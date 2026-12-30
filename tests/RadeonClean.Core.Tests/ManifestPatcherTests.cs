using System.Text.Json;
using RadeonClean.Core.Models;
using RadeonClean.Core.Packaging;
using RadeonClean.Core.Staging;

namespace RadeonClean.Core.Tests;

public class ManifestPatcherTests
{
    private const string ManifestJson = """
    {
      "Packages": {
        "Package": [
          { "Info": { "productName": "Display", "url": "Drivers\\Display\\WT6A_INF\\U0206916.INF" } },
          { "Info": { "productName": "HDMI Audio", "url": "Drivers\\Audio\\hdmi\\WT64A\\AtihdWT6.INF" } },
          { "Info": { "productName": "UEP", "url": "Apps\\AUEP64\\AUEP64.msi" } },
          { "Info": { "productName": "SDK", "url": "Apps\\RyzenMasterSDK\\RyzenMasterSDK.msi" } }
        ]
      }
    }
    """;

    private static PlannedManifestFilter Filter(string prefix, string file = "Config/InstallManifest.json") => new()
    {
        ComponentId = "test",
        Filter = new ManifestEntryFilter
        {
            File = file,
            ArrayPath = "Packages.Package",
            Field = "Info.url",
            Prefix = prefix,
        },
    };

    [Fact]
    public async Task RemovesMatchingEntriesAndKeepsTheRest()
    {
        using var temp = new TempDir();
        var path = temp.Write("Config/InstallManifest.json", ManifestJson);

        var results = ManifestPatcher.Patch(temp.Path, [Filter(@"Drivers\Audio"), Filter(@"Apps\AUEP64")]);

        var patch = Assert.Single(results);
        Assert.Equal("Config/InstallManifest.json", patch.File);
        Assert.Equal(2, patch.EntriesRemoved);
        var text = await File.ReadAllTextAsync(path);
        Assert.DoesNotContain("HDMI Audio", text, StringComparison.Ordinal);
        Assert.DoesNotContain("AUEP64", text, StringComparison.Ordinal);
        Assert.Contains("Display", text, StringComparison.Ordinal);
        Assert.Contains("RyzenMasterSDK", text, StringComparison.Ordinal);
        using var document = JsonDocument.Parse(text);
        Assert.Equal(2, document.RootElement.GetProperty("Packages").GetProperty("Package").GetArrayLength());
    }

    [Fact]
    public void PrefixMatchIsCaseInsensitive()
    {
        using var temp = new TempDir();
        temp.Write("Config/InstallManifest.json", ManifestJson);

        var results = ManifestPatcher.Patch(temp.Path, [Filter(@"apps\auep64")]);

        Assert.Equal(1, Assert.Single(results).EntriesRemoved);
    }

    [Fact]
    public void MissingFileOrNoMatchLeavesEverythingUntouched()
    {
        using var temp = new TempDir();
        var path = temp.Write("Config/InstallManifest.json", ManifestJson);

        Assert.Empty(ManifestPatcher.Patch(temp.Path, [Filter(@"Drivers\Nope")]));
        Assert.Empty(ManifestPatcher.Patch(temp.Path, [Filter(@"Drivers\Audio", "Config/DoesNotExist.json")]));
        Assert.Contains("HDMI Audio", File.ReadAllText(path), StringComparison.Ordinal);
    }

    [Fact]
    public void InvalidJsonIsLeftUntouched()
    {
        using var temp = new TempDir();
        var path = temp.Write("Config/InstallManifest.json", "{ not json");

        Assert.Empty(ManifestPatcher.Patch(temp.Path, [Filter(@"Drivers\Audio")]));
        Assert.Equal("{ not json", File.ReadAllText(path));
    }

    [Fact]
    public void EmptyFilterListDoesNothing()
    {
        using var temp = new TempDir();
        var path = temp.Write("Config/InstallManifest.json", ManifestJson);

        Assert.Empty(ManifestPatcher.Patch(temp.Path, []));
        Assert.Equal(ManifestJson, File.ReadAllText(path));
    }

    [Fact]
    public async Task BuilderAppliesManifestFiltersToStagedCopiesOnly()
    {
        using var temp = new TempDir();
        using var package = new TempDir();
        package.Write("Config/InstallManifest.json", ManifestJson);
        package.Write("Packages/Drivers/Display/display.sys", "display");
        package.Write("Packages/Apps/AUEP64/AUEP64.msi", "uep");
        var manifest = await RadeonClean.Core.Manifests.ManifestLoader.LoadFromJsonAsync("""
        {
          "layout": "filter-test",
          "components": [
            { "id": "framework", "title": "Framework", "required": true, "paths": ["Config"] },
            { "id": "display", "title": "Display", "required": true, "paths": ["Packages/Drivers/Display"] },
            { "id": "uep", "title": "UEP", "paths": ["Packages/Apps/AUEP64"],
              "manifestFilters": [ { "file": "Config/InstallManifest.json", "arrayPath": "Packages.Package", "field": "Info.url", "prefix": "Apps\\AUEP64" } ] }
          ]
        }
        """);
        var inspection = new RadeonClean.Core.Inspection.PackageInspector().Inspect(package.Path, manifest);
        var plan = new RadeonClean.Core.Planning.BuildPlanner().Plan(inspection, new ComponentSelection
        {
            ExcludedComponentIds = new HashSet<string>(["uep"]),
        }).Plan!;
        Assert.Single(plan.ManifestFilters);

        using var work = new TempDir();
        var builder = new InstallerBuilder(new SevenZipRunner(new FakePackageProcessRunner()));
        await builder.BuildAsync(new BuildRequest
        {
            Manifest = manifest,
            SourceDirectory = package.Path,
            OutputExePath = temp.Combine("out.exe"),
            SevenZip = new SevenZipOptions
            {
                SevenZipExePath = temp.WriteBytes("7zr.exe", [1]),
                SfxModulePath = temp.WriteBytes("7zSD.sfx", [2]),
            },
            Selection = new ComponentSelection { ExcludedComponentIds = new HashSet<string>(["uep"]) },
            WorkingDirectoryRoot = work.Path,
        });

        // The source package must not be modified by the build.
        Assert.Contains("AUEP64", await File.ReadAllTextAsync(package.Combine("Config/InstallManifest.json")), StringComparison.Ordinal);
        // The staged manifest seen by 7-Zip must no longer reference the removed component.
        var stagedManifest = await File.ReadAllTextAsync(Path.Combine(work.Path, "seen", "Config", "InstallManifest.json"));
        Assert.DoesNotContain("AUEP64", stagedManifest, StringComparison.Ordinal);
        Assert.Contains("HDMI Audio", stagedManifest, StringComparison.Ordinal);
    }

    /// <summary>Fake 7-Zip process: snapshots the staged tree and writes a dummy archive.</summary>
    private sealed class FakePackageProcessRunner : IProcessRunner
    {
        public Task<ProcessResult> RunAsync(System.Diagnostics.ProcessStartInfo startInfo, Action<string>? onOutputLine = null, CancellationToken cancellationToken = default)
        {
            if (startInfo.ArgumentList.Count > 0 && startInfo.ArgumentList[0] == "a")
            {
                var staged = startInfo.WorkingDirectory;
                var seenRoot = Path.GetFullPath(Path.Combine(staged, "..", "..", "..", "seen"));
                foreach (var file in Directory.EnumerateFiles(staged, "*", SearchOption.AllDirectories))
                {
                    var relative = Path.GetRelativePath(staged, file);
                    var target = Path.Combine(seenRoot, relative);
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(file, target, overwrite: true);
                }

                File.WriteAllBytes(startInfo.ArgumentList[2], [7, 7, 7]);
            }

            return Task.FromResult(new ProcessResult(0, string.Empty, string.Empty));
        }
    }
}
