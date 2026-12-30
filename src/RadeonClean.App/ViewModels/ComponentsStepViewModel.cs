using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadeonClean.Core.Models;
using RadeonClean.Core.Packaging;

namespace RadeonClean.App.ViewModels;

public sealed partial class ComponentItemViewModel : ObservableObject
{
    public ComponentItemViewModel(ComponentScan scan)
    {
        Scan = scan;
        DesiredIncluded = scan.Definition.Required || scan.Definition.DefaultIncluded;
        _isIncluded = DesiredIncluded;
        _sizeText = scan.FileCount > 0
            ? $"{scan.FileCount:N0} file(s) · {InstallerBuilder.FormatBytes(scan.TotalBytes)}"
            : scan.Definition.Paths.Count == 0
                ? "Group switch"
                : "not found in this package";
    }

    public ComponentScan Scan { get; }

    public ComponentDefinition Definition => Scan.Definition;

    public string Id => Definition.Id;

    public string Title => Definition.Title;

    public string PackageNameDisplay => HasPackageName ? $"({Definition.PackageName})" : string.Empty;

    public bool HasPackageName => !string.IsNullOrWhiteSpace(Definition.PackageName);

    public string Description => Definition.Description;

    public string Category => Definition.Category;

    public bool IsRequired => Definition.Required;

    /// <summary>The preference set by the user or preset, before parent gating is applied.</summary>
    internal bool DesiredIncluded { get; set; }

    /// <summary>True for components that group other components (for example Audio Drivers).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsGroup))]
    private bool _isParent;

    /// <summary>True for parts that live inside a parent component and are gated by it.</summary>
    [ObservableProperty]
    private bool _isChild;

    /// <summary>Friendly title of the parent component, e.g. "Audio Drivers".</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasParentTitle))]
    [NotifyPropertyChangedFor(nameof(StateNote))]
    private string _parentTitle = string.Empty;

    /// <summary>True while the parent is switched off: the part is forced off and cannot be toggled.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanToggle))]
    [NotifyPropertyChangedFor(nameof(StateNote))]
    private bool _isBlockedByParent;

    [ObservableProperty]
    private bool _isIncluded;

    [ObservableProperty]
    private string _sizeText;

    public bool IsGroup => IsParent && Definition.Paths.Count == 0;

    public bool HasParentTitle => !string.IsNullOrEmpty(ParentTitle);

    public bool CanToggle => !IsRequired && !IsBlockedByParent;

    public string StateNote
    {
        get
        {
            if (!HasParentTitle)
            {
                return string.Empty;
            }

            return IsBlockedByParent
                ? $"Turned off because {ParentTitle} is off. Turn {ParentTitle} on to use this part again."
                : $"Part of {ParentTitle}. On by default while {ParentTitle} is on; turn it off to remove just this part.";
        }
    }

    public bool HasStateNote => HasParentTitle;
}

public sealed partial class PresetOptionViewModel(PresetDefinition definition) : ObservableObject
{
    public PresetDefinition Definition { get; } = definition;

    public string Title => Definition.Title;

    public string Description => Definition.Description;

    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>
/// Step 2: component switches for the inspected package, with manifest presets.
/// Components with children act as master switches: when a parent is off its children are
/// forced off and cannot be toggled until the parent is switched on again (their individual
/// on/off preference is remembered).
/// </summary>
public sealed partial class ComponentsStepViewModel : ObservableObject
{
    private readonly Dictionary<string, ComponentItemViewModel> _byId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ComponentItemViewModel> _parentById = new(StringComparer.Ordinal);
    private bool _applyingPreset;
    private bool _syncing;

    public event EventHandler? SelectionChanged;

    public ObservableCollection<ComponentItemViewModel> Items { get; } = [];

    public ObservableCollection<PresetOptionViewModel> Presets { get; } = [];

    [ObservableProperty]
    private string _layoutName = string.Empty;

    [ObservableProperty]
    private string _layoutDescription = string.Empty;

    [ObservableProperty]
    private string _packageRoot = string.Empty;

    [ObservableProperty]
    private string _totalSummary = string.Empty;

    [ObservableProperty]
    private string _unmatchedSummary = string.Empty;

    [ObservableProperty]
    private bool _hasItems;

    [ObservableProperty]
    private bool _hasLayoutDescription;

    [ObservableProperty]
    private bool _hasPresets;

    [ObservableProperty]
    private string _activePresetDescription = string.Empty;

    public bool HasActivePresetDescription => !string.IsNullOrWhiteSpace(ActivePresetDescription);

    partial void OnActivePresetDescriptionChanged(string value) => OnPropertyChanged(nameof(HasActivePresetDescription));

    public void Load(PackageInspection inspection)
    {
        ArgumentNullException.ThrowIfNull(inspection);
        foreach (var old in Items)
        {
            old.PropertyChanged -= OnItemPropertyChanged;
        }

        Items.Clear();
        _byId.Clear();
        _parentById.Clear();

        // Build item objects in manifest order (the order matters for preset descriptions),
        // then present them depth-first so every parent is directly followed by its children.
        var created = new List<ComponentItemViewModel>();
        foreach (var scan in inspection.Components)
        {
            var item = new ComponentItemViewModel(scan);
            item.PropertyChanged += OnItemPropertyChanged;
            created.Add(item);
            _byId[item.Id] = item;
        }

        var childrenByParent = new Dictionary<string, List<ComponentItemViewModel>>(StringComparer.Ordinal);
        foreach (var item in created)
        {
            var parent = item.Definition.DependsOn
                .Select(id => _byId.GetValueOrDefault(id))
                .FirstOrDefault(candidate => candidate is not null);
            if (parent is null)
            {
                continue;
            }

            _parentById[item.Id] = parent;
            item.IsChild = true;
            item.ParentTitle = parent.Title;
            if (!childrenByParent.TryGetValue(parent.Id, out var children))
            {
                children = [];
                childrenByParent[parent.Id] = children;
            }

            children.Add(item);
        }

        foreach (var (parentId, children) in childrenByParent)
        {
            var parent = _byId[parentId];
            parent.IsParent = true;
            if (parent.Definition.Paths.Count == 0)
            {
                var totalBytes = children.Sum(c => c.Scan.TotalBytes);
                parent.SizeText = $"{children.Count} part(s) below · {InstallerBuilder.FormatBytes(totalBytes)}";
            }
        }

        var added = new HashSet<string>(StringComparer.Ordinal);
        void AddDepthFirst(ComponentItemViewModel item)
        {
            if (!added.Add(item.Id))
            {
                return;
            }

            Items.Add(item);
            if (childrenByParent.TryGetValue(item.Id, out var children))
            {
                foreach (var child in children)
                {
                    AddDepthFirst(child);
                }
            }
        }

        foreach (var item in created)
        {
            if (!_parentById.ContainsKey(item.Id))
            {
                AddDepthFirst(item);
            }
        }

        // Any component left over (for example inside a dependency cycle) still gets shown.
        foreach (var item in created)
        {
            AddDepthFirst(item);
        }

        Presets.Clear();
        foreach (var preset in inspection.Manifest.Presets)
        {
            Presets.Add(new PresetOptionViewModel(preset));
        }

        HasPresets = Presets.Count > 0;

        LayoutName = inspection.Manifest.Layout;
        LayoutDescription = inspection.Manifest.Description;
        HasLayoutDescription = !string.IsNullOrWhiteSpace(inspection.Manifest.Description);
        PackageRoot = inspection.RootPath;
        TotalSummary = $"{inspection.TotalFiles:N0} files · {InstallerBuilder.FormatBytes(inspection.TotalBytes)}";
        UnmatchedSummary = inspection.UnmatchedFiles == 0
            ? "Every file in this package is mapped to a component."
            : $"{inspection.UnmatchedFiles:N0} file(s) are not mapped to any component ({InstallerBuilder.FormatBytes(inspection.UnmatchedBytes)}) and are always kept.";
        HasItems = Items.Count > 0;

        var defaultPreset = Presets.FirstOrDefault(p => p.Definition.Default) ?? Presets.FirstOrDefault();
        if (defaultPreset is not null)
        {
            ApplyPresetCore(defaultPreset, raiseSelectionChanged: false);
        }
        else
        {
            RefreshEffectiveStates();
            ActivePresetDescription = string.Empty;
        }
    }

    [RelayCommand]
    private void ApplyPreset(PresetOptionViewModel? preset)
    {
        if (preset is null)
        {
            return;
        }

        ApplyPresetCore(preset, raiseSelectionChanged: true);
    }

    private void ApplyPresetCore(PresetOptionViewModel preset, bool raiseSelectionChanged)
    {
        _applyingPreset = true;
        try
        {
            var excluded = new HashSet<string>(preset.Definition.ExcludedComponentIds, StringComparer.Ordinal);
            foreach (var item in Items)
            {
                // Parts of an excluded group keep their own preference: when the group is
                // switched back on later they come back on by default.
                item.DesiredIncluded = item.IsRequired || !excluded.Contains(item.Id);
            }

            RefreshEffectiveStates();

            foreach (var option in Presets)
            {
                option.IsSelected = ReferenceEquals(option, preset);
            }

            ActivePresetDescription = preset.Description;
        }
        finally
        {
            _applyingPreset = false;
        }

        if (raiseSelectionChanged)
        {
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Recomputes the visible switch state and whether each switch can be toggled.
    /// Items are ordered depth-first, so a parent's effective state is always current before
    /// its children are evaluated.
    /// </summary>
    private void RefreshEffectiveStates()
    {
        var previous = _syncing;
        _syncing = true;
        try
        {
            foreach (var item in Items)
            {
                var parentIncluded = true;
                if (_parentById.TryGetValue(item.Id, out var parent))
                {
                    parentIncluded = parent.IsIncluded;
                }

                item.IsBlockedByParent = !item.IsRequired && !parentIncluded;
                item.IsIncluded = item.IsRequired || (item.DesiredIncluded && parentIncluded);
            }
        }
        finally
        {
            _syncing = previous;
        }
    }

    /// <summary>Ids that must be excluded from the package: every switch that is off, including gated children.</summary>
    public IReadOnlySet<string> GetExcludedIds() =>
        Items.Where(i => !i.IsIncluded).Select(i => i.Definition.Id).ToHashSet(StringComparer.Ordinal);

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ComponentItemViewModel.IsIncluded) || _applyingPreset || _syncing)
        {
            return;
        }

        if (sender is not ComponentItemViewModel item || item.IsBlockedByParent)
        {
            return;
        }

        item.DesiredIncluded = item.IsIncluded;
        RefreshEffectiveStates();

        // A manual change means the selection no longer matches a preset.
        foreach (var option in Presets)
        {
            option.IsSelected = false;
        }

        ActivePresetDescription = string.Empty;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
}
