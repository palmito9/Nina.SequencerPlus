using FluentAssertions;
using NINA.Plugin.SequencerPlus;
using NINA.Plugin.SequencerPlus.Migration;
using NINA.Sequencer;
using NINA.Sequencer.Trigger;
using NUnit.Framework;
using System.ComponentModel.Composition;

namespace SequencerPlus.Tests;

[TestFixture]
public class CompositionTests {
    private static readonly string[] RemovedTypeNames = [
        "CVContainer", "SetConstant", "SetVariable", "SetGlobalVariable", "ResetVariable",
        "ResetVariableToDate", "IfConstant", "LoopWhile", "WaitUntil", "WaitForTimeSpan",
        "DitherAfterExposures", "WaitUntilSafe", "ExternalScript", "CoolCamera",
        "MoveFocuserAbsolute", "MoveFocuserRelative", "MoveRotatorMechanical", "SetSwitchValue",
        "SlewDomeAzimuth", "SlewToAltAz", "SlewToRADec", "Center", "SwitchFilter",
        "TakeExposure", "TakeManyExposures", "SmartExposure", "TrainedFlatExposure",
        "TrainedDarkFlatExposure"
    ];

    [Test]
    public void Assembly_ExportsDIYTriggerAndSequenceUpgrader() {
        ExportContracts(typeof(DIYTrigger)).Should().Contain(typeof(ISequenceTrigger));
        ExportContracts(typeof(SequencerPlusUpgrader)).Should().Contain(typeof(ISequenceEntityUpgrader));
    }

    [Test]
    public void Assembly_DoesNotContainSupersededPaletteEntities() {
        var pluginTypes = typeof(DIYTrigger).Assembly.GetTypes()
            .Where(type => type.Namespace == typeof(DIYTrigger).Namespace)
            .Select(type => type.Name);

        pluginTypes.Should().NotIntersectWith(RemovedTypeNames);
    }

    private static IEnumerable<Type?> ExportContracts(Type type) => type
        .GetCustomAttributes(typeof(ExportAttribute), false)
        .Cast<ExportAttribute>()
        .Select(attribute => attribute.ContractType);
}