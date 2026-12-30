using RadeonClean.Core.Matching;
using RadeonClean.Core.Models;

namespace RadeonClean.Core.Inspection;

/// <summary>
/// Scans an extracted driver package once and assigns every file to the first manifest
/// component whose path patterns match it. Files owned by no component are "unmatched"
/// and are always kept by the build pipeline.
/// </summary>
public sealed class PackageInspector
{
    public PackageInspection Inspect(string rootDirectory, ComponentManifest manifest)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootDirectory);
        ArgumentNullException.ThrowIfNull(manifest);

        var root = Path.GetFullPath(rootDirectory);
        if (!Directory.Exists(root))
        {
            throw new DirectoryNotFoundException($"Package directory not found: {root}");
        }

        var matchers = manifest.Components
            .Select(c => (Component: c, Patterns: c.Paths.Select(GlobPattern.Parse).ToArray()))
            .ToArray();
        var detectPatterns = manifest.DetectAny.Select(GlobPattern.Parse).ToArray();
        var accumulators = manifest.Components.ToDictionary(
            c => c.Id,
            c => new Accumulator(c),
            StringComparer.Ordinal);

        var layoutApplies = detectPatterns.Length == 0;
        var totalFiles = 0;
        var totalBytes = 0L;
        var unmatchedFiles = 0;
        var unmatchedBytes = 0L;

        var enumerationOptions = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = 0,
            IgnoreInaccessible = false,
            ReturnSpecialDirectories = false,
        };

        foreach (var fullPath in Directory.EnumerateFiles(root, "*", enumerationOptions))
        {
            var relative = GlobPattern.NormalizeRelativePath(Path.GetRelativePath(root, fullPath));
            long length;
            try
            {
                length = new FileInfo(fullPath).Length;
            }
            catch (IOException)
            {
                length = 0;
            }

            totalFiles++;
            totalBytes += length;

            if (!layoutApplies && detectPatterns.Any(p => p.MatchesNormalized(relative)))
            {
                layoutApplies = true;
            }

            var owner = FindOwner(matchers, relative);
            if (owner is null)
            {
                unmatchedFiles++;
                unmatchedBytes += length;
            }
            else
            {
                accumulators[owner].Add(relative, length);
            }
        }

        return new PackageInspection
        {
            RootPath = root,
            Manifest = manifest,
            LayoutApplies = layoutApplies,
            TotalFiles = totalFiles,
            TotalBytes = totalBytes,
            UnmatchedFiles = unmatchedFiles,
            UnmatchedBytes = unmatchedBytes,
            Components = manifest.Components.Select(c => accumulators[c.Id].ToScan()).ToArray(),
        };
    }

    private static string? FindOwner(
        (ComponentDefinition Component, GlobPattern[] Patterns)[] matchers,
        string relativePath)
    {
        foreach (var (component, patterns) in matchers)
        {
            foreach (var pattern in patterns)
            {
                if (pattern.MatchesNormalized(relativePath))
                {
                    return component.Id;
                }
            }
        }

        return null;
    }

    private sealed class Accumulator(ComponentDefinition definition)
    {
        private readonly List<string> _paths = [];

        public long Bytes { get; private set; }

        public void Add(string relativePath, long length)
        {
            _paths.Add(relativePath);
            Bytes += length;
        }

        public ComponentScan ToScan() => new()
        {
            Definition = definition,
            TotalBytes = Bytes,
            RelativePaths = _paths.ToArray(),
        };
    }
}
