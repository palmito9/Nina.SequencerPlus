using NINA.Core.Utility;
using NINA.Equipment.Interfaces.ViewModel;
using NINA.Sequencer;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.WPF.Base.ViewModel;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel.Composition;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Input;

namespace NINA.Plugin.SequencerPlus {

    [Export(typeof(IDockableVM))]
    public class SequencerPlusPluginDockable : DockableVM {

        private static ISymbolBroker SymbolBroker;
        private static ConditionWatchdog ConditionWatchdog;
        private const char EXPR_DIVIDER = (char)0x0;
        private const char EXPR_INTERNAL_DIVIDER = (char)0x1;

        private static bool InhibitSave { get; set; } = false;

        public DockableExpression Exp { get; set; }
        public string ExpressionString { get; private set; }
        public static ObservableCollection<DockableExpression> ExpressionList { get; private set; } = new ObservableCollection<DockableExpression>();

        private GalaSoft.MvvmLight.Command.RelayCommand addInstruction;
        public ICommand AddInstruction => addInstruction ??= new GalaSoft.MvvmLight.Command.RelayCommand(PerformAddInstruction);

        [ImportingConstructor]
        public SequencerPlusPluginDockable(IProfileService profileService, ISymbolBroker symbolBroker) : base(profileService) {
            Title = "Sequencer+ Panel";
            SymbolBroker = symbolBroker;
            ExpressionString = SequencerPlusPlugin.DockableExpressions;
            BuildExprList();
            ConditionWatchdog = new ConditionWatchdog(UpdateData, TimeSpan.FromSeconds(5));
            ConditionWatchdog.Start();
        }

        private void BuildExprList() {
            InhibitSave = true;
            if (Exp == null) {
                // Placeholder DockableExpression used by the XAML bindings
                // (Exp.GenericData / GaugeSwitchData / WeatherData in DockableTemplates.xaml).
                // Use an empty definition so NCalc has nothing to resolve — passing a
                // non-literal name like "foo" forced NCalcParameterNotDefinedException
                // on every plugin startup.
                Exp = new DockableExpression("", SymbolBroker);
            }
            try {
                string[] l = ExpressionString.Split(EXPR_DIVIDER);
                foreach (string s in l) {
                    if (s.Length > 0) {
                        string[] parts = s.Split(EXPR_INTERNAL_DIVIDER);
                        DockableExpression expr = new DockableExpression(parts[0], SymbolBroker);
                        if (parts.Length > 1) expr.DisplayType = parts[1];
                        if (parts.Length > 2) expr.ConversionType = parts[2];
                        ExpressionList.Add(expr);
                    }
                }
            } finally {
                InhibitSave = false;
            }
        }

        public static Task UpdateData() {
            ISequenceItem runningItem = null;
            if (ExpressionList.Count > 0) {
                runningItem = SequencerPlusPlugin.GetRunningItem();
            }
            // Snapshot the list — entries can be removed concurrently by RemoveExpr
            // (the watchdog fires every 5s on its own thread).  Iterating the live
            // collection or touching a disposed Expression's NCalc state produces
            // the System.ObjectDisposedException flood seen in the debug output.
            foreach (DockableExpression e in ExpressionList.ToArray()) {
                try {
                    ISequenceEntity context = e.Context;
                    if (runningItem != null) {
                        e.Context = (ISequenceEntity)(object)runningItem;
                    }
                    e.SymbolBroker = SymbolBroker;
                    if (runningItem != null) {
                        e.Context = context;
                    }

                    // Pre-check every parameter reference against the broker before
                    // calling Evaluate.  NCalc throws (first-chance, then internally
                    // caught) NCalcParameterNotDefinedException for every unresolved
                    // parameter — the visible flood in the VS Output window comes
                    // from polling expressions like "Camera_Temperature" before the
                    // equipment is connected and the symbol is registered.
                    if (!AllReferencesResolved(e)) continue;

                    e.Evaluate(true);
                    e.DockableValue = "";
                } catch (ObjectDisposedException) {
                    // Expression was removed mid-iteration — skip silently.
                }
            }
            return Task.CompletedTask;
        }

        /// <summary>
        /// Returns true only when every parameter referenced by the expression
        /// can be resolved by the symbol broker.  Returns false (silently skips
        /// evaluation) when any reference is missing, so NCalc never sees an
        /// unknown parameter and never throws.
        /// </summary>
        private static bool AllReferencesResolved(NINA.Sequencer.Logic.Expression e) {
            if (e == null) return false;
            string def = e.Definition;
            if (string.IsNullOrWhiteSpace(def)) return false;
            var broker = e.SymbolBroker ?? SymbolBroker;
            if (broker == null) return false;
            var refs = e.References;
            if (refs == null || refs.Count == 0) {
                // No symbol references — literal expression, safe to evaluate.
                return true;
            }
            foreach (string r in refs) {
                if (string.IsNullOrEmpty(r)) continue;
                if (!broker.TryGetSymbol(r, out _)) return false;
            }
            return true;
        }

        public static void SaveDockableExpressions() {
            if (InhibitSave) return;
            int count = 0;
            StringBuilder sb = new StringBuilder();
            foreach (DockableExpression e in ExpressionList) {
                sb.Append(e.Definition);
                sb.Append(EXPR_INTERNAL_DIVIDER);
                sb.Append(e.DisplayType);
                sb.Append(EXPR_INTERNAL_DIVIDER);
                sb.Append(e.ConversionType);
                sb.Append(EXPR_DIVIDER);
                count++;
            }
            Logger.Info("SaveDockableExpressions saving " + count + " expressions");
            SequencerPlusPlugin.DockableExpressions = sb.ToString();
        }

        public static void RemoveExpr(DockableExpression e) {
            ExpressionList.Remove(e);
            SaveDockableExpressions();
        }

        private void PerformAddInstruction() {
            ExpressionList.Add(new DockableExpression("New", SymbolBroker));
            SaveDockableExpressions();
        }
    }
}
