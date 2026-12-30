namespace RadeonClean.Core.Models;

/// <summary>User decisions for one build.</summary>
public sealed record ComponentSelection
{
    public IReadOnlySet<string> ExcludedComponentIds { get; init; } = new HashSet<string>();
    public IReadOnlySet<string> EnabledTweakIds { get; init; } = new HashSet<string>();
    public static ComponentSelection Empty => new();
}

public enum PlanSeverity
{
    Warning,
    Error,
}

public sealed record PlanIssue(PlanSeverity Severity, string Code, string Message);

/// <summary>Files of one excluded component that will be removed from the staged package.</summary>
public sealed record PlannedRemoval
{
    public required string ComponentId { get; init; }
    public IReadOnlyList<string> RelativePaths { get; init; } = [];
    public long Bytes { get; init; }
}

/// <summary>A vendor manifest entry filter contributed by an excluded component.</summary>
public sealed record PlannedManifestFilter
{
    public required string ComponentId { get; init; }
    public required ManifestEntryFilter Filter { get; init; }
}

/// <summary>Resolved, validated description of what the build will do.</summary>
public sealed record BuildPlan
{
    public string PackageRoot { get; init; } = "";
    public IReadOnlyList<PlannedRemoval> Removals { get; init; } = [];
    public IReadOnlyList<PlannedManifestFilter> ManifestFilters { get; init; } = [];
    public IReadOnlyList<string> KeptComponentIds { get; init; } = [];
    public IReadOnlyList<string> ExcludedComponentIds { get; init; } = [];
    public IReadOnlyList<TweakDefinition> EnabledTweaks { get; init; } = [];
    public int FilesRemoved { get; init; }
    public long BytesRemoved { get; init; }
    public int FilesRemaining { get; init; }
    public long BytesRemaining { get; init; }
}

public sealed record PlanResult
{
    public BuildPlan? Plan { get; init; }
    public IReadOnlyList<PlanIssue> Issues { get; init; } = [];
    public bool Succeeded => Plan is not null && Issues.All(i => i.Severity != PlanSeverity.Error);
}
