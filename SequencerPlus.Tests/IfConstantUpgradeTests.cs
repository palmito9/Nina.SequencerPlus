using FluentAssertions;
using Newtonsoft.Json.Linq;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.Serialization;
using NINA.Sequencer.Trigger;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ----------------------------------------------------------
    // A v3 "If" becomes NINA's Conditional Instruction Set.  Its instructions were in the
    // removed Instructions container and pointed at it with "Parent": {"$ref"}; after loading
    // they must belong to the Conditional Instruction Set.
    // ----------------------------------------------------------
    [TestFixture]
    public class IfConstantUpgradeTests {

        private const string IfConstantType = "NINA.Plugin.SequencerPlus.IfConstant, NINA.Plugin.SequencerPlus";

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

        private static SequenceJsonConverter Converter() {
            var factory = new SequencerPlusUpgraderStage8Tests.FakeSequencerFactory();
            factory.Upgraders.Add(new SequencerPlusUpgrader { Name = "SequencerPlus", AssemblyName = "NINA.Plugin.SequencerPlus" });
            return new SequenceJsonConverter(factory);
        }

        // A v3 If as v3 wrote it (2026-Q2_IMAGING_SEQUENCE.json): no top-level Items, the instructions in
        // Instructions.Items, each pointing at the Instructions container.
        private static JObject V3If(string parentRef) {
            return new JObject {
                ["$id"] = "10",
                ["$type"] = IfConstantType,
                ["Predicate"] = JValue.CreateNull(),
                ["IfExpr"] = new JObject {
                    ["$id"] = "11",
                    ["$type"] = "NINA.Plugin.SequencerPlus.Expr, NINA.Plugin.SequencerPlus",
                    ["Expression"] = "1 > 0",
                    ["Type"] = "Any"
                },
                ["Condition"] = JValue.CreateNull(),
                ["Instructions"] = new JObject {
                    ["$id"] = "12",
                    ["$type"] = "NINA.Plugin.SequencerPlus.IfContainer, NINA.Plugin.SequencerPlus",
                    ["Strategy"] = new JObject { ["$type"] = "NINA.Sequencer.Container.ExecutionStrategy.SequentialStrategy, NINA.Sequencer" },
                    ["Name"] = "If",
                    ["Items"] = new JObject {
                        ["$id"] = "13",
                        ["$type"] = UpgraderPipelineIntegrationTests.ItemCollectionType,
                        ["$values"] = new JArray(new JObject {
                            ["$id"] = "14",
                            ["$type"] = "NINA.Plugin.SequencerPlus.Break, NINA.Plugin.SequencerPlus",
                            ["Parent"] = new JObject { ["$ref"] = "12" }
                        })
                    },
                    ["Parent"] = new JObject { ["$ref"] = "10" }
                },
                ["Parent"] = new JObject { ["$ref"] = parentRef },
                ["ErrorBehavior"] = 0,
                ["Attempts"] = 1
            };
        }

        [Test]
        public void V3If_InstructionsBelongToTheConditionalInstructionSet() {
            var rootJson = new JObject {
                ["$id"] = "1",
                ["$type"] = "NINA.Sequencer.Container.SequentialContainer, NINA.Sequencer",
                ["Strategy"] = new JObject { ["$type"] = "NINA.Sequencer.Container.ExecutionStrategy.SequentialStrategy, NINA.Sequencer" },
                ["Name"] = "root",
                ["Items"] = new JObject {
                    ["$id"] = "2",
                    ["$type"] = UpgraderPipelineIntegrationTests.ItemCollectionType,
                    ["$values"] = new JArray(V3If("1"))
                }
            };

            var root = Converter().Deserialize(rootJson.ToString());

            var conditional = root.Items.Should().ContainSingle().Which.Should().BeOfType<ConditionalContainer>().Subject;
            conditional.Parent.Should().BeSameAs(root);
            var child = conditional.Items.Should().ContainSingle().Which.Should().BeOfType<Break>().Subject;
            child.Parent.Should().BeSameAs(conditional, "the v3 instruction's container was removed, so it now belongs to the Conditional Instruction Set");
        }

        private static string RealV3File =>
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Conversion", "2026-Q2_IMAGING_SEQUENCE.json");

        // Every container reachable from the root: instructions, trigger runners and the containers that
        // S+ instructions hold in properties (If Fails, Send via Ground Station, ...).
        private static IEnumerable<ISequenceContainer> Containers(object node, HashSet<object> seen) {
            if (node == null || !seen.Add(node)) yield break;
            if (node is ISequenceContainer container) {
                yield return container;
                foreach (var item in container.GetItemsSnapshot())
                    foreach (var c in Containers(item, seen)) yield return c;
            }
            if (node is ITriggerable triggerable) {
                foreach (var trigger in triggerable.GetTriggersSnapshot())
                    foreach (var c in Containers(trigger, seen)) yield return c;
            }
            foreach (var p in node.GetType().GetProperties(BindingFlags.Instance | BindingFlags.Public)) {
                if (p.GetIndexParameters().Length > 0 || p.Name == "Parent" || p.Name == "PseudoParent"
                        || !typeof(ISequenceContainer).IsAssignableFrom(p.PropertyType)) continue;
                object value;
                try { value = p.GetValue(node); } catch { continue; }
                foreach (var c in Containers(value, seen)) yield return c;
            }
        }

        [Test]
        public void RealV3File_ConditionalInstructionSetsOwnTheirInstructions() {
            var root = Converter().Deserialize(File.ReadAllText(RealV3File));

            var conditionals = Containers(root, new HashSet<object>(ReferenceEqualityComparer.Instance))
                .OfType<ConditionalContainer>().ToList();
            var children = conditionals.SelectMany(c => c.GetItemsSnapshot().Select(i => (c, i)))
                .Where(x => !(x.i is UnknownSequenceItem)).ToList();

            children.Should().NotBeEmpty("2026-Q2_IMAGING_SEQUENCE.json has v3 Ifs with instructions");
            children.Where(x => x.i.Parent == null).Select(x => x.i.GetType().Name + " in " + x.c)
                .Should().BeEmpty("every instruction of a Conditional Instruction Set must have it as its Parent");
        }
    }
}
