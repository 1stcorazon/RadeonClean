namespace RadeonClean.Core.Models;

/// <summary>Result of scanning an extracted driver package against a manifest.</summary>
public sealed record PackageInspection
{
    public string RootPath { get; init; } = "";
    public required ComponentManifest Manifest { get; init; }

    /// <summary>True when the manifest's DetectAny patterns matched (or it declares none).</summary>
    public bool LayoutApplies { get; init; }

    public int TotalFiles { get; init; }
    public long TotalBytes { get; init; }

    /// <summary>Files not owned by any component. They are always kept.</summary>
    public int UnmatchedFiles { get; init; }
    public long UnmatchedBytes { get; init; }

    public IReadOnlyList<ComponentScan> Components { get; init; } = [];

    public ComponentScan? Find(string componentId) =>
        Components.FirstOrDefault(c => string.Equals(c.Definition.Id, componentId, StringComparison.Ordinal));
}

/// <summary>Files owned by one component definition.</summary>
public sealed record ComponentScan
{
    public required ComponentDefinition Definition { get; init; }
    public int FileCount => RelativePaths.Count;
    public long TotalBytes { get; init; }

    /// <summary>Relative paths using '/' separators.</summary>
    public IReadOnlyList<string> RelativePaths { get; init; } = [];
}
