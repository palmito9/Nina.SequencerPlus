using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using System.Linq;
using static SPTestHarness.G;

namespace SPTestHarness {

    public static partial class G {

        public static void ClearItems(ISequenceContainer c) {
            foreach (var i in c.GetItemsSnapshot().ToList()) c.Remove(i);
        }

        public static ISequenceTrigger When(string predicate, bool onceOnly, bool interrupt, params object[] body) {
            var w = (ISequenceTrigger)Build.Create(SP + "WhenSwitch");
            Build.Expr(w, "PredicateExpression", predicate);
            Build.Set(w, "OnceOnly", onceOnly);
            Build.Set(w, "Interrupt", interrupt);
            Fill(Slot(w, "Instructions"), body);
            return w;
        }

        public static ISequenceTrigger WhenUnsafe(bool interrupt, params object[] body) {
            var w = (ISequenceTrigger)Build.Create(SP + "WhenUnsafe");
            Build.Set(w, "Interrupt", interrupt);
            Fill(Slot(w, "Instructions"), body);
            return w;
        }

        // NINA's Programmable Meridian Flip, which DIY Meridian Flip becomes. Its instructions see only global variables.
        public static ISequenceTrigger ProgrammableMeridianFlip(object[] beforeFlipActions, params object[] afterFlipActions) {
            var t = (ISequenceTrigger)Build.Create("NINA.Sequencer.Trigger.MeridianFlip.ProgrammableMeridianFlipTrigger");
            Fill(Slot(t, "BeforeFlipActions"), beforeFlipActions);
            Fill(Slot(t, "AfterFlipActions"), afterFlipActions);
            return t;
        }

        // NINA's Trigger On Unsafe, which When Becomes Unsafe becomes when its sequence does not use SAFE. Its
        // instructions see only global variables.
        public static ISequenceTrigger TriggerOnUnsafe(object[] beforeWaitForSafe, params object[] afterWaitForSafe) {
            var t = (ISequenceTrigger)Build.Create("NINA.Sequencer.Trigger.SafetyMonitor.TriggerOnUnsafe");
            Fill(Slot(t, "BeforeWaitForSafe"), beforeWaitForSafe);
            Fill(Slot(t, "AfterWaitForSafe"), afterWaitForSafe);
            return t;
        }

        public static ISequenceTrigger Interrupt(params object[] runnerItems) {
            var t = (ISequenceTrigger)Build.Create(SP + "InterruptTrigger");
            var runner = Slot(t, "Runner");
            ClearItems(runner);
            Fill(runner, runnerItems);
            return t;
        }

        public static ISequenceTrigger AfTrigger(params object[] runnerItems) {
            var t = (ISequenceTrigger)Build.Create(SP + "AutofocusTrigger");
            var runner = Slot(t, "TriggerRunner");
            ClearItems(runner);
            Fill(runner, runnerItems);
            return t;
        }

        public static ISequenceTrigger Diy(ISequenceTrigger inner, params object[] body) {
            var t = (ISequenceTrigger)Build.Create(SP + "DIYTrigger");
            var runner = Slot(t, "TriggerRunner");
            if (inner != null) ((ITriggerable)runner).Add(inner);
            Fill(runner, body);
            return t;
        }

        public static ISequenceTrigger CondTrigger(string predicate, ISequenceTrigger inner) {
            var t = (ISequenceTrigger)Build.Create(SP + "ConditionalTrigger");
            Build.Expr(t, "PredicateExpression", predicate);
            var runner = Slot(t, "TriggerRunner");
            if (inner != null) ((ITriggerable)runner).Add(inner);
            return t;
        }

        public static ISequenceTrigger SafeTrigger(ISequenceTrigger inner) {
            var t = (ISequenceTrigger)Build.Create(SP + "SafeTrigger");
            var runner = Slot(t, "TriggerRunner");
            if (inner != null) ((ITriggerable)runner).Add(inner);
            return t;
        }

        public static ISequenceCondition RelaxedLoop(ISequenceCondition inner) {
            var c = (ISequenceCondition)Build.Create(SP + "LoopTrigger");
            var runner = Slot(c, "TriggerRunner");
            ((IConditionable)runner).Add(inner);
            return c;
        }

        public static ISequenceContainer With(this ISequenceContainer c, params object[] triggersOrConditions) {
            foreach (var t in triggersOrConditions) Build.Attach(c, t);
            return c;
        }
    }

    public static class SuiteTriggers {
        const string WH = SP + "WhenSwitch";
        const string CT = SP + "ConditionalTrigger";
        const string DIY = SP + "DIYTrigger";
        const string IT = SP + "InterruptTrigger";
        const string AF = SP + "AutofocusTrigger";
        const string RL = SP + "LoopTrigger";
        const string PredicatePinned = "Pins the predicate of When and Conditional Trigger, which the S+ upgrader used to delete on every load (fixed by patches 01 and 01b): a lost predicate makes this case fail.";

        public static void Build() {
            var s = NewSuite("TR", "SPT-03 Triggers (no equipment).json", "Triggers without equipment", "none",
                "When, Conditional Trigger, DIY Trigger, Interrupt Trigger, Autofocus Trigger (custom body), Relaxed Loop. All Whens use Interrupt=false.");
            s.RunNotes = "Runs unattended in about 40 s. RELOAD the file before every run: Interrupt and Autofocus triggers fire only once per loaded instance " +
                         "(TR-RELOAD fails and marks the run untrusted otherwise). Each load logs one ERROR from the S+ upgrader for every Interrupt Trigger " +
                         "(known defect, see README).";

            Canary("TR");
            ReloadCanary("TR");
            Case("TR-W01", "When fires at the next boundary after its predicate turns true", "when", WH)
                .With(DefVar("trW1", "0"), DefVar("trW1n", "0"),
                      Seq("TR-W01 C", Ann("SPTEST INFO TR-W01 before"), SetVar("trW1", "1"), Ann("SPTEST INFO TR-W01 after"))
                          .With(When("trW1 == 1", false, false, SetVar("trW1", "0"), Inc("trW1n"))),
                      Assert("TR-W01", "trW1n == 1", "fired {trW1n} times (expected 1)"))
                .Note(PredicatePinned);
            Case("TR-W02", "When re-fires at every boundary while its predicate stays true", "when", WH)
                .With(DefVar("trW2", "0"), DefVar("trW2n", "0"),
                      Seq("TR-W02 C", SetVar("trW2", "1"), Ann("SPTEST INFO TR-W02 a"), Ann("SPTEST INFO TR-W02 b"), SetVar("trW2", "0"), Ann("SPTEST INFO TR-W02 c"))
                          .With(When("trW2 == 1", false, false, Inc("trW2n"))),
                      Assert("TR-W02", "trW2n == 3", "fired {trW2n} times (expected 3: before a, before b, before the reset)"))
                .Note(PredicatePinned);
            Case("TR-W03", "When with OnceOnly fires once, after its predicate turned true", "when", WH)
                .With(DefVar("trW3", "0"), DefVar("trW3n", "0"), DefVar("trW3at", "-1"),
                      Seq("TR-W03 C", SetVar("trW3", "1"), Ann("SPTEST INFO TR-W03 a"), Ann("SPTEST INFO TR-W03 b"), SetVar("trW3", "0"), Ann("SPTEST INFO TR-W03 c"))
                          .With(When("trW3 == 1", true, false, SetVar("trW3at", "trW3"), Inc("trW3n"))),
                      Assert("TR-W03", "trW3n == 1 && trW3at == 1", "fired {trW3n} times, trW3 was {trW3at} when it fired (expected 1 and 1)"))
                .Note(PredicatePinned);
            Case("TR-W04", "When with a false predicate never fires (v4 predicate survives load)", "when", WH)
                .With(DefVar("trW4", "0"), DefVar("trW4n", "0"),
                      Seq("TR-W04 C", Ann("SPTEST INFO TR-W04 x"))
                          .With(When("trW4 == 1", true, false, Inc("trW4n"))),
                      Assert("TR-W04", "trW4n == 0", "fired {trW4n} times although trW4 stayed 0 (predicate lost on load?)"))
                .Note("Pins the When predicate from the other side: this case fails if the When fires although its predicate stays false. A When without a predicate never fires, so a lost predicate fails TR-W01..W03 instead.");
            Case("TR-CT01", "Conditional Trigger with a false predicate keeps its inner trigger inactive", "conditional", CT, IT)
                .With(DefVar("trCt1n", "0"),
                      Seq("TR-CT01 C", Ann("SPTEST INFO TR-CT01 a"), Ann("SPTEST INFO TR-CT01 b"))
                          .With(CondTrigger("0", Interrupt(Inc("trCt1n")))),
                      Assert("TR-CT01", "trCt1n == 0", "inner trigger ran {trCt1n} times (expected 0)"))
                .Note(PredicatePinned + " It also pins the Conditional Trigger's skip of a false predicate (fixed by patch 02).");
            Case("TR-CT02", "Conditional Trigger lets its inner trigger fire only once its predicate is true", "conditional", CT, IT)
                .With(DefVar("trCt2v", "0"), DefVar("trCt2n", "0"), DefVar("trCt2at", "-1"),
                      Seq("TR-CT02 C", Ann("SPTEST INFO TR-CT02 a"), SetVar("trCt2v", "1"), Ann("SPTEST INFO TR-CT02 b"), Ann("SPTEST INFO TR-CT02 c"))
                          .With(CondTrigger("trCt2v == 1", Interrupt(SetVar("trCt2at", "trCt2v"), Inc("trCt2n")))),
                      Assert("TR-CT02", "trCt2n == 1 && trCt2at == 1", "inner trigger ran {trCt2n} times, trCt2v was {trCt2at} when it fired (expected 1 and 1)"))
                .Note(PredicatePinned + " It also pins the Conditional Trigger's skip of a false predicate (fixed by patch 02).");
            Case("TR-D01", "DIY Trigger runs its body each time the underlying When turns true", "diy", DIY, WH)
                .With(DefVar("trD1", "0"), DefVar("trD1n", "0"), DefVar("trD1seen", "0"),
                      Seq("TR-D01 C", SetVar("trD1", "1"), Ann("SPTEST INFO TR-D01 d1"), SetVar("trD1", "1"), Ann("SPTEST INFO TR-D01 d2"))
                          .With(Diy(When("trD1 == 1", false, false), SetVar("trD1seen", "trD1seen + trD1"), SetVar("trD1", "0"), Inc("trD1n"))),
                      Assert("TR-D01", "trD1n == 2 && trD1seen == 2", "DIY body ran {trD1n} times and saw trD1 == 1 {trD1seen} times (expected 2 and 2)"))
                .Note(PredicatePinned + " (the inner When)");
            Case("TR-D02", "DIY Trigger with a one-shot underlying trigger runs its body once", "diy", DIY, IT)
                .With(DefVar("trD2n", "0"),
                      Seq("TR-D02 C", Ann("SPTEST INFO TR-D02 a"), Ann("SPTEST INFO TR-D02 b"), Ann("SPTEST INFO TR-D02 c"))
                          .With(Diy(Interrupt(), Inc("trD2n"))),
                      Assert("TR-D02", "trD2n == 1", "DIY body ran {trD2n} times (expected 1)"));
            Case("TR-IT01", "Interrupt Trigger fires once across 3 loop iterations", "interrupt", IT)
                .With(DefVar("trIt1n", "0"),
                      Loop("TR-IT01 L x3", 3, Ann("SPTEST INFO TR-IT01 i"))
                          .With(Interrupt(Inc("trIt1n"), Ann("SPTEST INFO TR-IT01 fired"))),
                      Assert("TR-IT01", "trIt1n == 1", "fired {trIt1n} times (expected 1)"));
            Case("TR-AF01", "Autofocus Trigger fires exactly once per loaded instance", "autofocus", AF)
                .With(Loop("TR-AF01 L x3", 3, Ann("SPTEST INFO TR-AF01 i"))
                          .With(AfTrigger(Obs("TR-AF01", "fired"))))
                .AsMatch("^fired$")
                .Note("The default body (Run Autofocus) is replaced by an Annotation so no focuser or camera is needed; the S+ UI does not let users edit this body, " +
                      "and its runner has no parent, so the body deliberately uses no variables. The log checker requires exactly one 'fired' line.");
            Case("TR-RL01", "Relaxed Loop with a Loop While condition repeats while true", "relaxed", RL)
                .With(DefVar("trRl", "0"),
                      Seq("TR-RL01 L", Ann("SPTEST INFO TR-RL01 iter {trRl}"), Inc("trRl"))
                          .With(RelaxedLoop(LoopWhile("trRl < 3")), LoopWhile("trRl < 10")),
                      Assert("TR-RL01", "trRl == 3", "trRl={trRl} (expected 3; 10 means only the Loop While guard stopped it)"));
            Case("TR-RL02", "Relaxed Loop with Loop for Time Span (7 s) expires", "relaxed", RL)
                .With(DefVar("trRl2", "0"),
                      Seq("TR-RL02 L", WaitS(2), Inc("trRl2"))
                          .With(RelaxedLoop(TimeSpanSec(7)), LoopWhile("trRl2 < 6")),
                      Assert("TR-RL02", "trRl2 >= 2 && trRl2 <= 3", "iterations={trRl2} (expected 2-3; 6 means the time span never expired and only the Loop While guard stopped it)"))
                .Known("LoopTrigger forwards no SequenceBlock hooks, so a Time Span condition inside a Relaxed Loop never starts its clock");
            Case("TR-RL03", "Relaxed Loop lets the running instruction finish when its condition turns false (no interrupt)", "relaxed", RL)
                .With(DefVar("trRl3go", "1"), DefVar("trRl3n", "0"), DefVar("trRl3t0", "0"), DefVar("trRl3t1", "0"),
                      SnapNow("trRl3t0"),
                      Bound("TR-RL03 bound 40 s", 40,
                          Parallel("TR-RL03 par",
                              Seq("TR-RL03 L", Inc("trRl3n"), WaitS(10)).With(RelaxedLoop(LoopWhile("trRl3go == 1")), LoopWhile("trRl3n < 2")),
                              Seq("TR-RL03 stopper", WaitS(2), SetVar("trRl3go", "0")))),
                      SnapNow("trRl3t1"),
                      Assert("TR-RL03", "trRl3t0 > 0 && trRl3n == 1 && trRl3t1 - trRl3t0 >= 9 && trRl3t1 - trRl3t0 <= 16",
                          "passes={trRl3n} elapsed={trRl3t1 - trRl3t0} s (expected 1 pass of about 10 s; about 5 s = the wait was interrupted like a strict Loop While; 2 passes = the condition was never re-checked)"))
                .Note("The condition turns false 2 s into a 10 s wait. A NINA Loop While would interrupt the wait (5 s watchdog); a Relaxed Loop must let it finish and then stop.");
            FinishSuite(s);
        }
    }
}
