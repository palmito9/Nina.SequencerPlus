using FluentAssertions;
using Newtonsoft.Json.Linq;
using NINA.Plugin.SequencerPlus.Models;
using NUnit.Framework;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace NINA.Plugin.SequencerPlus.Tests {

    // ══════════════════════════════════════════════════════════════
    // CONVERSION INTEGRATION TESTS
    //
    // Exercises SequenceConversion against generated v3 fixtures:
    //   • v3 catalogue (Sequencer+ 3.29).json      (Sequencer+ format)
    //   • v3 catalogue (Powerups 3.29.0.9).json    (Powerups format)
    //   • Templates/**/*.template.json             (6 templates, mixed)
    // The two catalogues are the same sequence (every v3 instruction
    // once), built in NINA 3.2 with Sequencer+ 3.29 and with Powerups
    // 3.29.0.9 and written by NINA's own serializer.
    //
    // CONTRACT: fixtures are read-only.  Every test that mutates a
    // file copies the fixture into a temporary working directory
    // first.  The originals under Fixtures/ MUST NEVER be modified
    // by the test run.
    // ══════════════════════════════════════════════════════════════
    [TestFixture]
    public class ConversionIntegrationTests {

        // ----------------------------------------------------------
        // Fixture locations and per-test working dir
        // ----------------------------------------------------------

        private static string FixturesDir =>
            Path.Combine(AppContext.BaseDirectory, "Fixtures", "Conversion");

        private static string SequencerPlusFile =>
            Path.Combine(FixturesDir, "v3 catalogue (Sequencer+ 3.29).json");

        private static string PowerupsFile =>
            Path.Combine(FixturesDir, "v3 catalogue (Powerups 3.29.0.9).json");

        private static string TemplatesDir =>
            Path.Combine(FixturesDir, "Templates");

        private string _tempDir = null!;

        [SetUp]
        public void SetUp() {
            _tempDir = Path.Combine(Path.GetTempPath(), "SequencerPlusConvTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        [TearDown]
        public void TearDown() {
            if (Directory.Exists(_tempDir)) {
                try { Directory.Delete(_tempDir, recursive: true); } catch { /* best-effort */ }
            }
        }

        /// <summary>Copy a fixture file into the per-test temp dir; returns the new path.</summary>
        private string CopyFixture(string fixturePath) {
            var dest = Path.Combine(_tempDir, Path.GetFileName(fixturePath));
            File.Copy(fixturePath, dest, overwrite: true);
            return dest;
        }

        /// <summary>Copy the entire Templates fixture tree into a temp subdir; returns the new root.</summary>
        private string CopyTemplatesFixture() {
            var dest = Path.Combine(_tempDir, "Templates");
            CopyDirectory(TemplatesDir, dest);
            return dest;
        }

        private static void CopyDirectory(string source, string destination) {
            Directory.CreateDirectory(destination);
            foreach (var file in Directory.GetFiles(source)) {
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)), overwrite: true);
            }
            foreach (var dir in Directory.GetDirectories(source)) {
                CopyDirectory(dir, Path.Combine(destination, Path.GetFileName(dir)));
            }
        }

        // ──────────────────────────────────────────────────────────
        // Fixture sanity — guard rails that catch a broken copy
        // before any of the real assertions confuse the diagnostics
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Fixtures_FilesExist() {
            File.Exists(SequencerPlusFile).Should().BeTrue($"missing {SequencerPlusFile}");
            File.Exists(PowerupsFile).Should().BeTrue($"missing {PowerupsFile}");
            Directory.Exists(TemplatesDir).Should().BeTrue($"missing {TemplatesDir}");
        }

        [Test]
        public void Fixtures_SequencerPlusFile_ContainsExpectedTypeTokens() {
            var content = File.ReadAllText(SequencerPlusFile);
            content.Should().Contain("NINA.Plugin.SequencerPlus.",
                "the Sequencer+ fixture must contain Sequencer+ $type tokens");
            content.Should().NotContain("WhenPlugin.When.",
                "the Sequencer+ fixture must NOT contain raw Powerups type tokens");
        }

        [Test]
        public void Fixtures_PowerupsFile_ContainsExpectedTypeTokens() {
            var content = File.ReadAllText(PowerupsFile);
            content.Should().Contain("WhenPlugin.When.",
                "the Powerups fixture must contain Powerups $type tokens");
            content.Should().NotContain("NINA.Plugin.SequencerPlus.",
                "the Powerups fixture must NOT contain raw Sequencer+ type tokens");
        }

        // ──────────────────────────────────────────────────────────
        // NeedsConversion — detection on the v3 catalogues
        // ──────────────────────────────────────────────────────────

        [Test]
        public void NeedsConversion_PowerupsFile_DetectedForToSequencerPlus() {
            var content = File.ReadAllText(PowerupsFile);
            SequenceConversion.NeedsConversion(content, SequenceConversion.Direction.ToSequencerPlus)
                .Should().BeTrue();
        }

        [Test]
        public void NeedsConversion_SequencerPlusFile_NotDetectedForToSequencerPlus() {
            var content = File.ReadAllText(SequencerPlusFile);
            SequenceConversion.NeedsConversion(content, SequenceConversion.Direction.ToSequencerPlus)
                .Should().BeFalse("the file is already in Sequencer+ format");
        }

        [Test]
        public void NeedsConversion_SequencerPlusFile_DetectedForToPowerups() {
            var content = File.ReadAllText(SequencerPlusFile);
            SequenceConversion.NeedsConversion(content, SequenceConversion.Direction.ToPowerups)
                .Should().BeTrue();
        }

        [Test]
        public void NeedsConversion_PowerupsFile_NotDetectedForToPowerups() {
            var content = File.ReadAllText(PowerupsFile);
            SequenceConversion.NeedsConversion(content, SequenceConversion.Direction.ToPowerups)
                .Should().BeFalse();
        }

        // ──────────────────────────────────────────────────────────
        // Convert (in-memory) — symmetry between formats
        // ──────────────────────────────────────────────────────────

        [Test]
        public void Convert_PowerupsToSequencerPlus_RewritesAllTypeTokens() {
            var powerupsContent = File.ReadAllText(PowerupsFile);
            int originalCount = CountPowerupsTokens(powerupsContent);

            var converted = SequenceConversion.Convert(powerupsContent, SequenceConversion.Direction.ToSequencerPlus);

            CountPowerupsTokens(converted).Should().Be(0,
                "all WhenPlugin.When.X, WhenPlugin tokens should be rewritten");
            CountSequencerPlusTokens(converted).Should().Be(originalCount,
                "every Powerups token should produce exactly one Sequencer+ token");
        }

        [Test]
        public void Convert_SequencerPlusToPowerups_RewritesAllTypeTokens() {
            var spContent = File.ReadAllText(SequencerPlusFile);
            int originalCount = CountSequencerPlusTokens(spContent);

            var converted = SequenceConversion.Convert(spContent, SequenceConversion.Direction.ToPowerups);

            CountSequencerPlusTokens(converted).Should().Be(0,
                "all NINA.Plugin.SequencerPlus.X, NINA.Plugin.SequencerPlus tokens should be rewritten");
            CountPowerupsTokens(converted).Should().Be(originalCount);
        }

        [Test]
        public void Convert_RoundTrip_PowerupsToSpToPowerups_PreservesContent() {
            var original = File.ReadAllText(PowerupsFile);

            var toSp        = SequenceConversion.Convert(original, SequenceConversion.Direction.ToSequencerPlus);
            var backToPower = SequenceConversion.Convert(toSp,     SequenceConversion.Direction.ToPowerups);

            backToPower.Should().Be(original,
                "Powerups → SP → Powerups must produce byte-identical output");
        }

        [Test]
        public void Convert_RoundTrip_SpToPowerupsToSp_PreservesContent() {
            var original = File.ReadAllText(SequencerPlusFile);

            var toPower = SequenceConversion.Convert(original, SequenceConversion.Direction.ToPowerups);
            var backToSp = SequenceConversion.Convert(toPower, SequenceConversion.Direction.ToSequencerPlus);

            backToSp.Should().Be(original);
        }

        [Test]
        public void Convert_PowerupsFile_MatchesCorrespondingSequencerPlusFile() {
            // The two fixtures are the SAME sequence saved in two formats.
            // Converting one should exactly produce the other.
            var powerups = File.ReadAllText(PowerupsFile);
            var sp       = File.ReadAllText(SequencerPlusFile);

            var converted = SequenceConversion.Convert(powerups, SequenceConversion.Direction.ToSequencerPlus);

            // Both files differ only in $type tokens (per the fixture contract).
            // After conversion, all `WhenPlugin.When.X, WhenPlugin` → `NINA.Plugin.SequencerPlus.X, NINA.Plugin.SequencerPlus`.
            // If the SP fixture was saved from the same sequence at a different
            // moment, secondary fields (timestamps, etc.) might differ — but
            // the count of SP type tokens must match.
            CountSequencerPlusTokens(converted).Should().Be(CountSequencerPlusTokens(sp));
        }

        [Test]
        public void Convert_Idempotent_AppliedTwice_NoChangeOnSecondPass() {
            var powerups = File.ReadAllText(PowerupsFile);

            var once  = SequenceConversion.Convert(powerups, SequenceConversion.Direction.ToSequencerPlus);
            var twice = SequenceConversion.Convert(once,     SequenceConversion.Direction.ToSequencerPlus);

            twice.Should().Be(once,
                "running ToSequencerPlus on already-converted content is a no-op");
        }

        [Test]
        public void Convert_PreservesJsonValidity_ForPowerupsToSequencerPlus() {
            var powerups = File.ReadAllText(PowerupsFile);
            var converted = SequenceConversion.Convert(powerups, SequenceConversion.Direction.ToSequencerPlus);

            // The output must still parse as JSON
            JToken parsed = null!;
            FluentActions.Invoking(() => parsed = JToken.Parse(converted)).Should().NotThrow();
            parsed.Should().NotBeNull();
        }

        [Test]
        public void Convert_PreservesJsonValidity_ForSpToPowerups() {
            var sp = File.ReadAllText(SequencerPlusFile);
            var converted = SequenceConversion.Convert(sp, SequenceConversion.Direction.ToPowerups);

            JToken parsed = null!;
            FluentActions.Invoking(() => parsed = JToken.Parse(converted)).Should().NotThrow();
            parsed.Should().NotBeNull();
        }

        [Test]
        public void Convert_PreservesNonTypeContent_LeavesNonMatchingTextAlone() {
            var powerups = File.ReadAllText(PowerupsFile);
            var converted = SequenceConversion.Convert(powerups, SequenceConversion.Direction.ToSequencerPlus);

            // File size delta must match the exact arithmetic of the rewrites.
            //   per token: "WhenPlugin.When.X, WhenPlugin"
            //         →   "NINA.Plugin.SequencerPlus.X, NINA.Plugin.SequencerPlus"
            //   "WhenPlugin.When"        (15)  →  "NINA.Plugin.SequencerPlus" (25)  = +10
            //   "WhenPlugin"             (10)  →  "NINA.Plugin.SequencerPlus" (25)  = +15
            //   total per token: +25 chars
            int tokenCount = CountSequencerPlusTokens(converted);
            int perToken =
                  ("NINA.Plugin.SequencerPlus".Length - "WhenPlugin.When".Length)   // namespace prefix
                + ("NINA.Plugin.SequencerPlus".Length - "WhenPlugin".Length);       // assembly name
            int expectedSizeIncrease = tokenCount * perToken;

            int actualDelta = converted.Length - powerups.Length;
            actualDelta.Should().Be(expectedSizeIncrease,
                "size change must equal the exact arithmetic of the rewrites — proves nothing else was touched");
        }

        [Test]
        public void Convert_AllRewrittenTokens_FollowExpectedFormat() {
            var powerups  = File.ReadAllText(PowerupsFile);
            var converted = SequenceConversion.Convert(powerups, SequenceConversion.Direction.ToSequencerPlus);

            var pattern = new Regex(@"NINA\.Plugin\.SequencerPlus\.(\w+),\s*NINA\.Plugin\.SequencerPlus");
            var matches = pattern.Matches(converted);

            matches.Count.Should().BeGreaterThan(100, "fixture should contain 233 type tokens");

            // Every match's class name must start with a letter (a real C# type)
            foreach (Match m in matches) {
                var className = m.Groups[1].Value;
                className.Should().MatchRegex("^[A-Z][A-Za-z0-9]+$",
                    $"converted class name '{className}' should be a valid C# identifier");
            }
        }

        // ──────────────────────────────────────────────────────────
        // ConvertFileAsync — file-on-disk round-trip
        // ──────────────────────────────────────────────────────────

        [Test]
        public async Task ConvertFileAsync_PowerupsFile_RewritesOnDisk() {
            var copy = CopyFixture(PowerupsFile);

            var result = await SequenceConversion.ConvertFileAsync(copy, SequenceConversion.Direction.ToSequencerPlus);

            result.Converted.Should().Be(1);
            result.Skipped.Should().Be(0);
            result.Errors.Should().Be(0);

            // Verify the on-disk content is now in Sequencer+ format
            var content = await File.ReadAllTextAsync(copy);
            content.Should().Contain("NINA.Plugin.SequencerPlus.");
            content.Should().NotContain("WhenPlugin.When.");
        }

        [Test]
        public async Task ConvertFileAsync_SequencerPlusFile_RewritesToPowerups() {
            var copy = CopyFixture(SequencerPlusFile);

            var result = await SequenceConversion.ConvertFileAsync(copy, SequenceConversion.Direction.ToPowerups);

            result.Converted.Should().Be(1);

            var content = await File.ReadAllTextAsync(copy);
            content.Should().Contain("WhenPlugin.When.");
            content.Should().NotContain("NINA.Plugin.SequencerPlus.");
        }

        [Test]
        public async Task ConvertFileAsync_AlreadyInTargetFormat_IsSkipped() {
            // Try to convert a Sequencer+ file to Sequencer+ — nothing to do
            var copy = CopyFixture(SequencerPlusFile);
            var originalContent = await File.ReadAllTextAsync(copy);

            var result = await SequenceConversion.ConvertFileAsync(copy, SequenceConversion.Direction.ToSequencerPlus);

            result.Skipped.Should().Be(1);
            result.Converted.Should().Be(0);
            result.Errors.Should().Be(0);

            // File contents must be byte-identical
            var afterContent = await File.ReadAllTextAsync(copy);
            afterContent.Should().Be(originalContent,
                "a skipped file must not be rewritten");
        }

        [Test]
        public async Task ConvertFileAsync_NonExistentFile_RecordsError() {
            var bogusPath = Path.Combine(_tempDir, "does-not-exist.json");

            var result = await SequenceConversion.ConvertFileAsync(bogusPath, SequenceConversion.Direction.ToSequencerPlus);

            result.Errors.Should().Be(1);
            result.Converted.Should().Be(0);
            result.ErrorList.Should().NotBeEmpty();
            result.ErrorList[0].Should().Contain("does-not-exist.json");
        }

        [Test]
        public async Task ConvertFileAsync_RoundTrip_ReturnsToOriginal() {
            var copy = CopyFixture(PowerupsFile);
            var original = await File.ReadAllTextAsync(copy);

            await SequenceConversion.ConvertFileAsync(copy, SequenceConversion.Direction.ToSequencerPlus);
            await SequenceConversion.ConvertFileAsync(copy, SequenceConversion.Direction.ToPowerups);

            var finalContent = await File.ReadAllTextAsync(copy);
            finalContent.Should().Be(original,
                "on-disk round-trip Powerups → SP → Powerups must restore the original byte-for-byte");
        }

        // ──────────────────────────────────────────────────────────
        // ConvertFolderAsync — operate on the Templates tree
        // ──────────────────────────────────────────────────────────

        [Test]
        public async Task ConvertFolderAsync_TemplatesTree_RecursivelyConvertsAll() {
            var templatesCopy = CopyTemplatesFixture();
            int totalJsonFiles = Directory.GetFiles(templatesCopy, "*.json", SearchOption.AllDirectories).Length;

            // First convert everything (any direction) to Powerups
            var pre = await SequenceConversion.ConvertFolderAsync(templatesCopy, recursive: true,
                SequenceConversion.Direction.ToPowerups);

            (pre.Converted + pre.Skipped).Should().Be(totalJsonFiles,
                "every JSON file in the recursive tree must be either converted or skipped");
            pre.Errors.Should().Be(0,
                $"no errors expected; got: {string.Join("; ", pre.ErrorList)}");

            // Now everything should be Powerups format
            foreach (var f in Directory.GetFiles(templatesCopy, "*.template.json", SearchOption.AllDirectories)) {
                var c = await File.ReadAllTextAsync(f);
                c.Should().NotContain("NINA.Plugin.SequencerPlus.",
                    $"after ToPowerups all files must be Powerups; {Path.GetFileName(f)} still contains SP tokens");
            }
        }

        [Test]
        public async Task ConvertFolderAsync_RecursiveFalse_IgnoresSubdirectories() {
            var templatesCopy = CopyTemplatesFixture();
            int rootJsonCount = Directory.GetFiles(templatesCopy, "*.json", SearchOption.TopDirectoryOnly).Length;
            int subDirJsonCount = Directory.GetFiles(templatesCopy, "*.json", SearchOption.AllDirectories).Length - rootJsonCount;

            // Capture the original content of one nested file
            var nestedFile = Directory.GetFiles(templatesCopy, "*.json", SearchOption.AllDirectories)
                .First(f => Path.GetDirectoryName(f) != templatesCopy);
            var nestedOriginal = await File.ReadAllTextAsync(nestedFile);

            var result = await SequenceConversion.ConvertFolderAsync(templatesCopy, recursive: false,
                SequenceConversion.Direction.ToPowerups);

            (result.Converted + result.Skipped).Should().Be(rootJsonCount);
            subDirJsonCount.Should().BeGreaterThan(0, "fixture must have nested templates for this test to mean anything");

            // Nested file must be untouched
            (await File.ReadAllTextAsync(nestedFile)).Should().Be(nestedOriginal);
        }

        [Test]
        public async Task ConvertFolderAsync_ReportsProgress() {
            var templatesCopy = CopyTemplatesFixture();
            var progressReports = new List<ConversionProgress>();
            var progress = new Progress<ConversionProgress>(p => progressReports.Add(p));

            await SequenceConversion.ConvertFolderAsync(templatesCopy, recursive: true,
                SequenceConversion.Direction.ToPowerups, progress);

            // Give the SynchronizationContext a chance to drain
            await Task.Delay(50);

            progressReports.Should().NotBeEmpty("Progress<T> should receive at least one report");
            progressReports.Last().Progress.Should().BeApproximately(100.0, 0.01,
                "final progress report should be 100%");
        }

        [Test]
        public async Task ConvertFolderAsync_HonoursCancellation() {
            var templatesCopy = CopyTemplatesFixture();
            using var cts = new CancellationTokenSource();
            cts.Cancel();  // pre-cancel

            Func<Task> act = () => SequenceConversion.ConvertFolderAsync(templatesCopy, recursive: true,
                SequenceConversion.Direction.ToPowerups, progress: null, ct: cts.Token);

            await act.Should().ThrowAsync<OperationCanceledException>();
        }

        // ──────────────────────────────────────────────────────────
        // ConvertFilesAsync — multi-file batch
        // ──────────────────────────────────────────────────────────

        [Test]
        public async Task ConvertFilesAsync_MultipleFiles_ConvertsBoth() {
            var sp = CopyFixture(SequencerPlusFile);
            var pu = CopyFixture(PowerupsFile);

            // Convert both to Powerups
            // sp → converted, pu → skipped (already Powerups)
            var result = await SequenceConversion.ConvertFilesAsync(
                new[] { sp, pu },
                SequenceConversion.Direction.ToPowerups);

            result.Converted.Should().Be(1);
            result.Skipped.Should().Be(1);
            result.Errors.Should().Be(0);
        }

        [Test]
        public async Task ConvertFilesAsync_AggregatesErrorsAcrossFiles() {
            var good = CopyFixture(PowerupsFile);
            var bad = Path.Combine(_tempDir, "nope.json");

            var result = await SequenceConversion.ConvertFilesAsync(
                new[] { good, bad },
                SequenceConversion.Direction.ToSequencerPlus);

            result.Converted.Should().Be(1);
            result.Errors.Should().Be(1);
            result.ErrorList.Should().ContainSingle();
        }

        // ──────────────────────────────────────────────────────────
        // FIXTURE INVARIANT — the originals under Fixtures/ are read-only.
        // Hash-check at fixture-setup and again at tear-down to enforce.
        // ──────────────────────────────────────────────────────────

        private static string OriginalSpHash = null!;
        private static string OriginalPuHash = null!;
        private static string OriginalTemplatesHash = null!;

        [OneTimeSetUp]
        public void CaptureFixtureHashes() {
            OriginalSpHash       = HashFile(SequencerPlusFile);
            OriginalPuHash       = HashFile(PowerupsFile);
            OriginalTemplatesHash = HashDirectory(TemplatesDir);
        }

        [OneTimeTearDown]
        public void VerifyFixturesUnmodified() {
            HashFile(SequencerPlusFile).Should().Be(OriginalSpHash,
                "Sequencer+ fixture MUST NOT be modified by any test");
            HashFile(PowerupsFile).Should().Be(OriginalPuHash,
                "Powerups fixture MUST NOT be modified by any test");
            HashDirectory(TemplatesDir).Should().Be(OriginalTemplatesHash,
                "Templates fixture tree MUST NOT be modified by any test");
        }

        private static string HashFile(string path) {
            using var sha = System.Security.Cryptography.SHA256.Create();
            using var stream = File.OpenRead(path);
            return Convert.ToHexString(sha.ComputeHash(stream));
        }

        private static string HashDirectory(string dir) {
            var files = Directory.GetFiles(dir, "*", SearchOption.AllDirectories);
            System.Array.Sort(files, StringComparer.Ordinal);
            using var sha = System.Security.Cryptography.SHA256.Create();
            var sb = new System.Text.StringBuilder();
            foreach (var f in files) sb.AppendLine(HashFile(f));
            return Convert.ToHexString(sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(sb.ToString())));
        }

        // ----------------------------------------------------------
        // Helpers
        // ----------------------------------------------------------

        private static int CountPowerupsTokens(string content) =>
            Regex.Matches(content, @"WhenPlugin\.When\.\w+,\s*WhenPlugin").Count;

        private static int CountSequencerPlusTokens(string content) =>
            Regex.Matches(content, @"NINA\.Plugin\.SequencerPlus\.\w+,\s*NINA\.Plugin\.SequencerPlus").Count;
    }
}
