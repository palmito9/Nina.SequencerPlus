using Newtonsoft.Json;
using NINA.Astrometry;
using NINA.Core.Enum;
using NINA.Core.Locale;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Core.Utility.Notification;
using NINA.Equipment.Interfaces;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Utility;
using NINA.Sequencer.Validations;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus {
    [ExportMetadata("Name", "Flip Scope")]
    [ExportMetadata("Description", "Performs a meridian flip: slews the scope to the target of the enclosing target container, without one to where the scope pointed before Wait to Pass Meridian stopped tracking, otherwise to where it points now.")]
    [ExportMetadata("Icon", "MeridianFlipSVG")]
    [ExportMetadata("Category", "Sequencer+ (Meridian Flip)")]
    [Export(typeof(ISequenceItem))]

    [JsonObject(MemberSerialization.OptIn)]

    public class DoFlip : SequenceItem, IValidatable {

        private ITelescopeMediator telescopeMediator;
        private IDomeMediator domeMediator;
        private IDomeFollower domeFollower;

        [ImportingConstructor]
        public DoFlip(ITelescopeMediator telescopeMediator, IDomeMediator domeMediator, IDomeFollower domeFollower) {
            this.telescopeMediator = telescopeMediator;
            this.domeMediator = domeMediator;
            this.domeFollower = domeFollower;
            Name = Name;
            Icon = Icon;
        }

        public DoFlip(DoFlip copyMe) : this(copyMe.telescopeMediator, copyMe.domeMediator, copyMe.domeFollower) {
            if (copyMe != null) {
                CopyMetaData(copyMe);
                Name = copyMe.Name;
                Icon = copyMe.Icon;
                FlipStatus = copyMe.FlipStatus;
            }
        }


        [JsonProperty]
        public String FlipStatus { get; set; }

        private IList<string> issues = new List<string>();

        public IList<string> Issues {
            get => issues;
            set {
                issues = value;
                RaisePropertyChanged();
            }
        }

        public override void AfterParentChanged() {
            Validate();
        }

        public async override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            progress.Report(new ApplicationStatus() { Status = Loc.Instance["LblFlippingScope"] });
            Coordinates targetCoordinates = FlipTarget();
            if (targetCoordinates == null) {
                throw new SequenceEntityFailedException("Flip Scope: no coordinates to flip to");
            }
            Logger.Info($"Meridian Flip - Scope will flip to coordinates RA: {targetCoordinates.RAString} Dec: {targetCoordinates.DecString} Epoch: {targetCoordinates.Epoch}");
            var flipsuccess = await telescopeMediator.MeridianFlip(targetCoordinates, token);
            Logger.Trace($"Meridian Flip - Successful flip: {flipsuccess}");

            var domeInfo = domeMediator.GetInfo();
            if (domeInfo.Connected && domeInfo.CanSetAzimuth && !domeFollower.IsFollowing) {
                progress.Report(new ApplicationStatus() { Status = Loc.Instance["LblSynchronizingDome"] });
                Logger.Info($"Meridian Flip - Synchronize dome to scope since dome following is not enabled");
                try {
                    if (!await domeFollower.TriggerTelescopeSync()) {
                        Notification.ShowWarning(Loc.Instance["LblDomeSyncFailureDuringMeridianFlip"]);
                        Logger.Warning("Meridian Flip - Synchronize dome operation didn't complete successfully. Moving on");
                    }
                } catch (Exception e) {
                    Notification.ShowWarning(Loc.Instance["LblDomeSyncFailureDuringMeridianFlip"]);
                    Logger.Error("Meridian Flip - Synchronize dome operation didn't complete successfully. Moving on", e);
                }
            }
        }

        // The target of the enclosing target container (as in Sequencer+ 3); without one, where the scope pointed before the
        // nearest earlier Wait to Pass Meridian stopped tracking; otherwise where it points now.
        private Coordinates FlipTarget() {
            Coordinates target = ItemUtility.RetrieveContextCoordinates(Parent)?.Coordinates;
            if (target != null && !(target.RADegrees == 0 && target.Dec == 0)) return target;
            return EarlierPassMeridian()?.PositionBeforeWaiting ?? telescopeMediator.GetCurrentPosition();
        }

        // The nearest Wait to Pass Meridian before this instruction, in the order the sequence runs, that has stopped
        // tracking in this run.
        private PassMeridian EarlierPassMeridian() {
            ISequenceItem item = this;
            ISequenceContainer container = Parent;
            while (container != null) {
                var items = container.GetItemsSnapshot().ToList();
                for (int i = items.IndexOf(item) - 1; i >= 0; i--) {
                    PassMeridian found = LastPassMeridianIn(items[i]);
                    if (found != null) return found;
                }
                item = container;
                container = container.Parent;
            }
            return null;
        }

        private static PassMeridian LastPassMeridianIn(ISequenceItem item) {
            if (item is PassMeridian passMeridian) return passMeridian.PositionBeforeWaiting != null ? passMeridian : null;
            if (item is ISequenceContainer container) {
                var items = container.GetItemsSnapshot().ToList();
                for (int i = items.Count - 1; i >= 0; i--) {
                    PassMeridian found = LastPassMeridianIn(items[i]);
                    if (found != null) return found;
                }
            }
            return null;
        }

        public override object Clone() {
            return new DoFlip(this) {
            };
        }

        public override string ToString() {
            return $"Category: {Category}, Item: DoFlip+";
        }

        public bool Validate() {
            var i = new List<string>();

            if (Status == SequenceEntityStatus.FINISHED) {
                FlipStatus = "Completed";
                RaisePropertyChanged("FlipStatus");
                return true;
            }

            var telescopeInfo = telescopeMediator.GetInfo();
            if (telescopeInfo == null || !telescopeInfo.Connected) {
                i.Add(Loc.Instance["LblTelescopeNotConnected"]);
                FlipStatus = "Telescope not connected";
                RaisePropertyChanged("FlipStatus");
            } else {
                Coordinates target = ItemUtility.RetrieveContextCoordinates(Parent)?.Coordinates;
                if (target == null || (target.RADegrees == 0 && target.Dec == 0)) {
                    target = EarlierPassMeridian()?.PositionBeforeWaiting ?? telescopeInfo.Coordinates;
                }

                if (target != null) {
                    FlipStatus = $"Scope will flip to coordinates RA: {target.RAString} Dec: {target.DecString} Epoch: {target.Epoch}";
                } else {
                    FlipStatus = "Cannot retrieve scope coordinates";
                }
                RaisePropertyChanged("FlipStatus");
            }

            Issues = i;
            return i.Count == 0;
        }
    }
}
