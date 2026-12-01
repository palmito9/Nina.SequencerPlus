#region "copyright"

/*
    Copyright © 2016 - 2023 Stefan Berg <isbeorn86+NINA@googlemail.com> and the N.I.N.A. contributors

    This file is part of N.I.N.A. - Nighttime Imaging 'N' Astronomy.

    This Source Code Form is subject to the terms of the Mozilla Public
    License, v. 2.0. If a copy of the MPL was not distributed with this
    file, You can obtain one at http://mozilla.org/MPL/2.0/.
*/

#endregion "copyright"

using NINA.Equipment.Interfaces.Mediator;
using System;
using System.ComponentModel.Composition;
using NINA.Core.Enum;
using NINA.Sequencer.Utility;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.Mediator;
using NINA.Sequencer;
using NINA.Core.Utility;
using NINA.Sequencer.SequenceItem;

namespace NINA.Plugin.SequencerPlus {

    [ExportMetadata("Name", "When Becomes Unsafe")]
    [ExportMetadata("Description", "Runs a customizable set of instructions within seconds of an 'Unsafe' condition being recognized.")]
    [ExportMetadata("Icon", "ShieldSVG")]
    [ExportMetadata("Category", "Sequencer+ (Safety)")]
    [Export(typeof(ISequenceTrigger))]

    public class WhenUnsafe : When { 
 
        [ImportingConstructor]
        public WhenUnsafe (ISafetyMonitorMediator safetyMediator, ISequenceMediator sequenceMediator, IApplicationStatusMediator applicationStatusMediator, ISwitchMediator switchMediator,
                IWeatherDataMediator weatherMediator, ICameraMediator cameraMediator, ITelescopeMediator telescopeMediator) 
            : base(safetyMediator, sequenceMediator, applicationStatusMediator, switchMediator, weatherMediator, cameraMediator, telescopeMediator) {
        }

        protected WhenUnsafe(WhenUnsafe cloneMe) : base(cloneMe.safetyMediator, cloneMe.sequenceMediator, cloneMe.applicationStatusMediator, cloneMe.switchMediator, cloneMe.weatherMediator, cloneMe.cameraMediator,
                cloneMe.telescopeMediator) {
            if (cloneMe != null) {
                CopyMetaData(cloneMe);
                Instructions = (IfContainer)cloneMe.Instructions.Clone();
                Instructions.AttachNewParent(Parent);
                Instructions.PseudoParent = this;
                Instructions.Name = cloneMe.Name;
                Instructions.Icon = cloneMe.Icon;
                IsExpanded = cloneMe.IsExpanded;
            }
        }

        public override object Clone() {
            return new WhenUnsafe(this);
        }

        protected bool IsActive() {
            return ItemUtility.IsInRootContainer(Parent) && Parent.Status == SequenceEntityStatus.RUNNING && Status != SequenceEntityStatus.DISABLED;
        }

        public override string ToString() {
            return $"Trigger: {nameof(WhenUnsafe)}";
        }

        public static bool WasSafe = true;

        public static ISequenceItem RunningItem = null;

        public static bool CheckSafe(ISequenceEntity item, ISafetyMonitorMediator safetyMediator) {
            var info = safetyMediator.GetInfo();

            // NINA has no information until its safety monitor panel has registered; that counts as not connected.
            bool connected = info?.Connected == true;
            bool safe = !connected || info.IsSafe;

            if (!safe && WasSafe) {
                Logger.Info("IsSafe is now FALSE; connected = " + connected + ", IsSafe = " + info.IsSafe);
            } else if (safe && !WasSafe) {
                Logger.Info("IsSafe is TRUE");
            }

            WasSafe = safe;
            
            // v4: look up the user "SAFE" symbol via NINA's UserSymbol (the plugin's
            // v3 Symbol no longer carries an Expr field).  If present and non-zero,
            // that value overrides the safety-monitor reading.
            double safeValue = Double.NaN;
            NINA.Sequencer.Logic.UserSymbol sym = NINA.Sequencer.Logic.UserSymbol.FindSymbol("SAFE", item.Parent);
            // As in v3, a SAFE Variable overrides the monitor only once it has executed, and only with a valid
            // value: an unexecuted Variable, an evaluation error or NaN leaves the monitor reading in charge.
            if (sym != null && sym.Expr != null
                    && !(sym is NINA.Sequencer.SequenceItem.Expressions.Variable variable && !variable.Executed)) {
                sym.Expr.Evaluate(true);
                safeValue = sym.Expr.Value;
                if (sym.Expr.Error == null && !double.IsNaN(safeValue)) {
                    PluginGlobals.LogOnce("SAFE is defined with value: " + safeValue);
                    SPLogger.Debug("SAFE is defined with value: " + safeValue);
                    return (safeValue != 0);
                }
            }
            // Otherwise, it's the safety monitor value, safe when no monitor is connected
            return safe;
        }

        public override bool Check() {
            bool IsSafe = CheckSafe(this, safetyMediator);
            //Logger.Info("When Unsafe: Check returning " + ((IsSafe && IsActive()) ? "TRUE" : "FALSE"));
            return IsSafe; // && IsActive();
        }
    }
}