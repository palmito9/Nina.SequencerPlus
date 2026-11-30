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
    "Adds variables, expressions, conditional logic, reusable functions, safety triggers, DIY Meridian Flip, and enhanced(+) versions of standard NINA instructions to the Advanced Sequencer.")]

[assembly: AssemblyCompany(" Carl Björk (Elveteek Sàrl)")]
[assembly: AssemblyProduct("SequencerPlus")] 
[assembly: AssemblyCopyright("Copyright © 2026 Elveteek Sàrl - Carl Björk")]

[assembly: AssemblyMetadata("MinimumApplicationVersion", "3.3.0.1069")]

[assembly: AssemblyMetadata("License", "MPL-2.0")]
[assembly: AssemblyMetadata("LicenseURL", "https://www.mozilla.org/en-US/MPL/2.0/")]
[assembly: AssemblyMetadata("Repository", "https://github.com/palmito9/Nina.SequencerPlus")]
[assembly: AssemblyMetadata("ChangelogURL", "https://github.com/palmito9/Nina.SequencerPlus/blob/main/CHANGELOG.md")]
[assembly: AssemblyMetadata("Homepage", "https://elveteek.ch/nina-plugins/sequencer-plus")]

[assembly: AssemblyMetadata("Tags", "Sequencer,Utility,Constants,Variables,Expressions,Safety,Interrupt,If,When")]

[assembly: AssemblyMetadata("FeaturedImageURL", "https://github.com/palmito9/Nina.SequencerPlus/blob/main/images/SequencerPlus_icon.png?raw=true")]
[assembly: AssemblyMetadata("ScreenshotURL", "https://github.com/palmito9/Nina.SequencerPlus/blob/main/images/SequencerPlus_DIYMeridianFlip.png?raw=true")]
[assembly: AssemblyMetadata("AltScreenshotURL", "https://github.com/palmito9/Nina.SequencerPlus/blob/main/images/SequencerPlus_WhenUnsafe.png?raw=true")]
[assembly: AssemblyMetadata("LongDescription", @"## This plugin contains a variety of useful instructions that enhance the power of the Advanced Sequencer.  The set of these instructions is expected to increase over time; consider them 'utility' instructions.  Many of these instructions allow you to take arbitrary sets of actions when specific circumstances arise; you specify these actions by dragging instructions into place, just as you would to create any instruction set or template.

## Among the more powerful Sequencer+ instructions are those related to Constants, Variables, and Expressions, and the Template by Reference instruction.


# Documentation draft for Sequencer+ is now available, check homepage.  This documentation is a work in progress, still many screenshots and details to be added, but it should give you a good idea of how to use the plugin and its various instructions.

## Comments, suggestions, bug reports, and feature requests are welcomed! You can reach me on the NINA Discord server or use the contact form at https://elveteek.ch. Please note that while I'll do my best to handle bugs, new features, and maintenance, I realistically won't have time for how-to questions — the NINA Discord community will be your best bet there.
")]

[assembly: ComVisible(false)]
[assembly: AssemblyConfiguration("")]
[assembly: AssemblyTrademark("")]
[assembly: AssemblyCulture("")]