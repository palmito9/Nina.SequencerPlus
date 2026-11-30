using FluentAssertions;
using Newtonsoft.Json.Linq;
using NINA.Core.Model;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem.Expressions;
using NUnit.Framework;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus.Tests {

    [TestFixture]
    public class CallFunctionReferenceTests {

        private static readonly PropertyInfo ControllerProperty =
            typeof(CallFunction).GetProperty("NinaTemplateController", BindingFlags.Static | BindingFlags.NonPublic)!;

        private SequentialContainer scope = null!;
        private Variable count = null!;
        private object? previousController;

        [SetUp]
        public void SetUp() {
            previousController = ControllerProperty.GetValue(null);
            ControllerProperty.SetValue(null, null);
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
            var root = new SequenceRootContainer();
            scope = new SequentialContainer();
            scope.AttachNewParent(root);
            count = new Variable("Count", "5", scope);
        }

        [TearDown]
        public void TearDown() {
            ControllerProperty.SetValue(null, previousController);
            UserSymbol.SymbolCache.Clear();
            UserSymbol.ClearUserSymbols();
        }

        private static CallFunction Call(ISequenceContainer parent, string definition, string label = "Arg1") {
            var call = new CallFunction((ISequenceMediator)null!);
            parent.Add(call);
            var arg = new ExpressionArg(label, call);
            arg.Expression.Definition = definition;
            call.Arguments.Add(arg);
            return call;
        }

        private static async Task SetInside(CallFunction call, string variable, string definition) {
            var body = new SequentialContainer();
            call.Add(body);
            var set = new ResetVariable { Variable = variable };
            body.Add(set);
            set.Expr = new Expression(definition, set);
            await set.Execute(null!, CancellationToken.None);
        }

        [TestCase("_Count", "Count")]
        [TestCase(" _Count ", "Count")]
        [TestCase("_count2", "count2")]
        [TestCase("Count", null)]
        [TestCase("__ENV_X", null)]
        [TestCase("_Count + 1", null)]
        [TestCase("_1x", null)]
        [TestCase("_", null)]
        [TestCase("", null)]
        [TestCase(null, null)]
        public void ReferencedName_IsTheNameAfterASingleUnderscore(string? definition, string? expected) {
            CallFunction.ReferencedName(definition!).Should().Be(expected);
        }

        [Test]
        public void Reference_BindsTheParameterToTheCallersVariable() {
            var call = Call(scope, "_Count");

            call.BindArguments();

            UserSymbol.FindSymbol("Arg1", call).Should().BeSameAs(count);
        }

        [Test]
        public async Task Reference_SetVariableInsideTheCall_ChangesTheCallersVariable() {
            var call = Call(scope, "_Count");
            call.BindArguments();

            await SetInside(call, "Arg1", "Arg1 + 1");

            count.Expr.Value.Should().Be(6);
        }

        [Test]
        public async Task Value_SetVariableInsideTheCall_LeavesTheCallersVariable() {
            var call = Call(scope, "Count");
            call.BindArguments();

            await SetInside(call, "Arg1", "Arg1 + 1");

            count.Expr.Value.Should().Be(5);
            UserSymbol.FindSymbol("Arg1", call).Should().NotBeSameAs(count);
            UserSymbol.FindSymbol("Arg1", call).Expr.Value.Should().Be(6);
        }

        [Test]
        public void Reference_ToAMissingVariable_IsAnIssue_AndFailsTheCall() {
            var call = Call(scope, "_Missing");

            call.Validate().Should().BeFalse();
            call.Issues.Should().ContainSingle().Which.Should().Contain("_Missing passes Missing by reference");
            FluentActions.Invoking(() => call.BindArguments())
                .Should().Throw<SequenceEntityFailedException>().WithMessage("*_Missing passes Missing by reference*");
        }

        [Test]
        public void Reference_ToAnExistingVariable_IsNoIssue() {
            var call = Call(scope, "_Count");

            call.Validate().Should().BeTrue();
        }

        [Test]
        public void DoubleUnderscore_IsAValue_NotAReference() {
            var call = Call(scope, "__ENV_SPT_NOT_PUBLISHED");

            FluentActions.Invoking(() => call.BindArguments())
                .Should().Throw<SequenceEntityFailedException>().WithMessage("*cannot be evaluated*");
        }

        [Test]
        public void BindingAgain_ReplacesTheEarlierBinding() {
            var call = Call(scope, "_Count");
            call.BindArguments();

            call.BindArguments();

            UserSymbol.FindSymbol("Arg1", call).Should().BeSameAs(count);
        }

        [Test]
        public void SwitchingFromReferenceToValue_ReleasesTheReference() {
            var call = Call(scope, "_Count");
            call.BindArguments();
            call.Arguments[0].Expression.Definition = "7";

            call.BindArguments();

            UserSymbol.FindSymbol("Arg1", call).Should().NotBeSameAs(count);
            UserSymbol.FindSymbol("Arg1", call).Expr.Value.Should().Be(7);
        }

        [Test]
        public void NestedReference_ReachesTheOriginalVariable() {
            var outer = Call(scope, "_Count");
            outer.BindArguments();
            var inner = Call(outer, "_Arg1");

            inner.BindArguments();

            UserSymbol.FindSymbol("Arg1", inner).Should().BeSameAs(count);
        }

        [Test]
        public void ParameterOfTheEnclosingFunction_IsNoIssue() {
            var function = new DefineFunction((ISequenceMediator)null!);
            function.Arguments.Add(new ArgumentItem("p"));
            scope.Add(function);
            var call = Call(function, "_p");

            call.Validate().Should().BeTrue();
        }

        [Test]
        public void V3Call_WithAReferenceArgument_KeepsIt() {
            var json = new JObject {
                ["$type"] = "NINA.Plugin.SequencerPlus.Call, NINA.Plugin.SequencerPlus",
                ["Arg1Expr"] = new JObject { ["Expression"] = "_Count" }
            };

            SequencerPlusUpgrader.RewriteV3Call(json);

            var argument = json["Arguments"]!["$values"]![0]!;
            argument["Label"]!.ToString().Should().Be("Arg1");
            argument["Expression"]!["Definition"]!.ToString().Should().Be("_Count");
        }
    }
}
