using FluentAssertions;
using Moq;
using NINA.Sequencer.Logic;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using NinaSymbol = NINA.Sequencer.Logic.Symbol;
using PluginSettings = NINA.Plugin.SequencerPlus.Properties.Settings;

namespace NINA.Plugin.SequencerPlus.Tests {

    [TestFixture]
    public class RoofStatusSymbolTests {

        private readonly List<(FieldInfo field, object? value)> replaced = new List<(FieldInfo field, object? value)>();
        private readonly List<object> statuses = new List<object>();
        private readonly List<string> removed = new List<string>();
        private NinaSymbol[]? constants;
        private Mock<ISymbolProvider> provider = null!;
        private string lastLine = string.Empty;
        private bool failRead;
        private string? readFile;

        private void Replace(string name, object? value) {
            var field = typeof(RoofStatusSymbol).GetField(name, BindingFlags.Static | BindingFlags.NonPublic);
            field.Should().NotBeNull($"RoofStatusSymbol.{name} is the seam this fixture replaces");
            replaced.Add((field!, field!.GetValue(null)));
            field.SetValue(null, value);
        }

        private Func<string, string> OriginalReadLastLine =>
            (Func<string, string>)replaced.First(r => r.field.Name == "ReadLastLine").value!;

        [SetUp]
        public void SetUp() {
            provider = new Mock<ISymbolProvider>();
            provider.Setup(p => p.AddOrUpdateSymbol("RoofStatus", It.IsAny<object>(), It.IsAny<NinaSymbol[]>()))
                .Callback<string, object, NinaSymbol[]>((name, value, values) => {
                    statuses.Add(value);
                    constants = values;
                });
            provider.Setup(p => p.RemoveSymbol(It.IsAny<string>()))
                .Callback<string>(name => removed.Add(name))
                .Returns(true);
            Replace("ReadLastLine", (Func<string, string>)(file => {
                readFile = file;
                if (failRead) throw new IOException("The file is in use");
                return lastLine;
            }));
            Replace("lastValidStatus", -1);
            Replace("invalidCount", 0);
            Replace("publishedTo", null);
        }

        [TearDown]
        public void TearDown() {
            for (int i = replaced.Count - 1; i >= 0; i--) {
                replaced[i].field.SetValue(null, replaced[i].value);
            }
            replaced.Clear();
            statuses.Clear();
            removed.Clear();
            constants = null;
            lastLine = string.Empty;
            failRead = false;
            readFile = null;
        }

        private void Refresh() => RoofStatusSymbol.Refresh(provider.Object, "roof.txt", "open");

        [Test]
        public void LastLineContainingTheOpenString_IgnoringCase_IsRoofOpen() {
            lastLine = "2026-11-30 22:00 Roof OPEN";

            Refresh();

            statuses.Should().Equal(1);
            readFile.Should().Be("roof.txt");
        }

        [Test]
        public void AnyOtherLastLine_IsRoofNotOpen() {
            lastLine = "2026-11-30 22:00 Roof closed";

            Refresh();

            statuses.Should().Equal(0);
        }

        [Test]
        public void TheThreeConstants_ArePublishedWithV3sValues() {
            Refresh();

            constants.Should().NotBeNull();
            constants!.Select(c => (c.Key, c.Value)).Should().Equal(
                ("RoofNotOpen", (object)0), ("RoofOpen", (object)1), ("RoofCannotOpenOrRead", (object)2));
        }

        [Test]
        public void FailedReads_KeepTheLastValidStatusFourTimes_ThenReportCannotOpenOrRead() {
            lastLine = "open";
            Refresh();
            failRead = true;

            for (int i = 0; i < 5; i++) Refresh();

            statuses.Should().Equal(1, 1, 1, 1, 1, 2);
        }

        [Test]
        public void FailedReads_BeforeAnyValidRead_ReportMinusOneFourTimes() {
            failRead = true;

            for (int i = 0; i < 5; i++) Refresh();

            statuses.Should().Equal(-1, -1, -1, -1, 2);
        }

        [Test]
        public void AValidRead_StartsTheFailureCountAgain() {
            failRead = true;
            for (int i = 0; i < 5; i++) Refresh();
            failRead = false;
            lastLine = "closed";
            Refresh();
            failRead = true;

            Refresh();

            statuses.Should().Equal(-1, -1, -1, -1, 2, 0, 0);
        }

        [TestCase("", "open")]
        [TestCase("roof.txt", "")]
        [TestCase(null, "open")]
        [TestCase("roof.txt", null)]
        public void WithoutTheFileOrTheOpenString_NothingIsPublished(string? file, string? openString) {
            RoofStatusSymbol.Refresh(provider.Object, file!, openString!);

            statuses.Should().BeEmpty();
            readFile.Should().BeNull();
        }

        [Test]
        public void ClearingASetting_RemovesTheSymbolAndItsConstants() {
            Refresh();

            RoofStatusSymbol.Refresh(provider.Object, "roof.txt", "");

            removed.Should().Equal("RoofStatus", "RoofNotOpen", "RoofOpen", "RoofCannotOpenOrRead");
        }

        [Test]
        public void ReadLastLine_ReadsTheLastLineOfTheFile_AndFailsOnAnEmptyOrMissingFile() {
            string file = Path.Combine(Path.GetTempPath(), "sp-roof-" + Guid.NewGuid().ToString("N") + ".txt");
            try {
                File.WriteAllText(file, "closed\r\nOPEN\r\n");
                OriginalReadLastLine(file).Should().Be("OPEN");

                File.WriteAllText(file, string.Empty);
                FluentActions.Invoking(() => OriginalReadLastLine(file)).Should().Throw<InvalidOperationException>();

                File.Delete(file);
                FluentActions.Invoking(() => OriginalReadLastLine(file)).Should().Throw<FileNotFoundException>();
            } finally {
                if (File.Exists(file)) File.Delete(file);
            }
        }

        [Test]
        public void ThePlugin_RefreshesFromTheTwoOptionsSettings() {
            var settings = PluginSettings.Default;
            string savedFile = settings.RoofStatus;
            string savedOpen = settings.RoofOpenString;
            var property = typeof(SequencerPlusPlugin).GetProperty(nameof(SequencerPlusPlugin.SymbolProvider))!;
            var savedProvider = property.GetValue(null);
            try {
                settings.RoofStatus = "observatory-roof.txt";
                settings.RoofOpenString = "Open";
                property.SetValue(null, provider.Object);
                lastLine = "roof open";
                var refresh = typeof(SequencerPlusPlugin).GetMethod("RefreshRoofStatus", BindingFlags.Static | BindingFlags.NonPublic);
                refresh.Should().NotBeNull("the watchdog runs SequencerPlusPlugin.RefreshRoofStatus every 5 s");

                ((Task)refresh!.Invoke(null, null)!).Wait();

                readFile.Should().Be("observatory-roof.txt");
                statuses.Should().Equal(1);
            } finally {
                settings.RoofStatus = savedFile;
                settings.RoofOpenString = savedOpen;
                property.SetValue(null, savedProvider);
            }
        }
    }
}
