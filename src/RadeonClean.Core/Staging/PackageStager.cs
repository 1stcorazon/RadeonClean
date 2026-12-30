using RadeonClean.Core.Matching;
using RadeonClean.Core.Models;

namespace RadeonClean.Core.Staging;

public sealed record StageResult(int FilesCopied, long BytesCopied);

/// <summary>Copies a package tree into a staging folder while omitting planned removals.</summary>
public static class PackageStager
{
    public static StageResult Stage(
        string sourceDirectory,
        BuildPlan plan,
        string destinationDirectory,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceDirectory);
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);

        var sourceRoot = Path.GetFullPath(sourceDirectory);
        var destinationRoot = Path.GetFullPath(destinationDirectory);
        if (!Directory.Exists(sourceRoot))
        {
            throw new DirectoryNotFoundException($"Source directory not found: {sourceRoot}");
        }

        var excluded = new HashSet<string>(
            plan.Removals.SelectMany(r => r.RelativePaths),
            StringComparer.OrdinalIgnoreCase);

        Directory.CreateDirectory(destinationRoot);

        var filesCopied = 0;
        var bytesCopied = 0L;
        var enumerationOptions = new EnumerationOptions
        {
            RecurseSubdirectories = true,
            AttributesToSkip = 0,
            IgnoreInaccessible = false,
        };

        foreach (var fullPath in Directory.EnumerateFiles(sourceRoot, "*", enumerationOptions))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var relative = Path.GetRelativePath(sourceRoot, fullPath);
            var normalized = GlobPattern.NormalizeRelativePath(relative);
            if (excluded.Contains(normalized))
            {
                continue;
            }

            var destination = Path.Combine(destinationRoot, relative);
            var parent = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(parent))
            {
                Directory.CreateDirectory(parent);
            }

            var length = new FileInfo(fullPath).Length;
            File.Copy(fullPath, destination, overwrite: true);
            filesCopied++;
            bytesCopied += length;
        }

        return new StageResult(filesCopied, bytesCopied);
    }
}
