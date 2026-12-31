using RadeonClean.Core.Util;

namespace RadeonClean.Core.Tests;

public class CacheLocationsTests
{
    [Fact]
    public void UsesCacheFolderNextToTheProgramWhenWritable()
    {
        using var temp = new TempDir();
        var fallback = temp.Combine("fallback");

        var root = CacheLocations.Resolve(temp.Path, fallback);

        Assert.Equal(Path.Combine(Path.GetFullPath(temp.Path), CacheLocations.PortableFolderName), root);
        Assert.True(Directory.Exists(root));
        Assert.Empty(Directory.GetFiles(root));
    }

    [Fact]
    public void FallsBackWhenProgramFolderCannotBeUsed()
    {
        using var temp = new TempDir();
        var notAFolder = temp.Write("RadeonClean.exe", "not a folder");
        var fallback = temp.Combine("fallback");

        var root = CacheLocations.Resolve(notAFolder, fallback);

        Assert.Equal(fallback, root);
    }

    [Fact]
    public void PutsOutputFolderNextToTheProgramInPortableMode()
    {
        using var temp = new TempDir();
        var fallback = temp.Combine("fallback");
        var cache = CacheLocations.Resolve(temp.Path, fallback);

        var output = CacheLocations.ResolveOutputDirectory(temp.Path, cache, fallback);

        Assert.Equal(Path.Combine(Path.GetFullPath(temp.Path), CacheLocations.OutputFolderName), output);
    }

    [Fact]
    public void PutsOutputFolderInTheFallbackRootWhenTheProgramFolderIsReadOnly()
    {
        using var temp = new TempDir();
        var notAFolder = temp.Write("RadeonClean.exe", "not a folder");
        var fallback = temp.Combine("fallback");
        var cache = CacheLocations.Resolve(notAFolder, fallback);

        var output = CacheLocations.ResolveOutputDirectory(notAFolder, cache, fallback);

        Assert.Equal(Path.Combine(Path.GetFullPath(fallback), CacheLocations.OutputFolderName), output);
    }
}
