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

    /// <summary>
    /// Optional .ico file bytes used to replace the SFX wrapper's icon resources with the app's
    /// own icon (RadeonClean's Open Bowl RC logo). The bundled 7zSD.sfx stays unmodified.
    /// </summary>
    public byte[]? SfxIconBytes { get; init; }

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

/// <summary>
/// Request for the fast path: stage the trimmed package into a persistent folder, ready to be
/// launched directly with its own Setup.exe. No 7-Zip archive or SFX is created.
/// </summary>
public sealed record DirectRunRequest
{
    public required ComponentManifest Manifest { get; init; }
    public required string SourceDirectory { get; init; }
    public required string StagingDirectory { get; init; }
    public ComponentSelection Selection { get; init; } = ComponentSelection.Empty;
}

public sealed record DirectRunPreparation
{
    public required string StagingDirectory { get; init; }
    public required string SetupExecutablePath { get; init; }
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
/// End-to-end build: inspect → plan → stage kept files → patch vendor manifests → apply tweaks.
/// Two outputs are supported: a full self-extracting installer (7z + SFX) or a prepared staging
/// folder that can be launched directly without any recompression.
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
        var (inspection, plan) = CreatePlan(request.Manifest, request.SourceDirectory, request.Selection);

        var workRoot = Path.Combine(
            request.WorkingDirectoryRoot ?? Path.GetTempPath(),
            "RadeonClean",
            "build-" + Guid.NewGuid().ToString("N"));
        var stageDirectory = Path.Combine(workRoot, "stage");
        var archivePath = Path.Combine(workRoot, "package.7z");

        try
        {
            await StageAndConfigureAsync(
                inspection.RootPath, plan, stageDirectory, progress, cancellationToken).ConfigureAwait(false);

            progress?.Report(new BuildProgress(BuildStage.Archiving, 0, "Creating 7z archive"));
            // Forward synchronously so progress events keep their order even when the caller has a
            // SynchronizationContext (Progress<T> would post them asynchronously and reorder them).
            var archiveProgress = new DelegateProgress<double>(p =>
                progress?.Report(new BuildProgress(BuildStage.Archiving, p, "Creating 7z archive")));
            await _sevenZip.CreateArchiveAsync(
                request.SevenZip, stageDirectory, archivePath, request.CompressionLevel, archiveProgress, cancellationToken)
                .ConfigureAwait(false);

            progress?.Report(new BuildProgress(BuildStage.Packaging, 0, "Writing self-extracting installer"));
            var outputPath = Path.GetFullPath(request.OutputExePath);
            var sfxModulePath = request.SevenZip.SfxModulePath;
            if (request.SfxIconBytes is { Length: > 0 } iconBytes)
            {
                // Brand a temporary copy of the SFX module so the output exe carries the
                // RadeonClean icon; fall back to the original module if branding is unavailable.
                var brandedModulePath = Path.Combine(workRoot, "7zSD-branded.sfx");
                if (SfxIconBrander.TryCreateBrandedModule(sfxModulePath, brandedModulePath, iconBytes, cancellationToken))
                {
                    sfxModulePath = brandedModulePath;
                }
            }

            await SfxPackageWriter.WriteAsync(
                sfxModulePath, archivePath, outputPath, request.Sfx, cancellationToken)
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

    /// <summary>
    /// Fast path: copies the kept files into <see cref="DirectRunRequest.StagingDirectory"/>,
    /// applies manifest filters and tweaks, and returns the Setup.exe to launch. No compression,
    /// no archive, no SFX module needed.
    /// </summary>
    public async Task<DirectRunPreparation> PrepareDirectRunAsync(
        DirectRunRequest request,
        IProgress<BuildProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        progress?.Report(new BuildProgress(BuildStage.Inspecting, 0, "Inspecting package layout"));
        var (inspection, plan) = CreatePlan(request.Manifest, request.SourceDirectory, request.Selection);

        var stagingDirectory = Path.GetFullPath(request.StagingDirectory);
        if (Directory.Exists(stagingDirectory))
        {
            Directory.Delete(stagingDirectory, recursive: true);
        }

        await StageAndConfigureAsync(
            inspection.RootPath, plan, stagingDirectory, progress, cancellationToken).ConfigureAwait(false);

        var setupPath = Path.Combine(stagingDirectory, "Setup.exe");
        if (!File.Exists(setupPath))
        {
            throw new InvalidOperationException(
                "The staged package has no Setup.exe at its root, so it cannot be launched directly. Save the installer instead.");
        }

        progress?.Report(new BuildProgress(BuildStage.Completed, 1, "Ready to run"));
        return new DirectRunPreparation
        {
            StagingDirectory = stagingDirectory,
            SetupExecutablePath = setupPath,
            Plan = plan,
            Inspection = inspection,
        };
    }

    private (PackageInspection Inspection, BuildPlan Plan) CreatePlan(
        ComponentManifest manifest, string sourceDirectory, ComponentSelection selection)
    {
        var inspection = new PackageInspector().Inspect(sourceDirectory, manifest);
        if (!inspection.LayoutApplies)
        {
            throw new BuildFailedException([
                new PlanIssue(PlanSeverity.Error, "layout-mismatch",
                    $"Manifest '{manifest.Layout}' does not match this package (DetectAny patterns did not match)."),
            ]);
        }

        var planResult = new BuildPlanner().Plan(inspection, selection);
        if (!planResult.Succeeded || planResult.Plan is null)
        {
            throw new BuildFailedException(planResult.Issues);
        }

        return (inspection, planResult.Plan);
    }

    private static async Task<string> StageAndConfigureAsync(
        string sourceRoot,
        BuildPlan plan,
        string stageDirectory,
        IProgress<BuildProgress>? progress,
        CancellationToken cancellationToken)
    {
        progress?.Report(new BuildProgress(BuildStage.Staging, 0, "Staging driver files"));
        var staged = await Task.Run(
            () => PackageStager.Stage(sourceRoot, plan, stageDirectory, cancellationToken),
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
        return extras;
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

    private sealed class DelegateProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
