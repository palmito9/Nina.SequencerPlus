using FluentAssertions;
using NUnit.Framework;
using System.IO;
using System.Xml.Linq;

namespace SequencerPlus.Tests;

[TestFixture]
public class BuildConfigurationTests {
    private static readonly string RepositoryRoot = FindRepositoryRoot();

    [Test]
    public void PluginProject_UsesOneSuppressibleMsBuildInstallTarget() {
        var project = XDocument.Load(Path.Combine(RepositoryRoot, "SequencerPlus.csproj"));
        var target = project.Root!.Elements("Target").Single(element =>
            element.Attribute("Name")?.Value == "InstallPluginLocally");

        target.Attribute("Condition")!.Value.Should().Contain("$(InstallPlugin)")
            .And.Contain("false");
        target.Elements("Copy").Should().ContainSingle()
            .Which.Attribute("SourceFiles")!.Value.Should().Be("$(TargetPath)");
        target.Elements("Exec").Should().BeEmpty();
    }

    [Test]
    public void TestProject_ExercisesGeneratedProductionSurfaceWithoutItsOwnGeneratorReference() {
        var project = XDocument.Load(Path.Combine(RepositoryRoot, "SequencerPlus.Tests", "SequencerPlus.Tests.csproj"));
        var packageNames = project.Descendants("PackageReference")
            .Select(element => element.Attribute("Include")?.Value)
            .ToArray();
        var projectReference = project.Descendants("ProjectReference").Single();

        packageNames.Should().NotContain("NINA.Sequencer.Generators");
        projectReference.Attribute("AdditionalProperties")!.Value.Should().Be("InstallPlugin=false");
    }

    [Test]
    public void ReleaseWorkflow_BuildsTestsAndPackagesTheCurrentTargetWithoutLegacyDependencies() {
        var workflow = File.ReadAllText(Path.Combine(RepositoryRoot, ".github", "workflows", "github-action.yaml"));

        workflow.Should().Contain("dotnet restore \"${{ env.PLUGIN_SLN_NAME }}.sln\"")
            .And.Contain("dotnet build \"${{ env.PLUGIN_SLN_NAME }}.sln\" -c Release --no-restore -p:InstallPlugin=false")
            .And.Contain("dotnet test \"SequencerPlus.Tests/SequencerPlus.Tests.csproj\" -c Release --no-build --no-restore -p:InstallPlugin=false")
            .And.Contain("bin/Release/net10.0-windows/${{ env.PLUGIN_DLL_NAME }}.dll")
            .And.NotContain("net8.0-windows8.0")
            .And.NotContain("NCalc")
            .And.NotContain("Parlot")
            .And.NotContain("ExtendedNumerics.BigDecimal")
            .And.NotContain("Microsoft.Extensions.Logging");
        workflow.Split('\n').Where(line => line.Contains("Copy-Item \"bin/Release", StringComparison.Ordinal))
            .Should().HaveCount(2)
            .And.OnlyContain(line => line.Contains("PLUGIN_DLL_NAME", StringComparison.Ordinal));
    }

    [Test]
    public void GitHubCli_UsesTheWorkflowTokenWithoutInteractiveAuthentication() {
        var workflow = File.ReadAllText(Path.Combine(RepositoryRoot, ".github", "workflows", "github-action.yaml"));

        workflow.Should().Contain("GH_TOKEN: ${{ secrets.PAT }}")
            .And.Contain("gh pr create")
            .And.NotContain("gh auth login");
    }

    private static string FindRepositoryRoot() {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "SequencerPlus.sln"))) {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new DirectoryNotFoundException("Unable to locate the SequencerPlus repository root.");
    }
}