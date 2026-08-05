using FluentAssertions;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NINA.Plugin.SequencerPlus;
using NINA.Sequencer.Container;
using NINA.Sequencer.SequenceItem;
using NINA.Core.Model;
using NUnit.Framework;

namespace SequencerPlus.Tests;

[TestFixture]
public class ExpressionCharacterizationTests {
    [Test]
    public void IfThenElse_CloneKeepsExpressionAndOwnsItsExpressionContext() {
        var root = new SequenceRootContainer();
        var parent = new SequentialContainer();
        var source = new IfThenElse();
        root.Add(parent);
        parent.Add(source);
        source.PredicateExpression.Definition = "1 + 2";

        source.PredicateExpression.Evaluate();
        var clone = (IfThenElse)source.Clone();

        source.PredicateExpression.Value.Should().Be(3);
        clone.PredicateExpression.Definition.Should().Be("1 + 2");
        clone.PredicateExpression.Context.Should().BeSameAs(clone);
    }

    [Test]
    public void IfThenElse_SerializesUsingTheCoreGeneratedDefinitionContract() {
        var sut = new IfThenElse();
        sut.PredicateExpression.Definition = "1 + 2";

        var json = JObject.Parse(JsonConvert.SerializeObject(sut));

        json["PredicateDefinition"]!.Value<string>().Should().Be("1 + 2");
    }

    [Test]
    public void IfThenElse_JsonPopulationRehomesItsCoreExpression() {
        var sut = new IfThenElse();

        JsonConvert.PopulateObject("{\"IfExpr\":{\"Definition\":\"2 + 2\"}}", sut);

        sut.PredicateExpression.Definition.Should().Be("2 + 2");
        sut.PredicateExpression.Context.Should().BeSameAs(sut);
    }

    [Test]
    public void ConditionalTrigger_JsonPopulationRehomesItsCoreExpression() {
        var sut = new ConditionalTrigger();

        JsonConvert.PopulateObject("{\"IfExpr\":{\"Definition\":\"1\"}}", sut);

        sut.PredicateExpression.Definition.Should().Be("1");
        sut.PredicateExpression.Context.Should().BeSameAs(sut);
    }

    [Test]
    public void ConditionalTrigger_SerializesUsingTheCoreGeneratedDefinitionContract() {
        var sut = new ConditionalTrigger();
        sut.PredicateExpression.Definition = "NINA_Uptime > 0";

        var json = JObject.Parse(JsonConvert.SerializeObject(sut));

        json["PredicateDefinition"]!.Value<string>().Should().Be("NINA_Uptime > 0");
    }

    [Test]
    public void ArrayInstructions_JsonPopulationRehomesEveryCoreExpression() {
        var initialize = new InitializeArray();
        var get = new GetArray();
        var put = new PutArray();

        JsonConvert.PopulateObject("{\"NameExpr\":{\"Definition\":\"items\"}}", initialize);
        JsonConvert.PopulateObject("{\"NameExpr\":{\"Definition\":\"items\"},\"IExpr\":{\"Definition\":\"0\"},\"VExpr\":{\"Definition\":\"result\"}}", get);
        JsonConvert.PopulateObject("{\"NameExpr\":{\"Definition\":\"items\"},\"IExpr\":{\"Definition\":\"1\"},\"VExpr\":{\"Definition\":\"42\"}}", put);

        initialize.ArrayNameExpression.Context.Should().BeSameAs(initialize);
        new[] { get.ArrayNameExpression, get.IndexExpression, get.ResultVariableExpression }.Should().OnlyContain(expression => ReferenceEquals(expression.Context, get));
        new[] { put.ArrayNameExpression, put.IndexExpression, put.ValueExpression }.Should().OnlyContain(expression => ReferenceEquals(expression.Context, put));
    }

    [Test]
    public void ArrayInstructions_SerializeUsingGeneratedDefinitionProperties() {
        var initialize = new InitializeArray();
        initialize.ArrayNameExpression.Definition = "items";
        var get = new GetArray();
        get.ArrayNameExpression.Definition = "items";
        get.IndexExpression.Definition = "0";
        get.ResultVariableExpression.Definition = "result";
        var put = new PutArray();
        put.ArrayNameExpression.Definition = "items";
        put.IndexExpression.Definition = "1";
        put.ValueExpression.Definition = "'value'";

        JObject.Parse(JsonConvert.SerializeObject(initialize))["ArrayNameDefinition"]!.Value<string>().Should().Be("items");
        var getJson = JObject.Parse(JsonConvert.SerializeObject(get));
        getJson["ArrayNameDefinition"]!.Value<string>().Should().Be("items");
        getJson["IndexDefinition"]!.Value<string>().Should().Be("0");
        getJson["ResultVariableDefinition"]!.Value<string>().Should().Be("result");
        var putJson = JObject.Parse(JsonConvert.SerializeObject(put));
        putJson["ArrayNameDefinition"]!.Value<string>().Should().Be("items");
        putJson["IndexDefinition"]!.Value<string>().Should().Be("1");
        putJson["ValueDefinition"]!.Value<string>().Should().Be("'value'");
    }

    [Test]
    public void ForEachInArray_SerializesUsingTheGeneratedArrayNameDefinition() {
        var sut = new ForEachInArray();
        sut.ArrayNameExpression.Definition = "items";

        var json = JObject.Parse(JsonConvert.SerializeObject(sut));

        json["ArrayNameDefinition"]!.Value<string>().Should().Be("items");
    }

    [TestCase("1", true)]
    [TestCase("0", false)]
    public async Task IfThenElse_ExecutesExactlyOneBranch(string predicate, bool thenExpected) {
        var sut = new IfThenElse();
        var thenItem = new RecordingItem();
        var elseItem = new RecordingItem();
        sut.Add(thenItem);
        sut.ElseInstructions.Add(elseItem);
        sut.PredicateExpression.Definition = predicate;

        await sut.Execute(null!, CancellationToken.None);

        thenItem.Executions.Should().Be(thenExpected ? 1 : 0);
        elseItem.Executions.Should().Be(thenExpected ? 0 : 1);
    }

    private sealed class RecordingItem : SequenceItem {
        public int Executions { get; private set; }

        public override object Clone() => new RecordingItem();

        public override Task Execute(IProgress<ApplicationStatus> progress, CancellationToken token) {
            Executions++;
            return Task.CompletedTask;
        }
    }
}