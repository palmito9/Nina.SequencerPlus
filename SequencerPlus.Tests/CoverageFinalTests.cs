using FluentAssertions;
using Moq;
using NINA.Profile.Interfaces;
using NINA.Sequencer.Container;
using NINA.Sequencer.Interfaces.Mediator;
using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ──────────────────────────────────────────────────────────────
    // IfFailed
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class IfFailedTests {

        [Test]
        public void Constructor_DoesNotThrow() {
            FluentActions.Invoking(() => new IfFailed()).Should().NotThrow();
        }

        [Test]
        public void Constructor_ConditionIsNotNull() {
            new IfFailed().Condition.Should().NotBeNull();
        }

        [Test]
        public void Constructor_InstructionsIsNotNull() {
            new IfFailed().Instructions.Should().NotBeNull();
        }

        [Test]
        public void Constructor_DropIntoIfCommandIsNotNull() {
            new IfFailed().DropIntoIfCommand.Should().NotBeNull();
        }

        [Test]
        public void Clone_ReturnsIfFailedInstance() {
            new IfFailed().Clone().Should().BeOfType<IfFailed>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = new IfFailed();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void Validate_ReturnsTrue() {
            // IfFailed.Validate always returns true (after CommonValidate)
            new IfFailed().Validate().Should().BeTrue();
        }

        [Test]
        public void ToString_ContainsIfFailed() {
            new IfFailed().ToString().Should().Contain("IfFailed");
        }
    }

    // Fail class was deleted in v4 (dormant, never-exported test stub) —
    // its test fixture was removed alongside.

    // ──────────────────────────────────────────────────────────────
    // DSOTarget — static utility helpers (all branches with null inputs)
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class DSOTargetTests {

        [Test]
        public void RetrieveTarget_ReturnsNull_WhenParentIsNull() {
            DSOTarget.RetrieveTarget(null!).Should().BeNull();
        }

        [Test]
        public void FindRunningItem_ReturnsNull_WhenContainerIsNull() {
            DSOTarget.FindRunningItem(null!).Should().BeNull();
        }

        [Test]
        public void FindTarget_ReturnsNull_WhenParentIsNull() {
            DSOTarget.FindTarget(null!).Should().BeNull();
        }

        [Test]
        public void _FindTarget_ReturnsNull_WhenParentIsNull() {
            DSOTarget._FindTarget(null!).Should().BeNull();
        }

        [Test]
        public void FindRunningItem_ReturnsNull_OnEmptyContainer() {
            var container = new SequentialContainer();
            DSOTarget.FindRunningItem(container).Should().BeNull();
        }
    }

    // ──────────────────────────────────────────────────────────────
    // IfContainer (CVE)
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class IfContainerTests {

        [Test]
        public void Constructor_DoesNotThrow() {
            FluentActions.Invoking(() => new IfContainer()).Should().NotThrow();
        }

        [Test]
        public void Constructor_PseudoParentIsNull() {
            new IfContainer().PseudoParent.Should().BeNull();
        }

        [Test]
        public void PseudoParent_Setter() {
            var sut = new IfContainer();
            var pseudo = new IfContainer();
            sut.PseudoParent = pseudo;
            sut.PseudoParent.Should().BeSameAs(pseudo);
        }

        [Test]
        public void Clone_ReturnsIfContainerInstance() {
            new IfContainer().Clone().Should().BeOfType<IfContainer>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = new IfContainer();
            sut.Clone().Should().NotBeSameAs(sut);
        }

        [Test]
        public void Items_IsEmptyOnConstruction() {
            new IfContainer().Items.Should().BeEmpty();
        }

        [Test]
        public void NighttimeData_ThrowsNotImplemented() {
            FluentActions.Invoking(() => _ = new IfContainer().NighttimeData)
                .Should().Throw<NotImplementedException>();
        }
    }

    // ──────────────────────────────────────────────────────────────
    // CVContainer (CVE)
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class CVContainerTests {

        private Mock<ISequenceMediator> _mediatorMock = null!;

        [SetUp]
        public void SetUp() {
            _mediatorMock = new Mock<ISequenceMediator>();
        }

        private CVContainer Create() => new CVContainer(_mediatorMock.Object);

        [Test]
        public void Constructor_DoesNotThrow() {
            FluentActions.Invoking(Create).Should().NotThrow();
        }

        [Test]
        public void Constructor_ItemsIsEmpty() {
            Create().Items.Should().BeEmpty();
        }

        [Test]
        public void AddTemplateCommand_IsNotNull() {
            Create().AddTemplateCommand.Should().NotBeNull();
        }

        [Test]
        public void Clone_ReturnsCVContainerInstance() {
            Create().Clone().Should().BeOfType<CVContainer>();
        }

        [Test]
        public void Clone_IsNewInstance() {
            var sut = Create();
            sut.Clone().Should().NotBeSameAs(sut);
        }
    }

    // ──────────────────────────────────────────────────────────────
    // ExprTests — DELETED.
    //
    // The plugin's v3 Expr class was removed in v4.  All expression
    // evaluation now goes through NINA's NINA.Sequencer.Logic.Expression
    // (covered by NINA's own test suite), and the v3-specific tests
    // here (constructors, JustWarnings, AddExprIssues, InfoButton* UI
    // helpers, ToString defaults) have no v4 equivalent worth porting.
    // ──────────────────────────────────────────────────────────────

    // ──────────────────────────────────────────────────────────────
    // WhenBaseTemplateHelper — WPF attached property
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    [Apartment(System.Threading.ApartmentState.STA)]
    public class WhenBaseTemplateHelperTests {

        [Test]
        public void PlaceholderTextProperty_IsRegistered() {
            WhenBaseTemplateHelper.PlaceholderTextProperty.Should().NotBeNull();
        }

        [Test]
        public void PlaceholderTextProperty_DefaultIsInstructions() {
            var obj = new System.Windows.Controls.Button();
            WhenBaseTemplateHelper.GetPlaceholderText(obj).Should().Be("Instructions");
        }

        [Test]
        public void SetPlaceholderText_RoundTrips() {
            var obj = new System.Windows.Controls.Button();
            WhenBaseTemplateHelper.SetPlaceholderText(obj, "Custom");
            WhenBaseTemplateHelper.GetPlaceholderText(obj).Should().Be("Custom");
        }
    }

    // ──────────────────────────────────────────────────────────────
    // CollapsibleInstructionsHelper — WPF attached properties
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    [Apartment(System.Threading.ApartmentState.STA)]
    public class CollapsibleInstructionsHelperTests {

        [Test]
        public void PlaceholderTextProperty_IsRegistered() {
            CollapsibleInstructionsHelper.PlaceholderTextProperty.Should().NotBeNull();
        }

        [Test]
        public void HeaderTextProperty_IsRegistered() {
            CollapsibleInstructionsHelper.HeaderTextProperty.Should().NotBeNull();
        }

        [Test]
        public void PlaceholderText_DefaultValue() {
            var obj = new System.Windows.Controls.Button();
            CollapsibleInstructionsHelper.GetPlaceholderText(obj).Should().Be("Drop instructions here");
        }

        [Test]
        public void HeaderText_DefaultValue() {
            var obj = new System.Windows.Controls.Button();
            CollapsibleInstructionsHelper.GetHeaderText(obj).Should().Be("Header Text");
        }

        [Test]
        public void SetPlaceholderText_RoundTrips() {
            var obj = new System.Windows.Controls.Button();
            CollapsibleInstructionsHelper.SetPlaceholderText(obj, "Mine");
            CollapsibleInstructionsHelper.GetPlaceholderText(obj).Should().Be("Mine");
        }

        [Test]
        public void SetHeaderText_RoundTrips() {
            var obj = new System.Windows.Controls.Button();
            CollapsibleInstructionsHelper.SetHeaderText(obj, "My Header");
            CollapsibleInstructionsHelper.GetHeaderText(obj).Should().Be("My Header");
        }
    }

    // ──────────────────────────────────────────────────────────────
    // WhenTreeViewDepthToColorConverter — WPF multi-value converter
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    [Apartment(System.Threading.ApartmentState.STA)]
    public class WhenTreeViewDepthToColorConverterTests {

        [Test]
        public void Convert_ReturnsTransparent_WhenValuesIsNull() {
            var sut = new WhenTreeViewDepthToColorConverter();
            sut.Convert(null!, typeof(System.Windows.Media.Brush), null!, System.Globalization.CultureInfo.InvariantCulture)
                .Should().Be(System.Windows.Media.Brushes.Transparent);
        }

        [Test]
        public void Convert_ReturnsTransparent_WhenValuesIsTooShort() {
            var sut = new WhenTreeViewDepthToColorConverter();
            sut.Convert(new object[] { null! }, typeof(System.Windows.Media.Brush), null!, System.Globalization.CultureInfo.InvariantCulture)
                .Should().Be(System.Windows.Media.Brushes.Transparent);
        }

        [Test]
        public void Convert_ReturnsBrush_WhenValuesAreValid() {
            var sut = new WhenTreeViewDepthToColorConverter();
            var result = sut.Convert(
                new object[] {
                    new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(91, 143, 191)),
                    null!  // no DependencyObject → depth = 0
                },
                typeof(System.Windows.Media.Brush),
                null!,
                System.Globalization.CultureInfo.InvariantCulture);
            result.Should().BeOfType<System.Windows.Media.SolidColorBrush>();
        }

        [Test]
        public void ConvertBack_ThrowsNotImplemented() {
            var sut = new WhenTreeViewDepthToColorConverter();
            FluentActions.Invoking(() => sut.ConvertBack(null!, null!, null!, System.Globalization.CultureInfo.InvariantCulture))
                .Should().Throw<NotImplementedException>();
        }
    }
}
