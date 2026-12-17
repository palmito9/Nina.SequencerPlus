# Sequencer+ — Changelog

## 4.0.0.2 — 2026-12-17

**Bug fixes**

- Fixed: N.I.N.A. crashed when a Trigger On Unsafe that Sequencer+ 4 had made from a Sequencer+ 3 When Becomes Unsafe fired, if the Sequencer+ 3 sequence had been saved after its When Becomes Unsafe had fired at least once. The crash came before any of its instructions ran, so nothing was parked or closed (GitHub issue #8). Such sequences now open correctly.

---

## 4.0.0.1 — 2026-12-09

**New**

- New value MoonSeparation: the angular distance in degrees between the target and the Moon, next to N.I.N.A.'s NINA_MoonAltitude and NINA_MoonIllumination. It uses the target of the target container that is running, not where the mount points, so a slew doesn't change it. Without a running target container it is empty, as N.I.N.A.'s own target values are. A warning names each instruction, condition or trigger that uses it outside a target container. Sequencer+ 3.29.0.14's MoonSeparation keeps its name when a file is opened.

**Changed**

- RoofStatus, RoofOpen, RoofNotOpen and RoofCannotOpenOrRead keep their names when a Sequencer+ 3 file is opened. Only while Sequencer Powerups is installed, which defines them too, they are written with the SequencerPlus_ prefix, and the warning about the functions both plugins define now names them too.
- When Becomes Unsafe stays one only where the sequence defines or sets SAFE, also in a template it uses. A Profile Global Variable named SAFE no longer keeps it: When Becomes Unsafe never read it, as Sequencer+ 3 never read its global constants there.
- Not in the 4.0.0.0 notes: with no safety monitor connected and SAFE undefined, When Becomes Unsafe, Once Safe and Wait Until Safe + count the state as safe, as the documentation says; Sequencer+ 3 counted it as unsafe.

**Bug fixes**

- Fixed: Opening a Sequencer+ 3 file renamed no filter name such as Filter_MyIRFilter. It now becomes N.I.N.A. 3.3's Filter_My_IR_Filter, from the active profile's filter list.
- Fixed: The {...} placeholders in a Send via Ground Station or Send via GNS message kept Sequencer+ 3's names when a file was opened.
- Fixed: An array name that Sequencer+ 3 took from a Variable or another expression became a literal name when a file was opened. It is now written in braces, as {ArrayName}.

---

## 4.0.0.0 — 2026-12-05

Sequencer+ 4 is Sequencer+ for **N.I.N.A. 3.3**. It needs N.I.N.A. 3.3 build 1069 or later and does not run in N.I.N.A. 3.2, and Sequencer+ 3 (3.29.x) does not run in N.I.N.A. 3.3. Sequencer+ 4 includes the fixes of 3.29.0.13.

**Upgrading from Sequencer+ 3**

- Sequences and templates are converted when N.I.N.A. 3.3 opens them. Nothing changes on disk until you save, but a file saved from N.I.N.A. 3.3 is in Sequencer+ 4's form, which Sequencer+ 3 cannot read correctly. Keep separate copies for N.I.N.A. 3.2.
- N.I.N.A. 3.2 and 3.3 share the plugin folder and the profiles, so Sequencer+ 3 and Sequencer+ 4 cannot be installed at the same time.
- The Global Constants of Sequencer+ 3's options page are imported once per profile as Profile Global Variables, which the options page now lets you add, edit and remove. Constants set for All Profiles are kept in N.I.N.A. 3.2's own settings, which N.I.N.A. 3.3 does not read: enter them again.
- Sequencer Powerups 4 and Sequencer+ 4 both define `array_length`, `array_sum`, `array_average`, `string_concat` and `format`. While Sequencer Powerups is installed, write them with the prefix, as in `SequencerPlus.format(...)`: Sequencer+ warns at start-up, and for each sequence that uses one of them without it. When both plugins have a roof status file set, `RoofStatus` and its constants need the prefix too, as in `SequencerPlus.RoofStatus`.

**Converting from Sequencer Powerups 4**

- Sequences and templates saved by Sequencer Powerups 4 can be converted with the conversion tool in the plugin options panel, as those of Sequencer Powerups 3 can. When N.I.N.A. 3.3 opens a converted file, the instructions that Sequencer Powerups 4 saves in another form keep their content: If/Then/Else with its condition and both branches, Once Safe, If Fails, If Timed Out, Repeat Until All Succeed, Send via GNS, Send via Ground Station, DIY Trigger, DIY Meridian Flip Trigger, Interrupt Trigger, Get from Array, Put into Array, Initialize Array and For Each in Array.
- Set Profile Variable has no Sequencer+ counterpart and loads as an unknown instruction. If Timed Out takes its time only as a number of seconds: a time that Sequencer Powerups 4 gave as an expression is not kept, and N.I.N.A.'s log says so.

**Changed**

- Expressions are N.I.N.A. 3.3's own: Sequencer+ 4's variables, constants and expressions are built on the expression engine that N.I.N.A. 3.3 introduced.
- Instructions that N.I.N.A. 3.3 now provides itself are converted to N.I.N.A.'s own when a file is opened: Annotation +, Cool Camera +, Dither After Exposures +, Move Focuser Absolute +, Move Focuser Relative +, Rotate by Mechanical Angle +, Set Switch Value +, Slew Dome Azimuth +, Slew to Alt/Az +, Slew to RA/Dec +, Slew to RA/Dec and Center +, Smart Exposure +, Switch Filter +, Take Exposure +, Take Many Exposures +, Trained Dark Exposure +, Trained Flat Exposure +, Wait for Time Span +, Loop While and Wait Until.
- Template by Reference becomes N.I.N.A.'s Linked Template when a file is opened, linked to the same template file. A reference to a template with a Constant/Variable Container or a target on top becomes a copy of the template instead, with a warning: as a linked template, the container's variables would not reach the instructions around it, and N.I.N.A. has no linked target templates. Once the file is saved, changes to that template no longer reach the copy.
- A template with a Constant/Variable Container on top that is added as a linked template (Ctrl+drop, or the Linked Templates menu) becomes a plain copy right after the drop, with a warning. Undo first brings the linked template back, then removes it.
- When Becomes Unsafe becomes N.I.N.A.'s Trigger On Unsafe when a file is opened, unless the sequence uses `SAFE`: it defines or sets `SAFE`, also in a template it uses, or `SAFE` is a global variable of the profile. Trigger On Unsafe does not know `SAFE`. The instructions before the first Wait Until Safe run before N.I.N.A. waits until safe, the rest once safe again. A warning says so, because Trigger On Unsafe always interrupts, runs its instructions once and then waits until safe, and its instructions see only global variables.
- DIY Meridian Flip becomes N.I.N.A.'s Programmable Meridian Flip when a file is opened: its instructions before Flip Scope run before the flip, the ones after it after the flip. A warning says so, because Programmable Meridian Flip uses the profile's meridian flip timing instead of the trigger's own, stops tracking before its before-flip instructions, always flips, and its instructions see only global variables.
- Wait to Pass Meridian and Flip Scope now work anywhere, not only inside DIY Meridian Flip. Wait to Pass Meridian has its own 'Minutes after meridian', set from the profile when it is added; it stops tracking and waits until the scope is that far past the meridian, and does not wait when it already is. Flip Scope flips to the target of its target container, without one to where the scope pointed before Wait to Pass Meridian stopped tracking.
- Variable and Constant become N.I.N.A.'s Define Scoped Variable, Global Variable becomes Define Variable, Set Variable becomes N.I.N.A.'s Set Variable, Set Variable to Time becomes Set Variable to Date/Time, and If becomes N.I.N.A.'s Conditional Instruction Set. A converted Constant is a N.I.N.A. variable, so it shows "Not evaluated" until it has run.
- Smart Subframe Exposure + becomes N.I.N.A.'s Smart Exposure when it took full frames. With a subframe set, it becomes an instruction set with the same Switch Filter, N.I.N.A.'s Take Subframe Exposure, the loop count and the dither.
- Call becomes Call Function. Functions are now defined with Define Function and called with Call Function, with named arguments and a result; a converted Call passes its Arg1 to Arg6 as arguments of those names. An argument written as `_name` is still passed by reference.
- External Script + and Wait Until Safe + remain Sequencer+ instructions and behave as in Sequencer+ 3.
- Data names follow N.I.N.A. 3.3. In converted expressions, including `{...}` placeholders in text, each name is rewritten with its source: for example `TIME` becomes `NINA_Uptime`, `EXITCODE` becomes `NINA_LastExternalScriptExitCode`, `Temperature` becomes `Weather_Temperature`, `Altitude` and `Azimuth` become `Mount_Altitude` and `Mount_Azimuth`, `RotatorPosition` becomes `Rotator_MechanicalPosition`, and `CurrentFilter` becomes `FilterWheel_CurrentFilterIndex`. `IsSafe` becomes `(Safety_Connected && Safety_IsSafe)`, which, as before, is false while no safety monitor is connected.
- Target Scheduler's values now come from Target Scheduler itself: `TS_WaitStart`, `TS_TargetName`, `TS_ProjectName`, `TS_Target_Rotation`, `TS_Target_RA` and `TS_Target_Dec` become `TS_NextTargetStart`, `TS_CurrentTargetName`, `TS_CurrentProjectName`, `TS_CurrentTargetRotation`, `TS_CurrentTargetRA` and `TS_CurrentTargetDec`. Target Scheduler clears them when they no longer apply, where Sequencer+ 3 kept the last values.
- `Defined()` is N.I.N.A.'s: it sees the data names N.I.N.A. and its plugins publish, not the sequence's own variables and constants.
- `RoofStatus` is refreshed every 5 seconds, so it can be up to 5 seconds old; Sequencer+ 3 also read it right before its own evaluations.
- `__ENV_NAME` is read every 5 seconds, when a sequence starts and right after External Script +, where Sequencer+ 3 read it at every evaluation. It now reads any number, where Sequencer+ 3 read only whole numbers from 0 to 4,294,967,295. An expression that is exactly `%NAME%` is converted to `__ENV_NAME`.
- `averageOfValues` of an empty array gives 0 (Sequencer+ 3: NaN), and a number written as text in an array, such as `'3'`, is read as a number (Sequencer+ 3 failed).
- `format` and `string_concat` write numbers with the invariant culture, so on a Windows that uses a decimal comma `format(1.5, 'F2')` is no longer read as 150.
- From build 1066, N.I.N.A. 3.3 slows fast loops: after the 10th iteration, each iteration takes at least 250 ms. This is N.I.N.A.'s own behaviour.
- A converted Set Switch Value + is N.I.N.A.'s Set Switch Value, which fails when it times out.
- A When with an empty expression shows "When requires an expression." and never fires, as N.I.N.A.'s own Conditional Instruction Set requires an expression. Sequencer+ 3 fired it, and with Interrupt on, about every 5 seconds.
- A Relaxed Loop whose inner condition is disabled is ignored, as N.I.N.A. ignores a disabled condition: the instruction set's other conditions decide, and without any it runs once. Sequencer+ 3 ended the instruction set at its next check.

**Removed**

- If Switch/Weather, already deprecated in Sequencer+ 3, which refused to run it, now loads as an unknown instruction. Use N.I.N.A.'s Conditional Instruction Set instead.
- The info tooltip (the 🛈 icon) of expression boxes and of the Sequencer+ Panel, which listed device, switch and weather values. N.I.N.A. 3.3's Symbols tab lists them by category.

**Bug fixes**

- Fixed: When Becomes Unsafe, Once Safe and Wait Until Safe + failed with an error when N.I.N.A. had no safety monitor information yet. They now treat the safety monitor as not connected.
- Fixed: A copy of When, When Becomes Unsafe, Once Safe, If Fails, If Timed Out, Repeat Until All Succeed, Interrupt Trigger or Send via GNS / Ground Station lost the conditions and triggers inside it.
- Fixed: The collapsed view of When Becomes Unsafe and Repeat Until All Succeed showed an empty body.
- Fixed: When and When Becomes Unsafe showed Reset and Clone buttons that did nothing, as in Sequencer+ 3. They now hide them.
- Fixed: Flip Scope failed when the dome could not be synchronized after the flip, for example with no dome radius set, although the mount had flipped. Like N.I.N.A.'s own meridian flip, it now shows a warning and goes on.

**Known limitations**

- An open Call Function drop-down goes blank right after N.I.N.A. reloads its templates. The selection and the run are right.

---

## 3.29.0.13 — 2026-11-28

**Bug fixes**

- Fixed: PassMeridian+ left telescope tracking off when its wait was cancelled or interrupted, so the meridian flip never completed. Tracking is now resumed. (reported by Indigo2233)
- Fixed: DIY Trigger, Conditional Trigger and Safe Trigger now pass the whole sequence lifecycle on to the trigger they wrap. A wrapped Center After Drift no longer keeps working on later containers, a wrapped Reconnect on Download Failure keeps reacting after the wrapper has run, and Safe Trigger now arms the trigger it wraps at all. (reported by isbeorn)
- Fixed: DIY Trigger, Conditional Trigger and Safe Trigger no longer fire for a wrapped trigger that is disabled.
- Fixed: When Becomes Unsafe could stop interrupting the sequence for the rest of the session after a short unsafe episode. (reported by archer3310, analysis by ivym1ke)
- Fixed: When Becomes Unsafe re-ran its instructions without any pause while conditions stayed unsafe. It now waits one second between runs.
- Fixed: If Timed Out watching an instruction set worked only the first time, for example inside When Becomes Unsafe. If Fails had the same problem inside Repeat Until All Succeed. (reported by jsanchez.es)
- Fixed: If Timed Out could abort the instruction it watches right at the start while reporting success.
- Fixed: Repeat Until All Succeed with Wait set to 0 could not be stopped.
- Fixed: Repeat Until All Succeed logged too many attempts and, while waiting, named the wrong instruction as the failed one.
- Fixed: A Relaxed Loop with Loop for Time Span never expired. Its remaining time now counts down.
- Fixed: Interrupt Trigger and Autofocus Trigger did not fire again after Reset Progress.
- Fixed: The template drop-down of a Call could show empty after its view was collapsed and expanded again.

---

## 3.29.0.12 — 2026-05-10

**Bug fixes**

- Fixed: Variable and Constant instructions can now be dropped directly into a Constant/Variable Container (drag-and-drop was previously rejected).
- Fixed: Long text in the plugin options panel now wraps correctly instead of overflowing.

Documentation is now available at [elveteek.ch/nina-plugins/sequencer-plus](https://elveteek.ch/nina-plugins/sequencer-plus).

---

## 3.29.0.11 — 2026-05-08

**Bug fix**

- Fixed: Assembly name written into converted sequence files was incorrect, causing Sequencer+ to fail to load those sequences. This affected files produced by the Sequencer Powerups → Sequencer+ conversion tool introduced in 3.29.0.10.

---

## 3.29.0.10 — 2026-05-08 — Community Recovery

This is the first release of **Sequencer+**, a community-maintained continuation of the **Sequencer Powerups** plugin originally developed by Marc Blank and released under the Mozilla Public License 2.0.

After Marc removed the plugin from the N.I.N.A. plugin repository and deleted the original GitHub repository, this project was reconstructed from a local clone of the original repository (v3.29.0.1) and the most recent released binary (v3.29.0.9). Changes introduced between those two versions were recovered by decompiling the v3.29.0.9 binary and diffing it against the cloned source.

The plugin has been rebranded as **Sequencer+** to avoid conflicts with any future reappearance of the original plugin. All assemblies, namespaces, identifiers, and sequence file tags have been renamed accordingly.

**What's included in this release**

- Full feature set of Sequencer Powerups v3.29.0.9: variables, constants, expressions, control flow (If / Loop While / Wait Until / For Each), enhanced instructions (`+` variants), Template by Reference, Functions, Arrays, safety handling (When Becomes Unsafe / Once Safe), custom triggers (DIY Trigger, Autofocus Trigger, Interrupt Trigger), DIY Meridian Flip, External Script+, and additional utility instructions.
- **Conversion tool** in the plugin options panel: migrates existing sequence files, targets, and templates between the Sequencer Powerups format and the Sequencer+ format in either direction (single file or folder, with optional sub-folder traversal).

A complete archive of the original repository as it existed at v3.29.0.1, including all 51 branches, is attached to the initial recovery release on GitHub for historical reference.