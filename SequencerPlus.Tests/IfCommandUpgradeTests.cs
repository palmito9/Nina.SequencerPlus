using FluentAssertions;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.Serialization;
using NUnit.Framework;
using System.Linq;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // If Fails / If Timed Out keep the instruction they watch in Condition.  Loading one,
    // with or without a body, must keep that instruction.
    // ----------------------------------------------------------
    [TestFixture]
    public class IfCommandUpgradeTests {

        [SetUp]
        public void SetUp() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        [TearDown]
        public void TearDown() {
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        private static ISequenceContainer Reload(ISequenceContainer root) {
            var factory = new SequencerPlusUpgraderStage8Tests.FakeSequencerFactory();
            factory.Upgraders.Add(new SequencerPlusUpgrader { Name = "SequencerPlus", AssemblyName = "NINA.Plugin.SequencerPlus" });
            var converter = new SequenceJsonConverter(factory);
            return converter.Deserialize(converter.Serialize(root));
        }

        [Test]
        public void IfFailed_EmptyBody_KeepsWatchedInstructionOnReload() {
            var root = new SequentialContainer { Name = "root" };
            var ifFailed = new IfFailed();
            root.Add(ifFailed);
            ifFailed.Condition.Add(new WaitIndefinitely());

            var loaded = Reload(root).Items.Should().ContainSingle().Which.Should().BeOfType<IfFailed>().Subject;

            loaded.Condition.Items.Should().ContainSingle("the instruction an If Fails watches is part of the sequence")
                .Which.Should().BeOfType<WaitIndefinitely>();
            loaded.Items.Should().BeEmpty();
        }

        [Test]
        public void IfTimeout_EmptyBody_KeepsWatchedInstructionOnReload() {
            var root = new SequentialContainer { Name = "root" };
            var ifTimeout = new IfTimeout { Time = 7 };
            root.Add(ifTimeout);
            ifTimeout.Condition.Add(new WaitIndefinitely());

            var loaded = Reload(root).Items.Should().ContainSingle().Which.Should().BeOfType<IfTimeout>().Subject;

            loaded.Condition.Items.Should().ContainSingle("the instruction an If Timed Out watches is part of the sequence")
                .Which.Should().BeOfType<WaitIndefinitely>();
            loaded.Time.Should().Be(7);
        }

        [Test]
        public void IfFailed_WithBody_KeepsWatchedInstructionAndBodyOnReload() {
            var root = new SequentialContainer { Name = "root" };
            var ifFailed = new IfFailed();
            root.Add(ifFailed);
            ifFailed.Condition.Add(new WaitIndefinitely());
            ifFailed.Instructions.Add(new Break());

            var loaded = Reload(root).Items.Should().ContainSingle().Which.Should().BeOfType<IfFailed>().Subject;

            loaded.Condition.Items.Should().ContainSingle().Which.Should().BeOfType<WaitIndefinitely>();
            loaded.Items.Should().ContainSingle().Which.Should().BeOfType<Break>();
        }
    }
}
