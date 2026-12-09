using FluentAssertions;
using Moq;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Utility;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.Linq;

namespace NINA.Plugin.SequencerPlus.Tests {

    // MoonSeparation has no target outside a target container: an instruction of the open sequence that uses it there gets
    // a warning, once, and again if it comes back.
    [TestFixture]
    public class MoonSeparationUsesTests {

        private readonly List<string> warnings = new List<string>();
        private Action<string> savedWarn = null!;

        [SetUp]
        public void SetUp() {
            savedWarn = MoonSeparationUses.Warn;
            MoonSeparationUses.Warn = warnings.Add;
            MoonSeparationUses.Reset();
            warnings.Clear();
        }

        [TearDown]
        public void TearDown() {
            MoonSeparationUses.Warn = savedWarn;
            MoonSeparationUses.Reset();
        }

        private static Annotation Note(string name, string text) => new Annotation { Name = name, Text = text };

        // NINA's target container, made with a mock for each service its constructor takes.
        private static DeepSkyObjectContainer TargetContainer() {
            var constructor = typeof(DeepSkyObjectContainer).GetConstructors().OrderByDescending(c => c.GetParameters().Length).First();
            object[] arguments = constructor.GetParameters()
                .Select(p => {
                    if (!p.ParameterType.IsInterface) return null;
                    var mock = (Mock)Activator.CreateInstance(typeof(Mock<>).MakeGenericType(p.ParameterType))!;
                    mock.DefaultValueProvider = new MockOrNullProvider();
                    return mock.Object;
                })
                .ToArray();
            var target = (DeepSkyObjectContainer)constructor.Invoke(arguments);
            target.Name = "M31";
            return target;
        }

        // A mock for each interface a member returns, null otherwise.
        private sealed class MockOrNullProvider : LookupOrFallbackDefaultValueProvider {
            protected override object GetFallbackDefaultValue(Type type, Mock mock) {
                if (type.IsValueType) return Activator.CreateInstance(type)!;
                if (!CanDerive(type)) return null!;
                var inner = (Mock)Activator.CreateInstance(typeof(Mock<>).MakeGenericType(type), mock.Behavior)!;
                inner.DefaultValueProvider = this;
                return inner.Object;
            }

            private static bool CanDerive(Type type) {
                return type.IsInterface;
            }
        }

        private static (SequenceRootContainer Root, SequentialContainer Start, DeepSkyObjectContainer Target) Sequence(params ISequenceItem[] outside) {
            var root = new SequenceRootContainer { Name = "Night" };
            var start = new SequentialContainer { Name = "Start" };
            foreach (var item in outside) { start.Add(item); }
            root.Add(start);
            DeepSkyObjectContainer target = TargetContainer();
            root.Add(target);
            return (root, start, target);
        }

        [Test]
        public void UsesOutsideATargetContainer_AreFound_AlsoInAnIfContainer() {
            var ifContainer = new IfContainer { Name = "If" };
            ifContainer.Add(Note("In If", "{MoonSeparation}"));
            var (root, _, target) = Sequence(Note("Before", "Moon at {MoonSeparation}"), Note("Plain", "no value here"), ifContainer);
            target.Add(Note("Inside", "Moon at {MoonSeparation}"));

            MoonSeparationUses.FindOutsideTargets(new object[] { root }).Select(e => e.Name).Should().BeEquivalentTo("Before", "In If");
        }

        [Test]
        public void ExpressionOfASequencerPlusInstruction_IsFound() {
            // Sequencer+ 3's expressions look up the plugin's global constants when they evaluate.
            SequencerPlusPlugin? savedPlugin = Symbol.SequencerPlusPluginObject;
            Symbol.SequencerPlusPluginObject = (SequencerPlusPlugin)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(typeof(SequencerPlusPlugin));
            try {
                FindsTheWait();
            } finally {
                Symbol.SequencerPlusPluginObject = savedPlugin!;
            }
        }

        private void FindsTheWait() {
            var wait = new WaitForTimeSpan { Name = "Wait" };
            wait.WaitExpr.Expression = "MoonSeparation > 30 ? 0 : 60";
            var (root, _, _) = Sequence(wait);

            MoonSeparationUses.FindOutsideTargets(new object[] { root }).Select(e => e.Name).Should().Equal("Wait");
        }

        [Test]
        public void Check_WarnsOncePerInstruction_AndAgainWhenItComesBack() {
            Annotation before = Note("Before", "Moon at {MoonSeparation}");
            var (root, start, _) = Sequence(before);

            MoonSeparationUses.Check(root);
            MoonSeparationUses.Check(root);
            warnings.Should().ContainSingle().Which.Should()
                .StartWith("The sequence 'Night' uses MoonSeparation outside a target container, in 'Before'.")
                .And.Contain("Move it into a target container.");

            start.Remove(before);
            MoonSeparationUses.Check(root);
            start.Add(Note("Again", "{MoonSeparation}"));
            MoonSeparationUses.Check(root);
            warnings.Should().HaveCount(2);
            warnings[1].Should().Contain("in 'Again'.");
        }
    }
}
