# Sequencer+ — Changelog

## 4.0.0.0 - 2026-08-05

**N.I.N.A. 3.3 expression integration**

- Raised the minimum N.I.N.A. version to 3.3.0.1053 and aligned all N.I.N.A. packages to that nightly build.
- Moved retained Sequencer+ workflows to N.I.N.A.'s core expressions, expandable strings, annotation-driven generated expression properties and symbol broker.
- Added automatic saved-sequence migration from superseded Sequencer+ entities to their core equivalents.
- Kept DIY Trigger as a distinct Sequencer+ workflow, including both before-instruction and after-instruction trigger behavior.
- Kept If/Then/Else, When, When Unsafe, Conditional Trigger, Once Safe, Safe Trigger, Smart Subframe Exposure, arrays, functions, messaging, Add Image Pattern and the dockable expression panel.
- Removed the local expression engine, duplicate core entities and direct expression-parser dependencies.
- Added regression tests for migration mappings, expression aliases, arrays, functions, conditional and trigger branches, serialization, conversion, symbols and runtime WPF templates.
- Preserved apostrophes and escaped characters when string values pass through functions or array instructions.
- Preserved the Sequencer+-specific `Altitude`, `DateTime`, conversion and array aggregation functions through the core function broker.
- Consolidated local installation and GitHub release automation around `InstallPlugin=false`, Release test execution and net10 plugin-only packaging.

---

## 3.29.0.12 - 2026-05-10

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
