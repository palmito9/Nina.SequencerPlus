using FluentAssertions;
using NINA.Plugin.SequencerPlus.Runtime;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NUnit.Framework;
using CoreVariable = NINA.Sequencer.SequenceItem.Expressions.Variable;

namespace SequencerPlus.Tests;

[TestFixture]
public class FunctionArgumentBinderTests {
    private FunctionArgumentBinder binder = null!;
    private SequenceRootContainer root = null!;
    private SequentialContainer scope = null!;

    [SetUp]
    public void SetUp() {
        UserSymbol.ClearUserSymbols();
        binder = new FunctionArgumentBinder();
        root = new SequenceRootContainer();
        scope = new SequentialContainer();
        root.Add(scope);
    }

    [Test]
    public void BindAll_AcceptsZeroArguments() {
        binder.BindAll([], scope).Should().BeEmpty();
    }

    [Test]
    public void BindAll_BindsAllSixArgumentsInOrder() {
        var arguments = new[] { "1", "'two'", "3", "4", "5", "6" }
            .Select(definition => new Expression(definition, scope));

        var bound = binder.BindAll(arguments, scope);

        bound.Select(variable => variable.Identifier).Should().Equal("Arg1", "Arg2", "Arg3", "Arg4", "Arg5", "Arg6");
        bound[0].Expr.Value.Should().Be(1);
        bound[1].Expr.StringValue.Should().Be("two");
        bound[5].Expr.Value.Should().Be(6);
    }

    [Test]
    public void Bind_ByValueDoesNotChangeWhenSourceChanges() {
        var source = CreateVariable("source", "10", scope);
        var expressionOwner = new NINA.Plugin.SequencerPlus.WaitIndefinitely();
        scope.Add(expressionOwner);
        var argument = new Expression("source + 1", expressionOwner);

        var bound = binder.Bind(argument, "Arg1", scope);
        source.Expr.Definition = "20";
        source.Expr.Evaluate();
        UserSymbol.SymbolDirty(source);

        bound.Expr.Value.Should().Be(11);
    }

    [Test]
    public void Bind_ByReferenceSharesNumericAndStringAssignments() {
        var source = CreateVariable("source", "1", scope);
        var bound = binder.Bind(new Expression("_source", scope), "Arg1", scope);

        binder.AssignResult("Arg1", new Expression("42", scope), scope);
        source.Expr.Value.Should().Be(42);

        binder.AssignResult("Arg1", new Expression("'done'", scope), scope);
        source.Expr.StringValue.Should().Be("done");
        bound.Expr.Should().BeSameAs(source.Expr);
    }

    [TestCase("123", 123, null)]
    [TestCase("'complete'", double.NegativeInfinity, "complete")]
    public void AssignResult_PreservesNumericAndStringResults(string definition, double numeric, string? text) {
        var target = CreateVariable("result", "0", scope);

        binder.AssignResult("result", new Expression(definition, scope), scope);

        if (text == null) {
            target.Expr.Value.Should().Be(numeric);
        } else {
            target.Expr.StringValue.Should().Be(text);
        }
    }

    [Test]
    public void Bind_NestedAndRecursiveScopesShadowArgumentsIndependently() {
        var nested = new SequentialContainer();
        var recursive = new SequentialContainer();
        scope.Add(nested);
        nested.Add(recursive);

        var outer = binder.Bind(new Expression("1", scope), "Arg1", scope);
        var inner = binder.Bind(new Expression("2", nested), "Arg1", nested);
        var deepest = binder.Bind(new Expression("3", recursive), "Arg1", recursive);

        UserSymbol.FindSymbol("Arg1", scope).Should().BeSameAs(outer);
        UserSymbol.FindSymbol("Arg1", nested).Should().BeSameAs(inner);
        UserSymbol.FindSymbol("Arg1", recursive).Should().BeSameAs(deepest);
    }

    [Test]
    public void Bind_InvalidExpressionFailsWithoutCreatingArgument() {
        var action = () => binder.Bind(new Expression("invalid +", scope), "Arg1", scope);

        action.Should().Throw<NINA.Core.Model.SequenceEntityFailedException>();
        UserSymbol.FindSymbol("Arg1", scope).Should().BeNull();
    }

    [Test]
    public void BindAll_StopsAfterSixInputsAndKeepsArgumentPositionsWhenBlankInputsAreSkipped() {
        Expression[] arguments = [null!, new Expression("2", scope), new Expression("3", scope), new Expression("4", scope), new Expression("5", scope), new Expression("6", scope), new Expression("7", scope)];

        var bound = binder.BindAll(arguments, scope);

        bound.Select(variable => variable.Identifier).Should().Equal("Arg2", "Arg3", "Arg4", "Arg5", "Arg6");
        UserSymbol.FindSymbol("Arg7", scope).Should().BeNull();
    }

    [Test]
    public void Bind_RejectsInvalidNamesAndMissingOrUnexecutedReferenceVariables() {
        ((Action)(() => binder.Bind(new Expression("1", scope), null!, scope)))
            .Should().Throw<NINA.Core.Model.SequenceEntityFailedException>();
        ((Action)(() => binder.Bind(new Expression("1", scope), "not valid", scope)))
            .Should().Throw<NINA.Core.Model.SequenceEntityFailedException>();
        ((Action)(() => binder.Bind(new Expression("_missing", scope), "Arg1", scope)))
            .Should().Throw<NINA.Core.Model.SequenceEntityFailedException>();

        var unexecuted = CreateVariable("pending", "1", scope);
        unexecuted.Executed = false;
        ((Action)(() => binder.Bind(new Expression("_pending", scope), "Arg1", scope)))
            .Should().Throw<NINA.Core.Model.SequenceEntityFailedException>();
    }

    [Test]
    public void AssignResult_RejectsMissingUnexecutedAndInvalidResults() {
        ((Action)(() => binder.AssignResult("missing", new Expression("1", scope), scope)))
            .Should().Throw<NINA.Core.Model.SequenceEntityFailedException>();

        var unexecuted = CreateVariable("pending", "0", scope);
        unexecuted.Executed = false;
        ((Action)(() => binder.AssignResult("pending", new Expression("1", scope), scope)))
            .Should().Throw<NINA.Core.Model.SequenceEntityFailedException>();

        CreateVariable("result", "0", scope);
        ((Action)(() => binder.AssignResult("result", new Expression("invalid +", scope), scope)))
            .Should().Throw<NINA.Core.Model.SequenceEntityFailedException>();
    }

    [Test]
    public void Bind_RejectsAnExpressionThatProducesNoValue() {
        var action = () => binder.Bind(new Expression(string.Empty, scope), "Arg1", scope);

        action.Should().Throw<NINA.Core.Model.SequenceEntityFailedException>()
            .WithMessage("*did not produce a value*");
    }

    [Test]
    public void Bind_StringValueEscapesApostrophesAndRemoveIsIdempotent() {
        var bound = binder.Bind(new Expression("\"isn't\"", scope), "Arg1", scope);

        bound.Expr.StringValue.Should().Be("isn't");
        binder.Remove("Arg1", scope);
        binder.Remove("Arg1", scope);
        binder.Remove("Arg1", null!);

        UserSymbol.FindSymbol("Arg1", scope).Should().BeNull();
    }

    [Test]
    public void PublicOperations_RejectNullRequiredInputs() {
        ((Action)(() => binder.BindAll(null!, scope))).Should().Throw<ArgumentNullException>();
        ((Action)(() => binder.BindAll([], null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => binder.Bind(null!, "Arg1", scope))).Should().Throw<ArgumentNullException>();
        ((Action)(() => binder.Bind(new Expression("1", scope), "Arg1", null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => binder.AssignResult("result", null!, scope))).Should().Throw<ArgumentNullException>();
    }

    private static CoreVariable CreateVariable(string identifier, string definition, SequentialContainer parent) {
        var variable = new CoreVariable();
        variable.AttachNewParent(parent);
        variable.Identifier = identifier;
        variable.OriginalExpr.Definition = definition;
        variable.Expr.Definition = definition;
        variable.Expr.Evaluate();
        variable.Executed = true;
        return variable;
    }
}