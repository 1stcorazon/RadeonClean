using RadeonClean.Core.Manifests;
using RadeonClean.Core.Models;
using RadeonClean.Core.Packaging;

namespace RadeonClean.Core.Tests;

/// <summary>
/// Exercises the real 7-Zip CLI when the tools were fetched with scripts/fetch-7zip.ps1.
/// The tests return early (pass) when third_party/7zip is empty, so CI without the tools
/// still works.
/// </summary>
public class SevenZipIntegrationTests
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

    private static SevenZipOptions? FindTools() => SevenZipLocator.Find(RepoRoot());

    private static TempDir CreateExamplePackage()
    {
        var package = new TempDir();
        package.WriteBytes("setup.exe", new byte[64]);
        package.WriteBytes("Example/Packages/Drivers/Display/amdkmdag.sys", new byte[2048]);
        package.WriteBytes("Example/Packages/Drivers/Audio/amdhda.sys", new byte[1024]);
        package.WriteBytes("Example/Packages/Apps/AMD Software/RadeonSoftware.exe", new byte[768]);
        package.WriteBytes("Example/Packages/Apps/Telemetry/telemetry.exe", new byte[512]);
        package.WriteBytes("Example/Packages/Apps/Telemetry/report.dll", new byte[256]);
        return package;
    }

    [Fact]
    public async Task RealSevenZipCreatesAndExtractsArchives()
    {
        var options = FindTools();
        if (options is null)
        {
            return;
        }

        using var temp = new TempDir();
        using var package = CreateExamplePackage();
        var runner = new SevenZipRunner();
        var archive = temp.Combine("roundtrip.7z");
        var extracted = temp.Combine("extracted");
        var progress = new RecordingProgress<double>();

        await runner.CreateArchiveAsync(options, package.Path, archive, compressionLevel: 1, progress);

        Assert.True(File.Exists(archive));
        Assert.True(new FileInfo(archive).Length > 0);
        Assert.NotEmpty(progress.Values);
        Assert.Equal(1.0, progress.Values[^1]);

        var extractProgress = new RecordingProgress<double>();
        await runner.ExtractAsync(options, archive, extracted, extractProgress);

        var original = await File.ReadAllBytesAsync(package.Combine("Example/Packages/Drivers/Display/amdkmdag.sys"));
        var roundTripped = await File.ReadAllBytesAsync(Path.Combine(extracted, "Example", "Packages", "Drivers", "Display", "amdkmdag.sys"));
        Assert.Equal(original, roundTripped);
        Assert.True(File.Exists(Path.Combine(extracted, "setup.exe")));
        Assert.Equal(1.0, extractProgress.Values[^1]);
    }

    [Fact]
    public async Task RealPipelineBuildsSelfExtractingInstaller()
    {
        var options = FindTools();
        if (options is null)
        {
            return;
        }

        using var temp = new TempDir();
        using var package = CreateExamplePackage();
        var manifest = await ManifestLoader.LoadFromFileAsync(Path.Combine(RepoRoot(), "manifests", "example-layout.json"));
        var builder = new InstallerBuilder(new SevenZipRunner());
        var output = temp.Combine(@"out\RadeonClean_demo_Setup.exe");

        var result = await builder.BuildAsync(new BuildRequest
        {
            Manifest = manifest,
            SourceDirectory = package.Path,
            OutputExePath = output,
            SevenZip = options,
            Selection = new ComponentSelection
            {
                ExcludedComponentIds = new HashSet<string>(["telemetry", "amd-software"]),
                EnabledTweakIds = new HashSet<string>(["telemetry-and-uep"]),
            },
            Sfx = new SfxConfig { Title = "RadeonClean integration test" },
            CompressionLevel = 1,
            WorkingDirectoryRoot = temp.Combine("work"),
        });

        var bytes = await File.ReadAllBytesAsync(output);
        var sfx = await File.ReadAllBytesAsync(options.SfxModulePath);
        Assert.True(bytes.Length > sfx.Length);
        Assert.Equal(sfx, bytes[..sfx.Length]); // output starts with the 7zSD.sfx module (MZ...)
        Assert.Equal("MZ"u8.ToArray(), bytes[..2]);
        Assert.Equal(3, result.Plan.FilesRemoved); // 2 telemetry files + 1 AMD Software exe
        Assert.Equal(512 + 256 + 768, result.Plan.BytesRemoved);
        Assert.Single(result.Plan.EnabledTweaks);
        Assert.Equal(await RadeonClean.Core.Util.Hashing.ComputeSha256Async(output), result.OutputSha256);
    }

    [Fact]
    public async Task RealPipelineBrandsSelfExtractingInstallerIcon()
    {
        var options = FindTools();
        if (options is null)
        {
            return;
        }

        using var temp = new TempDir();
        using var package = CreateExamplePackage();
        var manifest = await ManifestLoader.LoadFromFileAsync(Path.Combine(RepoRoot(), "manifests", "example-layout.json"));
        var builder = new InstallerBuilder(new SevenZipRunner());
        var output = temp.Combine(@"out\RadeonClean_branded_Setup.exe");

        await builder.BuildAsync(new BuildRequest
        {
            Manifest = manifest,
            SourceDirectory = package.Path,
            OutputExePath = output,
            SevenZip = options,
            Selection = new ComponentSelection
            {
                ExcludedComponentIds = new HashSet<string>(["telemetry"]),
            },
            Sfx = new SfxConfig { Title = "RadeonClean branding test" },
            SfxIconBytes = SfxIconBrander.RadeonCleanIcon,
            CompressionLevel = 1,
            WorkingDirectoryRoot = temp.Combine("work"),
        });

        var bytes = await File.ReadAllBytesAsync(output);
        var originalSfx = await File.ReadAllBytesAsync(options.SfxModulePath);
        Assert.True(bytes.Length > originalSfx.Length);
        Assert.Equal("MZ"u8.ToArray(), bytes[..2]);
        // The output starts with the branded copy of 7zSD.sfx, not the unbranded module.
        Assert.False(bytes.AsSpan(0, originalSfx.Length).SequenceEqual(originalSfx));
        Assert.Equal(originalSfx, await File.ReadAllBytesAsync(options.SfxModulePath));
    }
}
