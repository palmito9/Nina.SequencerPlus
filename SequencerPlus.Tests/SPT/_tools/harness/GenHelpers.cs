using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Utility;
using NINA.Sequencer.Trigger;
using System;
using System.Collections.Generic;
using System.Linq;

namespace SPTestHarness {

    public static partial class G {
        public const string SP = "NINA.Plugin.SequencerPlus.";
        public const string DefaultScriptPath = @"%USERPROFILE%\Documents\N.I.N.A\SequencerPlus Tests\_tools\sptest_exit.cmd";
        public static string ScriptPath = DefaultScriptPath;
        public static string MissingScriptPath => System.IO.Path.Combine(System.IO.Path.GetDirectoryName(ScriptPath), "sptest_no_such_script.cmd");

        // ---------- NINA core expression items ----------
        public static ISequenceItem DefVar(string name, string definition) {
            var v = (ISequenceItem)Build.Create("NINA.Sequencer.SequenceItem.Expressions.Variable");
            Build.Set(v, "Identifier", name);
            Build.Set(v, "OriginalDefinition", definition);
            return v;
        }

        public static ISequenceItem DefGlobal(string name, string definition) {
            var v = (ISequenceItem)Build.Create("NINA.Sequencer.SequenceItem.Expressions.GlobalVariable");
            Build.Set(v, "Identifier", name);
            Build.Set(v, "OriginalDefinition", definition);
            return v;
        }

        public static ISequenceItem DefConst(string name, string definition) {
            var v = (ISequenceItem)Build.Create("NINA.Sequencer.SequenceItem.Expressions.GlobalConstant");
            Build.Set(v, "Identifier", name);
            Build.Expr(v, "Expr", definition);
            return v;
        }

        public static ISequenceItem SetVar(string name, string definition) {
            var v = (ISequenceItem)Build.Create("NINA.Sequencer.SequenceItem.Expressions.ResetVariable");
            Build.Set(v, "Variable", name);
            Build.Expr(v, "Expr", definition);
            return v;
        }

        public static ISequenceItem Inc(string name) => SetVar(name, name + " + 1");

        public static ISequenceItem WaitS(int seconds) {
            var w = Build.Create<WaitForTimeSpan>();
            Build.Expr(w, "TimeExpression", seconds.ToString());
            return w;
        }

        public static ISequenceItem Script(string scriptText) {
            var s = Build.Create<ExternalScript>();
            Build.Set(s, "Script", scriptText);
            return s;
        }

        public static ISequenceItem ExitScript(string exitCodeExpression) => Script("\"" + ScriptPath + "\" {" + exitCodeExpression + "}");

        public static ISequenceContainer Cond(string predicate, params object[] children) {
            var c = (ISequenceContainer)Build.Create<ConditionalContainer>();
            Build.Expr(c, "PredicateExpression", predicate ?? string.Empty);
            foreach (var ch in children) AddAny(c, ch);
            return c;
        }

        public static ISequenceCondition LoopN(int n) {
            var c = Build.Create<LoopCondition>();
            Build.Expr(c, "IterationsExpression", n.ToString());
            return c;
        }

        public static ISequenceCondition LoopWhile(string predicate) {
            var c = (ISequenceCondition)Build.Create("NINA.Sequencer.Conditions.LoopWhile");
            Build.Expr(c, "PredicateExpression", predicate);
            return c;
        }

        public static ISequenceCondition TimeSpanSec(int seconds) {
            var c = (ISequenceCondition)Build.Create("NINA.Sequencer.Conditions.TimeSpanCondition");
            Build.Set(c, "Hours", 0);
            Build.Set(c, "Minutes", 0);
            Build.Set(c, "Seconds", seconds);
            return c;
        }

        public static ISequenceContainer Loop(string name, int n, params object[] children) {
            var c = Seq(name, children);
            Build.Attach(c, LoopN(n));
            return c;
        }

        public static ISequenceContainer Parallel(string name, params object[] branches) {
            var c = (ISequenceContainer)Build.Create<ParallelContainer>();
            c.Name = name;
            foreach (var b in branches) AddAny(c, b);
            return c;
        }

        public static object[] XErr(string id, params object[] children) {
            var list = new List<object> { Ann($"{Prefix} XERR BEGIN {id}") };
            list.AddRange(children);
            list.Add(Ann($"{Prefix} XERR END {id}"));
            return list.ToArray();
        }

        public static ISequenceItem SnapUptime(string var) => SetVar(var, "Uptime");

        public static ISequenceItem SnapNow(string var) => SetVar(var, "Now()");

        // A NINA-core safety net: the instruction set runs once and is interrupted after 'seconds'.
        public static ISequenceContainer Bound(string name, int seconds, params object[] children) {
            var c = Seq(name, children);
            Build.Attach(c, LoopN(1));
            Build.Attach(c, TimeSpanSec(seconds));
            return c;
        }

        // Two variable-driven If/Then/Else checks that must pass before any other verdict of the suite is trusted.
        public static TestCase Canary(string sid) {
            var id = sid + "-K01";
            var v = sid.ToLowerInvariant() + "K";
            return Case(id, "Canary: If/Then/Else selects Then for a true and Else for a false variable predicate", "canary", SP + "IfThenElse").AsCanary()
                .With(DefVar(v, "0"), DefVar(v + "t", "0"), DefVar(v + "e", "0"),
                      SetVar(v, "2"),
                      ITE(v + " == 2", new object[] { SetVar(v + "t", "1") }, new object[] { SetVar(v + "t", "-1") }, id + " true"),
                      ITE(v + " == 3", new object[] { SetVar(v + "e", "-1") }, new object[] { SetVar(v + "e", "1") }, id + " false"),
                      Assert(id, v + "t == 1 && " + v + "e == 1", "then-case={" + v + "t} else-case={" + v + "e} (expected 1 and 1; -1 = wrong branch, 0 = branch not run)"));
        }

        // An Interrupt Trigger fires once per LOADED instance; on a re-run without reloading it stays silent.
        public static TestCase ReloadCanary(string sid) {
            var id = sid + "-RELOAD";
            var g = "spt" + sid + "Fresh";
            return Case(id, "Reload canary: the file was freshly loaded (one-shot triggers armed)", "canary", SP + "InterruptTrigger").AsCanary()
                .With(DefGlobal(g, "0"),
                      Seq(id + " C", Ann("SPTEST INFO " + id + " probe")).With(Interrupt(SetVar(g, "1"))),
                      Assert(id, g + " == 1", "one-shot trigger did not fire: this loaded file already ran. Reload it, then run again"));
        }

        public static object[] FailFlag(string flag, object item) => new object[] { DefVar(flag, "0"), IfFailed(item, SetVar(flag, "1")) };

        public static ISequenceItem GuardMessageBox(string text) {
            var m = (ISequenceItem)Build.Create("NINA.Sequencer.SequenceItem.Utility.MessageBox");
            Build.Set(m, "Text", text);
            return m;
        }

        public static ISequenceItem SetVarToTime(string var, int h, int m, int s) {
            var v = (ISequenceItem)Build.Create("NINA.Sequencer.SequenceItem.Expressions.ResetVariableToDate");
            Build.Set(v, "Variable", var);
            var provider = Env.Factory.DateTimeProviders.First(p => p.GetType().Name == "TimeProvider");
            Build.Set(v, "SelectedProvider", provider);
            Build.Set(v, "Hours", h);
            Build.Set(v, "Minutes", m);
            Build.Set(v, "Seconds", s);
            return v;
        }

        public static ISequenceItem WaitUntil(string predicate) {
            var w = (ISequenceItem)Build.Create("NINA.Sequencer.SequenceItem.Utility.WaitUntil");
            Build.Expr(w, "PredicateExpression", predicate);
            return w;
        }

        public static ISequenceItem Core(string fullName, params (string prop, object value)[] props) {
            var o = (ISequenceItem)Build.Create(fullName);
            foreach (var p in props) {
                var pi = Build.Prop(o, p.prop);
                if (typeof(NINA.Sequencer.Logic.Expression).IsAssignableFrom(pi.PropertyType)) Build.Expr(o, p.prop, p.value?.ToString());
                else Build.Set(o, p.prop, p.value);
            }
            return o;
        }

        // ---------- S+ items ----------
        public static ISequenceItem InitArray(string name) {
            var a = (ISequenceItem)Build.Create(SP + "InitializeArray");
            Build.Set(a, "Identifier", name);
            return a;
        }

        public static ISequenceItem PutArray(string name, string index, string value) {
            var a = (ISequenceItem)Build.Create(SP + "PutArray");
            Build.Set(a, "Identifier", name);
            Build.Expr(a, "IndexExpression", index);
            Build.Expr(a, "ValueExpression", value);
            return a;
        }

        public static ISequenceItem GetArray(string name, string index, string resultVar) {
            var a = (ISequenceItem)Build.Create(SP + "GetArray");
            Build.Set(a, "Identifier", name);
            Build.Expr(a, "IndexExpression", index);
            Build.Set(a, "ResultVariable", resultVar);
            return a;
        }

        public static ISequenceContainer ForEachInArray(string name, string arrayName, string indexVar, string valueVar, params object[] children) {
            var c = (ISequenceContainer)Build.Create(SP + "ForEachInArray");
            c.Name = name;
            Build.Set(c, "Identifier", arrayName);
            Build.Set(c, "IndexVariable", indexVar);
            Build.Set(c, "ValueVariable", valueVar);
            foreach (var ch in children) AddAny(c, ch);
            return c;
        }

        public static ISequenceContainer ForEachList(string name, string variables, string list, params object[] children) {
            var c = (ISequenceContainer)Build.Create(SP + "ForEachList");
            c.Name = name;
            Build.Set(c, "Variable", variables);
            Build.Set(c, "ListExpression", list);
            foreach (var ch in children) AddAny(c, ch);
            return c;
        }

        public static ISequenceItem EIS(string target) {
            var e = (ISequenceItem)Build.Create(SP + "EndInstructionSet");
            Build.Set(e, "InstructionSetName", target);
            return e;
        }

        public static ISequenceItem Breakpoint(string reason) {
            var b = (ISequenceItem)Build.Create(SP + "Break");
            Build.Set(b, "Reason", reason);
            Build.Set(b, "InFlight", false);
            return b;
        }

        public static ISequenceItem WaitForever() {
            var w = (ISequenceItem)Build.Create(SP + "WaitIndefinitely");
            Build.Set(w, "InFlight", false);
            return w;
        }

        public static ISequenceContainer CV(string name, params object[] children) {
            var c = (ISequenceContainer)Build.Create(SP + "CVContainer");
            c.Name = name;
            foreach (var ch in children) AddAny(c, ch);
            return c;
        }

        public static ISequenceContainer Slot(object owner, string property) => (ISequenceContainer)Build.Get(owner, property);

        public static void Fill(ISequenceContainer slot, params object[] children) {
            foreach (var ch in children) AddAny(slot, ch);
        }

        public static ISequenceItem IfFailed(object watched, params object[] body) {
            var i = (ISequenceItem)Build.Create(SP + "IfFailed");
            Fill(Slot(i, "Condition"), watched);
            Fill(Slot(i, "Instructions"), body);
            return i;
        }

        public static ISequenceItem IfTimeout(int seconds, object watched, params object[] body) {
            var i = (ISequenceItem)Build.Create(SP + "IfTimeout");
            Build.Set(i, "Time", seconds);
            Fill(Slot(i, "Condition"), watched);
            Fill(Slot(i, "Instructions"), body);
            return i;
        }

        public static ISequenceItem RUAS(int waitSeconds, params object[] body) {
            var i = (ISequenceItem)Build.Create(SP + "RepeatUntilAllSucceed");
            Build.Expr(i, "WaitExpression", waitSeconds.ToString());
            Fill(Slot(i, "Instructions"), body);
            return i;
        }

        public static ISequenceItem ScriptPlus(string scriptText) {
            var s = (ISequenceItem)Build.Create(SP + "ExternalScript");
            Build.Set(s, "Script", scriptText);
            return s;
        }

        public static ISequenceItem ExitScriptPlus(string arguments) => ScriptPlus("\"" + ScriptPath + "\" " + arguments);
    }
}
