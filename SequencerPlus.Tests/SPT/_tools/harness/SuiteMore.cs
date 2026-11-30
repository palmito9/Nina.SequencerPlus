using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using static SPTestHarness.G;

namespace SPTestHarness {

    public static partial class G {
        public static ISequenceItem EndSeq() => (ISequenceItem)Build.Create(SP + "EndSequence");

        public static ISequenceItem OnceSafe(params object[] body) {
            var o = (ISequenceItem)Build.Create(SP + "OnceSafe");
            Fill(Slot(o, "Instructions"), body);
            return o;
        }
    }

    public static class SuiteEnd {
        public static void Build() {
            var s = NewSuite("ES", "SPT-04 End Sequence (no equipment).json", "End Sequence", "none",
                "End Sequence skips the rest of the Target area and the End area still runs. Kept in its own file because it ends every later test.");
            s.RunNotes = "Runs in under 5 s. No DONE marker is expected (End Sequence skips it; the checker flags a DONE); the END marker comes from the End area.";
            s.ExpectDone = false;
            s.Start.Add(DefGlobal("esAfter", "0"));
            s.Start.Add(DefGlobal("esReached", "0"));
            Canary("ES");
            Case("ES-01", "Instructions before End Sequence run (checked in the End area)", "end", SP + "EndSequence")
                .With(SetVar("esReached", "1"), EndSeq(), SetVar("esAfter", "1"), Fail("ES-02", "an instruction after End Sequence ran"));
            Case("ES-02", "Instructions after End Sequence are skipped (checked in the End area)", "end", SP + "EndSequence")
                .With(SetVar("esAfter", "2"), Fail("ES-02", "a later Target instruction set ran after End Sequence"));
            Case("ES-03", "The End area runs after End Sequence", "end", SP + "EndSequence")
                .Note("Its PASS marker is the first instruction of the End area, so a missing End area gives MISSING.");
            s.End.Remove(s.End.Items[0]);
            s.End.Add(Pass("ES-03"));
            s.End.Add(Assert("ES-01", "esReached == 1", "esReached={esReached} (expected 1: the instruction before End Sequence did not run)"));
            s.End.Add(Assert("ES-02", "esAfter == 0", "esAfter={esAfter} (1 = the item right after End Sequence ran, 2 = a later instruction set ran)"));
            s.End.Add(Ann($"{Prefix} END ES"));
            FinishSuite(s);
        }
    }

    public static class SuiteSafetyLogic {
        public static void Build() {
            var s = NewSuite("SF", "SPT-05 Safety logic via SAFE variable (no equipment).json", "Safety logic without a safety monitor", "none (works with or without a safety monitor)",
                "When Becomes Unsafe and Once Safe driven by the S+ 'SAFE' user variable override.");
            s.RunNotes = "Runs in about 20 s. Every When Becomes Unsafe / Once Safe sits in an instruction set bounded by a NINA Loop for Time Span (20-30 s), " +
                         "so a broken SAFE lookup becomes a FAIL instead of a hang; the 1 s wait at the start of each body caps a runaway loop at 1 Hz. " +
                         "Leave Interrupt off: with Interrupt on, When Becomes Unsafe cancels and restarts the whole sequence.";
            Canary("SF");
            Case("SF-U01", "When Becomes Unsafe fires once when SAFE turns 0 and stops when its body sets SAFE=1", "safety", SP + "WhenUnsafe")
                .With(DefVar("SAFE", "1"), DefVar("sfU1n", "0"), DefVar("sfU1at", "-1"),
                      Seq("SF-U01 C", Ann("SPTEST INFO SF-U01 a"), SetVar("SAFE", "0"), Ann("SPTEST INFO SF-U01 b"))
                          .With(WhenUnsafe(false, WaitS(1), SetVar("sfU1at", "SAFE"), Inc("sfU1n"), SetVar("SAFE", "1")), LoopN(1), TimeSpanSec(20)),
                      Assert("SF-U01", "sfU1n == 1 && sfU1at == 0", "body ran {sfU1n} times, SAFE was {sfU1at} when it fired (expected 1 and 0)"));
            Case("SF-U02", "When Becomes Unsafe re-runs its body until SAFE is restored", "safety", SP + "WhenUnsafe")
                .With(DefVar("SAFE", "1"), DefVar("sfU2n", "0"), DefVar("sfU2at", "0"),
                      Seq("SF-U02 C", Ann("SPTEST INFO SF-U02 a"), SetVar("SAFE", "0"), Ann("SPTEST INFO SF-U02 b"))
                          .With(WhenUnsafe(false, WaitS(1), SetVar("sfU2at", "sfU2at + SAFE"), Inc("sfU2n"), SetVar("SAFE", "if(sfU2n >= 2, 1, 0)")), LoopN(1), TimeSpanSec(20)),
                      Assert("SF-U02", "sfU2n == 2 && sfU2at == 0", "body ran {sfU2n} times, sum of SAFE at its starts={sfU2at} (expected 2 and 0)"));
            Case("SF-O01", "Once Safe runs its instructions when SAFE=1", "safety", SP + "OnceSafe")
                .With(DefVar("SAFE", "1"), DefVar("sfO1n", "0"),
                      Bound("SF-O01 bound 20 s", 20, OnceSafe(Inc("sfO1n"))),
                      Assert("SF-O01", "sfO1n == 1", "body ran {sfO1n} times (expected 1)"))
                .Known("Design question: Once Safe's wait honours SAFE, but its body is gated by a real-monitor SafetyMonitorCondition, so with no monitor (or an unsafe one) the body is skipped")
                .Note("PASSes when a connected safety monitor reports safe; FAILs (body skipped) with no monitor or an unsafe one, although SAFE=1 released the wait.");
            Case("SF-O02", "Once Safe waits while SAFE=0 and continues once SAFE=1", "safety", SP + "OnceSafe")
                .With(DefVar("SAFE", "0"), DefVar("sfO2rel", "0"), DefVar("sfO2seen", "-1"),
                      Bound("SF-O02 bound 30 s", 30,
                          Parallel("SF-O02 par",
                              Seq("SF-O02 waiter", OnceSafe(Ann("SPTEST INFO SF-O02 body")), SetVar("sfO2seen", "sfO2rel")),
                              Seq("SF-O02 releaser", WaitS(3), SetVar("sfO2rel", "1"), SetVar("SAFE", "1")))),
                      Assert("SF-O02", "sfO2seen == 1", "value seen when Once Safe released={sfO2seen} (1 = it waited for SAFE=1; 0 = it did not wait; -1 = it never released)"))
                .Note("Once Safe polls every 5 s, so this takes about 5 s.");
            FinishSuite(s);
        }
    }
}
