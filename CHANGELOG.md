# Sequencer+ — Changelog

## 3.29.0.14 — 2026-12-08

**New**

- New symbol MoonSeparation: the angular distance in degrees between the target and the Moon, next to MoonAltitude and MoonIllumination. It uses the target of the target container that is running, like TargetRA and TargetDec, not where the mount points, so a slew doesn't change it. Outside a target container it keeps the last target; before any target it is 0. A warning names each instruction that uses it outside a target container.

**Bug fixes**

- Fixed: A duplicated Global Variable stayed linked to the original after it was renamed, so Set Variable on the original changed the copy. The original now keeps its name. A copy that still has the original's name, like any second Global Variable with the same name in a sequence, shows the "already defined" warning and a validation issue and is not run until it is renamed.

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