namespace RadeonClean.Core.Util;

/// <summary>
/// Picks where RadeonClean keeps its temporary files. RadeonClean ships as a portable zip:
/// when the program folder is writable, downloads, extracted drivers and staging folders live
/// in a "cache" folder right next to the executable. If the program folder cannot be written
/// to (for example Program Files), it falls back to %LOCALAPPDATA%\RadeonClean.
/// </summary>
public static class CacheLocations
{
    public const string PortableFolderName = "cache";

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
}
