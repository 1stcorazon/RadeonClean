namespace RadeonClean.Core.Download;

/// <summary>
/// Decides whether an installer already present in the downloads cache can be reused.
/// Partial downloads live in "&lt;file&gt;.part" files, so a final file is complete unless it was
/// damaged externally. AMD's product pages list approximate sizes (for example 887 MB for a file
/// that is actually 957 MB), so an existing executable is accepted unless it is far smaller than
/// the listed size or does not start with an executable header.
/// </summary>
public static class DownloadCache
{
    private const long MinimumExecutableBytes = 1024 * 1024;

    public static bool IsReusableExecutable(string path, long? expectedSizeBytes = null)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return false;
        }

        long length;
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists)
            {
                return false;
            }

            length = info.Length;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }

        if (length <= MinimumExecutableBytes)
        {
            return false;
        }

        // AMD's listed size is often off by 5-10%; only reject files that are clearly incomplete
        // (less than half of the listed size).
        if (expectedSizeBytes is > 0 && length < expectedSizeBytes.Value / 2)
        {
            return false;
        }

        return HasExecutableHeader(path);
    }

    public static bool HasExecutableHeader(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            Span<byte> header = stackalloc byte[2];
            return stream.Read(header) == 2 && header[0] == (byte)'M' && header[1] == (byte)'Z';
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
