using FluentAssertions;
using Moq;
using NINA.Equipment.Interfaces.Mediator;
using NINA.Sequencer.Container;
using NUnit.Framework;
using System;
using System.Globalization;
using System.Windows.Media;

namespace NINA.Plugin.SequencerPlus.Tests {

    // NOTE: ValConverterTests and ExprConverterTests were deleted alongside the
    // v3 ValConverter / ExprConverter classes (Phase 6 of the v4 migration).
    // NINA's logic:ExprControl uses its own internal Expression display path,
    // so the plugin no longer ships UI converters for expression rendering.

    // ──────────────────────────────────────────────────────────────
    // UserSymbolsConverter (IValueConverter — joins symbol names)
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class UserSymbolsConverterTests {

        [SetUp]
        public void SetUp() {
            NINA.Sequencer.Logic.UserSymbol.SymbolCache.Clear();
            NINA.Sequencer.Logic.UserSymbol.ClearUserSymbols();
        }

        [TearDown]
        public void TearDown() {
            NINA.Sequencer.Logic.UserSymbol.SymbolCache.Clear();
            NINA.Sequencer.Logic.UserSymbol.ClearUserSymbols();
        }

        [Test]
        public void Convert_ReturnsEmpty_WhenValueIsNotContainer() {
            new UserSymbolsConverter()
                .Convert("not a container", typeof(string), null!, CultureInfo.InvariantCulture)
                .Should().Be(string.Empty);
        }

        [Test]
        public void Convert_ReturnsEmpty_WhenValueIsNull() {
            new UserSymbolsConverter()
                .Convert(null!, typeof(string), null!, CultureInfo.InvariantCulture)
                .Should().Be(string.Empty);
        }

        [Test]
        public void Convert_ReturnsEmpty_WhenContainerHasNoSymbols() {
            var container = new SequenceRootContainer();
            new UserSymbolsConverter()
                .Convert(container, typeof(string), null!, CultureInfo.InvariantCulture)
                .Should().Be(string.Empty);
        }

        [Test]
        public void Convert_ReturnsJoinedSortedNames_WhenContainerHasSymbols() {
            var container = new SequenceRootContainer();
            _ = new NINA.Sequencer.SequenceItem.Expressions.Variable("zVar", "1", container);
            _ = new NINA.Sequencer.SequenceItem.Expressions.Variable("aVar", "2", container);

            var result = (string)new UserSymbolsConverter()
                .Convert(container, typeof(string), null!, CultureInfo.InvariantCulture);

            result.Should().Be("aVar, zVar");  // alphabetical
        }

        [Test]
        public void ConvertBack_ThrowsNotImplemented() {
            FluentActions.Invoking(() => new UserSymbolsConverter().ConvertBack(null!, null!, null!, CultureInfo.InvariantCulture))
                .Should().Throw<NotImplementedException>();
        }
    }

    // ──────────────────────────────────────────────────────────────
    // ExpressionHelper (factory for NINA Expression with broker)
    // ──────────────────────────────────────────────────────────────
    [TestFixture]
    public class ExpressionHelperTests {

        [Test]
        public void Expr_ReturnsNonNullExpression() {
            var container = new SequenceRootContainer();
            var result = ExpressionHelper.Expr("42", container, null!, null);
            result.Should().NotBeNull();
        }

        [Test]
        public void Expr_PreservesDefinition() {
            var container = new SequenceRootContainer();
            var result = ExpressionHelper.Expr("42", container, null!, null);
            result.Definition.Should().Be("42");
        }

        [Test]
        public void Expr_AppliesDefaultWhenProvided() {
            var container = new SequenceRootContainer();
            var result = ExpressionHelper.Expr("", container, null!, 99);
            result.Default.Should().Be(99);
        }

        [Test]
        public void Expr_OmitsDefaultWhenNotProvided() {
            var container = new SequenceRootContainer();
            // Without an explicit default, Expression.Default stays at its
            // own default (don't assume what NINA picks — just that no crash)
            FluentActions.Invoking(() => ExpressionHelper.Expr("0", container, null!, null))
                .Should().NotThrow();
        }
    }

    // IfSwitch was deleted in v4 — its test fixture was removed alongside.
}
