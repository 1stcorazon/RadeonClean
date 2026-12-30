using RadeonClean.Core.Util;

namespace RadeonClean.Core.Tests;

public class CacheCleanupTests
{
    [Fact]
    public void MeasureCountsFilesInCacheFoldersOnly()
    {
        using var temp = new TempDir();
        temp.Write("downloads/driver.exe", "12345");
        temp.Write("downloads/driver.exe.part", "123");
        temp.Write("extract/abc/file.bin", "1234567");
        temp.Write("stage/run-1/staged.bin", "1234567890");
        temp.Write("other/keep.txt", "do not touch");

        var usage = CacheCleanup.Measure(temp.Path);

        Assert.Equal(5 + 3 + 7 + 10, usage.Bytes);
        Assert.Equal(4, usage.Files);
        Assert.True(File.Exists(temp.Combine("other/keep.txt")));
    }

    [Fact]
    public void CleanRemovesEverythingExceptPreservedStagingFolder()
    {
        using var temp = new TempDir();
        temp.Write("downloads/driver.exe", "12345");
        temp.Write("extract/abc/file.bin", "1234567");
        temp.Write("stage/run-1/old.bin", "123");
        temp.Write("stage/run-2/active.bin", "1234567890");
        temp.Write("other/keep.txt", "keep");

        var result = CacheCleanup.Clean(temp.Path, temp.Combine("stage/run-2"));

        Assert.Equal(5 + 7 + 3, result.BytesFreed);
        Assert.Equal(3, result.FilesDeleted);
        Assert.Equal(0, result.ItemsSkipped);
        Assert.False(File.Exists(temp.Combine("downloads/driver.exe")));
        Assert.False(Directory.Exists(temp.Combine("extract/abc")));
        Assert.False(File.Exists(temp.Combine("stage/run-1/old.bin")));
        Assert.True(File.Exists(temp.Combine("stage/run-2/active.bin")));
        Assert.True(File.Exists(temp.Combine("other/keep.txt")));

        var rest = CacheCleanup.Measure(temp.Path);
        Assert.Equal(10, rest.Bytes);
        Assert.Equal(1, rest.Files);

        var second = CacheCleanup.Clean(temp.Path);
        Assert.Equal(10, second.BytesFreed);
        Assert.Equal(0, CacheCleanup.Measure(temp.Path).Files);
    }

    [Fact]
    public void CleanPreservesMultipleStagingFolders()
    {
        using var temp = new TempDir();
        temp.Write("downloads/driver.exe", "12345");
        temp.Write("stage/run-1/a.bin", "123");
        temp.Write("stage/run-2/b.bin", "456");
        temp.Write("stage/run-3/c.bin", "789");

        var result = CacheCleanup.Clean(temp.Path, [temp.Combine("stage/run-1"), temp.Combine("stage/run-2")]);

        Assert.Equal(5 + 3, result.BytesFreed);
        Assert.True(Directory.Exists(temp.Combine("stage/run-1")));
        Assert.True(Directory.Exists(temp.Combine("stage/run-2")));
        Assert.False(Directory.Exists(temp.Combine("stage/run-3")));
        Assert.False(File.Exists(temp.Combine("downloads/driver.exe")));
    }

    [Fact]
    public void CleanDeletesReadOnlyFiles()
    {
        using var temp = new TempDir();
        var path = temp.Write("downloads/readonly.bin", "1234");
        File.SetAttributes(path, FileAttributes.ReadOnly);

        var result = CacheCleanup.Clean(temp.Path);

        Assert.Equal(4, result.BytesFreed);
        Assert.Equal(1, result.FilesDeleted);
        Assert.False(File.Exists(path));
    }
}
