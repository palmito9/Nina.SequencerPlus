using System;
using System.Collections.ObjectModel;
using NINA.Equipment.Equipment.MyFilterWheel;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Expressions;

namespace NINA.Plugin.SequencerPlus {

    public class DockableExpression : Expression {

        public static SequenceRootContainer PseudoRoot = new SequenceRootContainer();

        private bool isOpen;
        private string displayType = "Numeric";
        private string conversionType = "None";
        private const long ONE_YEAR = 31536000L;

        public override string Definition {
            get => base.Definition;
            set {
                base.Definition = value;
                if (value != null && value.Length == 0) {
                    SequencerPlusPluginDockable.RemoveExpr(this);
                }
                SequencerPlusPluginDockable.SaveDockableExpressions();
                RaisePropertyChanged("IsEditable");
            }
        }

        public override double Value {
            get => base.Value;
            set {
                base.Value = value;
                RaisePropertyChanged("IsEditable");
            }
        }

        public override string Error {
            get => base.Error;
            set {
                base.Error = value;
                RaisePropertyChanged("IsEditable");
            }
        }

        public bool IsEditable {
            get {
                ISequenceItem runningItem = SequencerPlusPlugin.GetRunningItem();
                if (runningItem != null) {
                    Context = (ISequenceEntity)(object)runningItem;
                }
                return UserSymbol.FindSymbol(Definition, ((IDroppable)Context).Parent) != null;
            }
            set { }
        }

        public bool IsOpen {
            get => isOpen;
            set {
                isOpen = value;
                RaisePropertyChanged("IsOpen");
                if (value) {
                    RaisePropertyChanged("DisplayType");
                    RaisePropertyChanged("ConversionType");
                }
            }
        }

        public string DisplayType {
            get => displayType;
            set {
                if (displayType != value) {
                    displayType = value;
                    RaisePropertyChanged("DisplayType");
                    RaisePropertyChanged("DockableValue");
                    SequencerPlusPluginDockable.SaveDockableExpressions();
                }
            }
        }

        public string ConversionType {
            get => conversionType;
            set {
                if (conversionType != value) {
                    conversionType = value;
                    RaisePropertyChanged("ConversionType");
                    RaisePropertyChanged("DockableValue");
                    SequencerPlusPluginDockable.SaveDockableExpressions();
                }
            }
        }

        public string DockableValue {
            get {
                Evaluate();
                if (Error != null) return Error;
                if (DisplayType.Equals("Numeric")) {
                    if (Value == double.NegativeInfinity) return StringValue;
                    if (ConversionType.Equals("C to F"))      return Math.Round(32.0 + Value * 9.0 / 5.0, 2) + "° F";
                    if (ConversionType.Equals("m/s to mph"))  return Math.Round(Value * 2.237, 2) + " mph";
                    if (ConversionType.Equals("kph to mph"))  return Math.Round(Value * 0.621, 2) + " mph";
                    if (ConversionType.Equals("hPa to inhg")) return Math.Round(Value * 0.0295, 2) + "\" hg";
                    return ExprValueString(Math.Round(Value, 2));
                }
                if (DisplayType.Equals("Boolean")) {
                    return Value != 0.0 ? "True" : "False";
                }
                FilterWheelInfo info = SequencerPlusPlugin.FilterWheelMediator.GetInfo();
                if (info == null || !info.Connected) return "Not connected";
                var filters = SequencerPlusPlugin.ProfileService.ActiveProfile.FilterWheelSettings.FilterWheelFilters;
                if (Value < filters.Count) return filters[(int)Value].Name;
                return "No filter";
            }
            set {
                RaisePropertyChanged("DockableValue");
            }
        }

        public DockableExpression(string definition, ISymbolBroker symbolBroker)
            : base(definition, (ISequenceEntity)(Variable)((SequenceItem)(object)new Variable()).Clone()) {
            ((IDroppable)Context).AttachNewParent((ISequenceContainer)(object)PseudoRoot);
            SymbolBroker = symbolBroker;
        }

        public static string ExprValueString(double value) {
            long start = DateTimeOffset.Now.ToUnixTimeSeconds() - ONE_YEAR;
            long end = start + (2 * ONE_YEAR);
            if (value > start && value < end) {
                DateTime dt = DateTimeOffset.FromUnixTimeSeconds((long)value).DateTime.ToLocalTime();
                if (dt.Day == DateTime.Now.Day + 1) return dt.ToShortTimeString() + " tomorrow";
                if (dt.Day == DateTime.Now.Day - 1) return dt.ToShortTimeString() + " yesterday";
                return dt.ToShortTimeString();
            }
            return value.ToString();
        }
    }
}
