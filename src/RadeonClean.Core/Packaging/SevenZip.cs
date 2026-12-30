namespace RadeonClean.Core.Packaging;

/// <summary>Paths to the bundled 7-Zip command line tool and installer SFX module.</summary>
public sealed record SevenZipOptions
{
    public required string SevenZipExePath { get; init; }
    public required string SfxModulePath { get; init; }
}

/// <summary>Finds the unmodified 7-Zip tools fetched by <c>scripts/fetch-7zip.ps1</c>.</summary>
public static class SevenZipLocator
{
    private static readonly string[] ExeNames = ["7zr.exe", "7za.exe", "7z.exe"];

    public static SevenZipOptions? Find(params string[] searchDirectories)
    {
        var candidates = new List<string>();
        foreach (var directory in searchDirectories)
        {
            if (!string.IsNullOrWhiteSpace(directory))
            {
                candidates.Add(Path.Combine(directory, "third_party", "7zip"));
            }
        }

        candidates.Add(Path.Combine(AppContext.BaseDirectory, "third_party", "7zip"));
        candidates.Add(AppContext.BaseDirectory);

        // Walk up from the app directory so `dotnet run` finds the repo's third_party/7zip.
        DirectoryInfo? current = new(AppContext.BaseDirectory);
        for (var i = 0; i < 8 && current is not null; i++, current = current.Parent)
        {
            candidates.Add(Path.Combine(current.FullName, "third_party", "7zip"));
        }

        foreach (var directory in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var sfxPath = Path.Combine(directory, "7zSD.sfx");
            if (!File.Exists(sfxPath))
            {
                continue;
            }

            foreach (var exeName in ExeNames)
            {
                var exePath = Path.Combine(directory, exeName);
                if (File.Exists(exePath))
                {
                    return new SevenZipOptions { SevenZipExePath = exePath, SfxModulePath = sfxPath };
                }
            }
        }

        return null;
    }
}
