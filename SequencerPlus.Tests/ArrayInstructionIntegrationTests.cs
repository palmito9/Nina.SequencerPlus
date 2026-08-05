using FluentAssertions;
using NINA.Plugin.SequencerPlus;
using NINA.Sequencer.Container;
using NINA.Sequencer.Logic;
using NINA.Sequencer.Conditions;
using NINA.Plugin.SequencerPlus.Runtime;
using NUnit.Framework;
using CoreVariable = NINA.Sequencer.SequenceItem.Expressions.Variable;

namespace SequencerPlus.Tests;

[TestFixture]
public class ArrayInstructionIntegrationTests {
    [SetUp]
    public void SetUp() {
        UserSymbol.ClearUserSymbols();
    }

    [Test]
    public async Task InitializePutAndGet_PreserveAStringContainingAnApostropheThroughRealInstructions() {
        var arrayName = "array_" + Guid.NewGuid().ToString("N");
        var root = new SequenceRootContainer();
        var scope = new SequentialContainer();
        root.Add(scope);
        var result = CreateVariable("result", "\"initial\"", scope);
        var initialize = new InitializeArray();
        initialize.ArrayNameExpression.Definition = arrayName;
        var put = new PutArray();
        put.ArrayNameExpression.Definition = arrayName;
        put.IndexExpression.Definition = "0";
        put.ValueExpression.Definition = "\"isn't\"";
        var get = new GetArray();
        get.ArrayNameExpression.Definition = arrayName;
        get.IndexExpression.Definition = "0";
        get.ResultVariableExpression.Definition = "result";
        scope.Add(initialize);
        scope.Add(put);
        scope.Add(get);

        await initialize.Execute(null!, CancellationToken.None);
        await put.Execute(null!, CancellationToken.None);
        await get.Execute(null!, CancellationToken.None);

        result.Expr.StringValue.Should().Be("isn't");
    }

    [Test]
    public async Task InitializePutAndGet_PreserveANumericValueThroughRealInstructions() {
        var arrayName = "array_" + Guid.NewGuid().ToString("N");
        var root = new SequenceRootContainer();
        var scope = new SequentialContainer();
        root.Add(scope);
        var result = CreateVariable("result", "0", scope);
        var initialize = new InitializeArray();
        initialize.ArrayNameExpression.Definition = arrayName;
        var put = new PutArray();
        put.ArrayNameExpression.Definition = arrayName;
        put.IndexExpression.Definition = "0";
        put.ValueExpression.Definition = "42.5";
        var get = new GetArray();
        get.ArrayNameExpression.Definition = arrayName;
        get.IndexExpression.Definition = "0";
        get.ResultVariableExpression.Definition = "result";
        scope.Add(initialize);
        scope.Add(put);
        scope.Add(get);

        await initialize.Execute(null!, CancellationToken.None);
        await put.Execute(null!, CancellationToken.None);
        await get.Execute(null!, CancellationToken.None);

        result.Expr.Value.Should().Be(42.5d);
    }

    [TestCase(0, "")]
    [TestCase(1, "0,2;")]
    [TestCase(2, "0,2;1,\"four\";")]
    public async Task ForEachInArray_ExecutionBuildsOrderedIterationValues(int count, string expectedList) {
        var arrayName = "array_" + Guid.NewGuid().ToString("N");
        SequenceArrayStore.Shared.Initialize(arrayName);
        if (count > 0) SequenceArrayStore.Shared.Put(arrayName, 0, 2d);
        if (count > 1) SequenceArrayStore.Shared.Put(arrayName, 1, "four");
        var sut = new ForEachInArray {
            IndexVariable = "index",
            ValueVariable = "value"
        };
        sut.ArrayNameExpression.Definition = arrayName;
        sut.Items.Clear();
        var condition = new LoopCondition();
        sut.Add(condition);

        await sut.Execute(null!, CancellationToken.None);

        sut.ListExpression.Should().Be(expectedList);
        sut.ETokens.Should().HaveCount(count);
        condition.Iterations.Should().Be(count);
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