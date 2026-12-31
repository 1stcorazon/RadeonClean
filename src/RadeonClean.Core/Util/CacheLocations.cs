namespace RadeonClean.Core.Util;

/// <summary>
/// Picks where RadeonClean keeps its files. RadeonClean ships as a portable zip: when the
/// program folder is writable, downloads, extracted drivers and staging folders live in a
/// "cache" folder right next to the executable, and created installer files go to an "output"
/// folder there too. If the program folder cannot be written to (for example Program Files),
/// both folders fall back to %LOCALAPPDATA%\RadeonClean.
/// </summary>
public static class CacheLocations
{
    public const string PortableFolderName = "cache";
    public const string OutputFolderName = "output";

    public static string Resolve(string appDirectory, string fallbackRoot)
    {
        if (!string.IsNullOrWhiteSpace(appDirectory))
        {
            try
            {
                var portable = Path.Combine(Path.GetFullPath(appDirectory), PortableFolderName);
                Directory.CreateDirectory(portable);

                // Creating the folder is not enough on locked-down locations; probe an actual write.
                var probe = Path.Combine(portable, ".write-test-" + Guid.NewGuid().ToString("N"));
                try
                {
                    using (File.Create(probe))
                    {
                    }

                    return portable;
                }
                finally
                {
                    try
                    {
                        if (File.Exists(probe))
                        {
                            File.Delete(probe);
                        }
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
            }
        }

        return fallbackRoot;
    }

    /// <summary>
    /// Directory for created installer files. In portable mode this is the "output" folder next
    /// to the executable (a sibling of "cache"); with the %LOCALAPPDATA% cache fallback it is
    /// the "output" folder inside that fallback root.
    /// </summary>
    public static string ResolveOutputDirectory(string appDirectory, string cacheRoot, string fallbackRoot)
    {
        if (!string.IsNullOrWhiteSpace(appDirectory) && !string.IsNullOrWhiteSpace(cacheRoot))
        {
            try
            {
                var appFull = Path.GetFullPath(appDirectory).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var cacheFull = Path.GetFullPath(cacheRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                var portableCache = Path.Combine(appFull, PortableFolderName);
                if (string.Equals(cacheFull, portableCache, StringComparison.OrdinalIgnoreCase))
                {
                    return Path.Combine(appFull, OutputFolderName);
                }
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or IOException)
            {
            }
        }

        var root = string.IsNullOrWhiteSpace(cacheRoot) ? fallbackRoot : cacheRoot;
        return Path.Combine(Path.GetFullPath(root), OutputFolderName);
    }
}
