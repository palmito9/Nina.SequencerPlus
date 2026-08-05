using FluentAssertions;
using NINA.Plugin.SequencerPlus;
using NINA.Sequencer.Logic;
using NINA.Core.Utility.Converters;
using NUnit.Framework;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace SequencerPlus.Tests;

[TestFixture]
[Apartment(ApartmentState.STA)]
public class UiTemplateTests {
    [Test]
    public void ResourceDictionaries_ConstructAndExposeRetainedTemplates() {
        EnsureApplicationResources();

        var options = new Options();
        var instructions = new WhenTemplates();
        var dockable = new DockableTemplates();

        options.Contains("Sequencer+_Options").Should().BeTrue();
        instructions.Contains(new DataTemplateKey(typeof(DIYTrigger))).Should().BeTrue();
        instructions.Contains(new DataTemplateKey(typeof(IfThenElse))).Should().BeTrue();
        dockable.Contains(new DataTemplateKey(typeof(DockableExpr))).Should().BeTrue();
    }

    private static readonly TestCaseData[] GeneratedExpressionTemplates = [
        Template<ConditionalTrigger>("PredicateExpression"),
        Template<IfThenElse>("PredicateExpression"),
        Template<WhenSwitch>("PredicateExpression"),
        Template<AddImagePattern>("ValueExpression"),
        Template<InitializeArray>("ArrayNameExpression"),
        Template<PutArray>("ArrayNameExpression", "IndexExpression", "ValueExpression"),
        Template<GetArray>("ArrayNameExpression", "IndexExpression", "ResultVariableExpression"),
        Template<ForEachInArray>("ArrayNameExpression"),
        Template<RepeatUntilAllSucceed>("WaitSecondsExpression"),
        Template<Return>("ResultExpression"),
        Template<Call>(
            "Argument1Expression",
            "Argument2Expression",
            "Argument3Expression",
            "Argument4Expression",
            "Argument5Expression",
            "Argument6Expression",
            "ResultVariableExpression")
    ];

    [TestCaseSource(nameof(GeneratedExpressionTemplates))]
    public void RetainedTemplates_BindCoreControlsToGeneratedExpressions(Type entityType, string[] expectedPaths) {
        EnsureApplicationResources();
        var dictionary = new WhenTemplates();
        var template = (DataTemplate)dictionary[new DataTemplateKey(entityType)];

        var content = (FrameworkElement)template.LoadContent();
        var paths = Descendants(content)
            .OfType<ExprControl>()
            .Select(control => BindingOperations.GetBinding(control, ExprControl.ExpProperty)?.Path.Path)
            .ToArray();

        paths.Should().Equal(expectedPaths);
    }

    [Test]
    public void DockableTemplate_DoesNotRenderLegacyLocalSymbolLists() {
        EnsureApplicationResources();
        var dictionary = new DockableTemplates();
        var template = (DataTemplate)dictionary[new DataTemplateKey(typeof(SequencerPlusPluginDockable))];

        var content = (FrameworkElement)template.LoadContent();

        Descendants(content).OfType<TextBlock>()
            .Should().NotContain(text => text.Text == "\U0001F6C8");
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root) {
        yield return root;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++) {
            foreach (var child in Descendants(VisualTreeHelper.GetChild(root, index))) {
                yield return child;
            }
        }
    }

    private static void EnsureApplicationResources() {
        if (Application.Current == null) {
            _ = new Application();
        }
        Application.Current!.Resources["BackgroundBrush"] = Brushes.Black;
        Application.Current.Resources["ButtonBackgroundBrush"] = Brushes.DimGray;
        Application.Current.Resources["ButtonForegroundBrush"] = Brushes.White;
        Application.Current.Resources["BorderBrush"] = Brushes.Gray;
        Application.Current.Resources["SequencerExpressionTextBrush"] = Brushes.LightGreen;
        Application.Current.Resources["NullToVisibilityCollapsedConverter"] = new NullToVisibilityCollapsedConverter();
        Application.Current.Resources["BooleanToVisibilityCollapsedConverter"] = new BooleanToVisibilityCollapsedConverter();
    }

    private static TestCaseData Template<TEntity>(params string[] expressionPaths) {
        return new TestCaseData(typeof(TEntity), expressionPaths)
            .SetName($"Template_{typeof(TEntity).Name}_UsesGeneratedExpressions");
    }
}