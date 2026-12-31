using System.Text;
using RadeonClean.Core.Packaging;

namespace RadeonClean.Core.Tests;

public class SfxIconBranderTests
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
    public void EmbedsAValidRadeonCleanIco()
    {
        var ico = SfxIconBrander.RadeonCleanIcon;

        Assert.True(ico.Length > 1000);
        Assert.Equal(0, ico[0]); // reserved
        Assert.Equal(0, ico[1]);
        Assert.Equal(1, ico[2]); // type 1 = icon
        Assert.Equal(0, ico[3]);
        var count = ico[4] | (ico[5] << 8);
        Assert.InRange(count, 1, 64);
    }

    [Fact]
    public async Task BrandsRealSfxModuleWhenToolsArePresent()
    {
        var options = SevenZipLocator.Find(RepoRoot());
        if (options is null)
        {
            return;
        }

        using var temp = new TempDir();
        var destination = temp.Combine("7zSD-branded.sfx");

        var brandedOk = SfxIconBrander.TryCreateBrandedModule(
            options.SfxModulePath, destination, SfxIconBrander.RadeonCleanIcon);

        Assert.True(brandedOk);
        var original = await File.ReadAllBytesAsync(options.SfxModulePath);
        var branded = await File.ReadAllBytesAsync(destination);
        Assert.True(branded.Length > original.Length);
        Assert.Equal("MZ"u8.ToArray(), branded[..2]);
        Assert.False(original.AsSpan().SequenceEqual(branded));
        Assert.True(File.Exists(options.SfxModulePath));
    }

    [Fact]
    public void ReturnsFalseForNonPeModule()
    {
        using var temp = new TempDir();
        var fake = temp.WriteBytes("fake.sfx", Encoding.ASCII.GetBytes("SFX-MODULE"));
        var destination = temp.Combine("out.sfx");

        var branded = SfxIconBrander.TryCreateBrandedModule(
            fake, destination, SfxIconBrander.RadeonCleanIcon);

        Assert.False(branded);
        Assert.False(File.Exists(destination));
    }
}
