using System;
using System.Linq;
using static SPTestHarness.G;

namespace SPTestHarness {

    public static class SuiteLogic {
        const string ITE = SP + "IfThenElse";
        const string IFF = SP + "IfFailed";
        const string IFT = SP + "IfTimeout";
        const string RUASX = SP + "RepeatUntilAllSucceed";
        const string EISX = SP + "EndInstructionSet";
        const string XS = SP + "ExternalScript";
        const string C4 = "C4 (NINA >= 1066): SequentialStrategy pads each fast repeat to 250 ms after 10 fast iterations";

        public static void Build() {
            var s = NewSuite("LG", "SPT-01 Logic and expressions (no equipment).json", "Logic and expressions", "none",
                "If/Then/Else, If Fails, If Timed Out, Repeat Until All Succeed, End Instruction Set, Breakpoint, Wait Indefinitely, " +
                "Constant/Variable Container, arrays, For Each, the S+ expression functions, NINA core variables/constants, C4, A2/A3 observations, " +
                "External Script + exit codes.");
            s.RunNotes = "Runs unattended in about 1.5 minutes on NINA 1045 (about 2.5 minutes on 1066+ because of loop pacing). Starts no equipment. " +
                         "Breakpoint shows a 'Breakpoint: SPTEST LG-B01' toast and If Timed Out a 'Timed out!' toast; both close by themselves. " +
                         "LG-R01 and LG-XS01..XS03 run the trivial script _tools\\sptest_exit.cmd (a console window may flash). External Script + resets the " +
                         "user environment variable NINAESRC before every run; LG-XS02's script sets it, and LG-XS03's run resets it again. On some PCs that " +
                         "reset takes a minute or more per External Script + run (see LG-XS01), which adds up to a few minutes. " +
                         "Reload the file before re-running it.";

            Canaries();
            Variables();
            Functions();
            Arrays();
            ForEach();
            Flow();
            Containers();
            Observations();
            ExternalScripts();
            V3Functions();
            FinishSuite(s);
        }

        static void Canaries() {
            Case("LG-C01", "If/Then/Else: a true predicate runs Then only", "canary", ITE).AsCanary()
                .With(G.ITE("1 == 1", new object[] { Pass("LG-C01") }, new object[] { Fail("LG-C01", "Else ran for predicate 1 == 1") }));
            Case("LG-C02", "If/Then/Else: a false predicate runs Else only", "canary", ITE).AsCanary()
                .With(G.ITE("1 == 2", new object[] { Fail("LG-C02", "Then ran for predicate 1 == 2") }, new object[] { Pass("LG-C02") }));
            Case("LG-C03", "If/Then/Else truthiness: 0 is false, 2 is true", "canary", ITE)
                .With(DefVar("lgC03", "0"),
                      G.ITE("0", new object[] { SetVar("lgC03", "100") }, new object[] { SetVar("lgC03", "lgC03 + 1") }),
                      G.ITE("2", new object[] { SetVar("lgC03", "lgC03 + 10") }, new object[] { SetVar("lgC03", "100") }),
                      Assert("LG-C03", "lgC03 == 11", "lgC03={lgC03} (expected 11)"));
            Case("LG-C04", "Nested If/Then/Else", "canary", ITE)
                .With(G.ITE("1 == 1",
                    new object[] { G.ITE("1 == 2", new object[] { Fail("LG-C04", "inner Then ran for 1 == 2") }, new object[] { Pass("LG-C04") }) },
                    new object[] { Fail("LG-C04", "outer Else ran for 1 == 1") }));
            Case("LG-C05", "Then runs all its items in order, Else untouched (variable predicate)", "canary", ITE).AsCanary()
                .With(DefVar("lgC05", "0"), DefVar("lgC05p", "7"),
                      G.ITE("lgC05p == 7", new object[] { SetVar("lgC05", "lgC05 * 10 + 1"), SetVar("lgC05", "lgC05 * 10 + 2"), SetVar("lgC05", "lgC05 * 10 + 3") },
                                           new object[] { SetVar("lgC05", "-1") }),
                      Assert("LG-C05", "lgC05 == 123", "lgC05={lgC05} (expected 123)"));
            Case("LG-C06", "Else runs all its items in order, Then untouched (variable predicate)", "canary", ITE).AsCanary()
                .With(DefVar("lgC06", "0"), DefVar("lgC06p", "7"),
                      G.ITE("lgC06p == 8", new object[] { SetVar("lgC06", "-1") },
                                           new object[] { SetVar("lgC06", "lgC06 * 10 + 4"), SetVar("lgC06", "lgC06 * 10 + 5") }),
                      Assert("LG-C06", "lgC06 == 45", "lgC06={lgC06} (expected 45)"));
            Case("LG-C07", "If/Then/Else is re-evaluated on every loop iteration", "canary", ITE)
                .With(DefVar("lgC07i", "0"), DefVar("lgC07t", "0"), DefVar("lgC07e", "0"),
                      Loop("lgC07 loop x3", 3,
                          Inc("lgC07i"),
                          G.ITE("lgC07i % 2 == 1", new object[] { Inc("lgC07t") }, new object[] { Inc("lgC07e") })),
                      Assert("LG-C07", "lgC07t == 2 && lgC07e == 1", "then={lgC07t} else={lgC07e} (expected 2 and 1)"));
            Case("LG-C08", "An erroring predicate runs neither branch", "canary", ITE)
                .With(DefVar("lgC08", "0"),
                      XErr("LG-C08", G.ITE("lgC08late == 1", new object[] { SetVar("lgC08", "1") }, new object[] { SetVar("lgC08", "2") })),
                      DefVar("lgC08late", "1"),
                      Assert("LG-C08", "lgC08 == 0", "lgC08={lgC08} (1 = Then ran, 2 = Else ran, expected neither)"))
                .XRequire("error in PredicateExpression: Not Evaluated: lgC08late")
                .Note("lgC08late is defined after the If/Then/Else, so the predicate is 'Not Evaluated' at run time (an error) but only a warning at validation.");
        }

        static void Variables() {
            Case("LG-V01", "Define Scoped Variable and Set Variable", "variables", "NINA.Sequencer.SequenceItem.Expressions.Variable", "NINA.Sequencer.SequenceItem.Expressions.ResetVariable")
                .With(DefVar("lgV01", "5"),
                      SetVar("lgV01", "lgV01 * 2 + 1"),
                      Assert("LG-V01", "lgV01 == 11", "lgV01={lgV01} (expected 11)"));
            Case("LG-V02", "Define Variable (global) is visible from a sibling instruction set", "variables", "NINA.Sequencer.SequenceItem.Expressions.GlobalVariable")
                .With(Seq("LG-V02 define", DefGlobal("lgV02g", "7")),
                      Seq("LG-V02 read", Assert("LG-V02", "lgV02g == 7", "lgV02g={lgV02g} (expected 7)")));
            Case("LG-V03", "Define Constant is usable before its position", "variables", "NINA.Sequencer.SequenceItem.Expressions.GlobalConstant")
                .With(Assert("LG-V03", "lgV03k * 2 == 6", "lgV03k={lgV03k} (expected 3)"),
                      DefConst("lgV03k", "3"));
            Case("LG-V04", "String variables and string_concat", "variables", "NINA.Sequencer.SequenceItem.Expressions.ResetVariable")
                .With(DefVar("lgV04", "'ab'"),
                      SetVar("lgV04", "SequencerPlus.string_concat(lgV04, 'cd')"),
                      Assert("LG-V04", "lgV04 == 'abcd'", "lgV04={lgV04} (expected abcd)"));
            Case("LG-V05", "Set Variable to Date/Time with a fixed time (12:00:00 today)", "variables", "NINA.Sequencer.SequenceItem.Expressions.ResetVariableToDate")
                .With(DefVar("lgV05", "0"),
                      SetVarToTime("lgV05", 12, 0, 0),
                      Assert("LG-V05", "Hour(lgV05) == 12 && Minute(lgV05) == 0 && Day(lgV05) == Day()",
                          "lgV05={lgV05} hour={Hour(lgV05)} minute={Minute(lgV05)} day={Day(lgV05)} today={Day()} (expected today 12:00)"));
            Case("LG-V06", "Wait Until (NINA) waits until its predicate turns true", "variables", "NINA.Sequencer.SequenceItem.Utility.WaitUntil")
                .With(DefVar("lgV06", "0"), DefVar("lgV06done", "-1"),
                      Bound("lgV06 bound 30 s", 30,
                          Parallel("lgV06 parallel",
                              Seq("lgV06 waiter", WaitUntil("lgV06 == 1"), SetVar("lgV06done", "lgV06")),
                              Seq("lgV06 setter", WaitS(2), SetVar("lgV06", "1")))),
                      Assert("LG-V06", "lgV06done == 1", "value seen when Wait Until released={lgV06done} (1 = it waited; 0 = it did not wait; -1 = it never released)"))
                .Note("Wait Until polls every 5 s, so this takes about 5 s. The 30 s bound turns a hang into a FAIL.");
            Case("LG-V07", "Loop While (NINA) repeats its instruction set while true", "variables", "NINA.Sequencer.Conditions.LoopWhile")
                .With(DefVar("lgV07", "0"),
                      Seq("lgV07 loop", Inc("lgV07")).With(LoopWhile("lgV07 < 3")),
                      Assert("LG-V07", "lgV07 == 3", "lgV07={lgV07} (expected 3)"));
        }

        static void Functions() {
            Case("LG-F01", "string_concat joins strings and numbers (under NINA's invariant culture)", "functions")
                .With(Assert("LG-F01", "SequencerPlus.string_concat('a', 'b') == 'ab' && SequencerPlus.string_concat('x', 1, 2.5) == 'x12.5'",
                    "concat1=[{SequencerPlus.string_concat('[', SequencerPlus.string_concat('a', 'b'), ']')}] concat2={SequencerPlus.string_concat('[', SequencerPlus.string_concat('x', 1, 2.5), ']')}"));
            Case("LG-F02", "string_concat accepts 10 arguments", "functions")
                .With(Assert("LG-F02", "SequencerPlus.string_concat('a','b','c','d','e','f','g','h','i','j') == 'abcdefghij'",
                    "got={SequencerPlus.string_concat('a','b','c','d','e','f','g','h','i','j')}"));
            Case("LG-F03", "format with an integer literal: format(5, 'D3') == '005'", "functions")
                .With(Assert("LG-F03", "SequencerPlus.format(5, 'D3') == '005'", "got={SequencerPlus.string_concat('[', SequencerPlus.format(5, 'D3'), ']')}"));
            Case("LG-F04", "format with a double: format(3.14159, 'F2') == '3.14'", "functions")
                .With(Assert("LG-F04", "SequencerPlus.format(3.14159, 'F2') == '3.14'", "got={SequencerPlus.string_concat('[', SequencerPlus.format(3.14159, 'F2'), ']')}"));
            Case("LG-F05", "format N1 under NINA's invariant culture: format(1234.5, 'N1') == '1,234.5'", "functions")
                .With(Assert("LG-F05", "SequencerPlus.format(1234.5, 'N1') == '1,234.5'", "got={SequencerPlus.string_concat('[', SequencerPlus.format(1234.5, 'N1'), ']')}"));
            Case("LG-F06", "format with an invalid format string returns an 'ERROR...' text, no exception", "functions")
                .With(Obs("LG-F06", "SequencerPlus.format(1.5,'Q') gives: {SequencerPlus.format(1.5, 'Q')}"),
                      Assert("LG-F06", "StartsWith(SequencerPlus.format(1.5, 'Q'), 'ERROR')", "got={SequencerPlus.string_concat('[', SequencerPlus.format(1.5, 'Q'), ']')}"));
            Case("LG-F07", "array_length/array_sum/array_average (unqualified) return -1 for a missing array", "functions")
                .With(Assert("LG-F07", "SequencerPlus.array_length('sptNoSuchArray') == -1 && SequencerPlus.array_sum('sptNoSuchArray') == -1 && SequencerPlus.array_average('sptNoSuchArray') == -1",
                    "len={SequencerPlus.array_length('sptNoSuchArray')} sum={SequencerPlus.array_sum('sptNoSuchArray')} avg={SequencerPlus.array_average('sptNoSuchArray')}"))
                .Note("Uses the unqualified names on purpose. With Sequencer Powerups loaded (NINA >= 1058) they are ambiguous: see README prerequisites.");
            Case("LG-Q01", "Qualified function name SequencerPlus_array_length works (A3, all builds)", "A3")
                .With(InitArray("sptArrQ"), PutArray("sptArrQ", "0", "4"), PutArray("sptArrQ", "1", "5"), PutArray("sptArrQ", "2", "6"),
                      Assert("LG-Q01", "SequencerPlus_array_length('sptArrQ') == 3 && SequencerPlus_array_sum('sptArrQ') == 15",
                          "length={SequencerPlus_array_length('sptArrQ')} sum={SequencerPlus_array_sum('sptArrQ')} (expected 3 and 15)"));
        }

        static void Arrays() {
            Case("LG-A01", "Initialize Array creates an empty array", "arrays", SP + "InitializeArray")
                .With(InitArray("sptArrA"),
                      Assert("LG-A01", "SequencerPlus_array_length('sptArrA') == 0 && SequencerPlus_array_sum('sptArrA') == 0 && SequencerPlus_array_average('sptArrA') == 0",
                          "len={SequencerPlus_array_length('sptArrA')} sum={SequencerPlus_array_sum('sptArrA')} avg={SequencerPlus_array_average('sptArrA')}"));
            Case("LG-A02", "Put into Array, then array length/sum/average", "arrays", SP + "PutArray")
                .With(InitArray("sptArrB"),
                      PutArray("sptArrB", "0", "10"), PutArray("sptArrB", "1", "20"), PutArray("sptArrB", "2", "30.5"),
                      Assert("LG-A02", "SequencerPlus_array_length('sptArrB') == 3 && SequencerPlus_array_sum('sptArrB') == 60.5 && Abs(SequencerPlus_array_average('sptArrB') - 60.5 / 3) < 0.000001",
                          "len={SequencerPlus_array_length('sptArrB')} sum={SequencerPlus_array_sum('sptArrB')} avg={SequencerPlus_array_average('sptArrB')}"));
            Case("LG-A03", "Get from Array writes into an existing variable", "arrays", SP + "GetArray")
                .With(InitArray("sptArrC"), PutArray("sptArrC", "1", "42"),
                      DefVar("lgA03", "0"),
                      GetArray("sptArrC", "1", "lgA03"),
                      Assert("LG-A03", "lgA03 == 42", "lgA03={lgA03} (expected 42)"));
            Case("LG-A04", "Get from Array with a missing index returns -1", "arrays", SP + "GetArray")
                .With(InitArray("sptArrD"), DefVar("lgA04", "0"),
                      XErr("LG-A04", GetArray("sptArrD", "7", "lgA04")),
                      Assert("LG-A04", "lgA04 == -1", "lgA04={lgA04} (expected -1)"))
                .XAllow("There is no value at index 7").XRequire("There is no value at index 7 in Array sptArrD");
            Case("LG-A05", "Put into Array overwrites; the index is truncated toward zero (positive and negative)", "arrays", SP + "PutArray")
                .With(InitArray("sptArrE"), PutArray("sptArrE", "2", "1"), PutArray("sptArrE", "2.9", "5"),
                      PutArray("sptArrE", "-1.5", "7"), DefVar("lgA05m", "0"),
                      XErr("LG-A05", GetArray("sptArrE", "-1", "lgA05m")),
                      Assert("LG-A05", "SequencerPlus_array_length('sptArrE') == 2 && SequencerPlus_array_sum('sptArrE') == 12 && lgA05m == 7",
                          "len={SequencerPlus_array_length('sptArrE')} sum={SequencerPlus_array_sum('sptArrE')} index -1 holds {lgA05m} (expected 2, 12, 7; -1 would mean -1.5 was floored to -2)"))
                .XAllow("There is no value at index");
            Case("LG-A06", "Negative indices are allowed", "arrays", SP + "PutArray")
                .With(InitArray("sptArrF"), PutArray("sptArrF", "-1", "4"), PutArray("sptArrF", "0", "6"),
                      Assert("LG-A06", "SequencerPlus_array_length('sptArrF') == 2 && SequencerPlus_array_sum('sptArrF') == 10",
                          "len={SequencerPlus_array_length('sptArrF')} sum={SequencerPlus_array_sum('sptArrF')}"));
            Case("LG-A07", "Initialize Array again clears the array", "arrays", SP + "InitializeArray")
                .With(InitArray("sptArrG"), PutArray("sptArrG", "0", "1"), InitArray("sptArrG"),
                      Assert("LG-A07", "SequencerPlus_array_length('sptArrG') == 0", "len={SequencerPlus_array_length('sptArrG')}"));
        }

        static void ForEach() {
            Case("LG-A08", "For Each in Array runs its body once per element", "foreach", SP + "ForEachInArray")
                .With(InitArray("sptArrH"), PutArray("sptArrH", "0", "1"), PutArray("sptArrH", "1", "2"), PutArray("sptArrH", "2", "3"),
                      DefVar("lgA08n", "0"),
                      ForEachInArray("LG-A08 for each in sptArrH", "sptArrH", "lgA08i", "lgA08v", Inc("lgA08n")),
                      Assert("LG-A08", "lgA08n == 3", "iterations={lgA08n} (expected 3)"));
            Case("LG-A09", "For Each in Array sets its index and value variables", "foreach", SP + "ForEachInArray")
                .With(InitArray("sptArrI"), PutArray("sptArrI", "0", "7"), PutArray("sptArrI", "1", "8"),
                      ForEachInArray("LG-A09 for each in sptArrI", "sptArrI", "lgA09i", "lgA09v", Obs("LG-A09", "i={lgA09i} v={lgA09v}")))
                .AsMatch(@"^i=0 v=7$", @"^i=1 v=8$")
                .Known("S+ ForEachInArray only sets LoopCondition.Iterations; IndexVariable/ValueVariable are never created or assigned")
                .Note("Checked by the log checker, not in-sequence: referencing the loop variables in an If predicate would put 'Undefined' issues in NINA's pre-run checklist. 'Error' means the variables were never set.");
            Case("LG-A10", "For Each (list) runs its body once per ';' group", "foreach", SP + "ForEachList")
                .With(DefVar("lgA10n", "0"),
                      ForEachList("LG-A10 for each", "lgA10x", "5;6;7", Inc("lgA10n")),
                      Assert("LG-A10", "lgA10n == 3", "iterations={lgA10n} (expected 3)"));
            Case("LG-A11", "For Each (list) assigns its variables per group", "foreach", SP + "ForEachList")
                .With(ForEachList("LG-A11 for each", "lgA11a,lgA11b", "1,2;3,4", Obs("LG-A11", "a={lgA11a} b={lgA11b}")))
                .AsMatch(@"^a=1 b=2$", @"^a=3 b=4$")
                .Known("S+ ForEachList has no Execute; its Variable names are never created or assigned")
                .Note("Checked by the log checker (see LG-A09). 'Error' means the variables were never assigned.");
            Case("LG-P01", "C4: a For Each over 100 items is not slowed down by loop pacing", "C4", SP + "ForEachList")
                .With(DefVar("lgP01n", "0"), DefVar("lgP01t0", "0"), DefVar("lgP01t1", "0"),
                      SnapNow("lgP01t0"),
                      ForEachList("LG-P01 for each x100", "lgP01x", string.Join(";", Enumerable.Range(1, 100)), Inc("lgP01n")),
                      SnapNow("lgP01t1"),
                      Obs("LG-P01", "100 iterations took {lgP01t1 - lgP01t0} s, n={lgP01n}"),
                      Assert("LG-P01", "lgP01t0 > 0 && lgP01n == 100 && lgP01t1 - lgP01t0 < 10", "n={lgP01n} elapsed={lgP01t1 - lgP01t0} s (expected 100 iterations in under 10 s)"))
                .Expect("NINA 1045: PASS in about 1 s. NINA 1066+ (SequentialStrategy pacing, a4a5e9922): about 22 s, so FAIL until S+ avoids the pacing.")
                .KnownIn(C4, 1066, null);
            Case("LG-P02", "C4: a For Each in Array over 100 elements is not slowed down by loop pacing", "C4", SP + "ForEachInArray")
                .With(new object[] { InitArray("sptArrP") }.Concat(Enumerable.Range(0, 100).Select(i => (object)PutArray("sptArrP", i.ToString(), "1"))).ToArray())
                .With(DefVar("lgP02n", "0"), DefVar("lgP02t0", "0"), DefVar("lgP02t1", "0"),
                      SnapNow("lgP02t0"),
                      ForEachInArray("LG-P02 for each in array x100", "sptArrP", "lgP02i", "lgP02v", Inc("lgP02n")),
                      SnapNow("lgP02t1"),
                      Obs("LG-P02", "100 iterations took {lgP02t1 - lgP02t0} s, n={lgP02n}"),
                      Assert("LG-P02", "lgP02t0 > 0 && lgP02n == 100 && lgP02t1 - lgP02t0 < 10", "n={lgP02n} elapsed={lgP02t1 - lgP02t0} s (expected 100 iterations in under 10 s)"))
                .KnownIn(C4, 1066, null);
            Case("LG-P03", "C4: a Relaxed Loop running 100 times is not slowed down by loop pacing", "C4", SP + "LoopTrigger")
                .With(DefVar("lgP03n", "0"), DefVar("lgP03t0", "0"), DefVar("lgP03t1", "0"),
                      SnapNow("lgP03t0"),
                      Seq("LG-P03 relaxed loop x100", Inc("lgP03n")).With(RelaxedLoop(LoopWhile("lgP03n < 100")), LoopWhile("lgP03n < 200")),
                      SnapNow("lgP03t1"),
                      Obs("LG-P03", "100 iterations took {lgP03t1 - lgP03t0} s, n={lgP03n}"),
                      Assert("LG-P03", "lgP03t0 > 0 && lgP03n == 100 && lgP03t1 - lgP03t0 < 10", "n={lgP03n} elapsed={lgP03t1 - lgP03t0} s (expected 100 iterations in under 10 s)"))
                .KnownIn(C4, 1066, null);
        }

        static void Flow() {
            Case("LG-IF01", "If Fails runs its body when the watched instruction fails", "flow", IFF)
                .With(DefVar("lgIF01", "0"),
                      XErr("LG-IF01", IfFailed(Cond(""), SetVar("lgIF01", "1"))),
                      Assert("LG-IF01", "lgIF01 == 1", "lgIF01={lgIF01} (expected 1: body ran)"))
                .XRequire("Conditional Instruction Set requires an expression")
                .Note("The watched instruction is a NINA Conditional Instruction Set with an empty expression, which always FAILS at run time.");
            Case("LG-IF02", "If Fails does not run its body when the watched instruction succeeds", "flow", IFF)
                .With(DefVar("lgIF02", "0"), DefVar("lgIF02w", "0"),
                      IfFailed(SetVar("lgIF02w", "1"), SetVar("lgIF02", "1")),
                      Assert("LG-IF02", "lgIF02 == 0 && lgIF02w == 1", "body={lgIF02} watched instruction ran={lgIF02w} (expected 0 and 1)"));
            Case("LG-IF03", "If Fails does not run its body when the watched instruction is skipped", "flow", IFF)
                .With(DefVar("lgIF03", "0"),
                      XErr("LG-IF03", IfFailed(Cond("1 == 2", Fail("LG-IF03", "the skipped instruction set ran")), SetVar("lgIF03", "1"))),
                      Assert("LG-IF03", "lgIF03 == 0", "lgIF03={lgIF03} (expected 0)"))
                .XAllow("Skipped .*Predicate: 1 == 2").XRequire("Skipped .*Predicate: 1 == 2");
            Case("LG-IT01", "If Timed Out runs its body when the watched instruction overruns", "flow", IFT)
                .With(DefVar("lgIT01", "0"), DefVar("lgIT01t0", "0"), DefVar("lgIT01t1", "0"),
                      SnapNow("lgIT01t0"),
                      IfTimeout(5, WaitS(60), SetVar("lgIT01", "1")),
                      SnapNow("lgIT01t1"),
                      Assert("LG-IT01", "lgIT01 == 1 && lgIT01t1 - lgIT01t0 >= 4 && lgIT01t1 - lgIT01t0 <= 14",
                          "body={lgIT01} elapsed={lgIT01t1 - lgIT01t0} s (expected 1 and 5-11 s)"))
                .Expect("Times out after 5-10 s (5 s watchdog granularity); a 'Timed out!' toast appears.");
            Case("LG-IT02", "If Timed Out does not run its body when the watched instruction finishes in time", "flow", IFT)
                .With(DefVar("lgIT02", "0"), DefVar("lgIT02w", "0"),
                      IfTimeout(10, Seq("lgIT02 watched", WaitS(1), SetVar("lgIT02w", "1")), SetVar("lgIT02", "1")),
                      Assert("LG-IT02", "lgIT02 == 0 && lgIT02w == 1", "body={lgIT02} watched finished={lgIT02w} (expected 0 and 1)"));
            Case("LG-R01", "Repeat Until All Succeed retries until the failing instruction succeeds", "flow", RUASX, "NINA.Sequencer.SequenceItem.Utility.ExternalScript")
                .With(DefVar("lgR01n", "0"), DefVar("lgR01t0", "0"), DefVar("lgR01t1", "0"),
                      SnapNow("lgR01t0"),
                      XErr("LG-R01", Bound("LG-R01 bound 40 s", 40, RUAS(1, Inc("lgR01n"), ExitScript("if(lgR01n < 3, 1, 0)")))),
                      SnapNow("lgR01t1"),
                      Assert("LG-R01", "lgR01n == 3 && LastExternalScriptExitCode == 0 && lgR01t1 - lgR01t0 < 30",
                          "passes={lgR01n} exit={LastExternalScriptExitCode} elapsed={lgR01t1 - lgR01t0} s (expected 3, 0, < 30 s)"))
                .XRequire("External command was unable to run successfully")
                .Note("The script exits 1 on passes 1-2 and 0 on pass 3. The 40 s Loop for Time Span bound turns an endless retry into a FAIL.");
            Case("LG-R01B", "Repeat Until All Succeed reports the right attempt count", "flow", RUASX)
                .AsLog("RetryUntilAllSucceed finished after 3 attempts")
                .KnownIn("RepeatUntilAllSucceed counts each failed pass twice ('finished after 5 attempts' for 3 passes)", null, null, "finished after 3 attempts")
                .Note("Judged from the log line written by LG-R01's Repeat Until All Succeed.");
            Case("LG-R02", "Repeat Until All Succeed runs once when everything succeeds", "flow", RUASX)
                .With(DefVar("lgR02n", "0"),
                      RUAS(1, Inc("lgR02n"), Ann("SPTEST INFO LG-R02 ok")),
                      Assert("LG-R02", "lgR02n == 1", "passes={lgR02n} (expected 1)"));
            Case("LG-E01", "End Instruction Set ends the named instruction set; its parent continues", "flow", EISX)
                .With(DefVar("lgE01a", "0"), DefVar("lgE01b", "0"),
                      Seq("lgE01set", SetVar("lgE01a", "1"), EIS("lgE01set"), SetVar("lgE01b", "1")),
                      Assert("LG-E01", "lgE01a == 1 && lgE01b == 0", "before={lgE01a} after={lgE01b} (expected 1 and 0)"));
            Case("LG-E02", "End Instruction Set ends a loop, including remaining iterations", "flow", EISX)
                .With(DefVar("lgE02n", "0"),
                      Loop("lgE02loop", 5, Inc("lgE02n"), EIS("lgE02loop")),
                      Assert("LG-E02", "lgE02n == 1", "iterations={lgE02n} (expected 1)"));
            Case("LG-E03", "End Instruction Set targeting 'Else' stops the Else branch", "flow", EISX)
                .With(DefVar("lgE03a", "0"), DefVar("lgE03b", "0"),
                      G.ITE("1 == 2", new object[] { Fail("LG-E03", "Then ran for 1 == 2") },
                                      new object[] { SetVar("lgE03a", "1"), EIS("Else"), SetVar("lgE03b", "1") }, "lgE03ite"),
                      Assert("LG-E03", "lgE03a == 1 && lgE03b == 0", "before={lgE03a} after={lgE03b} (expected 1 and 0)"));
            Case("LG-E04", "End Instruction Set in Else targeting the If/Then/Else stops the Else branch", "flow", EISX)
                .With(DefVar("lgE04a", "0"), DefVar("lgE04b", "0"),
                      G.ITE("1 == 2", new object[] { Fail("LG-E04", "Then ran for 1 == 2") },
                                      new object[] { SetVar("lgE04a", "1"), EIS("lgE04ite"), SetVar("lgE04b", "1") }, "lgE04ite"),
                      Assert("LG-E04", "lgE04a == 1 && lgE04b == 0", "before={lgE04a} after={lgE04b} (expected 1 and 0)"))
                .Known("IfThenElse.Interrupt never reaches ElseInstructions once the Then phase was skipped");
            Case("LG-E05", "End Instruction Set in Then targeting the If/Then/Else stops the Then branch (and Else stays untouched)", "flow", EISX)
                .With(DefVar("lgE05a", "0"), DefVar("lgE05b", "0"), DefVar("lgE05c", "0"),
                      G.ITE("1 == 1", new object[] { SetVar("lgE05a", "1"), EIS("lgE05ite"), SetVar("lgE05b", "1") },
                                      new object[] { SetVar("lgE05c", "1") }, "lgE05ite"),
                      Assert("LG-E05", "lgE05a == 1 && lgE05b == 0 && lgE05c == 0", "before={lgE05a} after={lgE05b} else={lgE05c} (expected 1, 0, 0)"));
            Case("LG-B01", "Breakpoint keeps waiting (a 60 s pause, not a loop break)", "flow", SP + "Break")
                .With(DefVar("lgB01", "0"), DefVar("lgB01t0", "0"), DefVar("lgB01t1", "0"),
                      SnapNow("lgB01t0"),
                      IfTimeout(5, Breakpoint("SPTEST LG-B01"), SetVar("lgB01", "1")),
                      SnapNow("lgB01t1"),
                      Assert("LG-B01", "lgB01 == 1 && lgB01t1 - lgB01t0 >= 4 && lgB01t1 - lgB01t0 <= 14",
                          "timedOut={lgB01} elapsed={lgB01t1 - lgB01t0} s (expected 1 and 5-11 s)"))
                .Note("If Timed Out (5 s) interrupts the Breakpoint, which would otherwise wait 60 s; toasts 'Breakpoint: SPTEST LG-B01' and 'Timed out!' appear.");
            Case("LG-W01", "Wait Indefinitely is ended by a Loop for Time Span on its instruction set", "flow", SP + "WaitIndefinitely")
                .With(DefVar("lgW01t0", "0"), DefVar("lgW01t1", "0"), DefVar("lgW01after", "0"),
                      SnapNow("lgW01t0"),
                      TimedSet("lgW01 time span 8 s", 8, WaitForever(), SetVar("lgW01after", "1")),
                      SnapNow("lgW01t1"),
                      Assert("LG-W01", "lgW01t0 > 0 && lgW01t1 - lgW01t0 >= 6 && lgW01t1 - lgW01t0 <= 14 && lgW01after == 0",
                          "elapsed={lgW01t1 - lgW01t0} s after={lgW01after} (expected about 8 s and 0)"));
            Case("LG-W02", "Wait Indefinitely is ended by End Instruction Set in a parallel branch", "flow", SP + "WaitIndefinitely", EISX)
                .With(DefVar("lgW02t0", "0"), DefVar("lgW02t1", "0"), DefVar("lgW02after", "0"),
                      SnapNow("lgW02t0"),
                      Bound("lgW02 bound 30 s", 30,
                          Parallel("lgW02par", Seq("lgW02 wait forever", WaitForever(), SetVar("lgW02after", "1")), Seq("lgW02 stopper", WaitS(2), EIS("lgW02par")))),
                      SnapNow("lgW02t1"),
                      Assert("LG-W02", "lgW02t0 > 0 && lgW02t1 - lgW02t0 >= 1 && lgW02t1 - lgW02t0 <= 10 && lgW02after == 0",
                          "elapsed={lgW02t1 - lgW02t0} s after={lgW02after} (expected about 2 s and 0; about 30 s means only the safety bound stopped it)"));
        }

        static NINA.Sequencer.Container.ISequenceContainer TimedSet(string name, int seconds, params object[] children) {
            var c = Seq(name, children);
            SPTestHarness.Build.Attach(c, TimeSpanSec(seconds));
            return c;
        }

        static void Containers() {
            Case("LG-CV01", "Constant/Variable Container: its variables are visible to siblings", "containers", SP + "CVContainer")
                .With(CV("lgCV01 cv", DefVar("lgCV01", "41")),
                      Assert("LG-CV01", "lgCV01 == 41", "lgCV01={lgCV01} (expected 41)"));
            Case("LG-CV02", "Constant/Variable Container: a sibling Set Variable updates its variable", "containers", SP + "CVContainer")
                .With(CV("lgCV02 cv", DefVar("lgCV02", "1")),
                      SetVar("lgCV02", "lgCV02 + 1"),
                      Assert("LG-CV02", "lgCV02 == 2", "lgCV02={lgCV02} (expected 2)"));
        }

        static void Observations() {
            Case("LG-OB1", "A2: device symbols as seen now (observation)", "A2").AsObs()
                .With(Obs("LG-OB1", "Safety_Connected={Safety_Connected} Safety_IsSafe={Safety_IsSafe} Camera_Connected={Camera_Connected} Camera_Temperature={Camera_Temperature} Mount_Connected={Mount_Connected} Mount_Altitude={Mount_Altitude} Focuser_Position={Focuser_Position} Weather_Connected={Weather_Connected}"),
                      Obs("LG-OB1", "null-discriminating: IsSafe len={StrLength(StrConcat(Safety_IsSafe, ''))} CamTemp len={StrLength(StrConcat(Camera_Temperature, ''))}"))
                .Note("Run with all devices DISCONNECTED. Annotation prints null as 0, so the 'len' line tells null (0), false (5) and absent (Error) apart.");
            Case("LG-OB2", "A2: Defined() on device symbols (observation)", "A2").AsObs()
                .With(Obs("LG-OB2", "Defined(Safety_IsSafe)={Defined('Safety_IsSafe')} Defined(Camera_Temperature)={Defined('Camera_Temperature')} Defined(Focuser_Position)={Defined('Focuser_Position')}"));
            Case("LG-OB3", "A3: bare versus qualified names (observation)", "A3").AsObs()
                .With(Obs("LG-OB3", "Temperature={Temperature} Camera_Temperature={Camera_Temperature} Altitude={Altitude} Mount_Altitude={Mount_Altitude} Position={Position} Focuser_Position={Focuser_Position}"));
            Case("LG-OB4", "A2: which branch an S+ If/Then/Else takes on 'Safety_IsSafe == 0' (observation)", "A2").AsObs()
                .With(DefVar("lgOB4", "0"),
                      XErr("LG-OB4", IfFailed(G.ITE("Safety_IsSafe == 0", new object[] { SetVar("lgOB4", "1") }, new object[] { SetVar("lgOB4", "2") }, "LG-OB4 If"), SetVar("lgOB4", "3"))),
                      Obs("LG-OB4", "branch={lgOB4} (1 = Then, 2 = Else, 3 = predicate error)"))
                .Note("The If sits in If Fails' watched slot, which NINA's pre-run checklist does not inspect, so an Undefined symbol cannot block the start.");
        }

        static void ExternalScripts() {
            const string Slow = "External Script + resets NINAESRC with Environment.SetEnvironmentVariable(User) before it starts the script, and that call " +
                                "broadcasts WM_SETTINGCHANGE, waiting up to 1 s for every window that does not answer: on some PCs that takes a minute or more, " +
                                "hence the 300 s bound. The OBS line records how long the run took.";
            Case("LG-XS01", "External Script + stores a non-zero exit code in LastExternalScriptExitCode and does not fail", "external", XS)
                .With(DefVar("lgXS01f", "0"), DefVar("lgXS01t0", "0"), DefVar("lgXS01t1", "0"),
                      SnapNow("lgXS01t0"),
                      Bound("LG-XS01 bound 300 s", 300, IfFailed(ExitScriptPlus("3"), Inc("lgXS01f"))),
                      SnapNow("lgXS01t1"),
                      Obs("LG-XS01", "External Script + took {lgXS01t1 - lgXS01t0} s"),
                      Assert("LG-XS01", "lgXS01f == 0 && LastExternalScriptExitCode == 3",
                          "failed={lgXS01f} exit code={LastExternalScriptExitCode} (expected 0 and 3; failed=1 = the exit code failed the instruction, as it fails NINA's External Script)"))
                .Note("NINA's External Script fails on a non-zero exit code; External Script + stores the code in NINA's LastExternalScriptExitCode and succeeds. " +
                      "Every External Script + here sits in If Fails' watched slot, which NINA's pre-run checklist does not inspect, so the placeholder script path adds no checklist issue. " + Slow);
            Case("LG-XS02", "External Script + returns the NINAESRC value its script sets instead of the exit code", "external", XS)
                .With(DefVar("lgXS02f", "0"), DefVar("lgXS02t0", "0"), DefVar("lgXS02t1", "0"),
                      SnapNow("lgXS02t0"),
                      Bound("LG-XS02 bound 300 s", 300, IfFailed(ExitScriptPlus("1 42"), Inc("lgXS02f"))),
                      SnapNow("lgXS02t1"),
                      Obs("LG-XS02", "External Script + took {lgXS02t1 - lgXS02t0} s"),
                      Assert("LG-XS02", "lgXS02f == 0 && LastExternalScriptExitCode == 42",
                          "failed={lgXS02f} exit code={LastExternalScriptExitCode} (expected 0 and 42; 1 = the exit code won: NINAESRC was ignored, or the _tools\\sptest_exit.cmd that ran is an older copy without the NINAESRC argument)"))
                .Note("The script writes 42 to the user environment variable NINAESRC (reg add) and exits 1. External Script + resets NINAESRC before every run, so LG-XS03 clears it again. " + Slow);
            Case("LG-XS03", "External Script + replaces {expressions} in the command line by their values", "external", XS)
                .With(DefVar("lgXS03f", "0"), DefVar("lgXS03n", "3"), DefVar("lgXS03t0", "0"), DefVar("lgXS03t1", "0"),
                      SnapNow("lgXS03t0"),
                      Bound("LG-XS03 bound 300 s", 300, IfFailed(ExitScriptPlus("{lgXS03n * 2 + 1}"), Inc("lgXS03f"))),
                      SnapNow("lgXS03t1"),
                      Obs("LG-XS03", "External Script + took {lgXS03t1 - lgXS03t0} s"),
                      Assert("LG-XS03", "lgXS03f == 0 && LastExternalScriptExitCode == 7",
                          "failed={lgXS03f} exit code={LastExternalScriptExitCode} (expected 0 and 7 = 3 * 2 + 1; failed=1 = the placeholder made the command line an error)"))
                .Note(Slow);
            Case("LG-XS04", "External Script + fails when its command is missing and leaves LastExternalScriptExitCode alone", "external", XS)
                .With(DefVar("lgXS04a", "-1"), DefVar("lgXS04f", "0"),
                      SetVar("lgXS04a", "LastExternalScriptExitCode"),
                      Bound("LG-XS04 bound 30 s", 30, XErr("LG-XS04", IfFailed(ScriptPlus("\"" + MissingScriptPath + "\" 6"), SetVar("lgXS04f", "1")))),
                      Assert("LG-XS04", "lgXS04f == 1 && LastExternalScriptExitCode == lgXS04a",
                          "If Fails body ran={lgXS04f}, exit code {lgXS04a} before and {LastExternalScriptExitCode} after (expected 1, and no change)"))
                .XAllow("Failed validation: .*ExternalScript", "Command not found", "External script was unable to run successfully", "Instruction .* failed after")
                .XRequire("(Failed validation: .*sptest_no_such_script\\.cmd.* (External Command Not Found|External command was not found at '.*sptest_no_such_script\\.cmd')|Command not found: .*sptest_no_such_script\\.cmd)")
                .Note("The External Script + names sptest_no_such_script.cmd next to sptest_exit.cmd, which does not exist. NINA validates an instruction before it runs it, " +
                      "so it fails the instruction with 'Failed validation: ... External Command Not Found' (from a97ebd7 on, NINA's own text: 'External command was not found at " +
                      "...') and External Script + never starts (run anyway, S+ would log 'Command not found'). Either way NINAESRC is not touched, so this run is quick.");
        }

        static void V3Functions() {
            const string V3 = "Sequencer+ 3's functions, registered again under the Sequencer+ provider (8b49db4). Neither NINA nor Sequencer Powerups 4.0.0.128 " +
                              "defines these names, so they need no prefix.";
            Case("LG-F08", "CtoF converts Celsius to Fahrenheit (v3 function)", "functions")
                .With(DefVar("lgF08", "20"),
                      Assert("LG-F08", "CtoF(0) == 32 && CtoF(100) == 212 && CtoF(-40) == -40 && Abs(CtoF(37) - 98.6) < 0.000001 && CtoF(lgF08) == 68",
                          "CtoF(0)={CtoF(0)} CtoF(100)={CtoF(100)} CtoF(-40)={CtoF(-40)} CtoF(37)={CtoF(37)} CtoF(lgF08)={CtoF(lgF08)} (expected 32, 212, -40, 98.6 and 68)"))
                .Note(V3 + " lgF08 = 20 shows that the argument is evaluated, not only a literal.");
            Case("LG-F09", "MStoMPH and KPHtoMPH convert to miles per hour with v3's factors 2.237 and 0.621 (v3 functions)", "functions")
                .With(Assert("LG-F09", "Abs(MStoMPH(10) - 22.37) < 0.000001 && Abs(KPHtoMPH(100) - 62.1) < 0.000001",
                          "MStoMPH(10)={MStoMPH(10)} KPHtoMPH(100)={KPHtoMPH(100)} (expected 22.37 and 62.1)"))
                .Note(V3);
            Case("LG-F10", "altitude meets two identities that hold for any site at any time (v3 function)", "functions")
                .With(DefVar("lgF10s", "0"), DefVar("lgF10o", "99"),
                      SetVar("lgF10s", "Pow(Sin(Rad(altitude(0, 0))), 2) + Pow(Sin(Rad(altitude(6, 0))), 2) + Pow(Sin(Rad(altitude(0, 90))), 2)"),
                      SetVar("lgF10o", "altitude(5.59, -5.39) + altitude(17.59, 5.39)"),
                      Obs("LG-F10", "pole altitude (the site latitude)={altitude(0, 90)} M42 altitude now={altitude(5.59, -5.39)} sum of sin^2={lgF10s} M42 + its opposite point={lgF10o}"),
                      Assert("LG-F10", "Abs(lgF10s - 1) < 0.0001 && Abs(lgF10o) < 0.001",
                          "sum of sin^2={lgF10s} (expected 1) M42 + its opposite point={lgF10o} (expected 0)"))
                .Note(V3 + " altitude(RA in hours, Dec in degrees) depends on the site in NINA's settings and on the time, so the test checks two identities " +
                      "that hold for any site at any moment: the sin^2 of the altitudes of three perpendicular directions (RA 0 h and 6 h on the celestial equator, " +
                      "and the celestial pole) add up to 1, and the opposite point of the sky (RA + 12 h, -Dec) has the opposite altitude. Each identity is one " +
                      "expression, so all its terms see the same time. The OBS line shows the pole's altitude, which is the site latitude.");
            Case("LG-F11", "length, sumOfValues and averageOfValues read an S+ array (v3 functions)", "functions")
                .With(InitArray("sptArrJ"), PutArray("sptArrJ", "0", "2"), PutArray("sptArrJ", "1", "4"), PutArray("sptArrJ", "2", "9"),
                      Assert("LG-F11", "length('sptArrJ') == 3 && sumOfValues('sptArrJ') == 15 && averageOfValues('sptArrJ') == 5",
                          "length={length('sptArrJ')} sum={sumOfValues('sptArrJ')} average={averageOfValues('sptArrJ')} (expected 3, 15 and 5)"))
                .Note(V3 + " They share array_length, array_sum and array_average's implementations.");
            Case("LG-F12", "length, sumOfValues and averageOfValues return -1 for a missing array (v3 functions)", "functions")
                .With(Assert("LG-F12", "length('sptNoSuchArray') == -1 && sumOfValues('sptNoSuchArray') == -1 && averageOfValues('sptNoSuchArray') == -1",
                          "length={length('sptNoSuchArray')} sum={sumOfValues('sptNoSuchArray')} average={averageOfValues('sptNoSuchArray')} (expected -1, -1 and -1)"))
                .Note(V3);
            Case("LG-F13", "dateTime returns 0, with or without arguments, as in Sequencer+ 3 (v3 function)", "functions")
                .With(Assert("LG-F13", "dateTime() == 0 && dateTime(5) == 0 && dateTime('x', 2) == 0",
                          "dateTime()={dateTime()} dateTime(5)={dateTime(5)} dateTime('x', 2)={dateTime('x', 2)} (expected 0, 0 and 0)"))
                .Note(V3 + " v3 documented no dateTime; its implementation returned 0.");
        }
    }
}
