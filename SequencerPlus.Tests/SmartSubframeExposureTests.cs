using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Equipment.Equipment.MyCamera;
using NINA.Equipment.Equipment.MyFilterWheel;
using NINA.Equipment.Equipment.MyGuider;
using NINA.Core.Utility;
using NINA.Core.Model.Equipment;
using NINA.Plugin.SequencerPlus;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Conditions;
using NINA.Sequencer.SequenceItem.Imaging;
using NINA.WPF.Base.Interfaces.Mediator;
using NINA.WPF.Base.Interfaces.ViewModel;
using NUnit.Framework;

namespace SequencerPlus.Tests;

[TestFixture]
public class SmartSubframeExposureTests {
    [Test]
    public void Constructor_ComposesOnlyCoreExpressionBackedChildren() {
        var sut = Create();

        sut.Items.Should().ContainSingle(x => x is NINA.Sequencer.SequenceItem.FilterWheel.SwitchFilter);
        sut.Items.Should().ContainSingle(x => x is TakeSubframeExposure);
        sut.Conditions.Should().ContainSingle(x => x is LoopCondition);
        sut.Triggers.Should().ContainSingle(x => x is NINA.Sequencer.Trigger.Guider.DitherAfterExposures);
    }

    [Test]
    public void Clone_PreservesAllExpressionsAndOwnsTheirContexts() {
        var source = Create();
        source.IterExpr.Definition = "2 + 3";
        source.DExpr.Definition = "4";
        source.FExpr.Definition = "FILTER_L";
        source.RExpr.Definition = "75";
        source.XExpr.Definition = "0";
        source.YExpr.Definition = "1";
        source.WExpr.Definition = "100";
        source.HExpr.Definition = "101";

        var clone = (SmartSubframeExposure)source.Clone();

        clone.IterExpr.Definition.Should().Be("2 + 3");
        clone.DExpr.Definition.Should().Be("4");
        clone.FExpr.Definition.Should().Be("FILTER_L");
        clone.RExpr.Definition.Should().Be("75");
        clone.XExpr.Definition.Should().Be("0");
        clone.YExpr.Definition.Should().Be("1");
        clone.WExpr.Definition.Should().Be("100");
        clone.HExpr.Definition.Should().Be("101");
        new[] { clone.IterExpr, clone.DExpr, clone.FExpr, clone.RExpr, clone.XExpr, clone.YExpr, clone.WExpr, clone.HExpr }
            .Should().OnlyContain(expression => expression.Context != null && !ReferenceEquals(expression.Context, source));
    }

    [Test]
    public void JsonPopulation_ClearsConstructorChildrenBeforeRestoringSavedChildren() {
        var sut = Create();

        JsonConvert.PopulateObject("{\"Items\":[],\"Conditions\":[],\"Triggers\":[]}", sut);

        sut.Items.Should().BeEmpty();
        sut.Conditions.Should().BeEmpty();
        sut.Triggers.Should().BeEmpty();
    }

    private static SmartSubframeExposure Create() {
        var profile = new Mock<IProfile>();
        var imageFileSettings = new Mock<IImageFileSettings>();
        imageFileSettings.SetupProperty(x => x.FilePath, Environment.CurrentDirectory);
        var filterWheelSettings = new Mock<IFilterWheelSettings>();
        filterWheelSettings.SetupProperty(x => x.FilterWheelFilters, new ObserveAllCollection<FilterInfo>());
        profile.SetupProperty(x => x.ImageFileSettings, imageFileSettings.Object);
        profile.SetupProperty(x => x.FilterWheelSettings, filterWheelSettings.Object);
        var profileService = new Mock<IProfileService>();
        profileService.SetupGet(x => x.ActiveProfile).Returns(profile.Object);

        var camera = new Mock<ICameraMediator>();
        camera.Setup(x => x.GetInfo()).Returns(new CameraInfo { Connected = false, XSize = 1000, YSize = 1000 });
        var filterWheel = new Mock<IFilterWheelMediator>();
        filterWheel.Setup(x => x.GetInfo()).Returns(new FilterWheelInfo { Connected = false });
        var guider = new Mock<IGuiderMediator>();
        guider.Setup(x => x.GetInfo()).Returns(new GuiderInfo { Connected = false });

        return new SmartSubframeExposure(
            profileService.Object,
            camera.Object,
            Mock.Of<IImagingMediator>(),
            Mock.Of<IImageSaveMediator>(),
            Mock.Of<IImageHistoryVM>(),
            filterWheel.Object,
            guider.Object,
            Mock.Of<ISafetyMonitorMediator>());
    }
}