namespace RadeonClean.Core.Models;

/// <summary>
/// Data-driven description of one extracted AMD driver package layout: which components
/// can be removed and which tweaks are offered. Stored as JSON under <c>manifests/</c>.
/// </summary>
public sealed record ComponentManifest
{
    public const string CurrentSchemaVersion = "1";

    public string SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>Stable layout id, e.g. <c>adrenalin-2026</c>.</summary>
    public string Layout { get; init; } = "";

    public string Description { get; init; } = "";

    /// <summary>
    /// Optional glob patterns that must match at least one file for this layout to apply.
    /// Empty means the layout is always considered applicable.
    /// </summary>
    public IReadOnlyList<string> DetectAny { get; init; } = [];

    public IReadOnlyList<ComponentDefinition> Components { get; init; } = [];

    public IReadOnlyList<TweakDefinition> Tweaks { get; init; } = [];

    /// <summary>Predefined component selections offered in the UI (for example Recommended, Full debloat).</summary>
    public IReadOnlyList<PresetDefinition> Presets { get; init; } = [];
}

/// <summary>A named selection: the listed components are excluded, everything else is included.</summary>
public sealed record PresetDefinition
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public IReadOnlyList<string> ExcludedComponentIds { get; init; } = [];

    /// <summary>When true this preset is applied automatically when the components step opens.</summary>
    public bool Default { get; init; }
}

/// <summary>A group of files/folders that the user may remove from the package.</summary>
public sealed record ComponentDefinition
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";

    /// <summary>Original package/folder name shown in parentheses next to the friendly title.</summary>
    public string PackageName { get; init; } = "";

    /// <summary>Optional icon name (for example "shield", "usb_plug") from the app icon set.</summary>
    public string Icon { get; init; } = "";

    public string Category { get; init; } = "Other";

    /// <summary>Required components cannot be excluded and are kept in every build.</summary>
    public bool Required { get; init; }

    /// <summary>Initial switch state when the user has not changed anything.</summary>
    public bool DefaultIncluded { get; init; } = true;

    /// <summary>
    /// Ids of components that must also be included whenever this one is included. A component
    /// listed here acts as a parent (master switch) in the UI.
    /// </summary>
    public IReadOnlyList<string> DependsOn { get; init; } = [];

    /// <summary>
    /// Globs relative to the package root. A directory path also matches everything beneath it.
    /// The first component in manifest order that matches a file owns that file.
    /// </summary>
    public IReadOnlyList<string> Paths { get; init; } = [];

    /// <summary>
    /// Vendor JSON manifest entries to strip when this component is excluded, so the vendor
    /// installer no longer references files that are no longer in the staged package.
    /// </summary>
    public IReadOnlyList<ManifestEntryFilter> ManifestFilters { get; init; } = [];
}

/// <summary>
/// Removes entries from a JSON array inside a vendor manifest file. An entry is removed when
/// the string value at <see cref="Field"/> starts with <see cref="Prefix"/> (case-insensitive).
/// </summary>
public sealed record ManifestEntryFilter
{
    /// <summary>Relative path of the JSON file inside the package, for example Config/InstallManifest.json.</summary>
    public string File { get; init; } = "";

    /// <summary>Dot-separated path to the JSON array, for example Packages.Package.</summary>
    public string ArrayPath { get; init; } = "";

    /// <summary>Dot-separated field inside each array element, for example Info.url.</summary>
    public string Field { get; init; } = "";

    /// <summary>Case-insensitive value prefix; matching entries are removed.</summary>
    public string Prefix { get; init; } = "";
}

public enum TweakActionKind
{
    /// <summary>Offered in the UI / recorded in the build plan, not applied automatically yet.</summary>
    NotImplemented,
    RegistryValue,
    ServiceDisable,
    ScheduledTaskDisable,
    FileWrite,
}

/// <summary>An optional post-install customization offered for a package layout.</summary>
public sealed record TweakDefinition
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "";
    public string Description { get; init; } = "";
    public string Group { get; init; } = "General";

    /// <summary>Optional icon name (for example "arrow_sync", "link") from the app icon set.</summary>
    public string Icon { get; init; } = "";

    public bool Recommended { get; init; }
    public bool DefaultEnabled { get; init; }
    public bool RequiresAdmin { get; init; } = true;
    public TweakActionKind Action { get; init; } = TweakActionKind.NotImplemented;
    public IReadOnlyDictionary<string, string> Parameters { get; init; } = new Dictionary<string, string>();
}
