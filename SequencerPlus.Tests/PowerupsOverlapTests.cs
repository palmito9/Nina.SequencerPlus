using FluentAssertions;
using Moq;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem.Expressions;
using NINA.ViewModel.Sequencer;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus.Tests {

    [TestFixture]
    public class PowerupsOverlapTests {

        private readonly List<string> warnings = new List<string>();
        private Func<bool> savedInstalled = null!;
        private Action<string> savedWarn = null!;
        private bool powerupsInstalled;

        [SetUp]
        public void SetUp() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
            savedInstalled = PowerupsOverlap.PowerupsInstalled;
            savedWarn = PowerupsOverlap.Warn;
            PowerupsOverlap.PowerupsInstalled = () => powerupsInstalled;
            PowerupsOverlap.Warn = warnings.Add;
            PowerupsOverlap.Reset();
            powerupsInstalled = true;
        }

        [TearDown]
        public void TearDown() {
            PowerupsOverlap.Reset();
            PowerupsOverlap.PowerupsInstalled = savedInstalled;
            PowerupsOverlap.Warn = savedWarn;
            warnings.Clear();
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        private static SequenceRootContainer Sequence(string name, out SequentialContainer inner) {
            var root = new SequenceRootContainer { Name = name };
            inner = new SequentialContainer();
            root.Add(inner);
            return root;
        }

        private static SequenceRootContainer SequenceUsing(string definition) {
            var root = Sequence("Night", out var inner);
            inner.Add(new Variable("v", definition, inner));
            return root;
        }

        [Test]
        public void Startup_WarnsOnce_WhilePowerupsIsInstalled() {
            PowerupsOverlap.Check(null!);
            PowerupsOverlap.Check(null!);

            warnings.Should().ContainSingle().Which.Should()
                .Contain("Sequencer Powerups is installed next to Sequencer+")
                .And.Contain("array_length, array_sum, array_average, string_concat, format, RoofStatus, RoofOpen, RoofNotOpen and RoofCannotOpenOrRead")
                .And.Contain("SequencerPlus.array_length('MyArray')")
                .And.Contain("uninstall Sequencer Powerups in NINA's plugin manager, or move its folder out of %LOCALAPPDATA%\\NINA\\Plugins\\3.0.0");
        }

        [Test]
        public void WithoutPowerups_NothingIsReported() {
            powerupsInstalled = false;

            PowerupsOverlap.Check(SequenceUsing("string_concat('a', 'b')"));

            warnings.Should().BeEmpty();
        }

        [Test]
        public void ASequenceWithPlainCalls_IsReportedOnce_NamingTheFunctions() {
            var night = SequenceUsing("string_concat('a', FORMAT(1.5, 'F2'))");

            PowerupsOverlap.Check(night);
            PowerupsOverlap.Check(night);

            warnings.Should().HaveCount(2);
            warnings[1].Should().StartWith("The sequence 'Night' uses string_concat and format.")
                .And.Contain("Sequencer Powerups defines them too")
                .And.Contain("SequencerPlus.string_concat")
                .And.Contain("To use them as written, uninstall Sequencer Powerups");
        }

        [Test]
        public void ASequenceWithoutPlainCalls_IsNotReported() {
            PowerupsOverlap.Check(SequenceUsing("SequencerPlus.format(1.5, 'F2') + SequencerPlus_array_sum('a') + length('a') + strConcat('a', 'b')"));

            warnings.Should().ContainSingle().Which.Should().StartWith("Sequencer Powerups is installed");
        }

        [Test]
        public void ACallAddedAfterTheSequenceWasOpened_IsReported() {
            var night = Sequence("Night", out var inner);
            inner.Add(new Variable("v", "1 + 1", inner));
            PowerupsOverlap.Check(night);

            inner.Add(new Variable("w", "array_average('a')", inner));
            PowerupsOverlap.Check(night);

            warnings.Should().HaveCount(2);
            warnings[1].Should().StartWith("The sequence 'Night' uses array_average.")
                .And.Contain("Sequencer Powerups defines it too, so while both plugins are installed it works only written with the SequencerPlus. prefix")
                .And.Contain("To use it as written");
        }

        [Test]
        public void EachOpenedSequence_IsReportedOnItsOwn() {
            PowerupsOverlap.Check(SequenceUsing("array_length('a')"));
            PowerupsOverlap.Check(SequenceUsing("array_length('a')"));

            warnings.Should().HaveCount(3);
        }

        [Test]
        public void PlaceholdersInText_AreLookedAt_TheRestOfTheTextIsNot() {
            var root = new SequenceRootContainer();
            root.Add(new ExternalScript { Script = "\"run.bat\" {format(1.5, 'F2')} format(this) {other}" });
            var plain = new SequenceRootContainer();
            plain.Add(new ExternalScript { Script = "\"run.bat\" array_sum(this) {length('a')}" });

            PowerupsOverlap.FindPlainCalls(new object[] { root }).Should().Equal("format");
            PowerupsOverlap.FindPlainCalls(new object[] { plain }).Should().BeEmpty();
        }

        [Test]
        public void ValidationIssues_NameEachSharedFunction_OnlyWhilePowerupsIsInstalled() {
            var root = new SequenceRootContainer();
            var expression = new Expression("string_concat('a', 'b') + Format(1, 'F0') + array_sum('x')", root);
            var issues = new List<string>();

            powerupsInstalled = false;
            ExpressionHelper.AddPowerupsConflictIssues(issues, expression);
            issues.Should().BeEmpty();

            powerupsInstalled = true;
            ExpressionHelper.AddPowerupsConflictIssues(issues, expression);
            issues.Should().Equal(
                ExpressionHelper.PowerupsConflictIssue("string_concat"),
                ExpressionHelper.PowerupsConflictIssue("format"),
                ExpressionHelper.PowerupsConflictIssue("array_sum"));
        }

        [Test]
        public void ValidationIssue_NamesTheQualifiedForm_AndTheUninstallAlternative() {
            ExpressionHelper.PowerupsConflictIssue("format").Should()
                .Be("format is also defined by Sequencer Powerups: while both plugins are installed it works only written as SequencerPlus.format. To use it as written, uninstall Sequencer Powerups.");
        }
    }

    [TestFixture]
    public class PowerupsOverlapPluginTests {

        private readonly List<(FieldInfo field, object? value)> replaced = new List<(FieldInfo field, object? value)>();
        private readonly List<string> warnings = new List<string>();
        private Func<bool> savedInstalled = null!;
        private Action<string> savedWarn = null!;
        private SequenceRootContainer root = null!;

        private void Replace(string name, object? value) {
            var field = typeof(SequencerPlusPlugin).GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
            field.Should().NotBeNull($"SequencerPlusPlugin.{name} is the seam this fixture replaces");
            replaced.Add((field!, field!.GetValue(null)));
            field.SetValue(null, value);
        }

        [SetUp]
        public void SetUp() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
            savedInstalled = PowerupsOverlap.PowerupsInstalled;
            savedWarn = PowerupsOverlap.Warn;
            PowerupsOverlap.PowerupsInstalled = () => true;
            PowerupsOverlap.Warn = warnings.Add;
            PowerupsOverlap.Reset();

            root = new SequenceRootContainer { Name = "Night" };
            var sequencer = new Mock<NINA.Sequencer.ISequencer>();
            sequencer.SetupGet(s => s.MainContainer).Returns(root);
            var sequence2VM = new Mock<ISequence2VM>();
            sequence2VM.SetupGet(v => v.Sequencer).Returns(sequencer.Object);
            Replace("SequenceMediator", new Mock<ISequenceMediator>().Object);
            Replace("sequenceNavigationVM", new Mock<ISequenceNavigationVM>().Object);
            Replace("s2vm", sequence2VM.Object);
        }

        [TearDown]
        public void TearDown() {
            for (int i = replaced.Count - 1; i >= 0; i--) {
                replaced[i].field.SetValue(null, replaced[i].value);
            }
            replaced.Clear();
            PowerupsOverlap.Reset();
            PowerupsOverlap.PowerupsInstalled = savedInstalled;
            PowerupsOverlap.Warn = savedWarn;
            warnings.Clear();
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        private static void RunTheFiveSecondCheck() {
            var check = typeof(SequencerPlusPlugin).GetMethod("CheckPowerupsOverlap", BindingFlags.Static | BindingFlags.NonPublic);
            check.Should().NotBeNull("a watchdog runs SequencerPlusPlugin.CheckPowerupsOverlap every 5 s");
            ((Task)check!.Invoke(null, null)!).Wait();
        }

        [Test]
        public void TheCheck_LooksAtTheOpenSequence() {
            root.Add(new ExternalScript { Script = "\"run.bat\" {string_concat('a', 'b')}" });

            RunTheFiveSecondCheck();

            warnings.Should().HaveCount(2);
            warnings[0].Should().StartWith("Sequencer Powerups is installed");
            warnings[1].Should().StartWith("The sequence 'Night' uses string_concat.");
        }
    }
}
