using RadeonClean.Core.Inspection;
using RadeonClean.Core.Models;
using RadeonClean.Core.Planning;
using RadeonClean.Core.Staging;

namespace RadeonClean.Core.Tests;

public class PackageStagerTests
{
    [Fact]
    public async Task StageCopiesKeptFilesAndOmitsRemovedComponents()
    {
        using var package = PackageInspectionTests.CreateSyntheticPackage();
        using var destination = new TempDir();
        var manifest = await PackageInspectionTests.LoadTestManifestAsync();
        var inspection = new PackageInspector().Inspect(package.Path, manifest);
        var plan = new BuildPlanner().Plan(inspection, new ComponentSelection
        {
            ExcludedComponentIds = new HashSet<string>(["amd-link", "telemetry"]),
        }).Plan!;

        var staged = PackageStager.Stage(package.Path, plan, destination.Combine("stage"));

        Assert.Equal(5, staged.FilesCopied);
        Assert.Equal(262 - 75, staged.BytesCopied);
        Assert.True(File.Exists(destination.Combine(@"stage\Setup.exe")));
        Assert.True(File.Exists(destination.Combine(@"stage\Packages\Drivers\Display\amdkmdag.sys")));
        Assert.True(File.Exists(destination.Combine(@"stage\Packages\Drivers\Audio\amdhda.sys")));
        Assert.True(File.Exists(destination.Combine(@"stage\Config\settings.ini")));
        Assert.False(File.Exists(destination.Combine(@"stage\Packages\Apps\AMD Link\amdlink.exe")));
        Assert.False(File.Exists(destination.Combine(@"stage\Packages\Apps\Telemetry\telemetry.exe")));
    }
}
