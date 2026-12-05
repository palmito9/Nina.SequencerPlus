# Sequencer+ v4 test sequences (NINA 3.3)

Self-checking NINA sequences for **every instruction, container, condition and trigger that Sequencer+ v4 exports**, plus every NINA 3.3 item
that the S+ v3-to-v4 upgrader maps to. Generated on 2026-11-16 by a Claude Code side session of the "Sequencer+ v4" work from the `develop`
working tree (S+ source as of 2026-11-15, retargeted build `s1069`), verified with NINA's own deserializer and sequencer, and reviewed
adversarially (details at the end).

Extended on 2026-11-30 to the two instructions Sequencer+ restored on 29 Nov, External Script + and Wait Until Safe +: both are in the
catalogue (SPT-00), SPT-01 tests External Script +'s exit codes (LG-XS01..XS04), and SPT-05 Wait Until Safe + with `SAFE` (SF-W01,
SF-W02). Since that restoration the upgrader keeps v3's External Script + and Wait Until Safe + as S+ instructions, so NINA's External
Script and Wait Until Safe are no longer among its targets; they stay in the files, because LG-R01 and DS-02 use them.

Extended on 2026-12-01 to the eight Sequencer+ 3 functions that S+ registers again since 29 Nov (8b49db4): SPT-01 tests CtoF, MStoMPH,
KPHtoMPH, altitude, length, sumOfValues, averageOfValues and dateTime (LG-F08..F13).

Changed on 2026-12-04 for the removal of Template by Reference, which NINA 3.3's Linked Template replaces: a sequence that holds one opens
with NINA linked templates instead (`TemplateReferenceConversion.cs`). FT-T01/FT-T02 now test NINA linked templates, the catalogue holds one
among the NINA mapping targets, SPT-30's VP-LT is a linked template to a missing template, and C6 no longer applies.

Changed again on 2026-12-04 for When Becomes Unsafe, which stays a Sequencer+ trigger only in a sequence that uses `SAFE` and otherwise opens
as NINA 3.3's Trigger On Unsafe (`WhenUnsafeConversion.cs`): SPT-10's DS-05/DS-07 now test Trigger On Unsafe, with global counters because
its lists see only global variables; the catalogue defines `SAFE`, so that its When Becomes Unsafe stays one, and holds a Trigger On Unsafe
among the NINA mapping targets.

Changed again on 2026-12-04 for the removal of DIY Meridian Flip, which opens as NINA 3.3's Programmable Meridian Flip
(`MeridianFlipConversion.cs`). Its Wait to Pass Meridian and Flip Scope stay and now work on their own: SPT-11's DM-03A/B/C test them that
way (F2 no longer applies), and the catalogue holds them on their own and a Programmable Meridian Flip among the NINA mapping targets.

Changed on 2026-12-05 for SPT-11's DM-03B, whose first run aimed its slew with a J2000 RA, about 83 s below the RA of date that Wait to Pass
Meridian goes by: its aim, and the HA that DM-03B and DM-03C log, now subtract the precession since J2000 (see F2).

**Scope (as interpreted):** (1) 100 % of the S+ v4 MEF exports (38 sequence-entity types) plus the 13 S+ expression functions; (2) each of the 28
NINA 3.3 target types of `SequencerPlusUpgrader.cs`, `TemplateReferenceConversion.cs`, `WhenUnsafeConversion.cs` and `MeridianFlipConversion.cs`
at least once, plus any NINA item needed to drive an S+ item; (3) NOT NINA's full catalogue and
NOT v3-format files for the upgrader (see "Not covered").

## Contents

| File (in this folder) | Equipment | Run? | Duration | What |
|---|---|---|---|---|
| `SPT-00 Catalogue - every item once (DO NOT RUN).json` | n/a | **never** | - | Every S+ type once and every NINA mapping target once. Load / inspect / save-as / compare. |
| `SPT-01 Logic and expressions (no equipment).json` | none | yes, unattended | ~30 s (before 1066), ~1.7 min (1066+: loop pacing), plus LG-XS01..XS03 (3 x 46 s on the development PC until 7524840) | If/Then/Else, If Fails, If Timed Out, Repeat Until All Succeed, End Instruction Set, Breakpoint, Wait Indefinitely, CV container, arrays, For Each, S+ functions, NINA variables, C4, A2/A3 observations, External Script + exit codes |
| `SPT-02 Functions and templates (no equipment).json` | none | yes, unattended | ~15 s (incl. a 10 s template wait) | Define/Call Function, Return, NINA linked templates (what a Template by Reference becomes), "argument already defined", `_result` auto-variable, nested call, arguments by reference (`_x`) |
| `SPT-03 Triggers (no equipment).json` | none | yes, unattended | ~25 s | When, Conditional Trigger, DIY Trigger, Interrupt Trigger, Autofocus Trigger (custom body), Relaxed Loop |
| `SPT-04 End Sequence (no equipment).json` | none | yes, unattended | <5 s | End Sequence (own file: it ends the Target area) |
| `SPT-05 Safety logic via SAFE variable (no equipment).json` | none | yes, unattended | ~15 s | When Becomes Unsafe / Once Safe / Wait Until Safe + driven by the S+ `SAFE` variable |
| `SPT-10 Safety monitor (simulator).json` | safety monitor | yes, prerequisites | 1-3 min, DS-06/07 interactive | Once Safe, Safe Trigger, Wait Until Safe, Trigger On Unsafe (what When Becomes Unsafe becomes without `SAFE`) with the real (simulated) monitor, Safety_ symbols |
| `SPT-11 Mount, rotator, dome (simulators).json` | mount, rotator, dome | yes, **simulators only** | 2-3 min | Slew Alt/Az & Ra/Dec, Wait to Pass Meridian and Flip Scope on their own (a real flip of the simulator), Flip Rotator, Rotate Image, rotator & dome |
| `SPT-12 Camera, focuser, switch, guider (simulators).json` | camera, focuser, filter wheel, switch, guider, mount | yes, **simulators only** | 1-2 min | Take (Many/Smart) Exposure, Cool/Warm Camera, focuser, Set Switch Value (F3), Dither, Add Image Pattern, Autofocus Trigger default |
| `SPT-13 F1 Center After Drift inside S+ triggers (advanced).json` | mount, camera with solvable frames, plate solver | yes, advanced prerequisites | 3-5 min | F1 |
| `SPT-20 Editor playground C1 C2 C3 D1 (DO NOT RUN).json` | n/a | **never** | - | Manual undo/redo and layout checks |
| `SPT-21 D1 D2 visual checks while running.json` | none | yes, watch it | 1-5 min (4 Breakpoint pauses, max 60 s each) | D1 folding in the Imaging tab, D2 Call Function body while running (pauses at S+ Breakpoints) |
| `SPT-30 Validation probes (shows the pre-run checklist).json` | none | press Start only to see the checklist, then **Cancel** | - | Expected validation issues (A3, Powerups name conflict, For Each variables, missing templates, ...) |
| `SPT-90 Send via GNS and Ground Station (opt-in).json` | none | opt-in | <5 s | Send via GNS / Ground Station wrapped around an Annotation: **sends nothing** as shipped |
| `_tools\check_sptest_log.py` | | | | Log checker (Python 2.7 or 3) |
| `_tools\sptest_manifest.json` | | | | Expected test IDs, kinds and known issues per suite (read by the checker) |
| `_tools\sptest_exit.cmd` | | | | Trivial helper: exits with its first argument; a second one goes to the user environment variable NINAESRC first (LG-R01, LG-XS01..XS03) |
| `_tools\harness\` | | | | Generator / verifier source (C#) and scripts to regenerate and re-verify everything |
| `COVERAGE.md` | | | | Item-by-item coverage with test IDs |

Templates (needed by SPT-02, SPT-21, the catalogue and the playground) are in `Templates\` (all named `SPTEST_*`). Copy them into a
`SequencerPlus Tests` folder under the profile's template folder (by default `%USERPROFILE%\Documents\N.I.N.A\Templates\`); S+ finds templates
by file name anywhere under that folder, so they show up in the template list under "SequencerPlus Tests". The linked templates in SPT-02,
SPT-30, the catalogue and `SPTEST_TbrBasic` name their template by its path, `SequencerPlus Tests/SPTEST_*.template.json`, as NINA does,
so that folder must sit directly under the template folder.

## How to run

1. **Environment A (your installed NINA 3.3.0.1045)**: NINA with the deployed S+ v4 `develop` build, a profile with log level **INFO**
   (DEMO is INFO). This runs everything except the newer-build halves of C1-C3, A2, A3, C4, F1 and F3 (undo/redo first appears in 1058).
   **Environment B (NINA >= 1058, e.g. a 3.3.0.1069 nightly installed side by side)**: needed for C1/C2/C3 and to see the defect side of C4
   (>= 1066), F1 (>= 1057), F3 (>= 1068), A2 null symbols (>= 1050) and dotted A3 names (>= 1066). The deployed `develop` S+ build does not load
   on >= 1051 (SymbolFunction signature change d3196f566): build the S+ tree retargeted to 1069 (the parent session's `s1069`, PostBuild
   disabled) and put its `NINA.Plugin.SequencerPlus.dll` into `%LOCALAPPDATA%\NINA\Plugins\3.0.0\Sequencer Plus\` while using 1069. That folder
   is shared by every 3.x install, so back up the `develop` DLL first and restore it before starting 1045 again. Sequencer Powerups can stay
   in `%LOCALAPPDATA%\NINA\Plugins\3.0.0\Sequencer Powerups` (see the next item); a cloned profile is recommended for Environment B.
2. **Sequencer Powerups can stay loaded.** Powerups 4.0.0.128 is installed; it fails to load on 1045 (it needs 1058) but loads on >= 1058
   and registers the same five functions as S+ (`array_length`, `array_sum`, `array_average`, `string_concat`, `format`). While both are
   loaded, NINA finds these only with a prefix, and S+ warns at NINA's start and flags plain calls in the pre-run checklist. The suite calls
   them as `SequencerPlus.<name>` (the array tests LG-Q01 and LG-A01..A07 as `SequencerPlus_array_*`); only SPT-30 VP-A3c calls
   `array_length` without the prefix, to show the conflict on purpose. Checked on 2026-12-01 in the harness with Powerups' functions
   registered: SPT-01, 02, 03 and 05 give the same results as without Powerups, and no other file has a Powerups checklist issue. With
   Powerups loaded the sidebar also shows duplicate When / If-Then-Else items during C1-C3.
3. Load one `SPT-*.json` (Sequencer > Load, or `NINA.exe -s "<file>"`; never `-r`). **Reload the file before every run**: Interrupt and
   Autofocus triggers fire once per loaded instance, OnceOnly Whens stay disabled, and a Call Function instance that already ran fails its next
   run. The `<suite>-RELOAD` test detects a stale file and marks the whole run UNTRUSTED.
4. For SPT-02 and SPT-21 wait ~10 s after loading (Call Function expands asynchronously, and NINA resolves linked templates once it has read
   its templates; the Start area also waits 10 s).
5. Start the sequence. The no-equipment suites (SPT-01..05, 21, 90) produce **no** pre-sequence checklist (verified with NINA's own
   checklist traversal on the 1069 and 1037 binaries: zero validation issues), so they start without a dialog; SPT-01 only once LG-R01's
   External Script names the real path of `sptest_exit.cmd` (see "Safety and side effects"). Device suites list "not connected" issues if
   their prerequisites are not met.
6. Check the log, from this folder: `python "_tools\check_sptest_log.py"`
   (newest log in `%LOCALAPPDATA%\NINA\Logs` that contains a BEGIN marker; or pass a log path; `--suite LG`, `--since 2026-11-16T20:00:00`,
   `--verbose`, `--all-errors`). Several suites can run in the same NINA session; only the last run of each suite is judged. Exit code 0 =
   all judged tests passed and the judged log windows are clean, 3 = only documented known issues, 1 = new failures or log problems, 2 = usage error.

### Markers and verdicts

Each test is an instruction set named `<ID> <title>`. Assertions are S+ **If/Then/Else** instructions: the Then branch logs
`SPTEST PASS <ID>`, the Else branch logs `SPTEST FAIL <ID> <detail with observed values>` (NINA Annotation, INFO, `Annotation: SPTEST ...`).
`BEGIN` (Start area), `DONE` (last Target item) and `END` (End area) bracket each suite; a missing DONE means the run stopped early (SPT-04 is
the exception: End Sequence must skip its DONE, and a logged DONE is reported as a problem).

| Verdict | Meaning |
|---|---|
| PASS | the PASS marker appeared, no FAIL marker (kind `match`: every OBS line matched; kind `log`: every expected NINA log line appeared) |
| FAIL | a FAIL marker appeared (the detail shows the observed values), an OBS line or expected log line did not match, or an expected error did not occur inside its XERR window |
| KNOWN | a FAIL that matches a documented S+ / NINA defect for this NINA build (the label names it); still exit code 3, never 0 |
| MISSING | no marker: the test did not run or its assertion errored (an erroring If/Then/Else runs neither branch) |
| INVALID | a PASS that means nothing while another listed test fails |
| OBS / MANUAL | observation only (A2/A3, device values) / visual check; printed, not judged |
| UNTRUSTED (suite) | the suite's own If/Then/Else canary (`<suite>-K01`, `LG-C01/C02/C05/C06`) or its RELOAD test did not pass, so none of its verdicts can be trusted |

Kinds: `auto` (PASS/FAIL markers), `match` (the checker matches the expanded OBS text, used where an If predicate would put "Undefined" issues
into NINA's pre-run checklist: LG-A09, LG-A11, FT-03B, FT-08, TR-AF01, DC-01..03, MSG-01), `log` (LG-R01B: a NINA log line), `obs`, `manual`.
`XERR BEGIN/END` windows mark instructions that are *meant* to log an ERROR/WARNING (If Fails watching a failing instruction, ...). Each
window lists the errors it may excuse and, where it matters, the error it must contain; anything else inside it still counts.
Log health is judged only inside the judged runs (BEGIN to END, plus sequence-loading problems between the `Loading sequence file` line and
BEGIN); documented known log errors (the S+ upgrader NullReferenceExceptions, saved targets that already contain unknown containers) are
listed separately and not counted.

## Expected results today

Measured headlessly on 2026-11-16 in NINA's own sequencer, deserializer and expression engine with devices mocked as disconnected:
**1069** = NINA 3.3.0.1069 packages + the S+ v4 source retargeted to 1069 (`s1069`); **1037** = the NINA 3.3.0.1037 binaries + the existing
S+ v4 build output (the closest binaries to your 1045 available offline).

| Suite | 1069: pass / known / fail / missing / obs | 1037: pass / known / fail / missing / obs |
|---|---|---|
| LG Logic and expressions | 48 / 7 / 0 / 0 / 4 | 51 / 4 / 0 / 0 / 4 (LG-P01..P03 PASS: no pacing before 1066) |
| FT Functions and templates | 9 / 4 / 0 / 0 / 0 | 9 / 4 / 0 / 0 / 0 |
| TR Triggers | 7 / 8 / 0 / 0 / 0 | 7 / 8 / 0 / 0 / 0 |
| ES End Sequence | 4 / 0 / 0 / 0 / 0 | 4 / 0 / 0 / 0 / 0 |
| SF Safety logic (SAFE) | 4 / 1 / 0 / 0 / 0 | 4 / 1 / 0 / 0 / 0 |
| D2 Visual checks | 0 / 0 / 0 / 0 / 2 | 0 / 0 / 0 / 0 / 2 |
| MSG GNS / Ground Station | 2 / 0 / 0 / 0 / 0 | 2 / 0 / 0 / 0 / 0 |

Re-measured on 2026-11-30 for the suites that test External Script + and Wait Until Safe + (1069 packages + the S+ tree of
`review/spt-coverage`, the harness on a private desktop; not run on 1037): **LG 56 / 3 / 0 / 0 / 4** and **SF 6 / 1 / 0 / 0 / 0**, 0
unexpected ERRORs, checker exit code 3 for both. The new LG-XS01..XS04 pass, LG-XS01..XS03 in 46 s each (the NINAESRC reset, see "Safety
and side effects"); LG-A09, LG-A11, LG-E04 and LG-R01B, KNOWN on 16 Nov, pass now; LG-P01..P03 (C4) stay KNOWN. The new SF-W01 and SF-W02
pass (Wait Until Safe + released 5 s after it started, at its first check after `SAFE` turned 1); SF-O01 stays KNOWN.

Re-measured on 2026-12-01 for SPT-01 with LG-F08..F13 (the same setup, the S+ tree of `review/spt-coverage-facts`):
**LG 62 / 3 / 0 / 0 / 4**, 0 unexpected ERRORs, checker exit code 3. The six new tests pass; LG-F10's OBS line shows the harness's site
(latitude 0, so the pole at altitude 0), a sin^2 sum of 1 and an opposite-point sum of 0.

Re-measured on 2026-12-01 with the test-suite corrections of `review/p3` (row 43; headless on 1069, the S+ tree of `review/p3` with
them, the harness's `run` naming the real `sptest_exit.cmd`): **LG 62 / 3 / 0 / 0 / 4, FT 15 / 0 / 0 / 0 / 0, TR 15 / 0 / 0 / 0 / 0,
SF 7 / 0 / 0 / 0 / 0**, 0 unexpected ERRORs and no known log error, checker exit code 3 for LG (LG-P01..P03, C4) and 0 for the
others; the same with Sequencer Powerups 4.0.0.128's functions registered. LG-R01, LG-R01B and LG-XS01..XS03 pass (`NINAESRC` was
-2147483648 before and after); the new FT-09 and FT-10 (arguments by reference) pass; SF-O01 checks Once Safe's documented behaviour
and passes. TR-W01..W04, TR-D01 and TR-CT01/02 lost their KNOWN labels, so a lost When or Conditional Trigger predicate is a FAIL now
(with every predicate removed from SPT-03: TR-W01..W03, TR-D01 and TR-CT01/02). The S+ upgrader logs no Stage 8 error any more, and
the checker no longer excuses one.

Re-measured on 2026-12-04 after the removal of Template by Reference (1069 packages, the S+ tree of `review/nina-equivalents`, the harness
with NINA's own template link resolver on a private desktop, its `run` naming the real `sptest_exit.cmd`): **LG 62 / 3 / 0 / 0 / 4,
FT 15 / 0 / 0 / 0 / 0, TR 15 / 0 / 0 / 0 / 0, ES 4 / 0 / 0 / 0 / 0, SF 7 / 0 / 0 / 0 / 0, D2 0 / 0 / 0 / 0 / 2, MSG 2 / 0 / 0 / 0 / 0**,
0 unexpected ERRORs and no known log error; "only documented known issues" for LG (LG-P01..P03, C4), "all judged tests passed, log clean"
for the others. FT-T01 and FT-T02 pass with NINA linked templates: the linked template and its nested linked template run, and the
template's Set Variable reaches the variables around the linked template, as v3's Template by Reference did.

Every judged log window was clean (0 unexpected ERRORs), every canary and RELOAD test passed, and the checker ended with exit code 3
("only documented known issues") for LG, FT, TR and SF, 0 for the others. Every KNOWN is a real S+ v4 or NINA behaviour, not a test fault:

| Test | Root cause |
|---|---|
| TR-W01..W04, TR-D01, TR-CT02 (and the predicate part of TR-CT01) | **S+ upgrader Stage 4 deletes `PredicateExpression`/`PredicateDefinition` of When and Conditional Trigger on every load** (`SequencerPlusUpgrader.cs` ~525-552), so a v4-saved When fires unconditionally at the first boundary (TR-W03: OnceOnly fired while `trW3` was still 0). With Interrupt on (the default) such a When cancels and restarts the whole sequence. Highest-priority defect. |
| TR-CT01, TR-CT02 | Conditional Trigger never skips: `[IsExpression(Default = 0)]` renders a false predicate as `{0}`, and `SkipTrigger` tests `ValueString == "0"`. |
| LG-A09, LG-A11 | For Each in Array / For Each never create or assign their loop variables (only the iteration count works). |
| FT-03, FT-03B | The same Call Function instance run again: its arguments are undefined on every second run (toast "The Constant/Variable a is already defined"; FT-03B shows 5, -1, 5). |
| FT-06 | `CallFunction.Clone` drops argument expressions, so a Call Function inside a function body passes `'{0}'`. |
| FT-08 | A second Call Function with the same `_name` Result in the same instruction set cannot return its value: "Result Variable 'ftAuto8' is not defined" (the first call works). |
| LG-E04 | End Instruction Set inside Else targeting the If/Then/Else does not stop the Else branch. |
| LG-R01B | Repeat Until All Succeed counts every failed pass twice: "finished after 5 attempts" for 3 passes. |
| TR-RL02 | Relaxed Loop forwards no SequenceBlock hooks: a Loop for Time Span inside never starts its clock, so it never expires. |
| LG-P01, LG-P02, LG-P03 | **C4**: NINA >= 1066 pads every fast loop iteration after the 10th to 250 ms: 100 iterations of For Each, For Each in Array and a Relaxed Loop took 23-24 s each. Labelled KNOWN only for builds >= 1066; on older builds they must PASS. |
| SF-O01 | Design question: Once Safe's wait honours `SAFE` (SF-O02 passes), but its body is gated by a real-monitor SafetyMonitorCondition, so with no (or an unsafe) monitor the body is skipped. |

Also expected in the log, listed by the checker as known and not counted: one ERROR `SequencerPlusUpgrader.cs|UpgradeInstruction`
(NullReferenceException) per Interrupt Trigger **on every load** (SPT-00: 4, SPT-02: 1, SPT-03: 5, SPT-10: 3, SPT-20: 1) and on every template
scan; and the S+ `TemplateContainer` is silently rewritten to `IfContainer` on load. Other measured behaviour worth knowing: on >= 1050 an
S+ If/Then/Else treats `Safety_IsSafe == 0` as false for a disconnected monitor (LG-OB4, see A2). Cosmetic: `TemplateContainer` was exported
with the sidebar name "Foo" (S+ no longer exports it since 2026-12-04).

Expected differences on your 1045: LG-P01..P03 PASS (no pacing before 1066); the A2/A3 observations (see Manual checks); DF-02/DF-03 PASS
(the F1 gate arrived in 1057). The device suites, F1 and the manual checks were not executed here (no equipment connected in this session).

## Manual checks (README checklist)

Record each result (OK / defect + what happened). **Never save over a shipped file**: use File > Save As into `%TEMP%`, and load the shipped
file fresh for every check (all of them are regenerated byte-identically by `_tools\harness` if one gets damaged).

**C1 - undo/redo cannot see side containers (Environment B, NINA >= 1058).** Each case starts from a **fresh load of `SPT-20`**; record
NINA's undo-history entry for every step.
- C1-a: drag "ED Else X" between "ED Then A" and "ED Then B", then Ctrl+Z. Correct: Then = [A, B], Else = [X, Y]. Predicted defect: X disappears.
- C1-b: Move Down on "ED Then B (last Then item)" (it moves to the top of Else), then Ctrl+Z. Correct: Then = [A, B], Else = [X, Y]. Predicted
  defect: B shown in both lists. Then Ctrl+Y: correct is Then = [A], Else = [B, X, Y]. Save As `%TEMP%\C1b.json`: "ED Then B" must occur once
  in the file, and a `{"$ref"}` in the Else items means a shared instance.
- C1-c: delete "ED Else Y", then Ctrl+Z. Correct: Y restored. Predicted defect: nothing restored.
- Repeat C1-a and C1-c for the When body, the When Becomes Unsafe body and the Interrupt Trigger runner (in "C1 trigger side containers") and
  for the If Fails body (in "C1 If Fails Condition").
- Relaxed Loop (in "C1 Relaxed Loop TriggerRunner"): delete its Loop While, then Ctrl+Z; then drop a new Loop While onto it, then Ctrl+Z
  (the original `1 == 2` condition must return).
- If Fails: drop an Annotation onto the "instruction to check" slot, then Ctrl+Z (the original watched instruction must return).

**C2 / C3 - template ComboBox undo, undo after save (Environment B).** Fresh load of `SPT-20` for each case.
- C2 first selection: in "C2 empty template selections" select `SPTEST_FnAdd` in the empty Call Function, then Ctrl+Z. Correct: the
  selection is empty again. Predicted defect: ERROR "Sequence edit replay failed; starting state verified" and an "edit could not be
  applied" message.
- C2 switch: in "C2/C3 template ComboBoxes" switch the Call Function from `SPTEST_FnAdd` to `SPTEST_FnStr`, then Ctrl+Z: the argument rows
  must read `a = 1`, `b = 2` again.
- C3: change the "C3 For Each" list `1;2;3` to `1;2`, **File > Save As `%TEMP%\SPT-20-scratch.json`**, then Ctrl+Z: the list must return to
  `1;2;3` and the sequence must show as changed. Judge only the displayed state; run nothing after a save.

**C6 - Template by Reference content detached after Save.** No longer applies: Sequencer+ removed Template by Reference on 2026-12-04,
and a sequence that holds one opens with NINA linked templates instead.

**D1 - collapsing / folding.** In `SPT-20`, scroll the long "D1 long flat list" so the S+ containers below it are near the window edge and
collapse/expand "D1 If/Then/Else to collapse", "D1 For Each to collapse", "D1 CV container to collapse" and the Call Function: they must not
jump ~144 px off-screen. Then run `SPT-21`: when the S+ Breakpoint toast says "D1: fold and unfold ...", fold and unfold that container in the
**Imaging tab** mini sequencer, note the result and press Continue (a toast continues by itself after 60 s).

**D2 - Call Function body while running.** Run `SPT-21`; when the toast "D2: is this Call Function body visible ..." appears, check that the
`SPTEST_FnSlow` body is visible (expanded) in the Sequencer and in the Imaging tab mini sequencer, then press Continue.

**A2 - device symbols while disconnected.** Run `SPT-01` with **all devices disconnected** and read LG-OB1, LG-OB2 and LG-OB4. The second
LG-OB1 line tells null, false and absent apart: `len` 0 = null (printed as 0 elsewhere), 5 = `False`, `Error` = symbol absent.
Measured on 1069 (harness, no device selected): `Safety_IsSafe=0`, `Defined(...)=1`, `IsSafe len=0 CamTemp len=0` (from 1050 every symbol
exists and is null while disconnected), and LG-OB4 `branch=2`: an S+ If/Then/Else treats `Safety_IsSafe == 0` as **false** for a disconnected
monitor, so a user's "if Safety_IsSafe == 0 then park" does not fire when the monitor drops out. Expected on 1045 with DEMO (a monitor is
selected but not connected): `Safety_IsSafe=0` and `Defined(Safety_IsSafe)=1` too, because 1045 keeps `Safety_IsSafe = Connected && IsSafe`
= false whenever a monitor is selected; the difference shows in `IsSafe len=5` (False) and in the value symbols of other devices
(`Camera_Temperature`: `CamTemp len=Error`, `Defined(Camera_Temperature)=0`). LG-OB4 then records how 1045's older NCalc compares `false`
with `0` (not measured here: the 1037 harness had no monitor selected, so its predicate errored, branch=3).

**A3 - ambiguous names.** LG-Q01 (automatic) proves the qualified function `SequencerPlus_array_length` works on every build; LG-OB3 shows bare
`Temperature` / `Altitude` / `Position` as `Error` while `Camera_Temperature` etc. resolve. `SPT-30` shows the validation side (below).

**Validation probes (`SPT-30`).** Press Start only to see NINA's pre-sequence checklist, compare, then Cancel. Expected on 1069 (harness,
no Powerups): `End Sequence must reside in the Target Area of the sequencer`; `'Temperature' is ambiguous, use one of Weather.Temperature;
Focuser.Temperature; Camera.Temperature`; `Undefined: vpX` (For Each loop variable); `Template "SPTEST_DoesNotExist" could not be found.`
(VP-LT, NINA's linked template); `The specified template 'SPTEST_DoesNotExist' was not found.` (VP-CF, Call Function); `The instruction set
name cannot be found!`; no issue for VP-A3c. On 1045 with nothing
connected expect `Undefined: Temperature` instead of the ambiguity message (no issue only with exactly one Temperature provider connected),
and a syntax-error issue for the dotted `Camera.Temperature` (dotted names arrive in 1066). With Sequencer Powerups loaded (>= 1058), VP-A3c's
unqualified `array_length` gets an "also defined by Sequencer Powerups" issue and the qualified one does not.

**F1 - Center After Drift inside S+ triggers.** `SPT-13` with its advanced prerequisites, while M42 is well above the horizon. DF-01 is the
control (NINA's CAD directly on the target must centre the mount: Dec about -5.391); DF-02 and DF-03 are conclusive only when DF-01 passes.
Expected: PASS on 1045; KNOWN (F1) on >= 1057, where CAD is gated on its parent being RUNNING (fe5ca093d) and the S+ trigger runner never is.

**F2 - DIY Meridian Flip timing.** No longer applies: on 2026-12-04 DIY Meridian Flip became NINA's Programmable Meridian Flip, which has
NINA's own timing. `SPT-11`'s DM-03A/B/C now test Wait to Pass Meridian and Flip Scope on their own: DM-03A (scope 30 min past the meridian,
10 min after) must return at once; DM-03B (scope about 40 s before the meridian, 0 min after) must wait, tracking off, 10 to 60 s (40 s less
the slew and the 3 s settle); DM-03C flips the simulator to DM-03B's position and is an observation. Slew to Ra/Dec takes a J2000 RA and
`Mount_RightAscensionJ2000` is one, while `LocalSiderealTime` and Wait to Pass Meridian work in coordinates of date, and NINA has no symbol for
the mount's RA of date. So DM-03B's aim and the HA that DM-03B/C log subtract the precession in RA since J2000 at Dec 0, 3.075 s a year from
`Now()` (about 83 s in December 2026). DM-02's HA check keeps the J2000 RA: its 0.25 h tolerance dwarfs the difference. First run on
2026-12-04 (NINA 1070, simulators, before that correction): DM-03A passed, DM-03C flipped from pier West to pier East, and DM-03B waited
104 s, because the scope started about 83 s further from the meridian than meant. Run again on 2026-12-05, with the correction (NINA
1070, simulators): 8 PASS and 0 FAIL; DM-03B waited 20 s, and DM-03C flipped from pier West to pier East, ending 20 s past the meridian.

**F3 - Set Switch Value timeout.** With the ASCOM switch simulator DC-06 only proves the success path (failed=0). No deterministic timeout
is possible with that simulator. With a genuinely slow **writable** switch (Set Switch Value only addresses writable switches): 1045 logs
ERROR "Timeout to set switch value" and the instruction FINISHES (failed=0); from 1068 it FAILS (failed=1), so If Fails / Repeat Until All
Succeed react.

## Safety and side effects

- No suite auto-runs, connects equipment or uses `-r`. `SPT-00` and `SPT-20` start with a NINA Message Box ("this file must NOT be run, press
  Cancel") followed by an End Sequence, so an accidental Start runs nothing; both also define `SAFE = 1` before their When Becomes Unsafe
  (which also keeps it a When Becomes Unsafe when the file opens).
- Every wait that could hang if the item under test broke is bounded by NINA core (Loop for Time Span + Loop 1x on the instruction set):
  LG-V06 30 s, LG-R01 40 s, LG-W02 30 s, LG-XS01..XS03 300 s, LG-XS04 30 s, TR-RL03 40 s, SF-U01/U02 20 s, SF-O01 20 s, SF-O02 30 s,
  SF-W01 20 s, SF-W02 30 s, DS-02/03 30 s, DS-05 30 s, DS-07 150 s.
  A broken item then FAILs instead of hanging. Wait Indefinitely is escaped by a Loop for Time Span (LG-W01) or End Instruction Set (LG-W02),
  When Becomes Unsafe bodies start with a 1 s wait (a runaway loop is capped at 1 Hz), and S+ Breakpoints continue by themselves after 60 s.
- All When / When Becomes Unsafe triggers use **Interrupt = off** (with Interrupt on they cancel and restart the whole sequence). Trigger On
  Unsafe (DS-05/07) has no such option: it always interrupts the running instruction, as NINA's trigger does.
- SPT-11 slews the mount, turns the rotator and the dome: **simulators only**; its End area stops tracking, the rotator stays at ~190 deg.
  SPT-13 slews and plate-solves. SPT-12 cools the camera to -5 C (DC-05) and its End area switches the cooler off (Warm Camera); DC-09 runs a
  (failing) autofocus, which may leave an autofocus report in NINA's autofocus folder.
- Frames: SPT-12 saves about 8 SNAPSHOT frames of 0.1-0.15 s, SPT-13 saves 2 s LIGHT frames, into the profile image folder. With DEMO that is
  `%USERPROFILE%\Documents\N.I.N.A\<date-12h>\SNAPSHOT\` (and `\LIGHT\`), i.e. inside the real documents folder; delete them afterwards or
  run the device suites in a cloned profile whose image path points to a scratch folder.
- Add Image Pattern registers its tokens (`$$SPTID$$`, `$$SPTCAT$$`) in NINA's image-pattern list when the file is loaded (validation) and
  shows a toast; they stay until NINA restarts.
- LG-R01 runs `_tools\sptest_exit.cmd` through NINA's External Script, and LG-XS01..XS03 through S+'s External Script + (a console window
  may flash each time); LG-XS04 names a script next to it that does not exist. Nothing else is executed. NINA needs the script's absolute
  path and expands no environment variables in it, so the shipped SPT-01 (and the catalogue) name the conventional location
  `%USERPROFILE%\Documents\N.I.N.A\SequencerPlus Tests\_tools\sptest_exit.cmd` literally. Until those instructions name the real path, NINA's
  pre-run checklist reports LG-R01's missing command, and starting anyway makes LG-R01 retry until its 40 s bound ends it (FAIL) and
  LG-XS01..XS03 FAIL. (The External Script + instructions sit in If Fails' watched slot, which the checklist does not inspect, so they add no
  checklist issue. Until 83680e1 (`review/validation-issues`), LG-XS03's would add one even with the real path: External Script + evaluates
  its `{lgXS03n * 2 + 1}` placeholder when it validates and reports "Not Evaluated: lgXS03n", because that Variable has not run yet; from
  83680e1 on, a Variable that has not run is no issue.) Regenerate with `--exit-script` (see
  "Regenerating"), or edit those instructions. The harness's `run` names the real path by itself (see "Regenerating"), so its runs execute
  the script and write NINAESRC. LG-XS02 needs the `sptest_exit.cmd` of 30 Nov or later: an older copy ignores the NINAESRC argument.
- External Script + resets the user environment variable `NINAESRC` (`HKCU\Environment`) to -2147483648 before every run, as Sequencer+
  always does, and reads it back afterwards. LG-XS02's script sets it to 42 (`reg add`), and LG-XS03's run resets it, so a complete run of
  SPT-01 leaves -2147483648 there. The variable stays defined until it is deleted. The reset goes through .NET's
  `Environment.SetEnvironmentVariable(..., User)`, which broadcasts WM_SETTINGCHANGE and waits up to 1 s for every window that does not
  answer at once. On the development PC that call alone took about 46 s on 30 Nov (47-126 s from a private desktop), so each of
  LG-XS01..XS03 can take minutes; their OBS lines record how long. 7524840 (`review/esrc-no-broadcast`) writes the value to the registry
  directly, without the broadcast.
- SPT-90 sends nothing as shipped (the wrapped instruction is an Annotation). Only if you replace it by a real GNS / Ground Station
  instruction will a real message be sent. The installed Ground Station / Discord Alert plugins react to failures only through their own
  triggers, which no file contains; plugins that act on every sequence or saved frame (Night Summary, Subframes.io, Web Session History,
  InfluxDB) still see these runs, mainly the frame-saving SPT-12/13: disable them or use a test profile for those.
- DEMO's weather device (`ASCOM.CloudWatcher.ObservingConditions`) is a real driver; no suite uses it.
- Arrays (`sptArr*`) live in a process-wide S+ dictionary until NINA restarts; the tests re-initialise them.

## Not covered (and why)

- **Run-time tests of Flip Scope (`DoFlip`) and Wait to Pass Meridian (`PassMeridian`)** without the simulators: since 2026-12-04 they
  work on their own and SPT-11's DM-03A/B/C test them with the simulators (first run on 2026-12-04, see F2); the catalogue holds both.
- **Log On Click (`LogThis`)**: it only logs when its UI button is clicked; nothing happens at run time. Catalogue only.
- **v3's Template by Reference and its `TemplateContainer`**: no longer S+ types (2026-12-04), and no SPT file holds either. When a
  sequence opens, the S+ upgrader turns a Template by Reference into a NINA linked template or a copy (`TemplateReferenceConversion.cs`,
  tested by `TemplateReferenceConversionTests` and by loading the v3 conversion fixtures) and any other `TemplateContainer` into an
  `IfContainer`.
- **Center, Trained Flat / Trained Dark Exposure, Switch Filter (core)**: catalogue only (need plate solving, trained flat settings, or
  profile filter names). Switch Filter also runs inside Smart Exposure (DC-03) with "(Current)".
- **Wait Until Safe + with a real (simulated) safety monitor**: SF-W01/W02 drive it with `SAFE`; SPT-10 runs NINA's Wait Until Safe (DS-02),
  not the S+ one.
- **S+ profile global variables** (`ProfileGlobalConstants`, registered under the `SequencerPlus` symbol provider): v4 has no UI to create them
  and testing needs a persistent profile change. Other S+ symbols are covered: the 13 functions, the qualified `SequencerPlus_` names (LG-Q01,
  LG-A01..A07) and Call Function string arguments published as `SequencerPlus` broker symbols (FT-05).
- **Undo/redo and layout** (C1, C2/C3, D1, D2): manual checklists above; C1-C3 need Environment B.
- **Device suites, F1, F3**: written, load- and validation-verified on 1069, 1037 and (load only) 1045; not executed in this session (no
  equipment connected, by instruction).
- **If Timed Out start race**: If Timed Out starts its watchdog before it sets its start time (`IfTimeout.cs` ~123-131). In a microsecond-wide
  window the watched instruction runs on a cancelled token; LG-IT02 now asserts that its watched instruction finished, so the race would show
  as a FAIL. Not observed; worth a fix in S+ (start the watchdog last).
- Out of scope by definition, suggested as follow-ups: NINA's full instruction catalogue, and **v3-format sequences for the S+ upgrader**
  (strongly recommended: the upgrader is where the most severe v4 defect sits).

## How this was verified

1. **Generated, not hand-written.** Every file was built from the real S+ v4 and NINA 3.3 types (factory clones of the MEF prototypes, exactly
   like dragging from the sidebar), background-validated like NINA does before a save, and written with NINA's own `SequenceJsonConverter`.
2. **Load with NINA's deserializer**, twice: NINA 3.3.0.1069 packages + the S+ v4 source retargeted to 1069, and the 3.3.0.1037 binaries of
   the existing S+ build output; S+ upgrader registered as in NINA. All 14 sequences and 8 templates load on both; **0 Unknown items,
   0 "NOT AVAILABLE"**. Re-serialization is byte-identical except: When / Conditional Trigger predicates (deleted on load: the S+ defect
   below), `TemplateContainer` -> `IfContainer`, and harmless runtime fields (Switch Filter `ComboBoxText`, the cached coordinates of the
   sidereal-time-dependent Ra expressions in SPT-11). SPT-00, SPT-01 and SPT-05, regenerated on 2026-11-30 (SPT-01 again on 2026-12-01),
   were verified again on 1069 only, with NINA's native libraries: 0 Unknown items, 0 "NOT AVAILABLE", no new re-serialization difference.
   On 2026-12-04, after the removal of Template by Reference, all 14 sequences and the 10 templates were regenerated (SPT-00, SPT-02, SPT-20,
   SPT-30 and `SPTEST_TbrBasic` changed) and verified on 1069 only: 0 Unknown items, 0 "NOT AVAILABLE", and no re-serialization difference
   but Switch Filter's `ComboBoxText` (SPT-00, SPT-12) and SPT-11's Ra. Later that day, for When Becomes Unsafe's conversion, all were
   regenerated again (SPT-00 and SPT-10 changed) and verified on 1069 only, with the same result. Loading SPT-00 and SPT-10 logs one NINA
   ERROR "Encountered unknown sequence container: NINA.Sequencer.Utility.TriggerRunnerRootContextContainer" per Trigger On Unsafe (SPT-00: 1,
   SPT-10: 2): NINA 3.3.0.1070 saves the runtime parent of the trigger's lists, as it does for one made in NINA. After the removal of DIY
   Meridian Flip all were regenerated once more (SPT-00 and SPT-11 changed) and verified on 1069 only, with the same result; SPT-00's
   Programmable Meridian Flip logs the same NINA ERROR (SPT-00: 2 in all). On 2026-12-05, for DM-03B's aim, all were regenerated again (only
   SPT-11 and the manifest changed) and verified on 1069 only, with the same result.
3. **NINA pre-sequence checklist** (NINA's exact `Sequencer.Validate` traversal): **0 issues** for every no-equipment suite (SPT-01..05, 21,
   90) on 1069 and 1037, so they start without the modal. Device suites list only "not connected" / image-folder issues (on pre-1050 builds
   also "Undefined: Safety_/Mount_/Focuser_..." while their devices are not connected, which the prerequisites rule out); `SPT-30` lists
   exactly the designed probe issues; the catalogue lists equipment issues plus the inherent Send-via-Ground-Station one.
4. **Coverage by reflection** over the built plugin: 38/38 exported S+ sequence-entity types present, 28/28 NINA mapping targets, 13/13 S+
   functions (measured on 2026-12-04, after the removal of DIY Meridian Flip; after When Becomes Unsafe's conversion: 39/39 and 27/27; after
   the removal of Template by Reference: 26/26 targets; before it: 41/41, of which 40 survived a load, see `TemplateContainer`, and 25/25).
   See `COVERAGE.md`.
5. **Executed headlessly** in NINA's real sequencer (1069 packages + S+ `s1069`, and the 1037 binaries + the S+ build output), with the log
   checker run on the resulting NINA logs: results above.
6. **In-app load on the installed NINA 3.3.0.1045** (DEMO profile, nothing connected, never started), one NINA start per file with
   `NINA.exe -p <DEMO> -s <file>`: all **14 sequences** (and, through NINA's template scan at every start, the 8 templates) load with
   **0 deserialization, unknown-item or template errors**; S+ 4.0.0.0 loaded; no device connected. The only S+ ERRORs are the expected
   upgrader NullReferenceExceptions, exactly one per Interrupt Trigger (SPT-00: 4, SPT-02: 1, SPT-03: 5, SPT-10: 3, SPT-20: 1). The 8
   "unknown sequence container" ERRORs in every one of those logs come from your saved targets (`Targets\M 13.json`, `NGC40.json`,
   `M_81.json` contain `UnknownSequenceContainer`), not from these files; the remaining startup ERRORs (Canon EDSDK, InfluxDB, Sequencer
   Powerups needs 1058, CameraChooserVM) are unrelated to them.
7. **Adversarial review**: 10 reviewer agents in 5 lenses (false PASSes, JSON compatibility with 1045/1069, expected values, hazards and
   requirements, log checker) produced 84 findings; an independent verifier per finding confirmed 81 and refuted 3 (installed notification
   plugins react to failures only through their own triggers, which no file contains; two checker findings were already stale). Every
   confirmed finding was fixed in this version or is documented here. The main changes: every When / Conditional-Trigger test now records the
   state at fire time (TR-W03 and TR-CT02 had passed only because of the deleted predicate); per-suite If/Then/Else canaries and RELOAD
   tests; XERR windows with allow/require lists; NINA-core time bounds on every wait that could hang; two-sided timing checks with `Now()`;
   device checks that cannot be satisfied by state left from an earlier run; a log rule for Send via GNS's own expansion (MSG-01); new
   tests for C4 on For Each in Array and Relaxed Loop (LG-P02/P03), the Relaxed Loop's no-interrupt semantics (TR-RL03), Once Safe's wait
   (SF-O02), the Safe Trigger and When Becomes Unsafe on an unsafe monitor (DS-06/07), the Call Function `_name` result (FT-08) and three
   executions (FT-03B); guard dialogs in the DO-NOT-RUN files; non-destructive C1/C2/C3/C6 procedures; corrected A2/A3/F2/F3 expectations.
   NINA UI language: the XERR checks compare English NINA messages (DEMO is en-GB).

## Regenerating

`_tools\harness\` contains the C# generator/verifier (`SPTestHarness`) and the scripts used here. It builds in place against this
repository's plugin project (`SPTestHarness.csproj` references `SequencerPlus.csproj`; the test project leaves `SPT\**\*.cs` out of its own
build). From the repository root: `dotnet build "SequencerPlus.Tests\SPT\_tools\harness\SPTestHarness.csproj"`. A command-line build does
not install the plugin into NINA (`InstallPlugin` is on by default only inside Visual Studio). Copy the native `External\x64\SOFA`,
`External\x64\NOVAS`, `External\JPLEPH` and `Database` from a NINA 3.3 install next to the exe (`bin\Debug\net10.0-windows\`), then run
`SPTestHarness gen --set all --out <dir>`, `verify --dir <dir> --templates <dir>\Templates`,
`run --file <sequence> --templates <dir>\Templates --timeout 420`, `coverage --gen <dir>`. Every command takes `--appdata <scratch dir>`: the
harness redirects NINA's app-data/log folder and `LOCALAPPDATA` there, so it never touches `%LOCALAPPDATA%\NINA` (logs, NINA.sqlite) or a
user profile.

`gen` writes `<dir>\Sequences\` (the `SPT-*.json` here), `<dir>\Templates\SequencerPlus Tests\` (`Templates\`) and
`<dir>\sptest_manifest.json` (`_tools\`). `--exit-script <path>` is the script that LG-R01's and the catalogue's External Script run, written
as given. Without it `gen` writes `%USERPROFILE%\Documents\N.I.N.A\SequencerPlus Tests\_tools\sptest_exit.cmd`, as the shipped files do, so a
plain `gen` reproduces them (SPT-11 apart: the cached Ra of its sidereal-time expressions follows the clock). For an SPT-01 whose LG-R01 runs,
pass the script's full path, e.g. `--exit-script "$env:USERPROFILE\Documents\N.I.N.A\SequencerPlus Tests\_tools\sptest_exit.cmd"` in PowerShell.
`run` needs no regenerated file: it loads a copy of the sequence (in the `--appdata` folder) in which that literal path names
`_tools\sptest_exit.cmd` next to the sequence file, or the script given with `run --exit-script <path>`, and prints how many it replaced.

`hx.ps1` (runs the harness), `runall.ps1` (headless runs + checker), `checkall.ps1` (checker over a log folder) and `smoke.ps1` /
`smoke-multi.ps1` (in-app NINA load test: refuses to start if NINA is already running, never uses `-r`, aborts if any device connects,
and stops only the NINA process it started) are the scripts used for the evidence above. `hx.ps1` and `runall.ps1` run the in-place build;
the scratch app-data folder (`-AppData`), the output folder (`-OutDir`), the NINA executable (`-NinaExe`) and the profile id (`-ProfileId`)
are parameters.
