using System.Text;
using RadeonClean.Core.Packaging;

namespace RadeonClean.Core.Tests;

public class SfxTests
{
    [Fact]
    public void ConfigTextHasSfxMarkersAndQuotedValues()
    {
        var config = new SfxConfig
        {
            Title = "RadeonClean - AMD Drivers",
            BeginPrompt = "Install \"modded\" drivers?",
            RunProgram = "Setup.exe -install",
            ExtractTitle = "Extracting",
            ExtraLines = ["Progress=\"yes\"", "", "  "],
        };

        var text = config.BuildConfigText();

        Assert.StartsWith(";!@Install@!UTF-8!\n", text, StringComparison.Ordinal);
        Assert.EndsWith(";!@InstallEnd@!\n", text, StringComparison.Ordinal);
        Assert.Contains("Title=\"RadeonClean - AMD Drivers\"\n", text, StringComparison.Ordinal);
        Assert.Contains("BeginPrompt=\"Install 'modded' drivers?\"\n", text, StringComparison.Ordinal);
        Assert.Contains("ExtractTitle=\"Extracting\"\n", text, StringComparison.Ordinal);
        Assert.Contains("RunProgram=\"Setup.exe -install\"\n", text, StringComparison.Ordinal);
        Assert.Contains("Progress=\"yes\"\n", text, StringComparison.Ordinal);
        var markers = text.Split(";!@InstallEnd@!")[0];
        Assert.DoesNotContain("\n\n", markers, StringComparison.Ordinal);
    }

    [Fact]
    public void ComposeConcatenatesModuleConfigAndArchive()
    {
        var sfx = Encoding.ASCII.GetBytes("SFX-MODULE");
        var archive = new byte[] { 0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C };
        var config = new SfxConfig { Title = "T" };

        var composed = SfxPackageWriter.Compose(sfx, config.BuildConfigText(), archive);

        var configBytes = Encoding.UTF8.GetBytes(config.BuildConfigText());
        Assert.Equal(sfx.Length + configBytes.Length + archive.Length, composed.Length);
        Assert.Equal(sfx, composed[..sfx.Length]);
        Assert.Equal(configBytes, composed[sfx.Length..(sfx.Length + configBytes.Length)]);
        Assert.Equal(archive, composed[(sfx.Length + configBytes.Length)..]);
    }

    [Fact]
    public void ComposeRejectsEmptyInputs()
    {
        Assert.Throws<ArgumentException>(() => SfxPackageWriter.Compose([], "x", [1]));
        Assert.Throws<ArgumentException>(() => SfxPackageWriter.Compose([1], "x", []));
    }

    [Fact]
    public async Task WriteAsyncWritesModuleConfigArchiveAndLeavesNoTempFile()
    {
        using var temp = new TempDir();
        var sfxPath = temp.WriteBytes("7zSD.sfx", Encoding.ASCII.GetBytes("MODULE"));
        var archivePath = temp.WriteBytes("package.7z", [1, 2, 3, 4]);
        var outputPath = temp.Combine(@"out\installer.exe");
        var config = new SfxConfig { Title = "Write test" };

        await SfxPackageWriter.WriteAsync(sfxPath, archivePath, outputPath, config);

        var bytes = await File.ReadAllBytesAsync(outputPath);
        Assert.Equal(SfxPackageWriter.Compose(await File.ReadAllBytesAsync(sfxPath), config.BuildConfigText(), await File.ReadAllBytesAsync(archivePath)), bytes);
        Assert.False(File.Exists(outputPath + ".tmp"));
    }
}
