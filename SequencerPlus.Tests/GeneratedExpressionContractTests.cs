using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Plugin.SequencerPlus;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Interfaces.Mediator;
using NINA.Sequencer;
using NINA.Sequencer.Logic;
using NINA.Sequencer.SequenceItem;
using NINA.WPF.Base.Interfaces.ViewModel;
using NINA.WPF.Base.Interfaces.Mediator;
using NUnit.Framework;
using System.Reflection;

namespace SequencerPlus.Tests;

[TestFixture]
public class GeneratedExpressionContractTests {
    private static readonly TestCaseData[] GeneratedEntityFactories = [
        Entity(() => new IfThenElse()),
        Entity(() => new ConditionalTrigger()),
        Entity(() => new InitializeArray()),
        Entity(() => new GetArray()),
        Entity(() => new PutArray()),
        Entity(() => new ForEachInArray()),
        Entity(() => new RepeatUntilAllSucceed()),
        Entity(() => new Return(Mock.Of<IFocuserMediator>())),
        Entity(() => new AddImagePattern(Mock.Of<IOptionsVM>())),
        Entity(() => new Call(Mock.Of<ISequenceMediator>(), Mock.Of<IProfileService>())),
        Entity(CreateWhen)
    ];

    [Test]
    public void RemainingExpressionEntities_SerializeUsingGeneratedDefinitionProperties() {
        var call = new Call(Mock.Of<ISequenceMediator>(), Mock.Of<IProfileService>());
        call.Argument1Expression.Definition = "'first'";
        call.Argument6Expression.Definition = "6";
        call.ResultVariableExpression.Definition = "answer";
        var callJson = Serialize(call);
        callJson["Argument1Definition"]!.Value<string>().Should().Be("'first'");
        callJson["Argument6Definition"]!.Value<string>().Should().Be("6");
        callJson["ResultVariableDefinition"]!.Value<string>().Should().Be("answer");

        var result = new Return(Mock.Of<IFocuserMediator>());
        result.ResultExpression.Definition = "Arg1 + 1";
        Serialize(result)["ResultDefinition"]!.Value<string>().Should().Be("Arg1 + 1");

        var repeat = new RepeatUntilAllSucceed();
        repeat.WaitSecondsExpression.Definition = "30";
        Serialize(repeat)["WaitSecondsDefinition"]!.Value<string>().Should().Be("30");

        var pattern = new AddImagePattern(Mock.Of<IOptionsVM>());
        pattern.ValueExpression.Definition = "IMAGE_HFR";
        Serialize(pattern)["ValueDefinition"]!.Value<string>().Should().Be("IMAGE_HFR");

        var when = new WhenSwitch(
            Mock.Of<ISafetyMonitorMediator>(),
            Mock.Of<ISequenceMediator>(),
            Mock.Of<IApplicationStatusMediator>(),
            Mock.Of<ISwitchMediator>(),
            Mock.Of<IWeatherDataMediator>(),
            Mock.Of<ICameraMediator>(),
            Mock.Of<ITelescopeMediator>());
        when.PredicateExpression.Definition = "WEATHER_DEWPOINT < 10";
        Serialize(when)["PredicateDefinition"]!.Value<string>().Should().Be("WEATHER_DEWPOINT < 10");
    }

    [TestCaseSource(nameof(GeneratedEntityFactories))]
    public void GeneratedExpressionClone_CopiesDefinitionsAndRehomesEveryContext(Func<ISequenceEntity> factory) {
        var source = factory();
        var sourceExpressions = GeneratedExpressions(source);
        sourceExpressions.Should().NotBeEmpty();
        for (var index = 0; index < sourceExpressions.Length; index++) {
            sourceExpressions[index].Definition = $"{index + 1} + 10";
        }

        var clone = (ISequenceEntity)source.Clone();
        var cloneExpressions = GeneratedExpressions(clone);

        cloneExpressions.Select(expression => expression.Definition)
            .Should().Equal(sourceExpressions.Select(expression => expression.Definition));
        cloneExpressions.Should().OnlyContain(expression => ReferenceEquals(expression.Context, clone));
        for (var index = 0; index < sourceExpressions.Length; index++) {
            cloneExpressions[index].Should().NotBeSameAs(sourceExpressions[index]);
        }
    }

    private static JObject Serialize(object value) => JObject.Parse(JsonConvert.SerializeObject(value));

    private static Expression[] GeneratedExpressions(ISequenceEntity entity) {
        return entity.GetType()
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(property => property.PropertyType == typeof(Expression))
            .Where(property => property.GetCustomAttribute<ObsoleteAttribute>() == null)
            .Select(property => (Expression)property.GetValue(entity)!)
            .ToArray();
    }

    private static TestCaseData Entity(Func<ISequenceEntity> factory) {
        return new TestCaseData(factory).SetName($"GeneratedClone_{factory().GetType().Name}");
    }

    private static WhenSwitch CreateWhen() {
        return new WhenSwitch(
            Mock.Of<ISafetyMonitorMediator>(),
            Mock.Of<ISequenceMediator>(),
            Mock.Of<IApplicationStatusMediator>(),
            Mock.Of<ISwitchMediator>(),
            Mock.Of<IWeatherDataMediator>(),
            Mock.Of<ICameraMediator>(),
            Mock.Of<ITelescopeMediator>());
    }
}