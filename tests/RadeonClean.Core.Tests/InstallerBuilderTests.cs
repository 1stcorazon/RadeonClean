using System.Diagnostics;
using System.Text;
using RadeonClean.Core.Models;
using RadeonClean.Core.Packaging;

namespace RadeonClean.Core.Tests;

public class InstallerBuilderTests
{
    /// <summary>Fake 7-Zip process: records arguments and writes a dummy archive when asked to add.</summary>
    private sealed class FakeSevenZipProcessRunner : IProcessRunner
    {
        public List<string> Arguments { get; } = [];
        public string? ArchiveWorkingDirectory { get; private set; }
        public string[] StagedFiles { get; private set; } = [];

        public Task<ProcessResult> RunAsync(ProcessStartInfo startInfo, Action<string>? onOutputLine = null, CancellationToken cancellationToken = default)
        {
            Arguments.AddRange(startInfo.ArgumentList);
            if (startInfo.ArgumentList.Count > 0 && startInfo.ArgumentList[0] == "a")
            {
                ArchiveWorkingDirectory = startInfo.WorkingDirectory;
                StagedFiles = Directory.GetFiles(startInfo.WorkingDirectory, "*", SearchOption.AllDirectories)
                    .Select(p => Path.GetRelativePath(startInfo.WorkingDirectory, p).Replace('\\', '/'))
                    .OrderBy(p => p, StringComparer.Ordinal)
                    .ToArray();
                var archivePath = startInfo.ArgumentList[2];
                File.WriteAllBytes(archivePath, Encoding.ASCII.GetBytes("FAKE-7Z-ARCHIVE"));
                onOutputLine?.Invoke(" 50%");
                onOutputLine?.Invoke("100%");
            }

            return Task.FromResult(new ProcessResult(0, "ok", ""));
        }
    }

    private static SevenZipOptions FakeOptions(TempDir temp) => new()
    {
        SevenZipExePath = temp.WriteBytes("7zr.exe", [0x4D, 0x5A]),
        SfxModulePath = temp.WriteBytes("7zSD.sfx", Encoding.ASCII.GetBytes("SFX-MODULE")),
    };

    [Fact]
    public async Task BuildStagesKeptFilesCreatesSfxAndCleansWorkingDirectory()
    {
        using var temp = new TempDir();
        using var package = PackageInspectionTests.CreateSyntheticPackage();
        var manifest = await PackageInspectionTests.LoadTestManifestAsync();
        var fakeProcess = new FakeSevenZipProcessRunner();
        var builder = new InstallerBuilder(new SevenZipRunner(fakeProcess));
        var workRoot = temp.Combine("work");
        Directory.CreateDirectory(workRoot);
        var outputPath = temp.Combine(@"out\RadeonClean_AMD_Setup.exe");
        var progress = new RecordingProgress<BuildProgress>();

        var result = await builder.BuildAsync(new BuildRequest
        {
            Manifest = manifest,
            SourceDirectory = package.Path,
            OutputExePath = outputPath,
            SevenZip = FakeOptions(temp),
            Selection = new ComponentSelection
            {
                ExcludedComponentIds = new HashSet<string>(["amd-link", "telemetry"]),
                EnabledTweakIds = new HashSet<string>(["disable-crash-defender"]),
            },
            Sfx = new SfxConfig { Title = "RadeonClean test build" },
            CompressionLevel = 7,
            WorkingDirectoryRoot = workRoot,
        }, progress);

        // Output = SFX module + config + fake archive
        var expectedSfx = Encoding.ASCII.GetBytes("SFX-MODULE");
        var configBytes = Encoding.UTF8.GetBytes(new SfxConfig { Title = "RadeonClean test build" }.BuildConfigText());
        var expectedArchive = Encoding.ASCII.GetBytes("FAKE-7Z-ARCHIVE");
        var actual = await File.ReadAllBytesAsync(outputPath);
        Assert.Equal(expectedSfx, actual[..expectedSfx.Length]);
        Assert.Equal(configBytes, actual[expectedSfx.Length..(expectedSfx.Length + configBytes.Length)]);
        Assert.Equal(expectedArchive, actual[(expectedSfx.Length + configBytes.Length)..]);

        // Result metadata
        Assert.Equal(Path.GetFullPath(outputPath), result.OutputPath);
        Assert.Equal(actual.Length, result.OutputBytes);
        Assert.Equal(await RadeonClean.Core.Util.Hashing.ComputeSha256Async(outputPath), result.OutputSha256);
        Assert.Equal(3, result.Plan.FilesRemoved);
        Assert.Single(result.Plan.EnabledTweaks);

        // What 7-Zip was asked to archive
        Assert.Equal(["Config/settings.ini", "Packages/Drivers/Audio/amdhda.sys", "Packages/Drivers/Display/amdkmdag.sys", "Packages/Drivers/Display/amdkmdap.sys", "Setup.exe"], fakeProcess.StagedFiles);
        Assert.Contains("-mx=7", fakeProcess.Arguments);
        Assert.Contains("-t7z", fakeProcess.Arguments);
        Assert.Contains("-bsp1", fakeProcess.Arguments);
        Assert.NotNull(fakeProcess.ArchiveWorkingDirectory);

        // The per-build working directory was removed
        var buildParent = Path.Combine(workRoot, "RadeonClean");
        Assert.True(!Directory.Exists(buildParent) || Directory.GetDirectories(buildParent).Length == 0);

        // Progress reached completion
        Assert.Equal(BuildStage.Completed, progress.Values[^1].Stage);
    }

    [Fact]
    public async Task BuildRejectsInvalidPlan()
    {
        using var temp = new TempDir();
        using var package = PackageInspectionTests.CreateSyntheticPackage();
        var manifest = await PackageInspectionTests.LoadTestManifestAsync();
        var builder = new InstallerBuilder(new SevenZipRunner(new FakeSevenZipProcessRunner()));

        var ex = await Assert.ThrowsAsync<BuildFailedException>(() => builder.BuildAsync(new BuildRequest
        {
            Manifest = manifest,
            SourceDirectory = package.Path,
            OutputExePath = temp.Combine("out.exe"),
            SevenZip = FakeOptions(temp),
            Selection = new ComponentSelection { ExcludedComponentIds = new HashSet<string>(["display-driver"]) },
        }));

        Assert.Contains(ex.Issues, i => i.Code == "required-component");
        Assert.False(File.Exists(temp.Combine("out.exe")));
    }

    [Fact]
    public async Task BuildRejectsManifestWhoseDetectPatternsDoNotMatch()
    {
        using var temp = new TempDir();
        using var package = new TempDir();
        package.WriteBytes("Setup.exe", new byte[1]);
        var manifest = await PackageInspectionTests.LoadTestManifestAsync();
        var builder = new InstallerBuilder(new SevenZipRunner(new FakeSevenZipProcessRunner()));

        var ex = await Assert.ThrowsAsync<BuildFailedException>(() => builder.BuildAsync(new BuildRequest
        {
            Manifest = manifest,
            SourceDirectory = package.Path,
            OutputExePath = temp.Combine("out.exe"),
            SevenZip = FakeOptions(temp),
        }));

        Assert.Contains(ex.Issues, i => i.Code == "layout-mismatch");
    }
}
