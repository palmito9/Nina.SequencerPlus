using NINA.Core.Locale;
using NINA.Plugin.SequencerPlus;
using NINA.Sequencer;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using System.Collections;
using static SPTestHarness.G;

namespace SPTestHarness {

    public static partial class G {
        public const string TplGroup = "SequencerPlus Tests";

        public static ISequenceContainer DefFn(string name, string[] args, params object[] body) {
            var d = (ISequenceContainer)Build.Create(SP + "DefineFunction");
            Build.Set(d, "FunctionName", name);
            var coll = (IList)Build.Get(d, "Arguments");
            foreach (var a in args) coll.Add(new ArgumentItem(a));
            foreach (var b in body) AddAny(d, b);
            return d;
        }

        public static ISequenceItem Return(string definition) {
            var r = (ISequenceItem)Build.Create(SP + "ReturnFunction");
            Build.Expr(r, "ReturnExpr", definition);
            return r;
        }

        public static ISequenceContainer Call(string template, string result, params string[] labelDefPairs) {
            var c = (ISequenceContainer)Build.Create(SP + "CallFunction");
            Build.Set(c, "TemplateName", template);
            Build.Set(c, "Result", result ?? string.Empty);
            var coll = (IList)Build.Get(c, "Arguments");
            for (int i = 0; i + 1 < labelDefPairs.Length; i += 2) {
                var ea = new ExpressionArg(labelDefPairs[i], c);
                ea.Expression.Definition = labelDefPairs[i + 1];
                coll.Add(ea);
            }
            return c;
        }

        // A NINA linked template to one of the templates in TplGroup, named as NINA names one dropped from its template list:
        // what a v3 Template by Reference becomes when the sequence opens (TemplateReferenceConversion).
        public static ISequenceContainer Linked(string template) {
            var l = (LinkedTemplateContainer)Build.Create(typeof(LinkedTemplateContainer));
            l.TemplateReference = new TemplateReference { SourceKind = TemplateReferenceSourceKind.User, RelativePath = TplGroup + "/" + template + ".template.json", DisplayName = template };
            l.Name = string.Format(Loc.Instance["Lbl_SequenceContainer_LinkedTemplateContainer_DisplayName"], template);
            return l;
        }
    }

    public static class SuiteFunctions {
        const string CF = SP + "CallFunction";
        const string DF = SP + "DefineFunction";
        const string RF = SP + "ReturnFunction";
        const string LT = "NINA.Sequencer.Container.LinkedTemplateContainer";
        const string CallTwice = "S+ CallFunction: arguments undefined on every second run of the same instance (UserSymbol cache collision)";
        static readonly string[] FnErrors = { "Undefined: ", "already defined", "Instruction (Return|Call Function|Define Function) failed after", "Failed validation: .*(ReturnFunction|CallFunction)" };

        public static void Templates() {
            NewTemplate("SPTEST_FnAdd", TplGroup, DefFn("SPTEST_FnAdd", new[] { "a", "b" }, Return("a + b")))
                .Description = "Function a + b (used by FT-01..FT-03, FT-06 and the catalogue).";
            NewTemplate("SPTEST_FnStr", TplGroup, DefFn("SPTEST_FnStr", new[] { "s" }, Return("s")))
                .Description = "Returns its string argument (FT-05).";
            NewTemplate("SPTEST_FnEarly", TplGroup, DefFn("SPTEST_FnEarly", new string[0],
                    SetVar("ftEarlyBefore", "1"), Return("1"), SetVar("ftEarlyAfter", "1")))
                .Description = "Return in the middle of the body (FT-04). Needs caller variables ftEarlyBefore/ftEarlyAfter.";
            NewTemplate("SPTEST_FnOuter", TplGroup, DefFn("SPTEST_FnOuter", new[] { "n" },
                    DefVar("ftInner", "-1"),
                    Call("SPTEST_FnAdd", "ftInner", "a", "n", "b", "1"),
                    Return("ftInner")))
                .Description = "Calls SPTEST_FnAdd(n, 1) and returns the result (FT-06, nested call).";
            NewTemplate("SPTEST_FnCaller", TplGroup, DefFn("SPTEST_FnCaller", new string[0], Return("ftCaller + 1")))
                .Description = "Reads the caller's variable ftCaller (FT-07, dynamic scope).";
            NewTemplate("SPTEST_FnByRef", TplGroup, DefFn("SPTEST_FnByRef", new[] { "v" }, Inc("v"), Return("v")))
                .Description = "Adds 1 to its argument v with Set Variable and returns v; called with '_x', v is the caller's x (FT-09, FT-10).";
            NewTemplate("SPTEST_FnByRefOuter", TplGroup, DefFn("SPTEST_FnByRefOuter", new[] { "w" },
                    Call("SPTEST_FnByRef", "", "v", "_w"),
                    Return("w")))
                .Description = "Passes its argument w on to SPTEST_FnByRef as '_w' and returns w (FT-10, a reference passed on).";
            NewTemplate("SPTEST_TbrLeaf", TplGroup, Seq("SPTEST_TbrLeaf", Inc("ftTbrLeaf")))
                .Description = "Increments the caller's ftTbrLeaf (nested linked template).";
            NewTemplate("SPTEST_TbrBasic", TplGroup, Seq("SPTEST_TbrBasic", Inc("ftTbr"), Linked("SPTEST_TbrLeaf")))
                .Description = "Increments the caller's ftTbr and holds a linked template to SPTEST_TbrLeaf (FT-T01, FT-T02).";
        }

        public static void Build() {
            Templates();
            var s = NewSuite("FT", "SPT-02 Functions and templates (no equipment).json", "Functions and templates", "none",
                "Define Function / Call Function / Return, NINA linked templates (what a Template by Reference becomes), the 'argument already defined' issue, nested calls.");
            s.RunNotes = "Needs the SPTEST_* templates in <Templates>\\SequencerPlus Tests\\. Load the sequence and wait about 10 s (template expansion) before " +
                         "starting; the Start area also waits 10 s. Runs unattended in about 25 s. A toast 'The Constant/Variable a is already defined' " +
                         "during FT-03 is the defect under test. RELOAD the file before every run: a Call Function instance that already ran " +
                         "fails its next run (the FT-03 defect), so a second run in the same load gives artefact FAILs (FT-RELOAD catches it).";
            s.Start.Add(WaitS(10));

            Canary("FT");
            ReloadCanary("FT");
            Case("FT-01", "Call Function with numeric arguments returns a + b", "functions", CF, DF, RF)
                .With(DefVar("ftR1", "-1"),
                      Call("SPTEST_FnAdd", "ftR1", "a", "2", "b", "3"),
                      Assert("FT-01", "ftR1 == 5", "ftR1={ftR1} (expected 5)"));
            Case("FT-02", "Two Call Function instances in a row", "functions", CF)
                .With(DefVar("ftR2a", "-1"), DefVar("ftR2b", "-1"),
                      Call("SPTEST_FnAdd", "ftR2a", "a", "2", "b", "3"),
                      Call("SPTEST_FnAdd", "ftR2b", "a", "4", "b", "5"),
                      Assert("FT-02", "ftR2a == 5 && ftR2b == 9", "first={ftR2a} second={ftR2b} (expected 5 and 9)"));
            Case("FT-03", "The same Call Function runs twice in a loop (arguments 'already defined')", "functions", CF)
                .With(DefVar("ftR3", "-1"), DefVar("ftR3sum", "0"),
                      XErr("FT-03", Loop("FT-03 loop x2", 2,
                          SetVar("ftR3", "-1"),
                          Call("SPTEST_FnAdd", "ftR3", "a", "2", "b", "3"),
                          SetVar("ftR3sum", "ftR3sum + ftR3"))),
                      Assert("FT-03", "ftR3sum == 10", "sum={ftR3sum} (expected 10 = 5 + 5; 4 means the second run lost its arguments)"))
                .XAllow(FnErrors)
                .Known(CallTwice);
            Case("FT-03B", "The same Call Function runs three times in a loop", "functions", CF)
                .With(DefVar("ftR3b", "-1"),
                      XErr("FT-03B", Loop("FT-03B loop x3", 3,
                          SetVar("ftR3b", "-1"),
                          Call("SPTEST_FnAdd", "ftR3b", "a", "2", "b", "3"),
                          Obs("FT-03B", "r={ftR3b}"))))
                .AsMatch("^r=5$", "^r=5$", "^r=5$")
                .XAllow(FnErrors)
                .Known(CallTwice)
                .Note("Shows which executions lose their arguments (every second one, or all after the first).");
            Case("FT-04", "Return ends the function body early", "functions", RF)
                .With(DefVar("ftEarlyBefore", "0"), DefVar("ftEarlyAfter", "0"),
                      Call("SPTEST_FnEarly", ""),
                      Assert("FT-04", "ftEarlyBefore == 1 && ftEarlyAfter == 0", "before={ftEarlyBefore} after={ftEarlyAfter} (expected 1 and 0)"));
            Case("FT-05", "String argument in, string result out", "functions", CF, RF)
                .With(DefVar("ftR5", "'none'"),
                      Call("SPTEST_FnStr", "ftR5", "s", "'hello'"),
                      Assert("FT-05", "ftR5 == 'hello'", "ftR5={ftR5} (expected hello)"));
            Case("FT-06", "A nested Call Function passes its arguments", "functions", CF)
                .With(DefVar("ftR6", "-1"),
                      XErr("FT-06", Call("SPTEST_FnOuter", "ftR6", "n", "3")),
                      Assert("FT-06", "SequencerPlus.string_concat(ftR6, '') == '4'", "ftR6={ftR6} (expected 4 = 3 + 1)"))
                .XAllow(FnErrors)
                .Known("S+ CallFunction.Clone drops argument expressions, so calls inside a function body pass '{0}'");
            Case("FT-07", "A function body sees the caller's variables", "functions", CF)
                .With(DefVar("ftCaller", "9"), DefVar("ftR7", "-1"),
                      Call("SPTEST_FnCaller", "ftR7"),
                      Assert("FT-07", "ftR7 == 10", "ftR7={ftR7} (expected 10)"));
            Case("FT-08", "Result '_name' auto-creates the result variable, also for a second Call Function in the same instruction set", "functions", CF, RF)
                .With(XErr("FT-08",
                          Call("SPTEST_FnAdd", "_ftAuto8", "a", "1", "b", "2"),
                          Obs("FT-08", "r1={ftAuto8}"),
                          Call("SPTEST_FnAdd", "_ftAuto8", "a", "2", "b", "2"),
                          Obs("FT-08", "r2={ftAuto8}")))
                .AsMatch("^r1=3$", "^r2=4$")
                .XAllow(FnErrors)
                .XAllow("Result Variable '.*' is not defined")
                .Known("S+ CallFunction: a second Call Function with the same '_name' Result in the same instruction set cannot return its value " +
                       "(ReturnFunction: 'Result Variable ... is not defined'; CallFunction.Execute creates the '_name' Variable again on every execution)")
                .Note("Judged by the log checker: ftAuto8 does not exist before the first call, so an If predicate on it would put an 'Undefined' issue in NINA's pre-run checklist.");
            Case("FT-09", "An argument written _name is passed by reference, a plain argument by value", "functions", CF)
                .With(DefVar("ftRef9", "4"), DefVar("ftVal9", "4"), DefVar("ftR9a", "-1"), DefVar("ftR9b", "-1"),
                      Call("SPTEST_FnByRef", "ftR9a", "v", "_ftRef9"),
                      Call("SPTEST_FnByRef", "ftR9b", "v", "ftVal9"),
                      Assert("FT-09", "ftRef9 == 5 && ftR9a == 5 && ftVal9 == 4 && ftR9b == 5",
                          "by reference ftRef9={ftRef9} result={ftR9a} (expected 5 and 5; 4 = passed by value), by value ftVal9={ftVal9} result={ftR9b} (expected 4 and 5)"))
                .Note("As documented (section 9.2 of the documentation, decision D3): an argument that is '_' and a variable name binds the parameter to that variable, so the function's Set Variable on its parameter changes the caller's variable.");
            Case("FT-10", "A reference passed on to a nested Call Function reaches the caller's variable", "functions", CF)
                .With(DefVar("ftRef10", "7"), DefVar("ftR10", "-1"),
                      Call("SPTEST_FnByRefOuter", "ftR10", "w", "_ftRef10"),
                      Assert("FT-10", "ftRef10 == 8 && ftR10 == 8", "ftRef10={ftRef10} result={ftR10} (expected 8 and 8; 7 = the reference did not reach the caller)"));
            Case("FT-T01", "A linked template (what a Template by Reference becomes) runs the template, its nested linked template and sees outer variables", "templates", LT)
                .With(DefVar("ftTbr", "0"), DefVar("ftTbrLeaf", "0"),
                      Linked("SPTEST_TbrBasic"),
                      Assert("FT-T01", "ftTbr == 1 && ftTbrLeaf == 1", "template={ftTbr} nested={ftTbrLeaf} (expected 1 and 1)"))
                .Note("As v3's Template by Reference: the template's Set Variable reaches the variables of the instruction set around the linked template.");
            Case("FT-T02", "A linked template inside a 3-iteration loop", "templates", LT)
                .With(DefVar("ftTbr", "0"), DefVar("ftTbrLeaf", "0"),
                      Loop("FT-T02 loop x3", 3, Linked("SPTEST_TbrBasic")),
                      Assert("FT-T02", "ftTbr == 3 && ftTbrLeaf == 3", "template={ftTbr} nested={ftTbrLeaf} (expected 3 and 3)"));
            FinishSuite(s);
        }
    }
}
