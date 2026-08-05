using Newtonsoft.Json;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Profile.Interfaces;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Imaging;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Trigger.Guider;
using NINA.Sequencer.Validations;
using NINA.WPF.Base.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.ViewModel;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Linq;
using System.Runtime.Serialization;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus {

    [ExportMetadata("Name", "Smart Subframe Exposure +")]
    [ExportMetadata("Description", "Take repeated subframe exposures with an optional filter and dither cadence.")]
    [ExportMetadata("Icon", "CameraSVG")]
    [ExportMetadata("Category", "Sequencer+ (Enhanced Instructions)")]
    [Export(typeof(ISequenceItem))]
    [Export(typeof(ISequenceContainer))]
    [JsonObject(MemberSerialization.OptIn)]
    public class SmartSubframeExposure : SequentialContainer, IImmutableContainer, IValidatable {
        private readonly IProfileService profileService;
        private readonly IFilterWheelMediator filterWheelMediator;

        [OnDeserializing]
        public void OnDeserializing(StreamingContext context) {
            Items.Clear();
            Conditions.Clear();
            Triggers.Clear();
        }

        [ImportingConstructor]
        public SmartSubframeExposure(
            IProfileService profileService,
            ICameraMediator cameraMediator,
            IImagingMediator imagingMediator,
            IImageSaveMediator imageSaveMediator,
            IImageHistoryVM imageHistoryVM,
            IFilterWheelMediator filterWheelMediator,
            IGuiderMediator guiderMediator,
            ISafetyMonitorMediator safetyMonitorMediator) {
            this.profileService = profileService;
            this.filterWheelMediator = filterWheelMediator;

            Add(new NINA.Sequencer.SequenceItem.FilterWheel.SwitchFilter(profileService, filterWheelMediator));
            Add(new TakeSubframeExposure(profileService, cameraMediator, imagingMediator, imageSaveMediator, imageHistoryVM));
            Add(new LoopCondition());
            Add(new NINA.Sequencer.Trigger.Guider.DitherAfterExposures(guiderMediator, imageHistoryVM, profileService, safetyMonitorMediator));
            IsExpanded = false;
        }

        private SmartSubframeExposure(SmartSubframeExposure source) {
            CopyMetaData(source);
            profileService = source.profileService;
            filterWheelMediator = source.filterWheelMediator;

            Add((ISequenceItem)source.GetSwitchFilter().Clone());
            Add((ISequenceItem)source.GetTakeExposure().Clone());
            Add((ISequenceCondition)source.GetLoopCondition().Clone());
            Add((ISequenceTrigger)source.GetDitherAfterExposures().Clone());
            FilterExpr = source.FilterExpr;
            ROIOption = source.ROIOption;
            ErrorBehavior = source.ErrorBehavior;
            Attempts = source.Attempts;
            IsExpanded = source.IsExpanded;
        }

        public NINA.Sequencer.SequenceItem.FilterWheel.SwitchFilter GetSwitchFilter() =>
            Items.OfType<NINA.Sequencer.SequenceItem.FilterWheel.SwitchFilter>().Single();

        public TakeSubframeExposure GetTakeExposure() => Items.OfType<TakeSubframeExposure>().Single();

        public LoopCondition GetLoopCondition() => Conditions.OfType<LoopCondition>().Single();

        public NINA.Sequencer.Trigger.Guider.DitherAfterExposures GetDitherAfterExposures() =>
            Triggers.OfType<NINA.Sequencer.Trigger.Guider.DitherAfterExposures>().Single();

        [JsonProperty]
        public Expression IterExpr {
            get => GetLoopCondition().IterationsExpression;
            set => GetLoopCondition().IterationsExpression = Rehome(value, GetLoopCondition());
        }

        [JsonProperty]
        public Expression DExpr {
            get => GetDitherAfterExposures().AfterExposuresExpression;
            set => GetDitherAfterExposures().AfterExposuresExpression = Rehome(value, GetDitherAfterExposures());
        }

        [JsonProperty]
        public Expression FExpr {
            get => GetSwitchFilter().XfilterExpression;
            set => GetSwitchFilter().XfilterExpression = Rehome(value, GetSwitchFilter());
        }

        [JsonProperty]
        public Expression RExpr {
            get => GetTakeExposure().ROIPctExpression;
            set => GetTakeExposure().ROIPctExpression = Rehome(value, GetTakeExposure());
        }

        [JsonProperty]
        public Expression XExpr {
            get => GetTakeExposure().LeftExpression;
            set => GetTakeExposure().LeftExpression = Rehome(value, GetTakeExposure());
        }

        [JsonProperty]
        public Expression YExpr {
            get => GetTakeExposure().TopExpression;
            set => GetTakeExposure().TopExpression = Rehome(value, GetTakeExposure());
        }

        [JsonProperty]
        public Expression WExpr {
            get => GetTakeExposure().WidthExpression;
            set => GetTakeExposure().WidthExpression = Rehome(value, GetTakeExposure());
        }

        [JsonProperty]
        public Expression HExpr {
            get => GetTakeExposure().HeightExpression;
            set => GetTakeExposure().HeightExpression = Rehome(value, GetTakeExposure());
        }

        [JsonProperty]
        public string IterationsExpr { get => null; set => IterExpr.Definition = value; }

        [JsonProperty]
        public string DitherExpr { get => null; set => DExpr.Definition = value; }

        [JsonProperty]
        public string FilterExpr {
            get => GetSwitchFilter().ComboBoxText;
            set => GetSwitchFilter().ComboBoxText = string.IsNullOrWhiteSpace(value) ? "(Current)" : value;
        }

        [JsonProperty]
        public string ROIOption {
            get => GetTakeExposure().ROIOption.ToString();
            set {
                if (Enum.TryParse(value, true, out SubframeType option)) {
                    GetTakeExposure().ROIOption = option;
                }
            }
        }

        public string[] ROIOptions => Enum.GetNames<SubframeType>();

        public bool IsROI => GetTakeExposure().ROIOption == SubframeType.ROI;

        public bool IsDimensions => GetTakeExposure().ROIOption == SubframeType.DIMENSIONS;

        public bool CanSubsample => GetTakeExposure().CameraInfo?.CanSubSample == true;

        public int IterationCount {
            get => GetLoopCondition().Iterations;
            set => GetLoopCondition().Iterations = value;
        }

        public int DitherCount {
            get => GetDitherAfterExposures().AfterExposures;
            set => GetDitherAfterExposures().AfterExposures = value;
        }

        public IReadOnlyList<string> FilterNames => profileService.ActiveProfile.FilterWheelSettings.FilterWheelFilters
            .Select(filter => filter.Name)
            .ToList();

        public string SelectedFilter { get; set; }

        public bool CVFilter => !string.IsNullOrWhiteSpace(FilterExpr) &&
            !FilterNames.Contains(FilterExpr) &&
            FilterExpr != "(Current)";

        public override object Clone() => new SmartSubframeExposure(this);

        public override TimeSpan GetEstimatedDuration() => GetTakeExposure().GetEstimatedDuration();

        public override Task Interrupt() => Parent?.Interrupt() ?? Task.CompletedTask;

        public override bool Validate() {
            var issues = new List<string>();
            ValidateChild(GetSwitchFilter(), issues);
            ValidateChild(GetTakeExposure(), issues);
            ValidateChild(GetLoopCondition(), issues);
            if (GetDitherAfterExposures().AfterExposures > 0) {
                ValidateChild(GetDitherAfterExposures(), issues);
            }

            Expression.ValidateExpressions(issues, IterExpr, DExpr, FExpr, RExpr, XExpr, YExpr, WExpr, HExpr);
            Issues = issues;
            RaisePropertyChanged(nameof(Issues));
            RaisePropertyChanged(nameof(CanSubsample));
            RaisePropertyChanged(nameof(FilterNames));
            return issues.Count == 0;
        }

        private static Expression Rehome(Expression value, ISequenceEntity context) =>
            value == null ? new Expression(string.Empty, context) : new Expression(value, context, value.Validator);

        private static void ValidateChild(object child, ICollection<string> issues) {
            if (child is IValidatable validatable) {
                validatable.Validate();
                foreach (var issue in validatable.Issues) {
                    issues.Add(issue);
                }
            }
        }
    }
}