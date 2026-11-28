using Newtonsoft.Json;
using NINA.Core.Model;
using NINA.Core.Utility;
using NINA.Sequencer.DragDrop;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using System;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace NINA.Plugin.SequencerPlus {
    [ExportMetadata("Name", "Send via GNS")]
    [ExportMetadata("Description", "Send a message via GNS, including Sequencer+ Expressions.")]
    [ExportMetadata("Icon", "Pen_NoFill_SVG")]
    [ExportMetadata("Category", "Sequencer+ (Fun-ctions)")]
    [Export(typeof(ISequenceItem))]
    [JsonObject(MemberSerialization.OptIn)]
    public class GNSSend : IfCommand {

        [ImportingConstructor]
        public GNSSend() {
            Condition = new IfContainer();
            Instructions = new IfContainer();
            DropIntoIfCommand = new GalaSoft.MvvmLight.Command.RelayCommand<DropIntoParameters>(DropIntoCondition);
        }
        public GNSSend(GNSSend copyMe) : this() {
            if (copyMe != null) {
                CopyMetaData(copyMe);
                Condition = (IfContainer)copyMe.Condition.Clone();
                Instructions = (IfContainer)copyMe.Instructions.Clone();
            }
        }

        public override object Clone() {
            return new GNSSend(this) {
            };
        }

        public ICommand DropIntoIfCommand { get; set; }

        /// <summary>
        /// Expands `{expression}` placeholders in the message using NINA's
        /// ExpressionExpander (which talks to ISymbolBroker for symbol resolution).
        /// </summary>
        public string ProcessedScript(string message) {
            return ExpressionExpander.Expand(message, SymbolBroker ?? SequencerPlusPlugin.SymbolBroker, this);
        }


        public override async Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            ISequenceItem condition = Condition.Items[0];

            if (condition == null) {
                Status = NINA.Core.Enum.SequenceEntityStatus.FAILED;
                return;
            }

            // Execute the conditional
            condition.Status = NINA.Core.Enum.SequenceEntityStatus.CREATED;

            var messageProperty = condition.GetType().GetProperty("Text");
            if (messageProperty == null) {
                throw new SequenceEntityFailedException("Not a GNS instruction?");
            }
            string message = (string)messageProperty.GetValue(condition);
            if (message == null) {
                throw new SequenceEntityFailedException("Message is null?");
            }
            message = message.Replace('\t', ' ');
            var processedMessage = ProcessedScript(message);
            Logger.Info("Sending to GNS: " + processedMessage);
            if (processedMessage == null) {
                throw new SequenceEntityFailedException("Processed message is null?");
            }
            messageProperty.SetValue(condition, processedMessage, null);
            condition.AttachNewParent(Parent);
            await condition.Run(progress, token);
            messageProperty.SetValue(condition, message, null);
        }

        // Allow only ONE instruction to be added to Condition
        public void DropIntoCondition (DropIntoParameters parameters) {
            lock (lockObj) {
                ISequenceItem item;
                var source = parameters.Source as ISequenceItem;

                if (source.Parent != null && !parameters.Duplicate) {
                    item = source;
                } else {
                    item = (ISequenceItem)source.Clone();
                }

                if (item.Parent != Condition) {
                    item.Parent?.Remove(item);
                    item.AttachNewParent(Condition);
                }

                Condition.Items.Clear();
                Condition.Items.Add(item);
           }
        }

        public override bool Validate() {
            Issues.Clear();
            if (Condition == null || Condition.Items.Count == 0) {
                issues.Add("There must be a GNS instruction included in this instruction");
            } else {
                var c = Condition.Items[0];

                var messageProperty = c.GetType().GetProperty("Text");
                if (messageProperty == null) {
                    issues.Add("This instruction cannot be used with Send via GNS");
                }
             }
            RaisePropertyChanged("Issues");
            return issues.Count == 0;
        }

        public override string ToString() {
            return $"Category: {Category}, Item: {nameof(GNSSend)}";
        }
    }
}
