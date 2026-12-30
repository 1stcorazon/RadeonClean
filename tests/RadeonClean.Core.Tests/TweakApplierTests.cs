using System.Xml.Linq;
using RadeonClean.Core.Models;
using RadeonClean.Core.Packaging;
using RadeonClean.Core.Staging;

namespace RadeonClean.Core.Tests;

public class TweakApplierTests
{
    private const string TaskXml = """
    <?xml version="1.0"?>
    <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
      <Triggers>
        <LogonTrigger>
          <Enabled>true</Enabled>
        </LogonTrigger>
      </Triggers>
      <Settings>
        <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
        <Enabled>true</Enabled>
        <Hidden>true</Hidden>
      </Settings>
    </Task>
    """;

    private static TweakDefinition TaskTweak(params string[] files) => new()
    {
        Id = "disable-task",
        Title = "Disable task",
        Action = TweakActionKind.ScheduledTaskDisable,
        Parameters = new Dictionary<string, string> { ["files"] = string.Join(';', files) },
    };

    [Fact]
    public void DisablesTaskSettingsEnabledButNotTriggerEnabled()
    {
        using var temp = new TempDir();
        var path = temp.Write("Config/AMDUpdater.xml", TaskXml);

        var results = TweakApplier.Apply(temp.Path, [TaskTweak("Config/AMDUpdater.xml")]);

        var result = Assert.Single(results);
        Assert.Equal(1, result.FilesModified);
        var document = XDocument.Load(path);
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        Assert.Equal("false", document.Root!.Element(ns + "Settings")!.Element(ns + "Enabled")!.Value);
        Assert.Equal("true", document.Root.Element(ns + "Triggers")!.Element(ns + "LogonTrigger")!.Element(ns + "Enabled")!.Value);
    }

    [Fact]
    public void TaskFileDeclaringUtf16ButStoredAsAsciiIsStillDisabled()
    {
        using var temp = new TempDir();
        // AMDUWPLauncher.xml in real AMD packages declares UTF-16 while being plain ASCII bytes.
        var path = temp.Write("Config/AMDUWPLauncher.xml", """
        <?xml version="1.0" encoding="UTF-16"?>
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <Triggers>
            <LogonTrigger>
              <Enabled>true</Enabled>
            </LogonTrigger>
          </Triggers>
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <Enabled>true</Enabled>
            <Hidden>true</Hidden>
          </Settings>
        </Task>
        """);

        var results = TweakApplier.Apply(temp.Path, [TaskTweak("Config/AMDUWPLauncher.xml")]);

        Assert.Equal(1, Assert.Single(results).FilesModified);
        var document = XDocument.Load(path);
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        Assert.Equal("false", document.Root!.Element(ns + "Settings")!.Element(ns + "Enabled")!.Value);
        Assert.Equal("true", document.Root.Element(ns + "Triggers")!.Element(ns + "LogonTrigger")!.Element(ns + "Enabled")!.Value);
    }

    [Fact]
    public void InsertsEnabledFalseBeforeHiddenWhenMissing()
    {
        using var temp = new TempDir();
        var path = temp.Write("Config/task.xml", """
        <?xml version="1.0"?>
        <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
          <Settings>
            <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
            <Hidden>true</Hidden>
          </Settings>
        </Task>
        """);

        var results = TweakApplier.Apply(temp.Path, [TaskTweak("Config/task.xml")]);

        Assert.Equal(1, Assert.Single(results).FilesModified);
        var document = XDocument.Load(path);
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        var settings = document.Root!.Element(ns + "Settings")!;
        Assert.Equal("false", settings.Element(ns + "Enabled")!.Value);
        var names = settings.Elements().Select(e => e.Name.LocalName).ToArray();
        Assert.True(Array.IndexOf(names, "Enabled") < Array.IndexOf(names, "Hidden"));
    }

    [Fact]
    public void MissingFilesAreSkippedAndReportedAsZeroModified()
    {
        using var temp = new TempDir();

        var results = TweakApplier.Apply(temp.Path, [TaskTweak("Config/nope.xml")]);

        Assert.Equal(0, Assert.Single(results).FilesModified);
    }

    [Fact]
    public void NotImplementedTweaksAreNotApplied()
    {
        using var temp = new TempDir();
        temp.Write("Config/AMDUpdater.xml", TaskXml);
        var tweak = new TweakDefinition { Id = "later", Title = "Later" };

        Assert.Empty(TweakApplier.Apply(temp.Path, [tweak]));
    }

    [Fact]
    public void MultipleFilesInOneTweakAreAllDisabled()
    {
        using var temp = new TempDir();
        temp.Write("Config/a.xml", TaskXml);
        temp.Write("Config/b.xml", TaskXml);

        var results = TweakApplier.Apply(temp.Path, [TaskTweak("Config/a.xml", "Config/b.xml")]);

        Assert.Equal(2, Assert.Single(results).FilesModified);
    }

    [Fact]
    public async Task BuilderAppliesTweaksToStagedCopyOnly()
    {
        using var temp = new TempDir();
        using var package = new TempDir();
        package.Write("Config/task.xml", TaskXml);
        package.Write("Packages/Drivers/Display/display.sys", "display");
        var manifest = await RadeonClean.Core.Manifests.ManifestLoader.LoadFromJsonAsync("""
        {
          "layout": "tweak-test",
          "components": [
            { "id": "framework", "title": "Framework", "required": true, "paths": ["Config"] },
            { "id": "display", "title": "Display", "required": true, "paths": ["Packages/Drivers/Display"] }
          ],
          "tweaks": [
            { "id": "disable-task", "title": "Disable task", "defaultEnabled": true, "action": "scheduledTaskDisable",
              "parameters": { "files": "Config/task.xml" } }
          ]
        }
        """);
        using var work = new TempDir();
        var builder = new InstallerBuilder(new SevenZipRunner(new SnapshotProcessRunner()));
        var result = await builder.BuildAsync(new BuildRequest
        {
            Manifest = manifest,
            SourceDirectory = package.Path,
            OutputExePath = temp.Combine("out.exe"),
            SevenZip = new SevenZipOptions
            {
                SevenZipExePath = temp.WriteBytes("7zr.exe", [1]),
                SfxModulePath = temp.WriteBytes("7zSD.sfx", [2]),
            },
            Selection = new ComponentSelection { EnabledTweakIds = new HashSet<string>(["disable-task"]) },
            WorkingDirectoryRoot = work.Path,
        });

        Assert.Single(result.Plan.EnabledTweaks);

        // Source package is untouched.
        Assert.Contains("<Enabled>true</Enabled>", await File.ReadAllTextAsync(package.Combine("Config/task.xml")), StringComparison.Ordinal);

        // The staged copy seen by 7-Zip has the task disabled.
        var staged = await File.ReadAllTextAsync(Path.Combine(work.Path, "seen", "Config", "task.xml"));
        var document = XDocument.Parse(staged);
        XNamespace ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";
        Assert.Equal("false", document.Root!.Element(ns + "Settings")!.Element(ns + "Enabled")!.Value);
        Assert.Equal("true", document.Root.Element(ns + "Triggers")!.Element(ns + "LogonTrigger")!.Element(ns + "Enabled")!.Value);
    }

    /// <summary>Fake 7-Zip process: snapshots the staged tree and writes a dummy archive.</summary>
    private sealed class SnapshotProcessRunner : IProcessRunner
    {
        public Task<ProcessResult> RunAsync(System.Diagnostics.ProcessStartInfo startInfo, Action<string>? onOutputLine = null, CancellationToken cancellationToken = default)
        {
            if (startInfo.ArgumentList.Count > 0 && startInfo.ArgumentList[0] == "a")
            {
                var staged = startInfo.WorkingDirectory;
                var seenRoot = Path.GetFullPath(Path.Combine(staged, "..", "..", "..", "seen"));
                foreach (var file in Directory.EnumerateFiles(staged, "*", SearchOption.AllDirectories))
                {
                    var target = Path.Combine(seenRoot, Path.GetRelativePath(staged, file));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(file, target, overwrite: true);
                }

                File.WriteAllBytes(startInfo.ArgumentList[2], [7, 7, 7]);
            }

            return Task.FromResult(new ProcessResult(0, string.Empty, string.Empty));
        }
    }
}
