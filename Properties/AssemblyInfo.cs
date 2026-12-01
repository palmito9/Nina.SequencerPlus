using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

[assembly: InternalsVisibleTo("SequencerPlus.Tests")]

[assembly: Guid("9bb66de3-b145-433c-b07b-1c432454817a")]

[assembly: SupportedOSPlatform("windows")]

[assembly: AssemblyVersion("4.0.0.0")]
[assembly: AssemblyFileVersion("4.0.0.0")]

[assembly: AssemblyTitle("Sequencer+")]
[assembly: AssemblyDescription("Advanced Sequencer on steroids.\n" +
    "Adds conditional logic, reusable functions, arrays, safety and custom triggers, Template by Reference and a DIY Meridian Flip to the Advanced Sequencer of NINA 3.3, built on NINA's own variables and expressions.")]

[assembly: AssemblyCompany(" Carl Björk (Elveteek Sàrl)")]
[assembly: AssemblyProduct("SequencerPlus")] 
[assembly: AssemblyCopyright("Copyright © 2026 Elveteek Sàrl - Carl Björk")]

[assembly: AssemblyMetadata("MinimumApplicationVersion", "3.3.0.1069")]

[assembly: AssemblyMetadata("License", "MPL-2.0")]
[assembly: AssemblyMetadata("LicenseURL", "https://www.mozilla.org/en-US/MPL/2.0/")]
[assembly: AssemblyMetadata("Repository", "https://github.com/palmito9/Nina.SequencerPlus")]
[assembly: AssemblyMetadata("ChangelogURL", "https://github.com/palmito9/Nina.SequencerPlus/blob/main/CHANGELOG.md")]
[assembly: AssemblyMetadata("Homepage", "https://elveteek.ch/nina-plugins/sequencer-plus")]

[assembly: AssemblyMetadata("Tags", "Sequencer,Utility,Constants,Variables,Expressions,Functions,Safety,Triggers,Interrupt,If,When,Meridian Flip")]

[assembly: AssemblyMetadata("FeaturedImageURL", "https://github.com/palmito9/Nina.SequencerPlus/blob/main/images/SequencerPlus_icon.png?raw=true")]
[assembly: AssemblyMetadata("ScreenshotURL", "https://github.com/palmito9/Nina.SequencerPlus/blob/main/images/SequencerPlus_DIYMeridianFlip.png?raw=true")]
[assembly: AssemblyMetadata("AltScreenshotURL", "https://github.com/palmito9/Nina.SequencerPlus/blob/main/images/SequencerPlus_WhenUnsafe.png?raw=true")]
[assembly: AssemblyMetadata("LongDescription", @"## This plugin contains a variety of useful instructions that enhance the power of the Advanced Sequencer.  The set of these instructions is expected to increase over time; consider them 'utility' instructions.  Many of these instructions allow you to take arbitrary sets of actions when specific circumstances arise; you specify these actions by dragging instructions into place, just as you would to create any instruction set or template.

## Among the more powerful Sequencer+ instructions are When and When Becomes Unsafe, If/Then/Else, the custom triggers, Define Function and Call Function, and Template by Reference. Sequencer+ 4 is built on the variables and expressions of NINA 3.3 and adds its own functions and values to them.

## Sequencer+ 4 needs NINA 3.3. It converts Sequencer+ 3 sequences and templates when NINA 3.3 opens them. Once saved from NINA 3.3, a file can no longer be used with Sequencer+ 3, so keep a copy. The changelog lists what changed.

# The documentation is on the homepage.

## Comments, suggestions, bug reports, and feature requests are welcomed! You can reach me on the NINA Discord server or use the contact form at https://elveteek.ch. Please note that while I'll do my best to handle bugs, new features, and maintenance, I realistically won't have time for how-to questions — the NINA Discord community will be your best bet there.
")]

[assembly: ComVisible(false)]
[assembly: AssemblyConfiguration("")]
[assembly: AssemblyTrademark("")]
[assembly: AssemblyCulture("")]