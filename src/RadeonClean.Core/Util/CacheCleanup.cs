namespace RadeonClean.Core.Util;

/// <summary>Size and file count of the RadeonClean cache folders.</summary>
public sealed record CacheUsage(long Bytes, int Files);

/// <summary>Outcome of a cache cleanup run.</summary>
public sealed record CleanupResult(long BytesFreed, int FilesDeleted, int ItemsSkipped);

/// <summary>
/// Measures and deletes RadeonClean's temporary files in the cache root chosen by
/// <see cref="CacheLocations"/> (portable "cache" folder next to the program, or the
/// %LOCALAPPDATA%\RadeonClean fallback): downloads, extract and stage. The user's created
/// installer files live elsewhere and are never touched. A staging folder that is still in use
/// by AMD Setup can be preserved.
/// </summary>
public static class CacheCleanup
{
    private static readonly string[] CacheFolders = ["downloads", "extract", "stage"];

    public static CacheUsage Measure(string root)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            return new CacheUsage(0, 0);
        }

        long bytes = 0;
        var files = 0;
        foreach (var folder in CacheFolders)
        {
            var directory = Path.Combine(root, folder);
            if (!Directory.Exists(directory))
            {
                continue;
            }

            foreach (var file in EnumerateFilesSafe(directory))
            {
                try
                {
                    bytes += new FileInfo(file).Length;
                    files++;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                }
            }
        }

        return new CacheUsage(bytes, files);
    }

    public static CleanupResult Clean(string root, string? preserveDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root))
        {
            return new CleanupResult(0, 0, 0);
        }

        var preserve = string.IsNullOrWhiteSpace(preserveDirectory)
            ? null
            : Path.GetFullPath(preserveDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        long bytesFreed = 0;
        var filesDeleted = 0;
        var itemsSkipped = 0;

        foreach (var folder in CacheFolders)
        {
            var directory = Path.Combine(root, folder);
            if (!Directory.Exists(directory))
            {
                continue;
            }

            string[] entries;
            try
            {
                entries = Directory.GetFileSystemEntries(directory);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                itemsSkipped++;
                continue;
            }

            foreach (var entry in entries)
            {
                DeleteEntry(entry, preserve, ref bytesFreed, ref filesDeleted, ref itemsSkipped);
            }
        }

        return new CleanupResult(bytesFreed, filesDeleted, itemsSkipped);
    }

    private static bool IsPreserved(string path, string? preserve)
    {
        if (preserve is null)
        {
            return false;
        }

        var full = Path.GetFullPath(path);
        return full.Equals(preserve, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(preserve + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static void DeleteEntry(string path, string? preserve, ref long bytesFreed, ref int filesDeleted, ref int itemsSkipped)
    {
        if (IsPreserved(path, preserve))
        {
            return;
        }

        if (Directory.Exists(path))
        {
            string[] children;
            try
            {
                children = Directory.GetFileSystemEntries(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                itemsSkipped++;
                return;
            }

            foreach (var child in children)
            {
                DeleteEntry(child, preserve, ref bytesFreed, ref filesDeleted, ref itemsSkipped);
            }

            try
            {
                if (Directory.GetFileSystemEntries(path).Length == 0)
                {
                    Directory.Delete(path);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                itemsSkipped++;
            }

            return;
        }

        try
        {
            var length = new FileInfo(path).Length;
            File.SetAttributes(path, FileAttributes.Normal);
            File.Delete(path);
            bytesFreed += length;
            filesDeleted++;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            itemsSkipped++;
        }
    }

    private static IEnumerable<string> EnumerateFilesSafe(string directory)
    {
        var pending = new Stack<string>();
        pending.Push(directory);
        while (pending.Count > 0)
        {
            var current = pending.Pop();
            string[] files;
            string[] subdirectories;
            try
            {
                files = Directory.GetFiles(current);
                subdirectories = Directory.GetDirectories(current);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            foreach (var file in files)
            {
                yield return file;
            }

            foreach (var subdirectory in subdirectories)
            {
                pending.Push(subdirectory);
            }
        }
    }
}
