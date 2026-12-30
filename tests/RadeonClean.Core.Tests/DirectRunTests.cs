using System.Xml.Linq;
using RadeonClean.Core.Models;
using RadeonClean.Core.Packaging;

namespace RadeonClean.Core.Tests;

public class DirectRunTests
{
    private const string TaskXml = """
    <?xml version="1.0"?>
    <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
      <Settings>
        <Enabled>true</Enabled>
      </Settings>
    </Task>
    """;

    private const string ManifestJson = """
    {
      "layout": "direct-run-test",
      "components": [
        { "id": "framework", "title": "Framework", "required": true, "paths": ["Config", "Setup.exe"] },
        { "id": "display", "title": "Display", "required": true, "paths": ["Packages/Drivers/Display"] },
        { "id": "uep", "title": "UEP", "paths": ["Packages/Apps/AUEP64"],
          "manifestFilters": [ { "file": "Config/InstallManifest.json", "arrayPath": "Packages.Package", "field": "Info.url", "prefix": "Apps\\AUEP64" } ] }
      ],
      "tweaks": [
        { "id": "disable-task", "title": "Disable task", "defaultEnabled": true, "action": "scheduledTaskDisable",
          "parameters": { "files": "Config/AMDUpdater.xml" } }
      ]
    }
    """;

    private const string InstallManifestJson = """
    {
      "Packages": { "Package": [
        { "Info": { "url": "Drivers\\Display\\WT6A_INF\\U0206916.INF" } },
        { "Info": { "url": "Apps\\AUEP64\\AUEP64.msi" } }
      ] }
    }
    """;

    private static TempDir CreateSyntheticPackage()
    {
        var package = new TempDir();
        package.WriteBytes("Setup.exe", new byte[16]);
        package.Write("Packages/Drivers/Display/display.sys", "display");
        package.Write("Packages/Apps/AUEP64/AUEP64.msi", "uep");
        package.Write("Config/InstallManifest.json", InstallManifestJson);
        package.Write("Config/AMDUpdater.xml", TaskXml);
        return package;
    }

    [Fact]
    public async Task PrepareDirectRunStagesTrimmedFolderWithoutSevenZip()
    {
        using var package = CreateSyntheticPackage();
        using var work = new TempDir();
        var manifest = await RadeonClean.Core.Manifests.ManifestLoader.LoadFromJsonAsync(ManifestJson);
        // No SevenZipRunner tools are needed on this path.
        var builder = new InstallerBuilder(new SevenZipRunner());
        var staging = work.Combine("stage");
        var progress = new RecordingProgress<BuildProgress>();

        var prep = await builder.PrepareDirectRunAsync(new DirectRunRequest
        {
            Manifest = manifest,
            SourceDirectory = package.Path,
            StagingDirectory = staging,
            Selection = new ComponentSelection
            {
                ExcludedComponentIds = new HashSet<string>(["uep"]),
                EnabledTweakIds = new HashSet<string>(["disable-task"]),
            },
        }, progress);

        Assert.Equal(Path.GetFullPath(staging), prep.StagingDirectory);
        Assert.Equal(Path.Combine(Path.GetFullPath(staging), "Setup.exe"), prep.SetupExecutablePath);
        Assert.True(File.Exists(prep.SetupExecutablePath));
        Assert.True(File.Exists(Path.Combine(staging, "Packages", "Drivers", "Display", "display.sys")));
        Assert.False(Directory.Exists(Path.Combine(staging, "Packages", "Apps", "AUEP64")));
        Assert.Equal(1, prep.Plan.FilesRemoved);

        // Staged manifest has the UEP entry stripped, the source package is untouched.
        Assert.DoesNotContain("AUEP64", await File.ReadAllTextAsync(Path.Combine(staging, "Config", "InstallManifest.json")), StringComparison.Ordinal);
        Assert.Contains("AUEP64", await File.ReadAllTextAsync(Path.Combine(package.Path, "Config", "InstallManifest.json")), StringComparison.Ordinal);

        // Tweak applied to the staged task XML only.
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        var stagedTask = XDocument.Load(Path.Combine(staging, "Config", "AMDUpdater.xml"));
        Assert.Equal("false", stagedTask.Root!.Element(ns + "Settings")!.Element(ns + "Enabled")!.Value);
        Assert.Contains("<Enabled>true</Enabled>", await File.ReadAllTextAsync(Path.Combine(package.Path, "Config", "AMDUpdater.xml")), StringComparison.Ordinal);

        // No archive or SFX was created in the staging folder.
        Assert.False(File.Exists(Path.Combine(staging, "package.7z")));
        Assert.Equal(BuildStage.Completed, progress.Values[^1].Stage);
    }

    [Fact]
    public async Task PrepareDirectRunFailsWhenStagedPackageHasNoSetupExe()
    {
        using var package = new TempDir();
        package.Write("Packages/Drivers/Display/display.sys", "display");
        using var work = new TempDir();
        var manifest = await RadeonClean.Core.Manifests.ManifestLoader.LoadFromJsonAsync("""
        {
          "layout": "no-setup",
          "components": [ { "id": "display", "title": "Display", "required": true, "paths": ["Packages/Drivers/Display"] } ]
        }
        """);
        var builder = new InstallerBuilder(new SevenZipRunner());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => builder.PrepareDirectRunAsync(new DirectRunRequest
        {
            Manifest = manifest,
            SourceDirectory = package.Path,
            StagingDirectory = work.Combine("stage"),
        }));

        Assert.Contains("no Setup.exe", ex.Message, StringComparison.OrdinalIgnoreCase);
    }
}
