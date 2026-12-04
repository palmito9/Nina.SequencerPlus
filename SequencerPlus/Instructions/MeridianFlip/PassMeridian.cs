using Newtonsoft.Json;
using NINA.Astrometry;
using NINA.Core.Enum;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Equipment.Equipment.MyTelescope;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Profile.Interfaces;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Utility;
using NINA.Sequencer.Validations;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Globalization;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus {
    [ExportMetadata("Name", "Wait to Pass Meridian")]
    [ExportMetadata("Description", "Stops tracking and waits until the scope is 'Minutes after meridian' past the meridian, then resumes tracking. It does not wait when the scope is already that far past.")]
    [ExportMetadata("Icon", "MeridianFlipSVG")]
    [ExportMetadata("Category", "Sequencer+ (Meridian Flip)")]
    [Export(typeof(ISequenceItem))]

    [JsonObject(MemberSerialization.OptIn)]

    public class PassMeridian : SequenceItem, IValidatable {

        private ITelescopeMediator telescopeMediator;
        private IProfileService profileService;
        // A new instruction takes the profile's 'Minutes after meridian' when it is added; a loaded or copied one keeps its own.
        private bool takeProfileSetting = true;

        [ImportingConstructor]
        public PassMeridian(ITelescopeMediator telescopeMediator, IProfileService profileService) {
            this.telescopeMediator = telescopeMediator;
            this.profileService = profileService;
            Name = Name;
            Icon = Icon;
            Waiting = false;
            FlipStatus = "Waiting...";
            minutesAfterMeridian = ProfileMinutesAfterMeridian();
        }

        public PassMeridian(PassMeridian copyMe) : this(copyMe.telescopeMediator, copyMe.profileService) {
            if (copyMe != null) {
                CopyMetaData(copyMe);
                Name = copyMe.Name;
                Icon = copyMe.Icon;
                Waiting = false;
                FlipStatus = copyMe.FlipStatus;
                MinutesAfterMeridian = copyMe.MinutesAfterMeridian;
                takeProfileSetting = copyMe.takeProfileSetting;
            }
        }

        [JsonProperty]
        public String FlipStatus { get; set; }

        private double minutesAfterMeridian;

        // How far past the meridian the scope has to be before the instruction ends. Once set, it is no longer taken from
        // the profile.
        [JsonProperty]
        public virtual double MinutesAfterMeridian {
            get => minutesAfterMeridian;
            set {
                minutesAfterMeridian = value;
                takeProfileSetting = false;
                RaisePropertyChanged();
            }
        }

        // Where the scope pointed before this instruction stopped tracking, during the run. Flip Scope flips there when it
        // has no target.
        public Coordinates PositionBeforeWaiting { get; private set; }

        private IList<string> issues = new List<string>();

        public IList<string> Issues {
            get => issues;
            set {
                issues = value;
                RaisePropertyChanged();
            }
        }

        private bool Waiting { get; set; }

        private double ProfileMinutesAfterMeridian() => profileService?.ActiveProfile?.MeridianFlipSettings?.MinutesAfterMeridian ?? 0;

        [OnDeserialized]
        public void OnDeserialized(StreamingContext context) {
            takeProfileSetting = false;
        }

        public override void AfterParentChanged() {
            if (takeProfileSetting && Parent != null) {
                MinutesAfterMeridian = ProfileMinutesAfterMeridian();
            }
            Validate();
        }

        public override void ResetProgress() {
            base.ResetProgress();
            PositionBeforeWaiting = null;
        }

        // The time until a scope pointing at the position is MinutesAfterMeridian past the meridian, zero when it already
        // is. Its hour angle grows by one sidereal hour every 0.99727 hours.
        private TimeSpan TimeToPass(Coordinates position, double siderealTime) {
            if (position == null || double.IsNaN(siderealTime)) return TimeSpan.Zero;
            double hourAngle = AstroUtil.EuclidianModulus(siderealTime - position.Transform(Epoch.JNOW).RA + 12, 24) - 12;
            double siderealHours = MinutesAfterMeridian / 60 - hourAngle;
            return siderealHours <= 0 ? TimeSpan.Zero : TimeSpan.FromHours(siderealHours / SiderealShiftTrackingRate.SIDEREAL_SEC_PER_SI_SEC);
        }

        // The wait, from where the scope pointed before tracking stopped.
        protected virtual TimeSpan CalculateMinimumTimeRemaining() {
            TelescopeInfo info = telescopeMediator.GetInfo();
            return TimeToPass(PositionBeforeWaiting ?? info?.Coordinates, info?.SiderealTime ?? double.NaN);
        }

        public async override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            Logger.Trace("Meridian Flip - Passing meridian");

            TelescopeInfo info = telescopeMediator.GetInfo();
            if (info == null || !info.Connected) {
                throw new SequenceEntityFailedException(Loc.Instance["LblTelescopeNotConnected"]);
            }
            PositionBeforeWaiting = info.Coordinates;
            TimeSpan remainingTime = CalculateMinimumTimeRemaining();
            if (remainingTime <= TimeSpan.Zero) {
                Logger.Info($"Meridian Flip - The scope is already {MinutesAfterMeridian} minutes or more past the meridian; not waiting");
                FlipStatus = $"Already {MinutesAfterMeridian} minutes or more past the meridian";
                RaisePropertyChanged(nameof(FlipStatus));
                return;
            }

            progress.Report(new ApplicationStatus() { Status = Loc.Instance["LblStopTracking"] });

            Logger.Info("Meridian Flip - Stopping tracking to pass meridian; time remaining = " + remainingTime);
            Waiting = true;
            bool trackingStopped = false;
            bool passed = false;
            try {
                telescopeMediator.SetTrackingEnabled(false);
                trackingStopped = true;
                do {
                    progress.Report(new ApplicationStatus() { Status = remainingTime.ToString(@"hh\:mm\:ss") });

                    var delta = await CoreUtil.Delay(1000, token);

                    remainingTime -= delta;
                    if (MinutesAfterMeridian > 0) {
                        FlipStatus = $"Flip expected at {TimeString(remainingTime)}, {MinutesAfterMeridian} minutes after transit";
                    }
                    else {
                        FlipStatus = $"Flip expected at {TimeString(remainingTime)}";
                    }
                    RaisePropertyChanged("FlipStatus");
                } while (remainingTime.TotalSeconds >= 1);
                passed = true;
            } finally {
                if (!passed) {
                    Waiting = false;
                    FlipStatus = "Waiting...";
                    RaisePropertyChanged("FlipStatus");
                    if (trackingStopped) {
                        Logger.Info("Meridian Flip - Waiting to pass meridian ended early; resuming tracking");
                        try {
                            telescopeMediator.SetTrackingEnabled(true);
                        } catch (Exception ex) {
                            Logger.Error("Meridian Flip - Could not resume tracking: " + ex);
                        }
                    }
                }
            }
            progress.Report(new ApplicationStatus() { Status = Loc.Instance["LblResumeTracking"] });

            Waiting = false;
            Logger.Info("Meridian Flip - Resuming tracking after passing meridian");
            telescopeMediator.SetTrackingEnabled(true);
         }


        public override object Clone() {
            return new PassMeridian(this) {
            };
        }

        public override string ToString() {
            return $"Category: {Category}, Item: PassMeridian+";
        }
        private string TimeString(TimeSpan min) {
            return (DateTime.Now + min).ToString("T", CultureInfo.CurrentCulture);

        }

        public bool Validate() {
            var i = new List<string>();

            var telescopeInfo = telescopeMediator.GetInfo();
            if (Status == SequenceEntityStatus.FINISHED) {
                FlipStatus = "Completed";
            } else if (telescopeInfo == null || !telescopeInfo.Connected) {
                i.Add(Loc.Instance["LblTelescopeNotConnected"]);
                FlipStatus = "";
            } else if (!Waiting) {
                Coordinates target = ItemUtility.RetrieveContextCoordinates(Parent)?.Coordinates;
                if (target == null || (target.RADegrees == 0 && target.Dec == 0)) {
                    target = telescopeInfo.Coordinates;
                }
                TimeSpan wait = TimeToPass(target, telescopeInfo.SiderealTime);
                if (target == null) {
                    FlipStatus = "";
                } else if (wait == TimeSpan.Zero) {
                    FlipStatus = $"Already {MinutesAfterMeridian} minutes or more past the meridian; will not wait.";
                } else if (MinutesAfterMeridian == 0) {
                    FlipStatus = $"Expected at {TimeString(wait)}.";
                } else {
                    FlipStatus = $"Expected at {TimeString(wait)}, {MinutesAfterMeridian} minutes after transit.";
                }
            }
            RaisePropertyChanged("FlipStatus");

            Issues = i;
            return i.Count == 0;
        }
    }
}
