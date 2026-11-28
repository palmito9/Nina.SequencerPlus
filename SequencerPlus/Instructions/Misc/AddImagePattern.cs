using Newtonsoft.Json;
using NINA.Core.Model;
using NINA.Sequencer.SequenceItem;
using System;
using System.ComponentModel.Composition;
using System.Threading;
using System.Threading.Tasks;
using System.Text.RegularExpressions;
using NINA.Sequencer.Validations;
using System.Collections.Generic;
using NINA.WPF.Base.Interfaces.ViewModel;
using NINA.Core.Utility.Notification;
using NINA.Sequencer.Generators;
using NINA.Sequencer.Logic;

namespace NINA.Plugin.SequencerPlus {
    [ExportMetadata("Name", "Add Image Pattern")]
    [ExportMetadata("Description", "Add an image pattern for file naming")]
    [ExportMetadata("Icon", "Pen_NoFill_SVG")]
    [ExportMetadata("Category", "Sequencer+ (Misc)")]
    [Export(typeof(ISequenceItem))]
    [JsonObject(MemberSerialization.OptIn)]
    [UsesExpressions]
    public partial class AddImagePattern : SequenceItem, IValidatable {

        public static IOptionsVM OptionsVM;

        [ImportingConstructor]
        public AddImagePattern(IOptionsVM options) : base() {
            Name = Name;
            Icon = Icon;
            OptionsVM = options;
        }

        public AddImagePattern(AddImagePattern copyMe) : this(OptionsVM) {
            if (copyMe != null) {
                CopyMetaData(copyMe);
                // ExprExpression copy handled by the generator-emitted Clone().
                Identifier = copyMe.Identifier;
                PatternDescription = copyMe.PatternDescription;
            }
        }

        [IsExpression]
        public partial string Expr { get; set; }

        [JsonProperty]
        public string Identifier { get; set; } = string.Empty;

        public override string ToString() {
            return $"AddImagePattern: {Identifier}, Expr: {ExprExpression?.Definition}";
        }

        public IList<String> Issues { get; set; } = new List<string>();

        public static readonly String VALID_SYMBOL = "^[A-Z]+$";

        private string ImagePatternAdded = String.Empty;

        [JsonProperty]
        public string PatternDescription { get; set; } = String.Empty;

        public class ImagePatternExpr {
            public ImagePatternExpr(ImagePattern p, Expression e) {
                Pattern = p;
                Expr = e;
            }

            public ImagePattern Pattern;
            public Expression Expr;
        }

        public static IList<ImagePatternExpr> ImagePatterns = new List<ImagePatternExpr>();

        public bool Validate() {
            if (Parent == null || Parent.Parent == null) return true;

            IList<string> i = new List<string>();

            string exprDef = ExprExpression?.Definition ?? string.Empty;
            string desc = PatternDescription ?? string.Empty;

            if (Identifier.Length == 0 || exprDef.Length == 0 || desc.Length == 0) {
                i.Add("A name, value, and description must be specified");
            } else if (!Regex.IsMatch(Identifier, VALID_SYMBOL)) {
                i.Add("The name of an image pattern token must be all uppercase alphabetic characters");
            } else {
                // Register it once
                if (ImagePatternAdded.Length == 0) {
                    ImagePatterns.Add(new ImagePatternExpr(new ImagePattern("$$" + Identifier + "$$", desc, "Sequencer+"), ExprExpression));
                    OptionsVM.AddImagePattern(new ImagePattern("$$" + Identifier + "$$", desc, "Sequencer+") { Value = "6.66" });
                    ImagePatternAdded = Identifier;
                    Notification.ShowInformation("Image pattern '" + Identifier + "' added");
                }
            }

            Expression.ValidateExpressions(i, ExprExpression);
            ExpressionHelper.AddPowerupsConflictIssues(i, ExprExpression);

            Issues = i;
            RaisePropertyChanged("Issues");
            return i.Count == 0;
        }

        public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            // Doesn't Execute
            return Task.CompletedTask;
        }
    }
}
