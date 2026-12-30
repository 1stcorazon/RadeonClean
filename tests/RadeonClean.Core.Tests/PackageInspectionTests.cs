using RadeonClean.Core.Inspection;
using RadeonClean.Core.Manifests;
using RadeonClean.Core.Models;

namespace RadeonClean.Core.Tests;

public class PackageInspectionTests
{
    internal const string TestManifestJson = """
    {
      "schemaVersion": "1",
      "layout": "adrenalin-test",
      "detectAny": ["Packages/Drivers/Display/**"],
      "components": [
        { "id": "display-driver", "title": "Display Driver", "required": true, "paths": ["Packages/Drivers/Display"] },
        { "id": "hd-audio", "title": "HD Audio", "paths": ["Packages/Drivers/Audio"] },
        { "id": "amd-link", "title": "AMD Link", "category": "Apps", "paths": ["Packages/Apps/AMD Link"] },
        { "id": "telemetry", "title": "Telemetry", "category": "Privacy", "paths": ["Packages/Apps/Telemetry"] }
      ],
      "tweaks": [
        { "id": "disable-telemetry", "title": "Disable telemetry", "group": "Privacy", "recommended": true, "defaultEnabled": true },
        { "id": "disable-crash-defender", "title": "Disable Crash Defender", "group": "Services" }
      ]
    }
    """;

    internal static async Task<ComponentManifest> LoadTestManifestAsync() =>
        await ManifestLoader.LoadFromJsonAsync(TestManifestJson);

    /// <summary>Creates a synthetic extracted package in <paramref name="temp"/>.</summary>
    internal static TempDir CreateSyntheticPackage()
    {
        var temp = new TempDir();
        temp.WriteBytes("Setup.exe", new byte[10]);
        temp.WriteBytes("Packages/Drivers/Display/amdkmdag.sys", new byte[100]);
        temp.WriteBytes("Packages/Drivers/Display/amdkmdap.sys", new byte[40]);
        temp.WriteBytes("Packages/Drivers/Audio/amdhda.sys", new byte[30]);
        temp.WriteBytes("Packages/Apps/AMD Link/amdlink.exe", new byte[50]);
        temp.WriteBytes("Packages/Apps/AMD Link/data.bin", new byte[20]);
        temp.WriteBytes("Packages/Apps/Telemetry/telemetry.exe", new byte[5]);
        temp.WriteBytes("Config/settings.ini", new byte[7]);
        return temp;
    }

    [Fact]
    public async Task AssignsFilesToComponentsAndCountsUnmatched()
    {
        var manifest = await LoadTestManifestAsync();
        using var package = CreateSyntheticPackage();

        var inspection = new PackageInspector().Inspect(package.Path, manifest);

        Assert.True(inspection.LayoutApplies);
        Assert.Equal(8, inspection.TotalFiles);
        Assert.Equal(10 + 100 + 40 + 30 + 50 + 20 + 5 + 7, inspection.TotalBytes);
        Assert.Equal(2, inspection.UnmatchedFiles); // Setup.exe + Config/settings.ini
        Assert.Equal(17, inspection.UnmatchedBytes);

        var display = inspection.Find("display-driver")!;
        Assert.Equal(2, display.FileCount);
        Assert.Equal(140, display.TotalBytes);
        Assert.Contains("Packages/Drivers/Display/amdkmdag.sys", display.RelativePaths);

        var link = inspection.Find("amd-link")!;
        Assert.Equal(2, link.FileCount);
        Assert.Equal(70, link.TotalBytes);

        Assert.Equal(1, inspection.Find("telemetry")!.FileCount);
        Assert.Equal(1, inspection.Find("hd-audio")!.FileCount);
    }

    [Fact]
    public async Task FirstMatchingComponentOwnsAFile()
    {
        using var package = new TempDir();
        package.WriteBytes("Shared/file.bin", new byte[4]);
        var manifest = await ManifestLoader.LoadFromJsonAsync("""
        {
          "layout": "overlap",
          "components": [
            { "id": "first", "title": "First", "paths": ["Shared/file.bin"] },
            { "id": "second", "title": "Second", "paths": ["Shared"] }
          ]
        }
        """);

        var inspection = new PackageInspector().Inspect(package.Path, manifest);

        Assert.Equal(1, inspection.Find("first")!.FileCount);
        Assert.Equal(0, inspection.Find("second")!.FileCount);
        Assert.Equal(0, inspection.UnmatchedFiles);
    }

    [Fact]
    public async Task LayoutAppliesIsFalseWhenDetectPatternsMiss()
    {
        var manifest = await LoadTestManifestAsync();
        using var package = new TempDir();
        package.WriteBytes("Packages/Apps/AMD Link/amdlink.exe", new byte[1]);

        var inspection = new PackageInspector().Inspect(package.Path, manifest);

        Assert.False(inspection.LayoutApplies);
        Assert.Equal(1, inspection.TotalFiles);
    }

    [Fact]
    public async Task EmptyDetectAnyMeansAlwaysApplicable()
    {
        var manifest = await ManifestLoader.LoadFromJsonAsync("""{ "layout": "any" }""");
        using var package = new TempDir();
        package.WriteBytes("whatever.bin", new byte[1]);

        var inspection = new PackageInspector().Inspect(package.Path, manifest);

        Assert.True(inspection.LayoutApplies);
    }

    [Fact]
    public void MissingDirectoryThrows()
    {
        using var package = new TempDir();
        var manifest = new ComponentManifest { Layout = "x" };
        Assert.Throws<DirectoryNotFoundException>(() =>
            new PackageInspector().Inspect(package.Combine("does-not-exist"), manifest));
    }
}
