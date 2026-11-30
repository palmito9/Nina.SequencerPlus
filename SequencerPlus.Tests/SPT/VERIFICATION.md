# Sequencer+ v4 - independent verification of the defects (2026-11-16)

These checks were independent of the session that generated the tests. They were read-only, with file:line evidence for every finding.
- Round 1 (9 agents) re-checked every defect the test suite reports and audited its coverage.
- Round 2 (8 agents) double-checked the new findings from round 1 and scanned the user's real files (428 JSON files in `Documents\N.I.N.A` and `Documents\N.I.N.A DEV`).

Full evidence, with lines, mechanism and fix sketch for each finding, is in `_verification\round1-detail.txt` and `_verification\round2-detail.txt`.

Origin tags:
- **v4**: introduced by the port.
- **v3**: already in shipped 3.29.0.12.
- **NINA**: NINA build change.

## Critical

1. **When / Conditional Trigger lose their predicate on every load of a v4-saved file** (v4).
   - Cause: `SequencerPlusUpgrader.cs:550-551` removes `PredicateExpression`/`PredicateDefinition` with no v3/v4 check.
   - Effect: the When fires before every instruction. With Interrupt on, it cancels the running item within about 5 s, and a repeating When does so every 5 s.
   - It is silent, and the next Save makes the loss permanent.
   - No real user file is damaged yet.

## High

2. **Conditional Trigger never skips** (v4). `SkipTrigger` compares `ValueString == "0"`, but with `Default = 0` NINA renders false as `{0}`. This is independent of #1.
3. **Call Function run more than once loses its numeric arguments on every second run** (v4). The argument Variables are never unregistered.
4. **A cloned Call Function loses its argument expressions** (v4). This affects nested calls, Template by Reference, template drops, duplicates and save-as-template.
5. **For Each / For Each in Array no longer assign declared loop variables per iteration** (v4). v3's AssignVariables child was dropped.
   - The tests LG-A09/A11 must declare the variables to be valid pins.
6. **Switch Filter + loads as Unknown** (v4). The S+ shell has no `[Export]`, so the stage 8 redirect is unreachable.
   - Inside Smart Exposure +, NINA's SmartExposure.Validate throws a NullReferenceException. The whole block becomes Unknown on 1045; on 1069 the whole file is expected to fail to load (derived from code, not run).
   - Real files: 381 occurrences in 18 files, 375 of them in ARCHIVE plus the SEQUENCER+ DEMO files. The current production files are not affected.
7. **SAFE override reads an unexecuted SAFE Variable as safe** (v4). The v3 guard `sv.Executed` was dropped from `WhenUnsafe.CheckSafe`.
   - Effect: `NaN != 0` disables When Becomes Unsafe and the Once Safe wait while SAFE has not executed (before it runs, after a loop reset or restart, when disabled).
   - Real files: only the SAFE demo, and there SAFE runs first.
   - Note: the exposure scan claimed the opposite (value 0, reads unsafe). The dedicated verifier traced `Expression.cs:137-145`: an empty definition with Default NaN gives NaN, which reads safe. Confirm with a unit test.
8. **Repeat Until All Succeed with Wait = 0 cannot be stopped** (v3, and also in Powerups). It swallows `OperationCanceledException` and nothing re-checks the token. Interrupts from ancestors hang as well.
9. Center After Drift inside S+ triggers is dead on NINA >= 1057 (F1). Root cause: the TriggerRunner is never RUNNING.

## Medium

10. **If Fails / If Timed Out with an empty body lose their watched instruction on every load** (v4, `UpdateIfContainer`). Two reviewers found this independently. Real files: 0.
11. **Call Function passes argument values as display strings** (v4).
    - 0 or false becomes `{0}` when the argument was added in the UI or cloned.
    - Timestamps become clock text, and errors pass through as text.
12. **Call Function string arguments are global broker symbols** (v4). Nested calls that share a name overwrite and then delete the caller's argument, and Stop leaks the symbol until NINA restarts.
13. `_name` result: a second call in the same set, or the second loop pass, fails and deletes the first result (v4).
14. End Instruction Set in Else that targets the If/Then/Else itself does not stop the Else branch (v4, deterministic).
15. If Timed Out race (v3). It was observed in 2 of 2 earlier runs: the watched step is silently aborted while the item reports success.
16. A Relaxed Loop with Loop for Time Span never expires (v3).
17. Once Safe body is gated by the real monitor and ignores SAFE (v3, an unintended leftover).
18. `Safety_IsSafe == 0` is false for a disconnected monitor on NINA >= 1050 (NINA, null symbols + NCalc 7).
19. v3 Wait Until Safe + is redirected to NINA's Wait Until Safe, which ignores SAFE (v4). Real files: 0.
20. **Upgrade data loss** (v4). Powerups 4 maps all of these; S+ v4 does not.
    - Smart Exposure +, Take Many Exposures and Trained (Dark) Flat Exposure are redirected by `$type` only. IterExpr, FExpr and DExpr are dropped, and expression counts freeze at the last saved number (72 real expressions, ARCHIVE and demo).
    - v3 Call has no mapping and loads as Unknown (1 ARCHIVE file).
    - Quoted array names fail validation (103 ARCHIVE items).
    - 26 legacy-format constants lose their name and value (4 ARCHIVE files).
21. v3 External Script +: a non-zero exit code now FAILS the item, and NINAESRC is ignored (v4 behaviour change). Real files: the production `TARP CONDITIONS` template (3 nodes) and DEV MONITOR/CHECK templates.
22. Every SetConstant becomes a NINA scoped Variable, which stays "Not evaluated" until it executes (by design, same as Powerups). Real files: 174 occurrences, including production 2026-Q2 sequences and the VARIABLES templates.

## Needs a load test (derived from code only, could affect production)

- The v3 `If` -> ConditionalContainer rewrite (`SequencerPlusUpgrader.cs:270-273`) lifts the children but does not re-point their `Parent` `$ref`, unlike `RewriteIfThenElse` at :306-316. The children may end up with Parent == null.
- 52 v3 If nodes in 7 production 2026 files.

## Low

- Repeat Until All Succeed logs 2n-1 attempts and names the wrong failed item (v3).
- Interrupt Trigger logs an NRE ERROR on every load and has no data effect (v4). Do not just delete the case: the default branch would rename every Interrupt Trigger.
- Safe Trigger is relabelled "*USE CONDITIONAL TRIGGER WITH IsSafe" on load (v4).
- Get from Array can overwrite a Global Constant (v4), and writes values with the current culture (v4).
- Conditional Trigger, DIY Trigger and Safe Trigger do not forward block teardown or RUNNING status to the trigger they wrap (v3).
- IfContainer.Clone drops Conditions/Triggers (v3, no functional impact).
- Relaxed Loop: disabling its inner condition skips the set (v3).
- A fresh When with an empty predicate fires and raises no validation issue (v3).
- Placeholders inside string literals are not symbol-upgraded. Example: `{round(FocuserTemperature, 1)}` in the production `FOCUS POSITION` template.

## Not a defect

- TemplateContainer -> IfContainer is the intended migration of the v3 holder.
- "Foo" never appears in the sidebar; README.md is wrong on this point.

## Test-suite corrections

- LG-A09/A11 must declare their loop variables.
- TR-CT01 does not pin #1.
- In the manifest, the regex `SequencerPlusUpgrader\.cs\|UpgradeInstruction\|` excuses every stage 8 error.
- The function coverage table is hard-coded, not derived by reflection.
- AddImagePattern, CoolCamera and DitherAfterExposures have observations only.
- Only 30 of the 39 S+ types ran. When and Conditional Trigger have no passing test.
- No v3-format file was ever loaded. The biggest gap is a v3 upgrader suite built from the user's real files.

## Corrections to the earlier NINA 1037->1069 review

- C4 loop pacing starts in 1066, and F3 in 1068 (both were one build late).
- The S+ load failure on >= 1051 comes from a single commit, d3196f566: plugin functions must take `ISymbolFunctionArguments`. The earlier statement "FunctionArgs became read-only" was wrong.
