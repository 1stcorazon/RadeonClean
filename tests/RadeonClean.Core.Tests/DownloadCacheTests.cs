using RadeonClean.Core.Download;

namespace RadeonClean.Core.Tests;

public class DownloadCacheTests
{
    private const long Megabyte = 1024 * 1024;

    private static string WriteExecutableLikeFile(TempDir temp, string relative, int length, bool executableHeader = true)
    {
        var bytes = new byte[length];
        if (executableHeader)
        {
            bytes[0] = (byte)'M';
            bytes[1] = (byte)'Z';
        }

        return temp.WriteBytes(relative, bytes);
    }

    [Fact]
    public void AcceptsExistingExecutableWhenAmdPageSizeIsOff()
    {
        using var temp = new TempDir();
        // Real example: the AMD page lists 887 MB for the 26.11.2 package, but the downloaded
        // installer is 957 MB (about 8% larger than listed). The fixture keeps this small:
        // an existing 2 MB executable is reused when AMD lists 3 MB, 1.5 MB or nothing.
        var path = WriteExecutableLikeFile(temp, "downloads/driver.exe", (int)(2 * Megabyte));

        Assert.True(DownloadCache.IsReusableExecutable(path, 3 * Megabyte));
        Assert.True(DownloadCache.IsReusableExecutable(path, (long)(1.5 * Megabyte)));
        Assert.True(DownloadCache.IsReusableExecutable(path, expectedSizeBytes: null));
    }

    [Fact]
    public void RejectsFileFarSmallerThanListedSize()
    {
        using var temp = new TempDir();
        var path = WriteExecutableLikeFile(temp, "downloads/driver.exe", (int)(2 * Megabyte));

        Assert.False(DownloadCache.IsReusableExecutable(path, 5 * Megabyte));
    }

    [Fact]
    public void RejectsNonExecutableAndTinyFiles()
    {
        using var temp = new TempDir();
        var notAnExe = WriteExecutableLikeFile(temp, "downloads/bad.exe", (int)(2 * Megabyte), executableHeader: false);
        var tinyExe = WriteExecutableLikeFile(temp, "downloads/tiny.exe", 512 * 1024);

        Assert.False(DownloadCache.IsReusableExecutable(notAnExe));
        Assert.False(DownloadCache.IsReusableExecutable(tinyExe));
    }

    [Fact]
    public void RejectsMissingFile()
    {
        using var temp = new TempDir();

        Assert.False(DownloadCache.IsReusableExecutable(temp.Combine("downloads/missing.exe")));
        Assert.False(DownloadCache.HasExecutableHeader(temp.Combine("downloads/missing.exe")));
    }
}
