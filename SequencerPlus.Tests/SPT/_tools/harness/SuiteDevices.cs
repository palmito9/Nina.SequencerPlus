using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Trigger;
using System.Linq;
using static SPTestHarness.G;

namespace SPTestHarness {

    public static partial class G {
        public const string NS = "NINA.Sequencer.SequenceItem.";

        public static ISequenceItem Expose(double seconds, string imageType) {
            var t = Core(NS + "Imaging.TakeExposure", ("ExposureTimeExpression", seconds.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            Build.Set(t, "ImageType", imageType);
            return t;
        }

        public static ISequenceContainer ExposeMany(string type, int n, double seconds, string imageType) {
            var c = (ISequenceContainer)Build.Create(NS + type);
            Build.Expr(c, "IterationsExpression", n.ToString());
            foreach (var i in Walker.All(c).Select(r => r.Entity).OfType<NINA.Sequencer.SequenceItem.Imaging.TakeExposure>()) {
                Build.Expr(i, "ExposureTimeExpression", seconds.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Build.Set(i, "ImageType", imageType);
            }
            return c;
        }

        // Sequencer+'s Wait to Pass Meridian with its own 'Minutes after meridian'.
        public static object PassMeridianWith(double minutesAfterMeridian) =>
            Make(SP + "PassMeridian", p => Build.Set(p, "MinutesAfterMeridian", minutesAfterMeridian));

        public static ISequenceTrigger Cad() {
            var t = (ISequenceTrigger)Build.Create("NINA.Sequencer.Trigger.Platesolving.CenterAfterDriftTrigger");
            Build.Expr(t, "DistanceArcMinutesExpression", "5");
            Build.Expr(t, "AfterExposuresExpression", "1");
            return t;
        }

        public static void AddToEnd(Suite s, params object[] items) {
            var endMarker = s.End.Items.Last();
            s.End.Remove(endMarker);
            foreach (var i in items) AddAny(s.End, i);
            s.End.Add(endMarker);
        }

        public static ISequenceContainer Dso(string name, string targetName, int raH, int raM, double raS, bool negDec, int decD, int decM, double decS, params object[] children) {
            var c = (ISequenceContainer)Build.Create("NINA.Sequencer.Container.DeepSkyObjectContainer");
            c.Name = name;
            var target = Build.Get(c, "Target");
            Build.Set(target, "TargetName", targetName);
            var ic = Build.Get(target, "InputCoordinates");
            Build.Set(ic, "RAHours", raH);
            Build.Set(ic, "RAMinutes", raM);
            Build.Set(ic, "RASeconds", raS);
            Build.Set(ic, "NegativeDec", negDec);
            Build.Set(ic, "DecDegrees", decD);
            Build.Set(ic, "DecMinutes", decM);
            Build.Set(ic, "DecSeconds", decS);
            foreach (var ch in children) AddAny(c, ch);
            return c;
        }
    }

    public static class SuiteDevices {
        const string NinaTriggerOnUnsafe = "NINA.Sequencer.Trigger.SafetyMonitor.TriggerOnUnsafe";

        static string HourAngleNear(double hours) =>
            "Abs(((LocalSiderealTime - Mount_RightAscensionJ2000 + 48) % 24) - " + hours.ToString(System.Globalization.CultureInfo.InvariantCulture) + ") < 0.25";

        const string UnixSecondsAtJ2000 = "946728000.0";
        const string SecondsPerJulianYear = "31557600.0";
        const string PrecessionInRaSecondsPerYearAtDec0 = "3.075";
        const string RaOfDateMinusJ2000Hours =
            "(" + PrecessionInRaSecondsPerYearAtDec0 + " * (Now() - " + UnixSecondsAtJ2000 + ") / " + SecondsPerJulianYear + " / 3600.0)";
        const string HourAngleOfDate = "(LocalSiderealTime - Mount_RightAscensionJ2000 - " + RaOfDateMinusJ2000Hours + " + 48) % 24";

        public static void Generate() {
            SafetyMonitor();
            Mount();
            Camera();
            F1();
        }

        static void SafetyMonitor() {
            var s = NewSuite("DS", "SPT-10 Safety monitor (simulator).json", "Safety monitor (N.I.N.A. Simulator Safety Device)", "safety monitor",
                "Once Safe, Safe Trigger, Wait Until Safe and the Safety_ symbols with a real (simulated) safety monitor.");
            s.RunNotes = "PREREQUISITE: connect the safety monitor 'N.I.N.A. Simulator Safety Device' and tick its Safe box BEFORE starting (it starts unsafe; " +
                         "otherwise DS-02 and DS-03 FAIL after 30 s each). DS-06 and DS-07 are interactive: S+ Breakpoint toasts ask you to untick Safe and press " +
                         "Continue, and later to tick Safe again and press Continue. A toast continues by itself after 60 s, so an unattended run FAILs DS-06/DS-07 " +
                         "instead of hanging. RELOAD the file before every run (DS-RELOAD). About 1-3 minutes.";
            Canary("DS");
            ReloadCanary("DS");
            Case("DS-01", "Safety_Connected and Safety_IsSafe report a connected, safe monitor", "safety")
                .With(Obs("DS-01", "Safety_Connected={Safety_Connected} Safety_IsSafe={Safety_IsSafe}"),
                      Assert("DS-01", "Safety_Connected && Safety_IsSafe", "Safety_Connected={Safety_Connected} Safety_IsSafe={Safety_IsSafe} (connect the simulator and tick Safe)"));
            Case("DS-02", "Wait Until Safe (NINA) returns immediately when safe", "safety", "NINA.Sequencer.SequenceItem.SafetyMonitor.WaitUntilSafe")
                .With(DefVar("dsW0", "0"), DefVar("dsW1", "0"),
                      SnapNow("dsW0"), Bound("DS-02 bound 30 s", 30, Core(NS + "SafetyMonitor.WaitUntilSafe")), SnapNow("dsW1"),
                      Assert("DS-02", "dsW0 > 0 && dsW1 - dsW0 < 10", "waited {dsW1 - dsW0} s (expected < 10 s; about 30 s = the 30 s bound ended an endless wait)"));
            Case("DS-03", "Once Safe runs its instructions once the monitor is safe", "safety", SP + "OnceSafe")
                .With(DefVar("dsO", "0"), DefVar("dsO0", "0"), DefVar("dsO1", "0"),
                      SnapNow("dsO0"), Bound("DS-03 bound 30 s", 30, OnceSafe(Inc("dsO"))), SnapNow("dsO1"),
                      Assert("DS-03", "dsO == 1 && dsO0 > 0 && dsO1 - dsO0 < 10", "body ran {dsO} times after {dsO1 - dsO0} s (expected 1, < 10 s)"));
            Case("DS-04", "Safe Trigger lets its inner trigger fire while safe", "safety", SP + "SafeTrigger")
                .With(DefVar("dsT", "0"),
                      Seq("DS-04 C", Ann("SPTEST INFO DS-04 a"), Ann("SPTEST INFO DS-04 b")).With(SafeTrigger(Interrupt(Inc("dsT")))),
                      Assert("DS-04", "dsT == 1", "inner trigger ran {dsT} times (expected 1)"));
            Case("DS-05", "Trigger On Unsafe (what When Becomes Unsafe becomes without SAFE) does not fire while the monitor is safe", "safety", NinaTriggerOnUnsafe)
                .With(DefGlobal("dsU0", "0"),
                      Seq("DS-05 C", WaitS(1), WaitS(1), WaitS(1)).With(TriggerOnUnsafe(new object[] { WaitS(1), Inc("dsU0") }), LoopN(1), TimeSpanSec(30)),
                      Assert("DS-05", "dsU0 == 0 && Safety_IsSafe", "list ran {dsU0} times while Safety_IsSafe={Safety_IsSafe} (expected 0 while safe)"));
            Case("DS-06", "Safe Trigger keeps its inner trigger inactive while unsafe (interactive)", "safety", SP + "SafeTrigger", SP + "Break")
                .With(DefVar("dsTu", "0"), DefVar("dsUns", "0"),
                      Breakpoint("SPTEST DS-06: untick Safe in the safety monitor simulator now, wait 3 s, then press Continue"),
                      WaitS(3),
                      SetVar("dsUns", "if(Safety_IsSafe, 0, 1)"),
                      Seq("DS-06 C", Ann("SPTEST INFO DS-06 a"), Ann("SPTEST INFO DS-06 b")).With(SafeTrigger(Interrupt(Inc("dsTu")))),
                      Assert("DS-06", "dsUns == 1 && dsTu == 0", "monitor unsafe={dsUns} (0 = Safe was not unticked, so nothing was tested), inner trigger ran {dsTu} times (expected 0)"));
            Case("DS-07", "Trigger On Unsafe runs its list once while unsafe and goes on once safe again (interactive)", "safety", NinaTriggerOnUnsafe, SP + "Break")
                .With(DefGlobal("dsU", "0"), DefGlobal("dsUa", "0"),
                      Seq("DS-07 C", Enumerable.Range(1, 5).Select(i => (object)WaitS(2)).ToArray())
                          .With(TriggerOnUnsafe(new object[] { Inc("dsU"), Breakpoint("SPTEST DS-07: Trigger On Unsafe fired. Tick Safe again now, wait 3 s, then press Continue") },
                                    Inc("dsUa"), WaitS(3)),
                                LoopN(1), TimeSpanSec(150)),
                      Assert("DS-07", "dsU == 1 && dsUa == 1 && Safety_IsSafe", "list before waiting ran {dsU} times, after {dsUa} times, Safety_IsSafe={Safety_IsSafe} at the end (expected 1, 1 and safe)"))
                .Note("Runs right after DS-06, while Safe is still unticked. The 150 s Loop for Time Span bounds it if Safe is never ticked again. "
                    + "Trigger On Unsafe runs its list once, waits until safe and runs the rest; When Becomes Unsafe re-ran its list while unsafe.");
            FinishSuite(s);
        }

        static void Mount() {
            var s = NewSuite("DM", "SPT-11 Mount, rotator, dome (simulators).json", "Mount, rotator and dome (ASCOM simulators)", "telescope, rotator, dome",
                "Slew to Alt/Az, Slew to Ra/Dec, the S+ Wait to Pass Meridian and Flip Scope on their own, Flip Rotator, Rotate Image, Move Rotator, Slew Dome.");
            s.RunNotes = "PREREQUISITE: connect ONLY the DEMO simulators (ScopeSim.Telescope, ASCOM.Simulator.Rotator, DomeSim.Dome), mount unparked. Profile settings as " +
                         "in DEMO: rotator range type FULL (with HALF, Flip Rotator's 190 deg target is mapped to 10 deg), dome 'follow telescope' and 'sync dome when " +
                         "mount slews' OFF (otherwise the dome follower moves the dome during DM-06). Never run this with real equipment: it slews the mount, " +
                         "rotates the rotator and the dome. The End area stops tracking. Takes about 2-3 minutes.";
            Canary("DM");
            Case("DM-01", "Slew to Alt/Az (NINA) reaches the requested position", "mount", NS + "Telescope.SlewScopeToAltAz")
                .With(Core(NS + "Telescope.SlewScopeToAltAz", ("AltExpression", "60"), ("AzExpression", "90")),
                      WaitS(3),
                      Assert("DM-01", "Abs(Mount_Altitude - 60) < 1 && Abs(Mount_Azimuth - 90) < 1", "alt={Mount_Altitude} az={Mount_Azimuth} (expected 60/90)"));
            Case("DM-02", "Slew to Ra/Dec (NINA) to hour angle +0.5 h, Dec 0", "mount", NS + "Telescope.SlewScopeToRaDec")
                .With(Core(NS + "Telescope.SetTracking", ("TrackingMode", 0)),
                      Core(NS + "Telescope.SlewScopeToRaDec", ("RaExpression", "(LocalSiderealTime + 23.5) % 24"), ("DecExpression", "0")),
                      WaitS(3),
                      Obs("DM-02", "LST={LocalSiderealTime} RA(J2000)={Mount_RightAscensionJ2000} Dec={Mount_DeclinationJ2000} pier={Mount_SideOfPier}"),
                      Assert("DM-02", HourAngleNear(0.5) + " && Abs(Mount_DeclinationJ2000) < 1",
                          "HA={(LocalSiderealTime - Mount_RightAscensionJ2000 + 48) % 24} h Dec={Mount_DeclinationJ2000} (expected HA about 0.5 h and Dec about 0)"));
            Case("DM-03A", "Wait to Pass Meridian (S+) returns at once when the scope is already past the meridian (HA +0.5 h, 10 min after)", "meridian", SP + "PassMeridian")
                .With(DefVar("dmA0", "0"), DefVar("dmA1", "0"),
                      Core(NS + "Telescope.SlewScopeToRaDec", ("RaExpression", "(LocalSiderealTime + 23.5) % 24"), ("DecExpression", "0")),
                      WaitS(3),
                      SnapNow("dmA0"), Bound("DM-03A bound 60 s", 60, PassMeridianWith(10)), SnapNow("dmA1"),
                      Assert("DM-03A", "dmA0 > 0 && dmA1 - dmA0 < 5", "Wait to Pass Meridian took {dmA1 - dmA0} s (expected < 5 s: the scope was already 30 min past)"));
            Case("DM-03B", "Wait to Pass Meridian (S+) waits, tracking off, until the scope is past the meridian (HA about -40 s, 0 min after)", "meridian", SP + "PassMeridian")
                .With(DefVar("dmB0", "0"), DefVar("dmB1", "0"),
                      Core(NS + "Telescope.SlewScopeToRaDec", ("RaExpression", "(LocalSiderealTime + 40.0 / 3600.0 - " + RaOfDateMinusJ2000Hours + " + 24) % 24"), ("DecExpression", "0")),
                      WaitS(3),
                      SnapNow("dmB0"), Bound("DM-03B bound 120 s", 120, PassMeridianWith(0)), SnapNow("dmB1"),
                      Obs("DM-03B", "waited {dmB1 - dmB0} s, pier={Mount_SideOfPier} HA={" + HourAngleOfDate + "}"),
                      Assert("DM-03B", "dmB0 > 0 && dmB1 - dmB0 > 10 && dmB1 - dmB0 < 60", "waited {dmB1 - dmB0} s (expected 10 to 60 s: 40 s less the slew and the 3 s settle)"))
                .Note("Added on 2026-12-04, when DIY Meridian Flip became NINA's Programmable Meridian Flip and its two steps began to work on their own. " +
                      "First run on 2026-12-04 (NINA 1070, simulators): it waited 104 s, because the slew aimed with a J2000 RA, about 83 s below the RA of " +
                      "date that Wait to Pass Meridian goes by. Since 2026-12-05 the aim and the HA subtract the precession since J2000 (3.075 s a year at " +
                      "Dec 0). Run again on 2026-12-05 (NINA 1070, simulators): it waited 20 s and passed.");
            Case("DM-03C", "Flip Scope (S+) flips to where the scope pointed before Wait to Pass Meridian stopped tracking (observation)", "meridian", SP + "DoFlip").AsObs()
                .With(Make(SP + "DoFlip"),
                      WaitS(3),
                      Obs("DM-03C", "pier={Mount_SideOfPier} RA(J2000)={Mount_RightAscensionJ2000} HA={" + HourAngleOfDate + "}"))
                .Note("Runs right after DM-03B, outside any target container: it flips to DM-03B's position. Added on 2026-12-04. First run on 2026-12-04 " +
                      "(NINA 1070, simulators): flipped from pier West to pier East. Since 2026-12-05 its HA is of date, as DM-03B's.");
            Case("DM-04", "Move Rotator (NINA) then Flip Rotator (S+) turns the rotator by 180 degrees", "rotator", NS + "Rotator.MoveRotatorMechanical", SP + "FlipRotator")
                .With(Core(NS + "Rotator.MoveRotatorMechanical", ("MechanicalPositionExpression", "10")),
                      Make(SP + "FlipRotator"),
                      WaitS(2),
                      Assert("DM-04", "Abs(Rotator_MechanicalPosition - 190) < 1", "mechanical position={Rotator_MechanicalPosition} (expected 190; 10 = the profile's rotator range type is HALF, see prerequisites)"));
            Case("DM-05", "Rotate Image (S+) twice completes without failing", "meridian", SP + "RotateImage")
                .With(DefVar("dmR5", "0"),
                      IfFailed(Make(SP + "RotateImage"), SetVar("dmR5", "dmR5 + 1")),
                      IfFailed(Make(SP + "RotateImage"), SetVar("dmR5", "dmR5 + 1")),
                      Obs("DM-05", "rotator mechanical position after two Rotate Image={Rotator_MechanicalPosition}"),
                      Assert("DM-05", "dmR5 == 0", "{dmR5} of 2 Rotate Image instructions failed"));
            Case("DM-06", "Slew Dome Azimuth (NINA) reaches two requested azimuths", "dome", NS + "Dome.SlewDomeAzimuth")
                .With(DefVar("dm6a", "-1"),
                      Core(NS + "Dome.SlewDomeAzimuth", ("AzimuthDegreesExpression", "80")),
                      WaitS(3),
                      SetVar("dm6a", "Dome_Azimuth"),
                      Core(NS + "Dome.SlewDomeAzimuth", ("AzimuthDegreesExpression", "90")),
                      WaitS(3),
                      Assert("DM-06", "Abs(dm6a - 80) < 2 && Abs(Dome_Azimuth - 90) < 2", "dome azimuth {dm6a} then {Dome_Azimuth} (expected 80 then 90; check that dome following / sync on slew are off)"));
            AddToEnd(s, Core(NS + "Telescope.SetTracking", ("TrackingMode", 5)));
            FinishSuite(s);
        }

        static void Camera() {
            var s = NewSuite("DC", "SPT-12 Camera, focuser, switch, guider (simulators).json", "Camera, focuser, switch and guider (simulators)", "camera, focuser, filter wheel, switch, guider, telescope",
                "Take Exposure, Take Many Exposures, Smart Exposure, Cool Camera, Move Focuser absolute/relative, Set Switch Value (F3), Dither after Exposures, " +
                "S+ Add Image Pattern and the S+ Autofocus Trigger with its default Run Autofocus.");
            s.RunNotes = "PREREQUISITE: connect ONLY the DEMO simulators (ASCOM.Simulator.Camera, FocusSim.Focuser, FilterWheelSim.FilterWheel, ASCOM.Simulator.Switch, " +
                         "ScopeSim.Telescope, Direct Guider). It saves about 8 tiny SNAPSHOT frames (0.1-0.15 s) under the profile image folder " +
                         "%USERPROFILE%\\Documents\\N.I.N.A\\<date>\\SNAPSHOT\\ (DEMO pattern $$DATEMINUS12$$\\$$IMAGETYPE$$\\...). DC-09 runs a real (simulated) autofocus: " +
                         "with the ASCOM camera simulator it fails for lack of stars (expected, observation only). The End area switches the camera cooler off (Warm Camera).";
            Canary("DC");
            Case("DC-01", "Take Exposure (NINA) sets Image_ExposureTime (0.123 s SNAPSHOT)", "camera", NS + "Imaging.TakeExposure")
                .With(FailFlag("dcF1", Expose(0.123, "SNAPSHOT")), WaitS(3),
                      Assert("DC-01", "dcF1 == 0", "Take Exposure failed"),
                      Obs("DC-01", "exposure={Image_ExposureTime}"))
                .AsMatch(@"^exposure=0\.12\d*$")
                .Note("Judged on the logged value, not in an If: on NINA 1045 an Image_ symbol in a predicate is 'Undefined' in the pre-run checklist until a first frame exists. " +
                      "The odd exposure time cannot be left over from an earlier frame.");
            Case("DC-02", "Take Many Exposures (NINA) x2 (0.131 s)", "camera", NS + "Imaging.TakeManyExposures")
                .With(FailFlag("dcF2", ExposeMany("Imaging.TakeManyExposures", 2, 0.131, "SNAPSHOT")), WaitS(3),
                      Assert("DC-02", "dcF2 == 0", "Take Many Exposures failed"),
                      Obs("DC-02", "exposure={Image_ExposureTime}"))
                .AsMatch(@"^exposure=0\.13\d*$");
            Case("DC-03", "Smart Exposure (NINA) x2 with the current filter (0.142 s)", "camera", NS + "Imaging.SmartExposure")
                .With(FailFlag("dcF3", ExposeMany("Imaging.SmartExposure", 2, 0.142, "SNAPSHOT")), WaitS(3),
                      Assert("DC-03", "dcF3 == 0", "Smart Exposure failed"),
                      Obs("DC-03", "exposure={Image_ExposureTime}"))
                .AsMatch(@"^exposure=0\.14\d*$");
            Case("DC-04", "Move Focuser absolute then relative (NINA)", "focuser", NS + "Focuser.MoveFocuserAbsolute", NS + "Focuser.MoveFocuserRelative")
                .With(DefVar("dcF4a", "-1"),
                      Core(NS + "Focuser.MoveFocuserAbsolute", ("PositionExpression", "1000")),
                      WaitS(2),
                      SetVar("dcF4a", "Focuser_Position"),
                      Core(NS + "Focuser.MoveFocuserRelative", ("RelativePositionExpression", "50")),
                      WaitS(3),
                      Assert("DC-04", "dcF4a == 1000 && Focuser_Position == 1050", "Focuser_Position {dcF4a} then {Focuser_Position} (expected 1000 then 1050)"));
            Case("DC-05", "Cool Camera (NINA) to -5 C, duration 0 (observation)", "camera", NS + "Camera.CoolCamera").AsObs()
                .With(XErr("DC-05", Core(NS + "Camera.CoolCamera", ("TemperatureExpression", "-5"), ("DurationExpression", "0"))),
                      WaitS(2),
                      Obs("DC-05", "Camera_CoolerOn={Camera_CoolerOn} Camera_TemperatureSetPoint={Camera_TemperatureSetPoint} Camera_Temperature={Camera_Temperature}"));
            Case("DC-06", "F3: Set Switch Value (NINA) on switch 0 succeeds with the simulator", "switch", NS + "Switch.SetSwitchValue")
                .With(DefVar("dcSwFail", "0"),
                      XErr("DC-06", IfFailed(Core(NS + "Switch.SetSwitchValue", ("SwitchIndex", (short)0), ("ValueExpression", "1")), SetVar("dcSwFail", "1"))),
                      WaitS(3),
                      Obs("DC-06", "failed={dcSwFail} connected={Switch_Connected}"),
                      Assert("DC-06", "dcSwFail == 0", "Set Switch Value failed (failed={dcSwFail})"))
                .Note("F3: the ASCOM switch simulator answers instantly, so the timeout path cannot be provoked here. With a genuinely slow writable switch, " +
                      "1045 logs ERROR 'Timeout to set switch value' and FINISHES (failed=0); from 1068 the instruction FAILS (failed=1). See README.");
            Case("DC-07", "Dither after Exposures (NINA) with the Direct Guider (observation)", "guider", "NINA.Sequencer.Trigger.Guider.DitherAfterExposures").AsObs()
                .With(XErr("DC-07", Seq("DC-07 C", Expose(0.1, "SNAPSHOT"), Expose(0.1, "SNAPSHOT"))
                          .With(Build.Create("NINA.Sequencer.Trigger.Guider.DitherAfterExposures"))),
                      Obs("DC-07", "two exposures with Dither after Exposures done; check the log for the dither"));
            Case("DC-08", "Add Image Pattern (S+) registers $$SPTID$$ (manual file-name check)", "camera", SP + "AddImagePattern").AsObs()
                .With(AddImagePattern("SPTID", "SequencerPlus.string_concat('SPT', 42)", "SPTEST image pattern"),
                      Expose(0.1, "SNAPSHOT"),
                      Obs("DC-08", "frame saved; if the profile file pattern contains $$SPTID$$ its file name contains SPT42"))
                .Note("Manual: add $$SPTID$$ to Options > Imaging > File pattern (a profile change; revert afterwards) and check the saved file name.");
            Case("DC-09", "Autofocus Trigger (S+) with its default Run Autofocus fires once (observation)", "autofocus", SP + "AutofocusTrigger").AsObs()
                .With(XErr("DC-09", Seq("DC-09 C", WaitS(1), WaitS(1)).With((ISequenceTrigger)Build.Create(SP + "AutofocusTrigger"))),
                      Obs("DC-09", "autofocus trigger section done; check the log for 'Run Autofocus' (fails without stars on the ASCOM camera simulator)"));
            AddToEnd(s, Core(NS + "Camera.WarmCamera"));
            FinishSuite(s);
        }

        static void F1() {
            var s = NewSuite("DF", "SPT-13 F1 Center After Drift inside S+ triggers (advanced).json", "F1: Center After Drift inside DIY / Conditional Trigger", "telescope, camera, plate solver",
                "A NINA Center After Drift directly on a target (control) and the same inside an S+ DIY Trigger and an S+ Conditional Trigger. " +
                "NINA >= 1057 gates Center After Drift on its parent being RUNNING, which an S+ trigger runner never is, so the S+ variants never fire.");
            s.RunNotes = "ADVANCED PREREQUISITES: plate solving must work on the frames the camera produces. The DEMO ASCOM camera simulator makes star-less frames, " +
                         "so switch to a camera that yields solvable images (e.g. the N.I.N.A. Simulator camera in Sky Survey mode with internet access, " +
                         "ASTAP installed with a star database) and connect ScopeSim. Run it while M42 (RA 5h35m) is well above the horizon of the profile location " +
                         "(DEMO is latitude 0: local sidereal time about 2-9 h). It slews the simulated mount 0.5 deg off target and takes 2 s LIGHT frames " +
                         "(saved under the profile image folder, LIGHT subfolder). About 3-5 minutes. DF-02/DF-03 are conclusive only when the control DF-01 PASSes.";
            Canary("DF");
            object Offset() => Core(NS + "Telescope.SlewScopeToRaDec", ("RaExpression", "5.6"), ("DecExpression", "-4.9"));
            const string Centered = "Abs(Mount_DeclinationJ2000 + 5.391) < 0.1";
            const string F1 = "F1: NINA >= 1057 (fe5ca093d) only lets Center After Drift measure drift while its parent is RUNNING; the S+ trigger runner never is";
            Case("DF-01", "Control: NINA Center After Drift directly on the target centers the mount", "F1", "NINA.Sequencer.Trigger.Platesolving.CenterAfterDriftTrigger")
                .With(Offset(),
                      Dso("DF-01 target", "SPTEST M42", 5, 35, 17.3, true, 5, 23, 28, Expose(2, "LIGHT"), Expose(2, "LIGHT"), Expose(2, "LIGHT")).With(Cad()),
                      Obs("DF-01", "Dec={Mount_DeclinationJ2000}"),
                      Assert("DF-01", Centered, "centering did not happen: Dec={Mount_DeclinationJ2000} (target -5.391, offset -4.9); fix plate solving before judging DF-02/DF-03"));
            Case("DF-02", "F1: Center After Drift inside an S+ DIY Trigger fires", "F1", SP + "DIYTrigger")
                .With(DefGlobal("dfDiy", "0"), Offset(),
                      Dso("DF-02 target", "SPTEST M42", 5, 35, 17.3, true, 5, 23, 28, Expose(2, "LIGHT"), Expose(2, "LIGHT"), Expose(2, "LIGHT"))
                          .With(Diy(Cad(), Inc("dfDiy"), Ann("SPTEST INFO DF-02 DIY body (drift detected)"))),
                      Obs("DF-02", "DIY body ran {dfDiy} times; Dec={Mount_DeclinationJ2000} (the DIY body replaces centering, so Dec stays near -4.9)"),
                      Assert("DF-02", "dfDiy >= 1", "DIY body ran {dfDiy} times (expected >= 1: the mount is 0.5 deg off target)"))
                .KnownIn(F1, 1057, null);
            Case("DF-03", "F1: Center After Drift inside an S+ Conditional Trigger centers the mount", "F1", SP + "ConditionalTrigger")
                .With(Offset(),
                      Dso("DF-03 target", "SPTEST M42", 5, 35, 17.3, true, 5, 23, 28, Expose(2, "LIGHT"), Expose(2, "LIGHT"), Expose(2, "LIGHT"))
                          .With(CondTrigger("1", Cad())),
                      Obs("DF-03", "Dec={Mount_DeclinationJ2000}"),
                      Assert("DF-03", Centered, "centering did not happen: Dec={Mount_DeclinationJ2000} (target -5.391, offset -4.9)"))
                .KnownIn(F1, 1057, null);
            FinishSuite(s);
        }
    }
}
