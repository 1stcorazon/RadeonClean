using RadeonClean.Core.Inspection;
using RadeonClean.Core.Manifests;
using RadeonClean.Core.Models;
using RadeonClean.Core.Planning;

namespace RadeonClean.Core.Tests;

/// <summary>
/// Runs against a real extracted Adrenalin package when RADEONCLEAN_PACKAGE_DIR points at one
/// (for example C:\Users\me\AppData\Local\RadeonClean\extract\whql-amd-...). Returns early and
/// passes otherwise, so CI stays hermetic.
/// </summary>
public class RealPackageLayoutTests
{
    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "RadeonClean.sln")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    [Fact]
    public async Task AdrenalinManifestCoversRealPackageAndBuildsCleanPlan()
    {
        var packageDir = Environment.GetEnvironmentVariable("RADEONCLEAN_PACKAGE_DIR");
        if (string.IsNullOrWhiteSpace(packageDir) || !Directory.Exists(packageDir))
        {
            return;
        }

        var manifest = await ManifestLoader.LoadFromFileAsync(Path.Combine(RepoRoot(), "manifests", "adrenalin-2026.json"));
        var inspection = new PackageInspector().Inspect(packageDir, manifest);

        Assert.True(inspection.LayoutApplies);
        Assert.True(inspection.TotalFiles > 100);
        Assert.Equal(0, inspection.UnmatchedFiles);
        Assert.All(inspection.Components, c =>
            Assert.True(c.FileCount > 0, $"Component '{c.Definition.Id}' matched no files in {packageDir}."));

        // Typical desktop slimming selection: drop NPU, camera, telemetry, Ryzen SDK, VC++ and branding.
        var selection = new ComponentSelection
        {
            ExcludedComponentIds = new HashSet<string>
            {
                "npu-drivers", "camera-isp-drivers", "uep-telemetry", "ryzen-master-sdk", "vc-redist", "branding",
            },
        };
        var result = new BuildPlanner().Plan(inspection, selection);

        Assert.True(result.Succeeded, string.Join("; ", result.Issues.Select(i => i.Message)));
        var plan = result.Plan!;
        Assert.True(plan.BytesRemoved > 500L * 1024 * 1024, $"Expected more than 500 MB removed, got {plan.BytesRemoved}.");
        Assert.True(plan.FilesRemoved > 100);
        Assert.NotEmpty(plan.ManifestFilters);

        // Required components cannot be excluded.
        var invalid = new BuildPlanner().Plan(inspection, new ComponentSelection
        {
            ExcludedComponentIds = new HashSet<string>(["display-driver"]),
        });
        Assert.False(invalid.Succeeded);
    }
}
