using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using System.Linq;
using static SPTestHarness.G;

namespace SPTestHarness {

    public static partial class G {
        public static ISequenceItem AddImagePattern(string id, string expr, string description) {
            var a = (ISequenceItem)Build.Create(SP + "AddImagePattern");
            Build.Set(a, "Identifier", id);
            Build.Expr(a, "ExprExpression", expr);
            Build.Set(a, "PatternDescription", description);
            return a;
        }

        public static ISequenceItem GnsSend(object child) {
            var g = (ISequenceItem)Build.Create(SP + "GNSSend");
            Fill(Slot(g, "Condition"), child);
            return g;
        }

        public static ISequenceItem GsSend(object child) {
            var g = (ISequenceItem)Build.Create(SP + "GSSend");
            Fill(Slot(g, "Condition"), child);
            return g;
        }
    }

    public static class SuiteCatalogue {

        static void AddGuard(Suite s) {
            s.Start.Add(GuardMessageBox("SPTEST: this file must NOT be run. Press Cancel to stop the sequence."));
            s.Start.Add(EndSeq());
        }

        public static void Generate() {
            Catalogue();
            Playground();
            CallFunctionWhileRunning();
            Probes();
            Messaging();
        }

        static void Catalogue() {
            var s = NewSuite("CAT", "SPT-00 Catalogue - every item once (DO NOT RUN).json", "Catalogue of every S+ v4 item and every NINA v3-to-v4 mapping target (DO NOT RUN)",
                "n/a (load/save only)", "Load / save / round-trip and editor checks. Contains hardware instructions; never start it.", runnable: false);
            s.RunNotes = "Load it, inspect it, save it under another name and compare. Do NOT start it: it contains slews, exposures, flats and a meridian flip. " +
                         "If it is started by accident, a Message Box asks you to press Cancel (which stops the run) and an End Sequence follows as a second guard.";
            AddGuard(s);

            var cfLoop = Make(SP + "ForEachList", o => { Build.Set(o, "Variable", "catX"); Build.Set(o, "ListExpression", "1;2"); }, "For Each");
            var feArr = ForEachInArray("For Each in Array", "sptCatArr", "catI", "catV", Ann("SPTEST INFO CAT for each in array"));
            var plus = Seq("S+ instructions and containers",
                DefGlobal("catV1", "1"),
                G.ITE("catV1 == 1", new object[] { Ann("CAT then") }, new object[] { Ann("CAT else") }, "If/Then/Else"),
                IfFailed(Ann("CAT watched"), Ann("CAT if fails body")),
                IfTimeout(10, WaitS(1), Ann("CAT if timed out body")),
                RUAS(1, Ann("CAT repeat body")),
                Seq("CAT EIS target", EIS("CAT EIS target")),
                Breakpoint("catalogue"),
                WaitForever(),
                CV("Constant/Variable Container", DefVar("catCv", "2")),
                InitArray("sptCatArr"), PutArray("sptCatArr", "0", "1"), DefVar("catGet", "0"), GetArray("sptCatArr", "0", "catGet"),
                cfLoop, feArr,
                DefVar("catRes", "0"), Call("SPTEST_FnAdd", "catRes", "a", "1", "b", "2"),
                DefFn("SPTEST_CatInline", new[] { "q" }, Ann("CAT inline Define Function body"), Return("1")),
                AddImagePattern("SPTCAT", "1 + 1", "catalogue pattern"),
                Make(SP + "LogThis"),
                OnceSafe(Ann("CAT once safe body")),
                Make(SP + "WaitUntilSafe"),
                ScriptPlus("\"" + ScriptPath + "\" 0"),
                GnsSend(Ann("CAT GNS text {1+1}")),
                GsSend(Ann("CAT GS text")),
                Make(SP + "FlipRotator"),
                Make(SP + "RotateImage"),
                Make(SP + "PassMeridian"),
                Make(SP + "DoFlip"),
                EndSeq());

            // When Becomes Unsafe stays one only in a sequence that uses SAFE; without it, opening the file converts it.
            var trig = Seq("S+ triggers and the Relaxed Loop condition", Ann("CAT trigger scope"), DefVar("SAFE", "1"))
                .With(When("catV1 == 2", true, false, Ann("CAT when body")),
                      WhenUnsafe(false, Ann("CAT when unsafe body")),
                      Interrupt(Ann("CAT interrupt runner")),
                      (ISequenceTrigger)Build.Create(SP + "AutofocusTrigger"),
                      Diy(Interrupt(), Ann("CAT DIY body")),
                      CondTrigger("catV1 == 1", Interrupt(Ann("CAT conditional inner"))),
                      SafeTrigger(Interrupt(Ann("CAT safe inner"))),
                      RelaxedLoop(LoopWhile("catV1 < 0")));

            var nina = Seq("NINA 3.3 targets of the S+ v3-to-v4 mapping",
                DefVar("ninaV", "1"), DefGlobal("ninaG", "2"), SetVar("ninaV", "3"), SetVarToTime("ninaV", 12, 0, 0),
                Ann("NINA annotation"), WaitS(1), WaitUntil("ninaV > 0"),
                Script("\"" + ScriptPath + "\" 0"),
                Cond("ninaV > 0", Ann("NINA conditional")),
                Seq("NINA loop while", Ann("loop while body")).With(LoopWhile("ninaV < 0")),
                DefVar("ftTbr", "0"), DefVar("ftTbrLeaf", "0"), Linked("SPTEST_TbrBasic"),
                Core(NS + "SafetyMonitor.WaitUntilSafe"),
                Core(NS + "Telescope.SlewScopeToAltAz", ("AltExpression", "45"), ("AzExpression", "180")),
                Core(NS + "Telescope.SlewScopeToRaDec", ("RaExpression", "1"), ("DecExpression", "2")),
                Core(NS + "Platesolving.Center"),
                Core(NS + "Focuser.MoveFocuserAbsolute", ("PositionExpression", "1000")),
                Core(NS + "Focuser.MoveFocuserRelative", ("RelativePositionExpression", "10")),
                Core(NS + "Rotator.MoveRotatorMechanical", ("MechanicalPositionExpression", "90")),
                Core(NS + "Dome.SlewDomeAzimuth", ("AzimuthDegreesExpression", "90")),
                Core(NS + "Switch.SetSwitchValue", ("SwitchIndex", (short)0), ("ValueExpression", "1")),
                Core(NS + "Camera.CoolCamera", ("TemperatureExpression", "-5"), ("DurationExpression", "0")),
                Core(NS + "FilterWheel.SwitchFilter"),
                Expose(0.1, "SNAPSHOT"),
                ExposeMany("Imaging.TakeManyExposures", 2, 0.1, "SNAPSHOT"),
                ExposeMany("Imaging.SmartExposure", 2, 0.1, "SNAPSHOT"),
                Build.Create(NS + "FlatDevice.TrainedFlatExposure"),
                Build.Create(NS + "FlatDevice.TrainedDarkFlatExposure"),
                Seq("NINA dither scope", Ann("dither scope")).With(Build.Create("NINA.Sequencer.Trigger.Guider.DitherAfterExposures")),
                Seq("NINA trigger on unsafe scope", Ann("trigger on unsafe scope")).With(TriggerOnUnsafe(new object[] { Ann("NINA before waiting until safe") }, Ann("NINA after waiting until safe"))),
                Seq("NINA programmable meridian flip scope", Ann("programmable meridian flip scope")).With(ProgrammableMeridianFlip(new object[] { Ann("NINA before the flip") }, Ann("NINA after the flip"))),
                Core(NS + "Telescope.SetTracking", ("TrackingMode", 0)),
                Core(NS + "Camera.WarmCamera"),
                GuardMessageBox("NINA Message Box (catalogue entry)"),
                Dso("CAT DSO with Center After Drift", "SPTEST M42", 5, 35, 17.3, true, 5, 23, 28, Ann("CAT DSO body")).With(Cad()));

            s.Body.Add(plus);
            s.Body.Add(trig);
            s.Body.Add(nina);
        }

        static void Playground() {
            var s = NewSuite("ED", "SPT-20 Editor playground C1 C2 C3 D1 (DO NOT RUN).json", "Editor playground for undo/redo and layout checks (DO NOT RUN)",
                "none", "Manual editor checks; see README sections C1, C2/C3, D1.", runnable: false);
            s.RunNotes = "Never start it. Load it fresh for every check, never save over it (use File > Save As into %TEMP%). " +
                         "If it is started by accident, a Message Box asks you to press Cancel and an End Sequence follows as a second guard.";
            AddGuard(s);
            s.Body.Add(DefVar("SAFE", "1"));
            s.Body.Add(G.ITE("1 == 1",
                new object[] { Ann("ED Then A"), Ann("ED Then B (last Then item)") },
                new object[] { Ann("ED Else X"), Ann("ED Else Y") }, "C1 If-Then-Else (move Else X to Then, Ctrl+Z ...)"));
            s.Body.Add(Seq("C1 trigger side containers", Ann("ED trigger scope"))
                .With(When("1 == 2", true, false, Ann("ED When body 1"), Ann("ED When body 2")),
                      WhenUnsafe(false, Ann("ED WhenUnsafe body 1"), Ann("ED WhenUnsafe body 2")),
                      Interrupt(Ann("ED Interrupt runner 1"), Ann("ED Interrupt runner 2"))));
            s.Body.Add(Seq("C1 Relaxed Loop TriggerRunner", Ann("ED relaxed loop body")).With(RelaxedLoop(LoopWhile("1 == 2"))));
            s.Body.Add(Seq("C1 If Fails Condition", IfFailed(Ann("ED watched instruction (IfCommand.Condition)"), Ann("ED If Fails body 1"), Ann("ED If Fails body 2"))));
            s.Body.Add(Seq("C2/C3 template ComboBoxes",
                DefVar("edR", "0"), Call("SPTEST_FnAdd", "edR", "a", "1", "b", "2"),
                ForEachList("C3 For Each", "edX", "1;2;3", Ann("ED for each body"))));
            var emptyCall = (ISequenceContainer)Build.Create(SP + "CallFunction");
            s.Body.Add(Seq("C2 empty template selections (first selection, then Ctrl+Z)", DefVar("edR3", "0"), emptyCall));
            var longSet = Seq("D1 long flat list (scroll down, then collapse the S+ containers below)");
            foreach (var i in Enumerable.Range(1, 40)) longSet.Add(Ann($"ED filler {i:00}"));
            s.Body.Add(longSet);
            s.Body.Add(G.ITE("1 == 1", new object[] { Ann("ED D1 then") }, new object[] { Ann("ED D1 else") }, "D1 If/Then/Else to collapse"));
            s.Body.Add(ForEachList("D1 For Each to collapse", "edY", "1;2", Ann("ED D1 for each body")));
            s.Body.Add(CV("D1 CV container to collapse", DefVar("edCv", "1")));
            s.Body.Add(DefVar("edR2", "0"));
            s.Body.Add(Call("SPTEST_FnAdd", "edR2", "a", "1", "b", "2"));
        }

        static void CallFunctionWhileRunning() {
            NewTemplate("SPTEST_FnSlow", TplGroup, DefFn("SPTEST_FnSlow", new string[0],
                    Ann("SPTEST INFO D2 Call Function body started: is the body visible in the Sequencer and the Imaging tab?"),
                    Breakpoint("SPTEST D2: is this Call Function body visible (expanded) in the Sequencer and in the Imaging tab? Note it, then press Continue"),
                    Ann("SPTEST INFO D2 Call Function body finished")))
                .Description = "Function body that pauses at an S+ Breakpoint (max 60 s) for the D2 visual check.";
            var s = NewSuite("D2", "SPT-21 D1 D2 visual checks while running.json", "D1/D2: visual checks while running", "none",
                "Runs a Call Function body, an If/Then/Else and a For Each that each pause at a non-modal S+ Breakpoint, so the Call Function body visibility (D2) " +
                "and folding in the Imaging-tab mini sequencer (D1) can be checked.");
            s.RunNotes = "Manual visual check. Each check pauses at an S+ Breakpoint toast with a Continue button (it continues by itself after 60 s). " +
                         "Open the Imaging tab mini sequencer while it runs; see README D1/D2.";
            s.Start.Add(WaitS(10));
            Case("D2-01", "Call Function body is visible while running (manual)", "D2", SP + "CallFunction").AsObs()
                .With(Call("SPTEST_FnSlow", ""),
                      Obs("D2-01", "call finished; record the visual result in the README checklist"));
            Case("D2-02", "D1: If/Then/Else and For Each fold in the Imaging tab mini sequencer (manual)", "D1", SP + "IfThenElse").AsObs()
                .With(G.ITE("1 == 1",
                          new object[] { Breakpoint("SPTEST D1: fold and unfold 'D1 fold me (If/Then/Else)' in the Imaging tab now, then press Continue"), Ann("SPTEST INFO D2-02 then") },
                          new object[] { Ann("SPTEST INFO D2-02 else") }, "D1 fold me (If/Then/Else)"),
                      ForEachList("D1 fold me (For Each)", "d2X", "1;2",
                          Breakpoint("SPTEST D1: fold and unfold 'D1 fold me (For Each)' in the Imaging tab now, then press Continue")),
                      Obs("D2-02", "fold check finished; record the visual result in the README checklist"));
            FinishSuite(s);
        }

        static void Probes() {
            var s = NewSuite("VP", "SPT-30 Validation probes (shows the pre-run checklist).json", "Validation probes: expected pre-sequence checklist issues", "none",
                "Every probe is DESIGNED to produce a validation issue; starting it shows NINA's pre-sequence checklist. Compare the listed issues with README; then Cancel.", runnable: false);
            s.RunNotes = "Do not run it: only press Start to see the checklist, compare, and press Cancel.";
            s.Body.Add(Seq("VP-A3 ambiguous bare name in an S+ predicate", G.ITE("Temperature > -1000", new object[] { Ann("VP then") }, new object[] { Ann("VP else") }, "VP-A3 If Temperature")));
            s.Body.Add(Seq("VP-A3b dotted qualified name (syntax error before 1066)", G.ITE("Camera.Temperature > -1000", new object[] { Ann("VP then") }, new object[] { Ann("VP else") }, "VP-A3b If Camera.Temperature")));
            s.Body.Add(Seq("VP-FE For Each loop variable used in an S+ predicate",
                ForEachList("VP-FE for each", "vpX", "1;2", G.ITE("vpX > 0", new object[] { Ann("VP then") }, new object[] { Ann("VP else") }, "VP-FE If vpX"))));
            s.Body.Add(Seq("VP-LT missing template of a linked template (what a Template by Reference to a missing template becomes)", Linked("SPTEST_DoesNotExist")));
            s.Body.Add(Seq("VP-CF missing function", Call("SPTEST_DoesNotExist", "")));
            s.Body.Add(Seq("VP-EIS unknown instruction set name", EIS("SPTEST no such set")));
            s.Body.Add(Seq("VP-A3c Sequencer Powerups function-name conflict",
                G.ITE("array_length('sptVpArr') == -1", new object[] { Ann("VP then") }, new object[] { Ann("VP else") }, "VP-A3c If array_length (unqualified)"),
                G.ITE("SequencerPlus_array_length('sptVpArr') == -1", new object[] { Ann("VP then") }, new object[] { Ann("VP else") }, "VP-A3c If SequencerPlus_array_length (qualified)")));
            s.Start.Add(EndSeq());
        }

        static void Messaging() {
            var s = NewSuite("MSG", "SPT-90 Send via GNS and Ground Station (opt-in).json", "Send via GNS / Ground Station (opt-in)", "none (the GNS / Ground Station plugins only for real sends)",
                "S+ Send via GNS and Send via Ground Station wrapped around a NINA Annotation: nothing is sent. Replace the Annotation by a real GNS/GS instruction ONLY if you want a real message.");
            s.RunNotes = "OPT-IN. As shipped it sends nothing. Send via Ground Station with an Annotation child is a negative test (it must fail and the If Fails body runs).";
            Case("MSG-01", "Send via GNS expands {expressions} in the wrapped instruction's Text", "messaging", SP + "GNSSend")
                .With(GnsSend(Obs("MSG-01", "text={1+1}")))
                .AsMatch("^text=2$")
                .ExpectLogLine("^Sending to GNS: SPTEST OBS MSG-01 text=2$")
                .Note("The Annotation would expand {1+1} by itself, so the checker also requires S+'s own 'Sending to GNS: ...' log line with the expanded text.");
            Case("MSG-02", "Send via Ground Station rejects an instruction without Message/Payload", "messaging", SP + "GSSend")
                .With(DefVar("msgFail", "0"),
                      XErr("MSG-02", IfFailed(GsSend(Fail("MSG-02", "Send via Ground Station ran an instruction that is not a Ground Station instruction")), SetVar("msgFail", "1"))),
                      Assert("MSG-02", "msgFail == 1", "If Fails body ran={msgFail} (expected 1: Send via Ground Station must fail)"))
                .XAllow("Not a Ground Station instruction", "Instruction .* failed after")
                .XRequire("Not a Ground Station instruction");
            FinishSuite(s);
        }
    }
}
