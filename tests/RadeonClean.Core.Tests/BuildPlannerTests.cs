using RadeonClean.Core.Inspection;
using RadeonClean.Core.Models;
using RadeonClean.Core.Planning;

namespace RadeonClean.Core.Tests;

public class BuildPlannerTests
{
    private static async Task<PackageInspection> InspectAsync(TempDir package)
    {
        var manifest = await PackageInspectionTests.LoadTestManifestAsync();
        return new PackageInspector().Inspect(package.Path, manifest);
    }

    private static HashSet<string> Set(params string[] values) => new(values, StringComparer.Ordinal);

    [Fact]
    public async Task ExcludingOptionalComponentsProducesRemovalsAndTotals()
    {
        using var package = PackageInspectionTests.CreateSyntheticPackage();
        var inspection = await InspectAsync(package);

        var result = new BuildPlanner().Plan(inspection, new ComponentSelection
        {
            ExcludedComponentIds = Set("telemetry", "amd-link"),
            EnabledTweakIds = Set("disable-telemetry"),
        });

        Assert.True(result.Succeeded);
        var plan = result.Plan!;
        Assert.Equal(2, plan.Removals.Count);
        Assert.Equal(3, plan.FilesRemoved);
        Assert.Equal(75, plan.BytesRemoved);
        Assert.Equal(262 - 75, plan.BytesRemaining);
        Assert.Equal(8 - 3, plan.FilesRemaining);
        Assert.Equal(["display-driver", "hd-audio"], plan.KeptComponentIds);
        Assert.Equal(["amd-link", "telemetry"], plan.ExcludedComponentIds);
        var tweak = Assert.Single(plan.EnabledTweaks);
        Assert.Equal("disable-telemetry", tweak.Id);
    }

    [Fact]
    public async Task RequiredComponentCannotBeExcluded()
    {
        using var package = PackageInspectionTests.CreateSyntheticPackage();
        var inspection = await InspectAsync(package);

        var result = new BuildPlanner().Plan(inspection, new ComponentSelection
        {
            ExcludedComponentIds = Set("display-driver"),
        });

        Assert.False(result.Succeeded);
        Assert.Null(result.Plan);
        var issue = Assert.Single(result.Issues);
        Assert.Equal("required-component", issue.Code);
        Assert.Equal(PlanSeverity.Error, issue.Severity);
    }

    [Fact]
    public async Task UnknownComponentAndTweakIdsAreErrors()
    {
        using var package = PackageInspectionTests.CreateSyntheticPackage();
        var inspection = await InspectAsync(package);

        var result = new BuildPlanner().Plan(inspection, new ComponentSelection
        {
            ExcludedComponentIds = Set("no-such-component"),
            EnabledTweakIds = Set("no-such-tweak"),
        });

        Assert.False(result.Succeeded);
        Assert.Contains(result.Issues, i => i.Code == "unknown-component");
        Assert.Contains(result.Issues, i => i.Code == "unknown-tweak");
    }

    [Fact]
    public async Task ExcludingADependencyOfAKepComponentIsAnError()
    {
        var manifest = await RadeonClean.Core.Manifests.ManifestLoader.LoadFromJsonAsync("""
        {
          "layout": "dep",
          "components": [
            { "id": "base", "title": "Base", "paths": ["base"] },
            { "id": "app", "title": "App", "dependsOn": ["base"], "paths": ["app"] }
          ]
        }
        """);
        using var package = new TempDir();
        package.WriteBytes("base/b.bin", new byte[2]);
        package.WriteBytes("app/a.bin", new byte[2]);
        var inspection = new PackageInspector().Inspect(package.Path, manifest);

        var broken = new BuildPlanner().Plan(inspection, new ComponentSelection { ExcludedComponentIds = Set("base") });
        Assert.False(broken.Succeeded);
        var issue = Assert.Single(broken.Issues);
        Assert.Equal("dependency-excluded", issue.Code);
        Assert.Contains("'App' requires 'Base'", issue.Message, StringComparison.Ordinal);

        // Excluding both satisfies the dependency constraint.
        var fine = new BuildPlanner().Plan(inspection, new ComponentSelection { ExcludedComponentIds = Set("base", "app") });
        Assert.True(fine.Succeeded);
        Assert.Equal(2, fine.Plan!.FilesRemoved);
    }

    [Fact]
    public async Task ExcludingEverythingOptionalKeepsUnmatchedFiles()
    {
        using var package = PackageInspectionTests.CreateSyntheticPackage();
        var inspection = await InspectAsync(package);

        var result = new BuildPlanner().Plan(inspection, new ComponentSelection
        {
            ExcludedComponentIds = Set("hd-audio", "amd-link", "telemetry"),
        });

        Assert.True(result.Succeeded);
        Assert.Equal(4, result.Plan!.FilesRemoved);
        Assert.Equal(105, result.Plan.BytesRemoved);
        Assert.Equal(4, result.Plan.FilesRemaining); // Setup.exe, 2 display files, settings.ini
        Assert.Equal(157, result.Plan.BytesRemaining);
    }
}
