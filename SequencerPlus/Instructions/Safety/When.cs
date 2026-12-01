#region "copyright"

/*
    Copyright © 2016 - 2023 Stefan Berg <isbeorn86+NINA@googlemail.com> and the N.I.N.A. contributors

    This file is part of N.I.N.A. - Nighttime Imaging 'N' Astronomy.

    This Source Code Form is subject to the terms of the Mozilla Public
    License, v. 2.0. If a copy of the MPL was not distributed with this
    file, You can obtain one at http://mozilla.org/MPL/2.0/.
*/

#endregion "copyright"

using Newtonsoft.Json;
using NINA.Core.Enum;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer;
using NINA.Sequencer.Generators;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Utility;
using NINA.Sequencer.Validations;
using NINA.WPF.Base.Interfaces.Mediator;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;

namespace NINA.Plugin.SequencerPlus {

    [ExportMetadata("Name", "When")]
    [ExportMetadata("Description", "Runs a customizable set of instructions when the specified Expression is true.")]
    [ExportMetadata("Icon", "ShieldSVG")]
    [ExportMetadata("Category", "Sequencer+ (Expressions)")]
    [Export(typeof(ISequenceTrigger))]
    [JsonObject(MemberSerialization.OptIn)]
    [UsesExpressions]
    public partial class WhenSwitch : When, IValidatable, ITrueFalse {

        [ImportingConstructor]
        public WhenSwitch(ISafetyMonitorMediator safetyMediator, ISequenceMediator sequenceMediator, IApplicationStatusMediator applicationStatusMediator, ISwitchMediator switchMediator,
                IWeatherDataMediator weatherMediator, ICameraMediator cameraMediator, ITelescopeMediator telescopeMediator)
            : base(safetyMediator, sequenceMediator, applicationStatusMediator, switchMediator, weatherMediator, cameraMediator, telescopeMediator) {
        }

        public ICameraConsumer cameraConsumer { get; set; }

        public WhenSwitch(WhenSwitch cloneMe) : base(cloneMe.safetyMediator, cloneMe.sequenceMediator, cloneMe.applicationStatusMediator, cloneMe.switchMediator, cloneMe.weatherMediator, cloneMe.cameraMediator,
                cloneMe.telescopeMediator) {
            if (cloneMe != null) {
                CopyMetaData(cloneMe);
                // PredicateExpression copy handled by the generator-emitted Clone().
                Instructions = (IfContainer)cloneMe.Instructions.Clone();
                Instructions.AttachNewParent(Parent);
                Instructions.PseudoParent = this;
                Instructions.Name = cloneMe.Name;
                Instructions.Icon = cloneMe.Icon;
                OnceOnly = cloneMe.OnceOnly;
                Interrupt = cloneMe.Interrupt;
                IsExpanded = cloneMe.IsExpanded;
            }
        }

        [IsExpression]
        public partial double Predicate { get; set; }

        public bool Disabled { get; set; } = false;

        private bool iOnceOnly = false;

        [JsonProperty]
        public bool OnceOnly {
            get => iOnceOnly;
            set {
                iOnceOnly = value;
                RaisePropertyChanged();
            }
        }

        public string ValidateConstant(double temp) {
            if ((int)temp == 0) {
                return "False";
            } else if ((int)temp == 1) {
                return "True";
            }
            return string.Empty;
        }

        protected bool IsActive() {
            return ItemUtility.IsInRootContainer(Parent) && Parent.Status == SequenceEntityStatus.RUNNING && Status != SequenceEntityStatus.DISABLED;
        }

        public override bool Check() {
            Logger.Trace("When Check " + whenId + ", Expr = " + PredicateExpression.Definition);
            if (Disabled) {
                Logger.Trace("Check = TRUE (Disabled)");
                return true;
            }

            if (string.IsNullOrWhiteSpace(PredicateExpression.Definition)) {
                Logger.Trace("Check = TRUE (no expression)");
                return true;
            }

            PredicateExpression.Evaluate();

            if (!string.Equals(PredicateExpression.ValueString, "0", StringComparison.OrdinalIgnoreCase)
                    && PredicateExpression.Error == null) {
                Logger.Trace("Check = FALSE");
                return false;
            }
            Logger.Info("When Check = TRUE, Expr = " + PredicateExpression.Definition);
            return true;
        }

        public override string ToString() {
            return $"Trigger: {nameof(When)} Expression: {PredicateExpression?.Definition} Value: {PredicateExpression?.ValueString}";
        }

        public override bool AllowMultiplePerSet => true;

        // v3 Switches property removed — only consumer was deleted ExprComboControl.

        public new bool Validate() {
            CommonValidate();

            var i = new List<string>();
            if (string.IsNullOrWhiteSpace(PredicateExpression.Definition)) {
                i.Add("When requires an expression.");
            } else {
                Expression.ValidateExpressions(i, PredicateExpression);
                ExpressionHelper.AddPowerupsConflictIssues(i, PredicateExpression);
            }

            Issues = i;
            return i.Count == 0;
        }
    }
}
