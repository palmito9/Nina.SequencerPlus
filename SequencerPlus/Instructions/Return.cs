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
using NINA.Core.Model;
using NINA.Sequencer.Validations;
using NINA.Equipment.Interfaces.Mediator;
using System;
using System.Collections.Generic;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Container;
using NINA.Core.Utility;
using NINA.Sequencer.Logic;
using NINA.Plugin.SequencerPlus.Runtime;
using NINA.Sequencer.Generators;

namespace NINA.Plugin.SequencerPlus {

    [ExportMetadata("Name", "Return")]
    [ExportMetadata("Description", "Return a value from a Function")]
    [ExportMetadata("Icon", "MoveFocuserRelativeSVG")]
    [ExportMetadata("Category", "Sequencer+ (Fun-ctions)")]
    [Export(typeof(ISequenceItem))]
    [JsonObject(MemberSerialization.OptIn)]
    [UsesExpressions]
    public partial class Return : SequenceItem, IValidatable {
        private readonly FunctionArgumentBinder argumentBinder = new FunctionArgumentBinder();

        [ImportingConstructor]
        public Return(IFocuserMediator focuserMediator) {
            this.focuserMediator = focuserMediator;
            ResultExpression.Type = "Any";
        }

        private Return(Return cloneMe) : this(cloneMe.focuserMediator) {
            CopyMetaData(cloneMe);
        }

        public override void AfterParentChanged() {
            base.AfterParentChanged();
            Validate();
        }

        [IsExpression]
        public partial double Result { get; set; }

        [JsonProperty]
        [Obsolete("Use ResultExpression instead.")]
        public Expression RExpr {
            get => ResultExpression;
            set {
                ResultExpression.Definition = value?.Definition ?? string.Empty;
                RaisePropertyChanged(nameof(RExpr));
            }
        }
        public bool ShouldSerializeRExpr() => false;


        private IFocuserMediator focuserMediator;


        [JsonProperty]
        public string RelativePositionExpr {
            get => null;
            set {
                ResultExpression.Definition = value;
            }
        }
        public bool ShouldSerializeRelativePositionExpr() => false;

        private IList<string> issues = new List<string>();

        public IList<string> Issues {
            get => issues;
            set {
                issues = value;
                RaisePropertyChanged();
            }
        }

        public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            ISequenceContainer p = Parent;
            while (p != null) {
                if (p is TemplateContainer tc && tc.PseudoParent is Call c) {
                    p.Interrupt();
                    p.Status = NINA.Core.Enum.SequenceEntityStatus.FINISHED;
                    foreach (var item in p.Items) {
                        p.Status = NINA.Core.Enum.SequenceEntityStatus.FINISHED;
                    }
                    string resultName = c.ResultVariableExpression.Definition;
                    if (resultName == null || resultName.Length == 0) {
                        return Task.CompletedTask; // throw new SequenceEntityFailedException("There must be a result Variable specified in order to use the Return instruction");
                    }
                    Logger.Warning("Call " + tc.Items[0].Name + " with Arg1 = " + c.Argument1Expression.ValueString + " is returning: " + ResultExpression.ValueString);
                    argumentBinder.AssignResult(resultName, ResultExpression, tc);
                    c.ResultVariableExpression.Evaluate();
                    return Task.CompletedTask;
                }
                p = p.Parent;
            }
            throw new SequenceEntityFailedException("Return is not within a Call instruction");
        }

        public bool Validate() {
            var i = new List<string>();

            Expression.ValidateExpressions(i, ResultExpression);
            Issues = i;
            RaisePropertyChanged("Issues");
            return i.Count == 0;
        }

        public override string ToString() {
            return $"Category: {Category}, Item: {nameof(Return)}, Result: {ResultExpression.Value}";
        }
    }
}