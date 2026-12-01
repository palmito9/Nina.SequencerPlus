using FluentAssertions;
using NINA.Core.Utility;
using NUnit.Framework;
using System.Reflection;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace NINA.Plugin.SequencerPlus.Tests {

    [TestFixture]
    public class BuildConfigurationTests {

        private const string InstallTargetName = "InstallPluginLocally";

        private static readonly string RepositoryRoot = FindRepositoryRoot();

        [Test]
        public void PluginProject_InstallsThroughOneMsBuildTarget() {
            var project = PluginProject();
            var target = InstallTarget();

            project.Elements("Target").Select(t => (string?)t.Attribute("Name")).Should().NotContain("PostBuild");
            project.Descendants("Exec").Should().BeEmpty();
            ((string?)target.Attribute("AfterTargets")).Should().Be("Build");
            ((string?)target.Attribute("Condition")).Should().Contain("'$(InstallPlugin)' == 'true'");
            target.Elements("Copy").Should().ContainSingle()
                .Which.Attribute("DestinationFolder")!.Value.Should().Be("$(PluginInstallDirectory)");
        }

        [Test]
        public void PluginProject_InstallsByDefaultOnlyWhenVisualStudioBuilds() {
            var setting = PluginProject().Descendants("InstallPlugin").Should().ContainSingle().Which;

            ((string?)setting.Attribute("Condition")).Should().Be("'$(InstallPlugin)' == '' and '$(BuildingInsideVisualStudio)' == 'true'");
            setting.Value.Should().Be("true");
        }

        [Test]
        public void PluginProject_InstallsIntoTheFolderNinasPluginManagerUses() {
            var title = typeof(ExpressionHelper).Assembly.GetCustomAttribute<AssemblyTitleAttribute>()!.Title;
            var ninaFolder = Path.GetDirectoryName(global::NINA.Plugin.Constants.BaseUserExtensionsFolder)!;
            var pluginsFolder = Path.GetRelativePath(ninaFolder, global::NINA.Plugin.Constants.UserExtensionsFolder);
            var folder = PluginProject().Descendants("PluginInstallDirectory").Should().ContainSingle().Which;

            ((string?)folder.Attribute("Condition")).Should().Be("'$(PluginInstallDirectory)' == ''");
            folder.Value.Should().Be(Path.Combine(@"$(LocalAppData)\NINA", pluginsFolder, CoreUtil.ReplaceAllInvalidFilenameChars(title)));
        }

        [Test]
        public void PluginProject_InstallsTheFilesTheReleasePackageShips() {
            const string dll = "NINA.Plugin.SequencerPlus";
            var installed = InstallTarget().Elements("ItemGroup").Elements("_PluginInstallFile")
                .Select(item => ((string?)item.Attribute("Include") ?? string.Empty)
                    .Replace("$(TargetPath)", dll + ".dll")
                    .Replace("$(TargetDir)", string.Empty)
                    .Replace("$(TargetName)", dll))
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToList();
            var packaged = Regex.Matches(Workflow(), "Copy-Item \"bin/Release/net10.0-windows/([^\"]+)\"")
                .Select(match => match.Groups[1].Value.Replace("${{ env.PLUGIN_DLL_NAME }}", dll))
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToList();

            packaged.Should().NotBeEmpty();
            installed.Should().Equal(packaged);
        }

        [Test]
        public void PluginProject_WarnsWhileTheOldDevFolderExists() {
            var warning = InstallTarget().Elements("Warning").Should().ContainSingle().Which;

            ((string?)warning.Attribute("Condition")).Should().Contain(@"Exists('$(LocalAppData)\NINA\Plugins\3.0.0\Sequencer Plus')");
        }

        [Test]
        public void TestProject_ReferencesThePluginWithoutGlobalProperties() {
            var project = XDocument.Load(Path.Combine(RepositoryRoot, "SequencerPlus.Tests", "SequencerPlus.Tests.csproj")).Root!;
            var reference = project.Descendants("ProjectReference").Should().ContainSingle().Which;
            string[] globalPropertyMetadata = ["AdditionalProperties", "SetConfiguration", "SetPlatform", "SetTargetFramework", "GlobalPropertiesToRemove", "UndefineProperties"];

            ((string?)reference.Attribute("Include")).Should().Be(@"..\SequencerPlus.csproj");
            reference.Attributes().Select(a => a.Name.LocalName).Concat(reference.Elements().Select(e => e.Name.LocalName))
                .Should().NotIntersectWith(globalPropertyMetadata);
        }

        [Test]
        public void ReleaseWorkflow_BuildsWithoutInstallingThePlugin() {
            var build = Workflow().Split('\n').Select(line => line.Trim())
                .Should().ContainSingle(line => line.StartsWith("dotnet build ")).Which;

            build.Should().Contain(" -p:InstallPlugin=false").And.NotContain("PostBuildEvent");
        }

        [Test]
        public void ReleaseWorkflow_StopsWhenTheDllVersionDiffersFromTheTag() {
            var workflow = Workflow();
            var tests = workflow.IndexOf("- name: Run tests", StringComparison.Ordinal);
            var check = workflow.IndexOf("- name: Check DLL version matches tag", StringComparison.Ordinal);
            var package = workflow.IndexOf("- name: Prepare package", StringComparison.Ordinal);

            check.Should().BeGreaterThan(tests).And.BeLessThan(package);
            workflow[check..package].Should()
                .Contain("(Get-Item \"bin/Release/net10.0-windows/${{ env.PLUGIN_DLL_NAME }}.dll\").VersionInfo.FileVersion")
                .And.Contain("if ($v -ne \"${{ github.ref_name }}\")")
                .And.Contain("exit 1");
        }

        // PR #2's two workflow guards, adapted to this workflow: the tests run on the Release build before anything is
        // packaged, the package comes from the net10 build with no NCalc or Parlot, and the manifest pull request is
        // opened with the PAT. ExtendedNumerics.BigDecimal and Microsoft.Extensions.Logging.Abstractions are left to
        // row 11's check on what NINA 3.3 provides.
        [Test]
        public void ReleaseWorkflow_TestsTheReleaseBuildBeforePackagingIt() {
            var workflow = Workflow();
            var build = workflow.IndexOf("- name: Build .NET Assemblies", StringComparison.Ordinal);
            var tests = workflow.IndexOf("- name: Run tests", StringComparison.Ordinal);
            var package = workflow.IndexOf("- name: Prepare package", StringComparison.Ordinal);

            tests.Should().BeGreaterThan(build).And.BeLessThan(package);
            workflow[tests..package].Should().Contain("dotnet test SequencerPlus.Tests/SequencerPlus.Tests.csproj -c Release --no-build");
            Regex.Matches(workflow, "Copy-Item \"(bin/[^\"]+)\"").Select(match => match.Groups[1].Value).Should().NotBeEmpty()
                .And.OnlyContain(source => source.StartsWith("bin/Release/net10.0-windows/", StringComparison.Ordinal));
            workflow.Should().NotContain("net8.0-windows8.0").And.NotContain("NCalc").And.NotContain("Parlot");
        }

        [Test]
        public void ReleaseWorkflow_OpensTheManifestPullRequestWithThePat() {
            var workflow = Workflow();
            var step = workflow.IndexOf("- name: Create pull request", StringComparison.Ordinal);

            step.Should().BeGreaterThan(0);
            workflow[step..].Should().Contain("GH_TOKEN: ${{ secrets.PAT }}").And.Contain("gh pr create");
            workflow.Should().NotContain("gh auth login");
        }

        private static XElement PluginProject() =>
            XDocument.Load(Path.Combine(RepositoryRoot, "SequencerPlus.csproj")).Root!;

        private static XElement InstallTarget() =>
            PluginProject().Elements("Target").Should()
                .ContainSingle(target => (string?)target.Attribute("Name") == InstallTargetName).Which;

        private static string Workflow() =>
            File.ReadAllText(Path.Combine(RepositoryRoot, ".github", "workflows", "github-action.yaml"));

        private static string FindRepositoryRoot() {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SequencerPlus.sln"))) {
                directory = directory.Parent;
            }
            return directory?.FullName ?? throw new DirectoryNotFoundException("SequencerPlus.sln not found above " + AppContext.BaseDirectory);
        }
    }
}
