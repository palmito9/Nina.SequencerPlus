using FluentAssertions;
using Moq;
using NINA.Sequencer.Conditions;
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
    public class EnvironmentSymbolsTests {

        private readonly Dictionary<string, string?> userVariables = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> requested = new List<string>();
        private readonly Dictionary<string, object> symbols = new Dictionary<string, object>(StringComparer.Ordinal);
        private Mock<ISymbolProvider> provider = null!;
        private Func<string, string> savedRead = null!;

        [SetUp]
        public void SetUp() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
            savedRead = EnvironmentSymbols.ReadUserVariable;
            EnvironmentSymbols.ReadUserVariable = name => {
                requested.Add(name);
                return userVariables.TryGetValue(name, out var value) ? value : null;
            };
            provider = new Mock<ISymbolProvider>();
            provider.Setup(p => p.AddOrUpdateSymbol(It.IsAny<string>(), It.IsAny<object>()))
                .Callback<string, object>((name, value) => symbols[name] = value);
            provider.Setup(p => p.RemoveSymbol(It.IsAny<string>()))
                .Callback<string>(name => symbols.Remove(name))
                .Returns(true);
        }

        [TearDown]
        public void TearDown() {
            EnvironmentSymbols.Publish(null!, System.Array.Empty<string>());
            EnvironmentSymbols.ReadUserVariable = savedRead;
            userVariables.Clear();
            requested.Clear();
            symbols.Clear();
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        [TestCase("5", 5.0)]
        [TestCase("-5", -5.0)]
        [TestCase("2.5", 2.5)]
        [TestCase(" 7 ", 7.0)]
        [TestCase("1e3", 1000.0)]
        [TestCase("4294967296", 4294967296.0)]
        [TestCase("2,5", 0.0)]
        [TestCase("abc", 0.0)]
        [TestCase("", 0.0)]
        [TestCase(null, 0.0)]
        [TestCase("NaN", 0.0)]
        [TestCase("Infinity", 0.0)]
        public void ValueOf_ReadsAnyNumber_AndZeroForAnythingElse(string? text, double expected) {
            EnvironmentSymbols.ValueOf(text!).Should().Be(expected);
        }

        [Test]
        public void Publish_ReadsEachNameFromTheUserEnvironment_AbsentReadsZero() {
            userVariables["MYVAL"] = "12.5";

            EnvironmentSymbols.Publish(provider.Object, new[] { "__ENV_MYVAL", "__ENV_MISSING" });

            symbols.Should().HaveCount(2);
            symbols["__ENV_MYVAL"].Should().Be(12.5);
            symbols["__ENV_MISSING"].Should().Be(0.0);
            requested.Should().BeEquivalentTo("MYVAL", "MISSING");
        }

        [Test]
        public void Publish_KeepsTheNameAsWritten_AndAsksForTheVariableInThatSpelling() {
            userVariables["MYVAL"] = "3";

            EnvironmentSymbols.Publish(provider.Object, new[] { "__ENV_myVal" });

            symbols.Should().ContainKey("__ENV_myVal").WhoseValue.Should().Be(3.0);
            requested.Should().Equal("myVal");
        }

        [Test]
        public void Publish_RemovesNamesNoLongerInUse() {
            EnvironmentSymbols.Publish(provider.Object, new[] { "__ENV_A", "__ENV_B" });

            EnvironmentSymbols.Publish(provider.Object, new[] { "__ENV_B" });

            provider.Verify(p => p.RemoveSymbol("__ENV_A"), Times.Once);
            symbols.Keys.Should().Equal("__ENV_B");
        }

        [Test]
        public void Refresh_ReadsThePublishedNamesAgain() {
            userVariables["A"] = "1";
            EnvironmentSymbols.Publish(provider.Object, new[] { "__ENV_A" });
            userVariables["A"] = "2";

            EnvironmentSymbols.Refresh();

            symbols["__ENV_A"].Should().Be(2.0);
        }

        [Test]
        public void Refresh_WithNothingPublished_ReadsNothing() {
            EnvironmentSymbols.Refresh();

            requested.Should().BeEmpty();
        }

        [Test]
        public void FindReferences_FindsTheNamesInExpressionsAndTextThroughoutTheSequence() {
            var root = new SequenceRootContainer();
            var inner = new SequentialContainer();
            root.Add(inner);

            var variable = new Variable("v", "__ENV_VAR + 1", inner);
            inner.Add(variable);

            var loop = new LoopCondition();
            loop.IterationsExpression.Definition = "__ENV_LOOPS";
            inner.Add(loop);

            inner.Add(new ExternalScript { Script = "\"run.bat\" {__ENV_SCRIPT} {other}" });

            var call = new CallFunction((ISequenceMediator)null!);
            var argument = new ExpressionArg("Arg1", inner);
            argument.Expression.Definition = "__ENV_ARG * 2";
            call.Arguments.Add(argument);
            inner.Add(call);

            var panel = new List<Expression> { new Expression("__ENV_PANEL > 0", root) };

            EnvironmentSymbols.FindReferences(new object[] { root, panel })
                .Should().BeEquivalentTo("__ENV_VAR", "__ENV_LOOPS", "__ENV_SCRIPT", "__ENV_ARG", "__ENV_PANEL");
        }

        [Test]
        public void FindReferences_TakesWholeNamesOnly() {
            var root = new SequenceRootContainer();
            root.Add(new ExternalScript { Script = "X__ENV_Y __ENV_Z SequencerPlus.__ENV_Q __env_lower" });

            EnvironmentSymbols.FindReferences(new object[] { root })
                .Should().BeEquivalentTo("__ENV_Z", "__ENV_Q");
        }
    }

    [TestFixture]
    public class EnvironmentSymbolsPluginTests {

        private readonly List<(FieldInfo field, object? value)> replaced = new List<(FieldInfo field, object? value)>();
        private readonly Dictionary<string, object> symbols = new Dictionary<string, object>(StringComparer.Ordinal);
        private readonly List<string> requested = new List<string>();
        private Func<string, string> savedRead = null!;
        private ISymbolProvider? savedProvider;
        private Mock<ISequence2VM> sequence2VM = null!;
        private SequenceRootContainer root = null!;

        private static PropertyInfo ProviderProperty => typeof(SequencerPlusPlugin).GetProperty(nameof(SequencerPlusPlugin.SymbolProvider))!;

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
            savedRead = EnvironmentSymbols.ReadUserVariable;
            EnvironmentSymbols.ReadUserVariable = name => {
                requested.Add(name);
                return name == "FLAG" ? "4" : null;
            };
            var provider = new Mock<ISymbolProvider>();
            provider.Setup(p => p.AddOrUpdateSymbol(It.IsAny<string>(), It.IsAny<object>()))
                .Callback<string, object>((name, value) => symbols[name] = value);
            provider.Setup(p => p.RemoveSymbol(It.IsAny<string>()))
                .Callback<string>(name => symbols.Remove(name))
                .Returns(true);
            savedProvider = (ISymbolProvider?)ProviderProperty.GetValue(null);
            ProviderProperty.SetValue(null, provider.Object);

            root = new SequenceRootContainer();
            var sequencer = new Mock<NINA.Sequencer.ISequencer>();
            sequencer.SetupGet(s => s.MainContainer).Returns(root);
            sequence2VM = new Mock<ISequence2VM>();
            sequence2VM.SetupGet(v => v.Sequencer).Returns(sequencer.Object);
            Replace("SequenceMediator", new Mock<ISequenceMediator>().Object);
            Replace("sequenceNavigationVM", new Mock<ISequenceNavigationVM>().Object);
            Replace("s2vm", sequence2VM.Object);
            Replace("environmentRefreshOnStart", false);
        }

        [TearDown]
        public void TearDown() {
            EnvironmentSymbols.Publish(null!, System.Array.Empty<string>());
            for (int i = replaced.Count - 1; i >= 0; i--) {
                replaced[i].field.SetValue(null, replaced[i].value);
            }
            replaced.Clear();
            ProviderProperty.SetValue(null, savedProvider);
            EnvironmentSymbols.ReadUserVariable = savedRead;
            symbols.Clear();
            requested.Clear();
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        private static void RunTheFiveSecondScan() {
            var scan = typeof(SequencerPlusPlugin).GetMethod("RefreshEnvironmentSymbols", BindingFlags.Static | BindingFlags.NonPublic);
            scan.Should().NotBeNull("the watchdog runs SequencerPlusPlugin.RefreshEnvironmentSymbols every 5 s");
            ((Task)scan!.Invoke(null, null)!).Wait();
        }

        [Test]
        public void Scan_PublishesTheNamesUsedInTheOpenSequence() {
            root.Add(new ExternalScript { Script = "\"run.bat\" {__ENV_FLAG} {__ENV_GONE}" });

            RunTheFiveSecondScan();

            symbols.Should().HaveCount(2);
            symbols["__ENV_FLAG"].Should().Be(4.0);
            symbols["__ENV_GONE"].Should().Be(0.0);
        }

        [Test]
        public void SequenceStart_PublishesNamesAddedSinceTheLastScan_OnceEvenAfterSeveralScans() {
            RunTheFiveSecondScan();
            RunTheFiveSecondScan();
            symbols.Should().BeEmpty();
            root.Add(new ExternalScript { Script = "\"run.bat\" {__ENV_FLAG}" });

            sequence2VM.Raise(v => v.SequenceStarting += null, sequence2VM.Object, EventArgs.Empty);

            symbols.Should().ContainKey("__ENV_FLAG").WhoseValue.Should().Be(4.0);
            requested.Should().Equal(new[] { "FLAG" }, "the start hook is subscribed once, however many scans ran");
        }
    }
}
