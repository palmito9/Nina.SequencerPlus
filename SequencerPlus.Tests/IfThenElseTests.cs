using FluentAssertions;
using Newtonsoft.Json.Linq;
using NINA.Core.Enum;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.Serialization;
using NUnit.Framework;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus.Tests {

    [TestFixture]
    public class IfThenElseTests {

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

        private static (IfThenElse ite, CountingInstruction thenItem, CountingInstruction elseItem) Build(string predicate) {
            var root = new SequenceRootContainer();
            var outer = new SequentialContainer();
            root.Add(outer);
            var ite = new IfThenElse();
            outer.Add(ite);
            ite.PredicateExpression.Definition = predicate;
            var thenItem = new CountingInstruction { Name = "Then" };
            ite.Add(thenItem);
            var elseItem = new CountingInstruction { Name = "Else" };
            ite.ElseInstructions.Add(elseItem);
            return (ite, thenItem, elseItem);
        }

        // ── Execution ────────────────────────────────────────────

        [Test]
        public async Task PredicateTrue_RunsThenOnly_ElseSkipped() {
            var (ite, thenItem, elseItem) = Build("1");

            await ite.Run(null!, CancellationToken.None);

            thenItem.ExecuteCount.Should().Be(1);
            elseItem.ExecuteCount.Should().Be(0);
            elseItem.Status.Should().Be(SequenceEntityStatus.SKIPPED);
            ite.Status.Should().Be(SequenceEntityStatus.FINISHED);
        }

        [Test]
        public async Task PredicateFalse_RunsElseOnly_ThenSkipped() {
            var (ite, thenItem, elseItem) = Build("0");

            await ite.Run(null!, CancellationToken.None);

            thenItem.ExecuteCount.Should().Be(0);
            thenItem.Status.Should().Be(SequenceEntityStatus.SKIPPED);
            elseItem.ExecuteCount.Should().Be(1);
            ite.Status.Should().Be(SequenceEntityStatus.FINISHED,
                "running Else is a normal outcome, not a skipped instruction set");
        }

        [Test]
        public async Task ArithmeticPredicate_TruthyValue_RunsThen() {
            var (ite, thenItem, elseItem) = Build("2+3");

            await ite.Run(null!, CancellationToken.None);

            thenItem.ExecuteCount.Should().Be(1);
            elseItem.ExecuteCount.Should().Be(0);
        }

        [Test]
        public async Task EmptyPredicate_Fails_AndRunsNeitherBranch() {
            var (ite, thenItem, elseItem) = Build("");

            await ite.Run(null!, CancellationToken.None);

            ite.Status.Should().Be(SequenceEntityStatus.FAILED);
            thenItem.ExecuteCount.Should().Be(0);
            elseItem.ExecuteCount.Should().Be(0);
        }

        [Test]
        public async Task ResetAll_ResetsBothBranches_AllowingReRun() {
            var (ite, _, elseItem) = Build("0");
            await ite.Run(null!, CancellationToken.None);

            ite.ResetAll();

            elseItem.Status.Should().Be(SequenceEntityStatus.CREATED);
            ite.ElseInstructions.Status.Should().Be(SequenceEntityStatus.CREATED);
            await ite.Run(null!, CancellationToken.None);
            elseItem.ExecuteCount.Should().Be(2);
        }

        // ── Clone ────────────────────────────────────────────────

        [Test]
        public void Clone_CopiesPredicateAndBothBranches_WithCorrectParents() {
            var (ite, thenItem, elseItem) = Build("x > 0");
            ite.Name = "My If";

            var clone = (IfThenElse)ite.Clone();

            clone.Should().NotBeSameAs(ite);
            clone.Name.Should().Be("My If");
            clone.PredicateExpression.Should().NotBeSameAs(ite.PredicateExpression);
            clone.PredicateExpression.Definition.Should().Be("x > 0");

            clone.Items.Should().ContainSingle();
            clone.Items[0].Should().NotBeSameAs(thenItem);
            clone.Items[0].Parent.Should().BeSameAs(clone);

            clone.ElseInstructions.Should().NotBeSameAs(ite.ElseInstructions);
            clone.ElseInstructions.Parent.Should().BeSameAs(clone);
            clone.ElseInstructions.Items.Should().ContainSingle();
            clone.ElseInstructions.Items[0].Should().NotBeSameAs(elseItem);
            clone.ElseInstructions.Items[0].Parent.Should().BeSameAs(clone.ElseInstructions);
        }

        // ── Moves across the Then/Else boundary ──────────────────

        [Test]
        public void LastThenItem_MoveDown_GoesToTopOfElse() {
            var (ite, thenItem, elseItem) = Build("1");

            thenItem.MoveDown();

            ite.Items.Should().BeEmpty();
            ite.ElseInstructions.Items.Should().Equal(thenItem, elseItem);
            thenItem.Parent.Should().BeSameAs(ite.ElseInstructions);
        }

        [Test]
        public void FirstElseItem_MoveUp_GoesToEndOfThen() {
            var (ite, thenItem, elseItem) = Build("1");

            elseItem.MoveUp();

            ite.Items.Should().Equal(thenItem, elseItem);
            ite.ElseInstructions.Items.Should().BeEmpty();
            elseItem.Parent.Should().BeSameAs(ite);
        }

        [Test]
        public void LastElseItem_MoveDown_LeavesBlockDirectlyBelowIt() {
            var (ite, _, elseItem) = Build("1");
            var outer = ite.Parent;

            elseItem.MoveDown();

            outer.Items.Should().Equal(ite, elseItem);
            elseItem.Parent.Should().BeSameAs(outer);
            ite.ElseInstructions.Items.Should().BeEmpty();
        }

        // ── Loading a v3 If/Then/Else through NINA's own deserializer ──

        [Test]
        public void V3Json_DeserializesThroughNinaConverter_WithBothBranchesAttached() {
            var factory = new SequencerPlusUpgraderStage8Tests.FakeSequencerFactory();
            factory.Upgraders.Add(new SequencerPlusUpgrader { Name = "SequencerPlus", AssemblyName = "NINA.Plugin.SequencerPlus" });
            var rootJson = new JObject {
                ["$id"] = "1",
                ["$type"] = "NINA.Sequencer.Container.SequentialContainer, NINA.Sequencer",
                ["Strategy"] = new JObject { ["$type"] = "NINA.Sequencer.Container.ExecutionStrategy.SequentialStrategy, NINA.Sequencer" },
                ["Name"] = "root",
                ["Items"] = new JObject {
                    ["$id"] = "2",
                    ["$type"] = UpgraderPipelineIntegrationTests.ItemCollectionType,
                    ["$values"] = new JArray(UpgraderPipelineIntegrationTests.V3IfThenElseJson("1", "1 > 0"))
                }
            };

            var container = new SequenceJsonConverter(factory).Deserialize(rootJson.ToString());

            var ite = container.Items.Single().Should().BeOfType<IfThenElse>().Subject;
            ite.Parent.Should().BeSameAs(container);
            ite.Name.Should().NotContain("NOT AVAILABLE");
            ite.PredicateExpression.Definition.Should().Be("1 > 0");

            ite.Items.Should().ContainSingle().Which.Should().BeOfType<Break>("the v3 Then item");
            ite.Items[0].Parent.Should().BeSameAs(ite);

            ite.ElseInstructions.Should().BeOfType<ElseContainer>();
            ite.ElseInstructions.Parent.Should().BeSameAs(ite);
            ite.ElseInstructions.Items.Should().ContainSingle().Which.Should().BeOfType<WaitIndefinitely>("the v3 Else item");
            ite.ElseInstructions.Items[0].Parent.Should().BeSameAs(ite.ElseInstructions);
        }
    }
}
