using RadeonClean.Core.Inspection;
using RadeonClean.Core.Models;
using RadeonClean.Core.Planning;
using RadeonClean.Core.Staging;
using RadeonClean.Core.Util;

namespace RadeonClean.Core.Packaging;

public enum BuildStage
{
    Inspecting,
    Staging,
    Archiving,
    Packaging,
    Completed,
}

public sealed record BuildProgress(BuildStage Stage, double Fraction, string Message);

public sealed record BuildRequest
{
    public required ComponentManifest Manifest { get; init; }
    public required string SourceDirectory { get; init; }
    public required string OutputExePath { get; init; }
    public required SevenZipOptions SevenZip { get; init; }
    public ComponentSelection Selection { get; init; } = ComponentSelection.Empty;
    public SfxConfig Sfx { get; init; } = new();
    public int CompressionLevel { get; init; } = 5;

    /// <summary>Overrides the temp root (tests / custom scratch location).</summary>
    public string? WorkingDirectoryRoot { get; init; }
}

public sealed record BuildResult
{
    public required string OutputPath { get; init; }
    public long OutputBytes { get; init; }
    public required string OutputSha256 { get; init; }
    public required BuildPlan Plan { get; init; }
    public required PackageInspection Inspection { get; init; }
}

public sealed class BuildFailedException(IReadOnlyList<PlanIssue> issues)
    : Exception("Build plan contains errors: " +
        string.Join("; ", issues.Where(i => i.Severity == PlanSeverity.Error).Select(i => i.Message)))
{
    public IReadOnlyList<PlanIssue> Issues { get; } = issues;
}

/// <summary>
/// End-to-end build: inspect → plan → stage kept files → 7z archive → SFX installer.
/// </summary>
public sealed class InstallerBuilder(SevenZipRunner sevenZip)
{
    private readonly SevenZipRunner _sevenZip = sevenZip ?? throw new ArgumentNullException(nameof(sevenZip));

    public async Task<BuildResult> BuildAsync(
        BuildRequest request,
        IProgress<BuildProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        progress?.Report(new BuildProgress(BuildStage.Inspecting, 0, "Inspecting package layout"));
        var inspection = new PackageInspector().Inspect(request.SourceDirectory, request.Manifest);
        if (!inspection.LayoutApplies)
        {
            throw new BuildFailedException([
                new PlanIssue(PlanSeverity.Error, "layout-mismatch",
                    $"Manifest '{request.Manifest.Layout}' does not match this package (DetectAny patterns did not match)."),
            ]);
        }

        var planResult = new BuildPlanner().Plan(inspection, request.Selection);
        if (!planResult.Succeeded || planResult.Plan is null)
        {
            throw new BuildFailedException(planResult.Issues);
        }

        var plan = planResult.Plan;
        var workRoot = Path.Combine(
            request.WorkingDirectoryRoot ?? Path.GetTempPath(),
            "RadeonClean",
            "build-" + Guid.NewGuid().ToString("N"));
        var stageDirectory = Path.Combine(workRoot, "stage");
        var archivePath = Path.Combine(workRoot, "package.7z");

        try
        {
            progress?.Report(new BuildProgress(BuildStage.Staging, 0, "Staging driver files"));
            var staged = await Task.Run(
                () => PackageStager.Stage(inspection.RootPath, plan, stageDirectory, cancellationToken),
                cancellationToken).ConfigureAwait(false);
            var patchResults = ManifestPatcher.Patch(stageDirectory, plan.ManifestFilters);
            var tweakResults = TweakApplier.Apply(stageDirectory, plan.EnabledTweaks);
            var extras = string.Empty;
            if (patchResults.Count > 0)
            {
                extras += $" Updated {patchResults.Count} installer manifest file(s).";
            }

            if (tweakResults.Count > 0)
            {
                extras += $" Applied {tweakResults.Count} tweak(s), {tweakResults.Sum(t => t.FilesModified)} file(s) modified.";
            }

            progress?.Report(new BuildProgress(
                BuildStage.Staging, 1,
                $"Staged {staged.FilesCopied:N0} files ({FormatBytes(staged.BytesCopied)}).{extras}"));

            progress?.Report(new BuildProgress(BuildStage.Archiving, 0, "Creating 7z archive"));
            var archiveProgress = new Progress<double>(p =>
                progress?.Report(new BuildProgress(BuildStage.Archiving, p, "Creating 7z archive")));
            await _sevenZip.CreateArchiveAsync(
                request.SevenZip, stageDirectory, archivePath, request.CompressionLevel, archiveProgress, cancellationToken)
                .ConfigureAwait(false);

            progress?.Report(new BuildProgress(BuildStage.Packaging, 0, "Writing self-extracting installer"));
            var outputPath = Path.GetFullPath(request.OutputExePath);
            await SfxPackageWriter.WriteAsync(
                request.SevenZip.SfxModulePath, archivePath, outputPath, request.Sfx, cancellationToken)
                .ConfigureAwait(false);

            var outputInfo = new FileInfo(outputPath);
            var sha256 = await Hashing.ComputeSha256Async(outputPath, cancellationToken).ConfigureAwait(false);
            progress?.Report(new BuildProgress(BuildStage.Completed, 1, "Done"));
            return new BuildResult
            {
                OutputPath = outputPath,
                OutputBytes = outputInfo.Length,
                OutputSha256 = sha256,
                Plan = plan,
                Inspection = inspection,
            };
        }
        finally
        {
            TryDeleteDirectory(workRoot);
        }
    }

    public static string FormatBytes(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0 ? $"{bytes:N0} B" : $"{value:0.##} {units[unit]}";
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
