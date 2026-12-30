namespace RadeonClean.Core.Models;

public enum DriverChannel
{
    Whql,
    Optional,
    Beta,
}

/// <summary>One downloadable AMD Radeon driver release.</summary>
public sealed record DriverRelease
{
    public string Id { get; init; } = "";
    public string Version { get; init; } = "";
    public string DisplayName { get; init; } = "";
    public DriverChannel Channel { get; init; } = DriverChannel.Whql;

    /// <summary>True when AMD labels this release as recommended for the product.</summary>
    public bool Recommended { get; init; }

    public DateOnly? ReleaseDate { get; init; }
    public long? SizeBytes { get; init; }
    public Uri? DownloadUri { get; init; }
    public string? Sha256 { get; init; }
    public Uri? ReleaseNotesUri { get; init; }
    public IReadOnlyList<string> SupportedProducts { get; init; } = [];
}
