# Sequencer+ — Community Recovery of Sequencer Powerups

## Introduction

This repository is a community recovery of the **Sequencer Powerups** plugin for N.I.N.A. (Nighttime Imaging 'N' Astronomy).

The plugin was originally developed and maintained by Marc Blank, who released it under the **Mozilla Public License 2.0 (MPL-2.0)**. At some point, he chose to remove the plugin from the N.I.N.A. plugin repository and delete the original GitHub repository, along with all associated documentation.

Under the Mozilla Public License 2.0, the license grant is irrevocable: anyone who received the software while it was publicly available retains the rights to use, study, modify, and redistribute it. The MPL also explicitly requires that source code be made available when binaries are distributed, meaning the community has both the legal right and, arguably, the standing to preserve and maintain this work.

This repository was reconstructed from a local clone of the original repository.

### Original Source Archive

A release attached to the initial recovery commit contains a complete archive of the original repository as it existed at v3.29.0.1, including all 51 branches. It is provided for historical reference and reproducibility.

The release includes:
- `WhenPlugin-source.zip` — original source at v3.29.0.1
- `WhenPlugin.dll` — the corresponding original binary
- `ExtendedNumerics.BigDecimal.dll`
- `Microsoft.Extensions.Logging.Abstractions.dll`
- `Microsoft.Extensions.Logging.Configuration.dll`
- `Microsoft.Extensions.Logging.Console.dll`
- `Microsoft.Extensions.Logging.dll`
- `Microsoft.Extensions.Logging.TraceSource.dll`
- `Microsoft.Extensions.Options.dll`
- `NCalc.Core.dll`
- `NCalc.Sync.dll`
- `Parlot.dll`
- `FIlter_Logger.flt`

### Branch Structure

The original repository contained 51 branches. To keep the repository manageable while preserving history, the following reorganisation was applied:

- Branches with unique commits were retained under a `historic/` prefix
- All other branches, whose commits were already reachable from the main line, were deleted
- `newdevelop` (the former stable branch) was renamed to `main`
- `main` (stale experiment) was renamed to `historic/develop-powerupslite`
- `develop` is a fresh branch created from `main`

**Preserved historic branches:** `historic/beta`, `historic/develop`, `historic/develop-powerupslite`, `historic/lite`, `historic/litedockable`, `historic/load`, `historic/master`, `historic/onerror`, `historic/smart`, `historic/smf`

The complete original branch set, including all 51 branches, is available in the `WhenPlugin-source.zip` archive attached to the initial recovery release.

---

## About Sequencer+

Sequencer+ is the continuation of Sequencer Powerups under a new name — a clean break required to avoid conflicts with the original plugin. It is a powerful plugin for N.I.N.A.'s Advanced Sequencer that brings programmatic control to your imaging sequences. Where the built-in sequencer provides a fixed set of instructions with static parameters, Sequencer+ lets you introduce variables, expressions, constants, conditional logic, reusable functions, and dynamic triggers — turning your imaging sequence into something closer to a programmable automation script.

It is particularly valuable for users who want to build sophisticated, reusable, and self-adapting sequences, especially for remote or unattended observatory operation.

### Variables and Constants

In Sequencer+ 3, **Constants** (fixed key-value pairs) and **Variables** (values that can change during sequence execution) were Sequencer+'s own. NINA 3.3 has its own — **Define Variable**, **Define Scoped Variable** and **Set Variable** — and Sequencer+ 4 converts Sequencer+ 3's Constants and Variables to them when a sequence opens. You reference them throughout your sequence using expressions, so you can define exposure time or gain once at the top of your sequence and have every instruction that needs it read from that single definition — no more hunting through dozens of instructions to change one value. Sequencer+ 4's options page adds **Profile Global Variables**, which replace Sequencer+ 3's Global Constants.

### Expressions

Most numeric parameters of NINA 3.3's own instructions accept **Expressions** — mathematical or logical formulas that are evaluated at runtime. Expressions can reference variables and live NINA data such as current HFR, focuser position, or temperature, and Sequencer+ 4 adds its own functions and values to them. This allows sequences to adapt dynamically to conditions as they evolve through the night.

### Enhanced Instructions

In Sequencer+ 3, enhanced versions of many built-in NINA instructions, identified by a `+` suffix (e.g. `Smart Exposure+`, `Cool Camera+`, `Switch Filter+`, `Annotation+`), accepted Expressions in their parameter fields. NINA 3.3's own instructions take expressions themselves, so Sequencer+ 4 converts these into NINA's own when a sequence opens. `External Script+` and `Wait Until Safe+` remain Sequencer+ instructions.

### Template by Reference

In Sequencer+ 3, **Template by Reference** kept a single master template and referenced it by name, so that a change to the template reached every sequence using it. NINA 3.3 does this itself with linked templates, and Sequencer+ 4 converts each Template by Reference into one when a sequence opens. A template with a Constant/Variable Container or a target on top becomes a copy instead, with a warning.

### Functions

Sequencer+ also introduces **Functions**: templates defined with **Define Function** and called with **Call Function**, which passes named arguments and receives the result that **Return** gives back. An argument written as `_name` is passed by reference. This makes it possible to build genuinely reusable logic, such as computing a value, making a decision, or encapsulating a complex multi-step procedure that varies based on input. When a sequence opens, a Sequencer+ 3 Call becomes Call Function, its Arg1 to Arg6 becoming arguments of those names.

### Triggers

Sequencer+ adds four new **Triggers** to complement NINA's built-in ones:

- **When / When Becomes Unsafe** — unlike standard NINA triggers which only fire between instructions, these react within seconds of a condition changing, enabling rapid response to weather or observatory safety events. When Becomes Unsafe also follows the `SAFE` variable; in a sequence that does not use `SAFE`, Sequencer+ 4 turns it into NINA's own Trigger On Unsafe.
- **DIY Trigger** — lets you separate the *condition* of an existing trigger from its *action*, so you can reuse a trigger's detection logic while substituting your own response instructions.
- **Autofocus Trigger** — a one-time trigger you can drop into a running sequence to fire an autofocus as soon as the current instruction completes, useful when you spot a problem during an unattended session.
- **Interrupt Trigger** — similar to Autofocus Trigger but lets you specify any instruction(s) to execute, rather than being limited to autofocus.

### Wait to Pass Meridian and Flip Scope

NINA 3.3's Programmable Meridian Flip lets you run your own instructions before and after the flip, and Sequencer+ 4 converts each DIY Meridian Flip into one when a sequence opens. Its two steps remain as instructions that work anywhere: **Wait to Pass Meridian** stops tracking and waits until the scope is past the meridian by its own 'Minutes after meridian', and **Flip Scope** flips the scope to its target.

### External Script+

An enhanced version of NINA's External Script instruction with two key additions: variable values can be passed into the called batch script, and a non-zero exit code does not fail the instruction, so the script can hand a single value back to the sequence. Like NINA's own External Script, it leaves the exit code in `NINA_LastExternalScriptExitCode`; Sequencer+ 3's reserved word `EXITCODE` is renamed to it when a sequence opens. This opens the door to integrating external tools, logging systems, or custom hardware control into a NINA sequence.

---

## License

Mozilla Public License 2.0 — see [LICENSE](LICENSE).

## Contributing

Contributions, bug fixes, and improvements are welcome. Please open an issue or pull request.