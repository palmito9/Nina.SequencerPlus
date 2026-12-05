using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.Sequencer.SequenceItem.Expressions;
using NINA.Sequencer.Trigger;
using NINA.Sequencer.Utility.DateTimeProvider;
using NINA.WPF.Base.Interfaces.Mediator;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ══════════════════════════════════════════════════════════════
    // SequencerPlusUpgrader — Stage 8 (AfterPopulate) tests
    //
    // Stage 8 is the ~400-line semantic migration switch.  It mutates
    // or replaces live deserialized v3 plugin objects to produce v4
    // NINA-native equivalents.
    //
    // Coverage strategy:
    //   • In-place mutation cases (no Factory needed) — direct
    //   • Predicate moves (IfExpr JSON → PredicateExpression)
    //   • Default unknown-type marker
    //   • UpdateSymbols inside Stage 8 expression rewrites
    //   • A few Factory-driven create-new-type cases (parameterless ctors)
    //
    // Deferred: types requiring NINA mediator-heavy constructors
    // (e.g. WaitUntil, TakeExposure, CoolCamera) — they need full
    // mediator injection which is a separate test infra effort.
    // ══════════════════════════════════════════════════════════════
    [TestFixture]
    public class SequencerPlusUpgraderStage8Tests {

        // ----------------------------------------------------------
        // FakeSequencerFactory — test double for ISequencerFactory.
        // Returns `new T()` for any T with a parameterless constructor.
        // Types needing mediator injection should not be requested
        // from this factory in the test suite.
        // ----------------------------------------------------------
        internal sealed class FakeSequencerFactory : ISequencerFactory {
            public IList<ISequenceCondition> Conditions { get; } = new List<ISequenceCondition>();
            public IList<ISequenceContainer> Container  { get; } = new List<ISequenceContainer>();
            public IList<ISequenceItem>      Items      { get; } = new List<ISequenceItem>();
            public IList<ISequenceTrigger>   Triggers   { get; } = new List<ISequenceTrigger>();
            public IList<IDateTimeProvider>  DateTimeProviders { get; } = new List<IDateTimeProvider>();
            public IList<ISequenceEntityUpgrader> Upgraders { get; } = new List<ISequenceEntityUpgrader>();
            public System.ComponentModel.ICollectionView ItemsView        { get; } = null!;
            public System.ComponentModel.ICollectionView InstructionsView { get; } = null!;
            public System.ComponentModel.ICollectionView ConditionsView   { get; } = null!;
            public System.ComponentModel.ICollectionView TriggersView     { get; } = null!;
            public string ViewFilter { get; set; } = "";

            public T GetCondition<T>() where T : ISequenceCondition =>
                (T)Activator.CreateInstance(typeof(T))!;

            public T GetContainer<T>() where T : ISequenceContainer =>
                (T)Activator.CreateInstance(typeof(T))!;

            public T GetItem<T>() where T : ISequenceItem =>
                (T)Activator.CreateInstance(typeof(T))!;

            public T GetTrigger<T>() where T : ISequenceTrigger =>
                (T)Activator.CreateInstance(typeof(T))!;
        }

        // ----------------------------------------------------------
        // Helper builders
        // ----------------------------------------------------------

        private SequencerPlusUpgrader Create() =>
            new SequencerPlusUpgrader { Name = "test", AssemblyName = "test" };

        private SequenceUpgradeContext Ctx(string originalType, JObject? json = null) {
            json ??= new JObject { ["$type"] = originalType };
            return new SequenceUpgradeContext {
                Serializer         = new JsonSerializer(),
                RequestedType      = typeof(object),
                Json               = json,
                OriginalTypeString = originalType,
                Factory            = new FakeSequencerFactory()
            };
        }

        // ──────────────────────────────────────────────────────────
        // Default case — unknown type gets the "*NOT AVAILABLE" marker
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Stage8_UnknownItemType_AppendsNotAvailableSuffix() {
            // Build a v3 plugin item whose type name doesn't match any
            // switch case — LogThis is in the "survives as-is" list,
            // but Break is too.  Use a type that hits the default branch.
            // RelaxedLoop and IfConstant are now redirected in Stage 1
            // (BeforeCreate) → they never reach Stage 8.  We need a v3 type name NOT in
            // any list.  Use the literal name of a class not in any case.
            //
            // The cleanest "definitely default" v3 plugin item is one that
            // exists for instantiation but isn't named in any case.  Build
            // a fake one with a SequenceItem subclass.
            var item = new IntegrationTests_DummyItem();   // defined below
            var ctx = Ctx("NINA.Plugin.SequencerPlus.NoSuchInstruction, NINA.Plugin.SequencerPlus");

            // Snapshot name before
            string originalName = item.Name ?? "Dummy";
            item.Name = originalName;

            var result = Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, item);

            result.Should().BeSameAs(item);
            ((ISequenceEntity)item).Name.Should().EndWith("*NOT AVAILABLE IN SEQUENCER+ 4");
        }

        // ──────────────────────────────────────────────────────────
        // SafeTrigger — survives as-is: it reacts at once, which a Conditional Trigger
        // with IsSafe does not, so its name gets no replacement hint
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Stage8_SafeTrigger_KeepsItsName() {
            var safetyMock = new Mock<ISafetyMonitorMediator>();
            safetyMock.Setup(m => m.GetInfo()).Returns(new NINA.Equipment.Equipment.MySafetyMonitor.SafetyMonitorInfo());

            var trigger = new SafeTrigger(safetyMock.Object) { Name = "MySafeTrigger" };
            var ctx = Ctx("NINA.Plugin.SequencerPlus.SafeTrigger, NINA.Plugin.SequencerPlus");

            Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, trigger);

            ((ISequenceEntity)trigger).Name.Should().Be("MySafeTrigger");
        }

        // ──────────────────────────────────────────────────────────
        // ConditionalTrigger — iIfExpr (live property) → PredicateExpression.Definition
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Stage8_ConditionalTrigger_TransfersIfExprToPredicateExpression() {
            // v4: iIfExpr (v3 Expr) → Predicate ([IsExpression] partial double).
            // The plugin's ConditionalTrigger no longer carries the iIfExpr property;
            // Stage 8 reads iIfExpr directly out of the JSON payload.
            var trigger = new ConditionalTrigger();
            _ = trigger.PredicateExpression;

            var json = new JObject {
                ["$type"]    = "NINA.Plugin.SequencerPlus.ConditionalTrigger, NINA.Plugin.SequencerPlus",
                ["iIfExpr"]  = new JObject { ["Expression"] = "1==1" }
            };
            var ctx = Ctx("NINA.Plugin.SequencerPlus.ConditionalTrigger, NINA.Plugin.SequencerPlus", json);

            Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, trigger);

            trigger.PredicateExpression.Definition.Should().Be("1==1",
                "Stage 8 must copy iIfExpr.Expression into PredicateExpression.Definition");
        }

        [Test]
        public void Stage8_ConditionalTrigger_RewritesV3SymbolsInExpression() {
            var trigger = new ConditionalTrigger();
            _ = trigger.PredicateExpression;

            var json = new JObject {
                ["$type"]   = "NINA.Plugin.SequencerPlus.ConditionalTrigger, NINA.Plugin.SequencerPlus",
                ["iIfExpr"] = new JObject { ["Expression"] = "TIME > 60" }
            };
            var ctx = Ctx("NINA.Plugin.SequencerPlus.ConditionalTrigger, NINA.Plugin.SequencerPlus", json);

            Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, trigger);

            trigger.PredicateExpression.Definition.Should().Be("NINA_Uptime > 60",
                "v3 'TIME' symbol must be rewritten to v4 'NINA_Uptime' during the predicate transfer");
        }

        // NOTE: IfConstant is redirected to NINA's ConditionalContainer and IfThenElse is
        // reshaped onto its ConditionalContainer-based v4 class, both in Stage 1 (BeforeCreate).
        // See RewriteIfThenElse coverage in UpgraderPipelineIntegrationTests.

        // ──────────────────────────────────────────────────────────
        // Survives-as-is types — Upgrade returns the same object
        // with no name/property mutations
        // ──────────────────────────────────────────────────────────

        [TestCase("DefineFunction")]
        [TestCase("CallFunction")]
        [TestCase("LogThis")]
        [TestCase("ExternalScript")]
        [TestCase("WaitUntilSafe")]
        [TestCase("Break")]
        [TestCase("WaitIndefinitely")]
        [TestCase("EndInstructionSet")]
        [TestCase("IfThenElse")]
        [TestCase("ElseContainer")]
        public void Stage8_SurvivesAsIsTypes_ReturnObjectUntouched(string className) {
            // Build via reflection; many of these have parameterless ctors
            var t = Type.GetType($"NINA.Plugin.SequencerPlus.{className}, NINA.Plugin.SequencerPlus");
            if (t == null) Assert.Ignore($"{className} not present in build");

            object item = className switch {
                "CallFunction"   => new CallFunction(new Mock<ISequenceMediator>().Object),
                "DefineFunction" => new DefineFunction(new Mock<ISequenceMediator>().Object),
                "WaitUntilSafe"  => new WaitUntilSafe(new Mock<ISafetyMonitorMediator>().Object, new Mock<ISequenceMediator>().Object,
                                        new Mock<NINA.Profile.Interfaces.IProfileService>().Object),
                _                => Activator.CreateInstance(t)!
            };
            string originalName = ((ISequenceEntity)item).Name ?? className;
            ((ISequenceEntity)item).Name = originalName;

            var ctx = Ctx($"NINA.Plugin.SequencerPlus.{className}, NINA.Plugin.SequencerPlus");

            var result = Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, item);

            result.Should().BeSameAs(item, "survives-as-is types must be returned unchanged");
            ((ISequenceEntity)item).Name.Should().Be(originalName,
                "name must NOT be appended with the *NOT AVAILABLE marker");
            ((ISequenceEntity)item).Name.Should().NotContain("*NOT AVAILABLE");
        }

        // NOTE: tests for SetVariable / SetConstant / SetGlobalVariable /
        // ResetVariable / ResetVariableToDate are gone.  The deleted-v3 types
        // (and the V3ExprStub helper) no longer exist in the plugin source —
        // they were the failed stub-class approach the user rejected.
        //
        // Stage 1 (BeforeCreate) now rewrites v3 JSON to v4 NINA-native shape
        // directly; NINA's default Create + Populate produces the v4 instance
        // without any Stage 8 involvement.  Stage 1 coverage for these types
        // lives in UpgraderPipelineIntegrationTests.cs (Stage1_SetVariable_*,
        // Stage1_ResetVariable_*, etc.).

        // ──────────────────────────────────────────────────────────
        // OnceSafe — UpdateIfContainer moves Condition[0] to CheckInstruction
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Stage8_OnceSafe_LeavesContainerStructureIntact_WhenNoCondition() {
            var safetyMock = new Mock<ISafetyMonitorMediator>();
            safetyMock.Setup(m => m.GetInfo()).Returns(new NINA.Equipment.Equipment.MySafetyMonitor.SafetyMonitorInfo());

            var oncesafe = new OnceSafe(safetyMock.Object);
            // Don't add anything to Condition — UpdateIfContainer should be a no-op
            int conditionsBefore = oncesafe.Instructions.Conditions.Count;

            var ctx = Ctx("NINA.Plugin.SequencerPlus.OnceSafe, NINA.Plugin.SequencerPlus");

            var result = Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, oncesafe);

            result.Should().BeSameAs(oncesafe);
            oncesafe.Instructions.Conditions.Count.Should().Be(conditionsBefore);
        }

        // ──────────────────────────────────────────────────────────
        // RepeatUntilAllSucceed — WaitExpr transfer to WaitExpression
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Stage8_RepeatUntilAllSucceed_TransfersIWaitExprToWaitExpression() {
            var ruas = new RepeatUntilAllSucceed();
            _ = ruas.WaitExpression;   // force generator-side init

            var json = new JObject {
                ["$type"]     = "NINA.Plugin.SequencerPlus.RepeatUntilAllSucceed, NINA.Plugin.SequencerPlus",
                ["iWaitExpr"] = new JObject { ["Expression"] = "120" }
            };
            var ctx = Ctx("NINA.Plugin.SequencerPlus.RepeatUntilAllSucceed, NINA.Plugin.SequencerPlus", json);

            Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, ruas);

            ruas.WaitExpression.Definition.Should().Be("120");
        }

        [Test]
        public void Stage8_RepeatUntilAllSucceed_NoIWaitExprInJson_LeavesObjectAlone() {
            var ruas = new RepeatUntilAllSucceed();
            string originalName = ruas.Name;

            // No iWaitExpr key in JSON → the rename branch is skipped
            var ctx = Ctx("NINA.Plugin.SequencerPlus.RepeatUntilAllSucceed, NINA.Plugin.SequencerPlus");

            var result = Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, ruas);

            result.Should().BeSameAs(ruas);
            ruas.Name.Should().Be(originalName,
                "without iWaitExpr the upgrader should not mutate the name");
        }

        // ──────────────────────────────────────────────────────────
        // IfTimeout / IfFailed — UpdateIfContainer behaviour
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Stage8_IfTimeout_NoConditionItems_IsNoOp() {
            var ift = new IfTimeout();
            int instructionsBefore = ift.Items.Count;

            var ctx = Ctx("NINA.Plugin.SequencerPlus.IfTimeout, NINA.Plugin.SequencerPlus");

            var result = Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, ift);

            result.Should().BeSameAs(ift);
            ift.Items.Count.Should().Be(instructionsBefore);
        }

        [Test]
        public void Stage8_IfFailed_NoConditionItems_IsNoOp() {
            var iff = new IfFailed();
            var ctx = Ctx("NINA.Plugin.SequencerPlus.IfFailed, NINA.Plugin.SequencerPlus");

            Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, iff);

            // Just verify no crash — IfFailed.UpdateIfContainer is a no-op
            // when Condition is empty.
            iff.Should().NotBeNull();
        }

        // ──────────────────────────────────────────────────────────
        // GNSSend / GSSend — Condition[*] items move into the item itself
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Stage8_GNSSend_EmptyCondition_IsNoOp() {
            var gns = new GNSSend();
            int itemsBefore = gns.Items.Count;

            var ctx = Ctx("NINA.Plugin.SequencerPlus.GNSSend, NINA.Plugin.SequencerPlus");

            Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, gns);

            gns.Items.Count.Should().Be(itemsBefore,
                "empty Condition → no items moved");
        }

        // ──────────────────────────────────────────────────────────
        // DIYTrigger — TriggerRunner items move to Instructions
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Stage8_DIYTrigger_EmptyTriggerRunner_IsNoOp() {
            var diy = new DIYTrigger();
            var ctx = Ctx("NINA.Plugin.SequencerPlus.DIYTrigger, NINA.Plugin.SequencerPlus");

            // DIYTrigger has no `Instructions` property → the property
            // reflection returns null and the upgrader short-circuits.
            FluentActions.Invoking(() =>
                Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, diy))
                .Should().NotThrow();
        }

        // ──────────────────────────────────────────────────────────
        // InitializeArray — iNameExpr JSON → Identifier (plain string)
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Stage8_InitializeArray_TransfersINameExprToIdentifier() {
            var item = new InitializeArray();
            var json = new JObject {
                ["$type"]      = "NINA.Plugin.SequencerPlus.InitializeArray, NINA.Plugin.SequencerPlus",
                ["iNameExpr"]  = new JObject { ["Expression"] = "MyArray" }
            };
            var ctx = Ctx("NINA.Plugin.SequencerPlus.InitializeArray, NINA.Plugin.SequencerPlus", json);

            Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, item);

            // v3 evaluated the name: unquoted, it is a symbol holding the name.
            item.Identifier.Should().Be("{MyArray}",
                "Stage 8 must read iNameExpr.Expression directly from JSON and assign it to Identifier");
        }

        [Test]
        public void Stage8_InitializeArray_NoINameExprInJson_LeavesIdentifierEmpty() {
            var item = new InitializeArray();
            // No iNameExpr in JSON
            var ctx = Ctx("NINA.Plugin.SequencerPlus.InitializeArray, NINA.Plugin.SequencerPlus");

            Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, item);

            item.Identifier.Should().BeEmpty();
        }

        [Test]
        public void Stage8_InitializeArray_RewritesV3SymbolsInIdentifier() {
            var item = new InitializeArray();
            var json = new JObject {
                ["$type"]     = "NINA.Plugin.SequencerPlus.InitializeArray, NINA.Plugin.SequencerPlus",
                ["iNameExpr"] = new JObject { ["Expression"] = "arr_{Target}" }
            };
            var ctx = Ctx("NINA.Plugin.SequencerPlus.InitializeArray, NINA.Plugin.SequencerPlus", json);

            Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, item);

            // No symbol upgrade triggered for "Target" — pass-through
            item.Identifier.Should().Be("arr_{Target}");
        }

        // ──────────────────────────────────────────────────────────
        // ForEachInArray — iNameExpr JSON → Identifier (plain string)
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Stage8_ForEachInArray_TransfersINameExprToIdentifier() {
            var item = new ForEachInArray();
            var json = new JObject {
                ["$type"]      = "NINA.Plugin.SequencerPlus.ForEachInArray, NINA.Plugin.SequencerPlus",
                ["iNameExpr"]  = new JObject { ["Expression"] = "items" }
            };
            var ctx = Ctx("NINA.Plugin.SequencerPlus.ForEachInArray, NINA.Plugin.SequencerPlus", json);

            Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, item);

            item.Identifier.Should().Be("{items}");
        }

        // ──────────────────────────────────────────────────────────
        // AddImagePattern — iExpr JSON → ExprExpression.Definition
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Stage8_AddImagePattern_TransfersIExprToExprExpression() {
            var optionsMock = new Mock<NINA.WPF.Base.Interfaces.ViewModel.IOptionsVM>();
            var item = new AddImagePattern(optionsMock.Object);
            // Force ExprExpression to be initialized so PutExpr finds it
            _ = item.ExprExpression;

            var json = new JObject {
                ["$type"] = "NINA.Plugin.SequencerPlus.AddImagePattern, NINA.Plugin.SequencerPlus",
                ["iExpr"] = new JObject { ["Expression"] = "2 * 3" }
            };
            var ctx = Ctx("NINA.Plugin.SequencerPlus.AddImagePattern, NINA.Plugin.SequencerPlus", json);

            Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, item);

            item.ExprExpression.Definition.Should().Be("2 * 3",
                "Stage 8 must copy iExpr.Expression into the generated ExprExpression.Definition");
        }

        [Test]
        public void Stage8_AddImagePattern_RewritesV3SymbolsInExpression() {
            var optionsMock = new Mock<NINA.WPF.Base.Interfaces.ViewModel.IOptionsVM>();
            var item = new AddImagePattern(optionsMock.Object);
            _ = item.ExprExpression;

            var json = new JObject {
                ["$type"] = "NINA.Plugin.SequencerPlus.AddImagePattern, NINA.Plugin.SequencerPlus",
                ["iExpr"] = new JObject { ["Expression"] = "TIME + 1" }
            };
            var ctx = Ctx("NINA.Plugin.SequencerPlus.AddImagePattern, NINA.Plugin.SequencerPlus", json);

            Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, item);

            item.ExprExpression.Definition.Should().Be("NINA_Uptime + 1");
        }

        // ──────────────────────────────────────────────────────────
        // PutArray — iNameExpr → Identifier (string), iIExpr → IndexExpression,
        //            iVExpr → ValueExpression
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Stage8_PutArray_TransfersAllThreeJsonKeysToNewProperties() {
            var item = new PutArray();
            _ = item.IndexExpression;
            _ = item.ValueExpression;

            var json = new JObject {
                ["$type"]     = "NINA.Plugin.SequencerPlus.PutArray, NINA.Plugin.SequencerPlus",
                ["iNameExpr"] = new JObject { ["Expression"] = "MyArr" },
                ["iIExpr"]    = new JObject { ["Expression"] = "3" },
                ["iVExpr"]    = new JObject { ["Expression"] = "42" }
            };
            var ctx = Ctx("NINA.Plugin.SequencerPlus.PutArray, NINA.Plugin.SequencerPlus", json);

            Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, item);

            item.Identifier.Should().Be("{MyArr}");
            item.IndexExpression.Definition.Should().Be("3");
            item.ValueExpression.Definition.Should().Be("42");
        }

        [Test]
        public void Stage8_PutArray_NoJsonKeys_LeavesObjectAlone() {
            var item = new PutArray();
            var ctx = Ctx("NINA.Plugin.SequencerPlus.PutArray, NINA.Plugin.SequencerPlus");

            Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, item);

            item.Identifier.Should().BeEmpty();
        }

        // ──────────────────────────────────────────────────────────
        // GetArray — iNameExpr → Identifier, iIExpr → IndexExpression,
        //            iVExpr → ResultVariable (plain string)
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Stage8_GetArray_TransfersAllThreeJsonKeysToNewProperties() {
            var item = new GetArray();
            _ = item.IndexExpression;

            var json = new JObject {
                ["$type"]     = "NINA.Plugin.SequencerPlus.GetArray, NINA.Plugin.SequencerPlus",
                ["iNameExpr"] = new JObject { ["Expression"] = "MyArr" },
                ["iIExpr"]    = new JObject { ["Expression"] = "0" },
                ["iVExpr"]    = new JObject { ["Expression"] = "myVariable" }
            };
            var ctx = Ctx("NINA.Plugin.SequencerPlus.GetArray, NINA.Plugin.SequencerPlus", json);

            Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, item);

            item.Identifier.Should().Be("{MyArr}");
            item.IndexExpression.Definition.Should().Be("0");
            item.ResultVariable.Should().Be("myVariable");
        }

        // ──────────────────────────────────────────────────────────
        // Robustness — Stage 8 must never throw on null current
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Stage8_NullCurrent_ReturnsNullWithoutThrowing() {
            var ctx = Ctx("NINA.Plugin.SequencerPlus.Anything, NINA.Plugin.SequencerPlus");

            object result = null!;
            FluentActions.Invoking(() =>
                result = Create().Upgrade(ctx, SequenceUpgradeStage.AfterPopulate, current: null))
                .Should().NotThrow();

            result.Should().BeNull(
                "Stage 8 starts by casting to ISequenceItem/Condition/Trigger — all return null → early exit");
        }

        // ──────────────────────────────────────────────────────────
        // Helper: a stub v3 SetConstant-like object for default-case test
        // ──────────────────────────────────────────────────────────

        internal class V3SetConstantStub : SequenceItem {
            public string Identifier { get; set; } = "";
            public string Definition { get; set; } = "";

            public V3SetConstantStub() { Name = "stub"; }
            public override object Clone() => new V3SetConstantStub {
                Identifier = Identifier, Definition = Definition, Name = Name
            };
            public override System.Threading.Tasks.Task Execute(
                IProgress<NINA.Core.Model.ApplicationStatus> progress, System.Threading.CancellationToken token) =>
                System.Threading.Tasks.Task.CompletedTask;
        }

        // Tiny SequenceItem with no special behaviour for the default-case test
        internal class IntegrationTests_DummyItem : SequenceItem {
            public IntegrationTests_DummyItem() { Name = "Dummy"; }
            public override object Clone() => new IntegrationTests_DummyItem { Name = Name };
            public override System.Threading.Tasks.Task Execute(
                IProgress<NINA.Core.Model.ApplicationStatus> progress, System.Threading.CancellationToken token) =>
                System.Threading.Tasks.Task.CompletedTask;
        }
    }
}
