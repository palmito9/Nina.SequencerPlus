using FluentAssertions;
using Moq;
using Newtonsoft.Json.Linq;
using NINA.Core.Model.Equipment;
using NINA.Core.Utility;
using NINA.Profile.Interfaces;
using NUnit.Framework;
using System;
using System.Collections.Generic;

namespace NINA.Plugin.SequencerPlus.Tests {

    // Sequencer+ 3 named a filter Filter_ + its name without the characters other than letters, digits, '.' and '_'
    // (Filter_MyIRFilter); NINA 3.3 publishes Filter_ + SymbolBroker.SanitizeIdentifier(name) (Filter_My_IR_Filter, and
    // '_' before a leading digit). Opening a Sequencer+ 3 file renames them from the active profile's filter list.
    [TestFixture]
    public class FilterSymbolUpgradeTests {

        private const string LoopWhileType = "NINA.Plugin.SequencerPlus.LoopWhile, NINA.Plugin.SequencerPlus";
        private const string LogType = "NINA.Plugin.SequencerPlus.Log, NINA.Plugin.SequencerPlus";

        private Func<IEnumerable<string>> savedFilterNames = null!;
        private IProfileService savedProfileService = null!;

        [SetUp]
        public void SetUp() {
            savedFilterNames = SequencerPlusUpgrader.FilterNames;
            savedProfileService = SequencerPlusPlugin.ProfileService;
        }

        [TearDown]
        public void TearDown() {
            SequencerPlusUpgrader.FilterNames = savedFilterNames;
            SequencerPlusPlugin.ProfileService = savedProfileService;
        }

        private static void Filters(params string[] names) => SequencerPlusUpgrader.FilterNames = () => names;

        // The definition a v3 Loop While gets after Stage 1.
        private static string Upgraded(string definition) {
            var json = new JObject { ["$type"] = LoopWhileType, ["PredicateExpr"] = new JObject { ["Expression"] = definition } };
            return SequencerPlusUpgrader.Stage1TypeRedirect(LoopWhileType, json)!["PredicateExpression"]!["Definition"]!.ToString();
        }

        [TestCase("My IR Filter", "Filter_MyIRFilter", "Filter_My_IR_Filter")]
        [TestCase("O-III", "Filter_OIII", "Filter_O_III")]
        [TestCase("H-alpha (7nm)", "Filter_Halpha7nm", "Filter_H_alpha__7nm_")]
        [TestCase("3nm Ha", "Filter_3nmHa", "Filter__3nm_Ha")]
        public void FilterSymbolRenames_MapsTheV3NameToNinasName(string filter, string v3Name, string v4Name) {
            SequencerPlusUpgrader.FilterSymbolRenames(new[] { filter }).Should().Equal(new Dictionary<string, string> { [v3Name] = v4Name });
        }

        [Test]
        public void FilterSymbolRenames_NameOfLettersDigitsAndUnderscores_IsTheSame() {
            SequencerPlusUpgrader.FilterSymbolRenames(new[] { "Ha", "OIII_3nm", "L2" }).Should().BeEmpty();
        }

        [Test]
        public void FilterSymbolRenames_NameWithADot_IsLeftOut() {
            // Sequencer+ 3 published Filter_SII6.5nm, which its expressions could not parse.
            SequencerPlusUpgrader.FilterSymbolRenames(new[] { "SII 6.5nm" }).Should().BeEmpty();
        }

        [Test]
        public void FilterSymbolRenames_TwoFiltersWithOneV3Name_TheFirstWins() {
            // Sequencer+ 3 could not add the second Filter_MyIR: the first filter kept the name.
            SequencerPlusUpgrader.FilterSymbolRenames(new[] { "My IR", "My-IR", "O III" })
                .Should().Equal(new Dictionary<string, string> { ["Filter_MyIR"] = "Filter_My_IR", ["Filter_OIII"] = "Filter_O_III" });
            SequencerPlusUpgrader.FilterSymbolRenames(new[] { "My (IR)", "My IR" })
                .Should().Equal(new Dictionary<string, string> { ["Filter_MyIR"] = "Filter_My__IR_" });
        }

        [Test]
        public void FilterSymbolRenames_NameThatNinaPublishesToo_Stays() {
            // Filter_MyIR is the NINA 3.3 name of the filter MyIR, so an expression may mean that filter.
            SequencerPlusUpgrader.FilterSymbolRenames(new[] { "My IR", "MyIR" }).Should().BeEmpty();
            SequencerPlusUpgrader.FilterSymbolRenames(new[] { "MyIR", "My IR" }).Should().BeEmpty();
        }

        [Test]
        public void FilterSymbolRenames_NullOrEmptyNames_AreLeftOut() {
            SequencerPlusUpgrader.FilterSymbolRenames(new[] { null!, "", "-" }).Should().BeEmpty();
        }

        [Test]
        public void Expression_FilterName_IsRenamed_WithTheOtherV3Symbols() {
            Filters("L", "My IR Filter");

            Upgraded("CurrentFilter == Filter_MyIRFilter || CurrentFilter == Filter_L")
                .Should().Be("FilterWheel_CurrentFilterIndex == Filter_My_IR_Filter || FilterWheel_CurrentFilterIndex == Filter_L");
        }

        [Test]
        public void Expression_QuotedTextAndLongerNames_AreLeftAlone() {
            Filters("My IR Filter");

            Upgraded("'Filter_MyIRFilter' + Filter_MyIRFilter2").Should().Be("'Filter_MyIRFilter' + Filter_MyIRFilter2");
        }

        [Test]
        public void Expression_FilterOfAnotherProfile_IsLeftAlone() {
            Filters("Ha");

            Upgraded("Filter_MyIRFilter").Should().Be("Filter_MyIRFilter");
        }

        [Test]
        public void Placeholder_InLogText_IsRenamed() {
            Filters("My IR Filter");
            var json = new JObject { ["$type"] = LogType, ["Script"] = "Filter {Filter_MyIRFilter} of {CurrentFilter}" };

            SequencerPlusUpgrader.Stage1TypeRedirect(LogType, json)!["Text"]!.ToString()
                .Should().Be("Filter {Filter_My_IR_Filter} of {FilterWheel_CurrentFilterIndex}");
        }

        [Test]
        public void SwitchFilterPlus_FilterSymbol_IsRenamed() {
            Filters("My IR Filter");
            var json = new JObject { ["FilterExpr"] = "Filter_MyIRFilter" };

            SequencerPlusUpgrader.RewriteSwitchFilterShape(json);

            json["ComboBoxText"]!.ToString().Should().Be("Filter_My_IR_Filter");
        }

        [Test]
        public void SwitchFilterPlus_FilterName_StaysTheName() {
            // NINA's Switch Filter sanitizes the name itself and finds the filter by it.
            Filters("My IR Filter");
            var json = new JObject { ["FilterExpr"] = "My IR Filter" };

            SequencerPlusUpgrader.RewriteSwitchFilterShape(json);

            json["ComboBoxText"]!.ToString().Should().Be("My IR Filter");
        }

        [Test]
        public void ChangedFilterList_IsUsedForTheNextFile() {
            Filters("My IR Filter");
            Upgraded("Filter_MyIRFilter").Should().Be("Filter_My_IR_Filter");

            Filters("My-IR-Filter");
            Upgraded("Filter_MyIRFilter").Should().Be("Filter_My_IR_Filter");

            Filters("Ha");
            Upgraded("Filter_MyIRFilter").Should().Be("Filter_MyIRFilter");
        }

        [Test]
        public void ByDefault_TheActiveProfilesFiltersAreUsed() {
            SequencerPlusUpgrader.FilterNames = savedFilterNames;
            var profile = new Mock<IProfileService> { DefaultValue = DefaultValue.Mock };
            profile.Setup(p => p.ActiveProfile.FilterWheelSettings.FilterWheelFilters).Returns(new ObserveAllCollection<FilterInfo> {
                new FilterInfo("Ha", 0, 0), new FilterInfo("My IR Filter", 0, 1)
            });
            SequencerPlusPlugin.ProfileService = profile.Object;

            Upgraded("Filter_MyIRFilter + Filter_Ha").Should().Be("Filter_My_IR_Filter + Filter_Ha");
        }

        [Test]
        public void ByDefault_WithoutAProfile_NothingIsRenamed() {
            SequencerPlusUpgrader.FilterNames = savedFilterNames;
            SequencerPlusPlugin.ProfileService = null!;

            Upgraded("Filter_MyIRFilter + TIME").Should().Be("Filter_MyIRFilter + NINA_Uptime");
        }
    }
}
