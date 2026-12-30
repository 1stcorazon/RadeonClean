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
        _isIncluded = scan.Definition.Required || scan.Definition.DefaultIncluded;
    }

    public ComponentScan Scan { get; }

    public ComponentDefinition Definition => Scan.Definition;

    public string Title => Definition.Title;

    public string PackageNameDisplay => HasPackageName ? $"({Definition.PackageName})" : string.Empty;

    public bool HasPackageName => !string.IsNullOrWhiteSpace(Definition.PackageName);

    public string Description => Definition.Description;

    public string Category => Definition.Category;

    public bool IsRequired => Definition.Required;

    public bool CanToggle => !Definition.Required;

    public bool HasDescription => !string.IsNullOrWhiteSpace(Definition.Description);

    public bool HasDependencyNote => Definition.DependsOn.Count > 0;

    public string DependencyNote => HasDependencyNote ? "Requires: " + string.Join(", ", Definition.DependsOn) : string.Empty;

    public string SizeText => Scan.FileCount == 0
        ? "not found in this package"
        : $"{Scan.FileCount:N0} file(s) · {InstallerBuilder.FormatBytes(Scan.TotalBytes)}";

    [ObservableProperty]
    private bool _isIncluded;
}

public sealed partial class PresetOptionViewModel(PresetDefinition definition) : ObservableObject
{
    public PresetDefinition Definition { get; } = definition;

    public string Title => Definition.Title;

    public string Description => Definition.Description;

    [ObservableProperty]
    private bool _isSelected;
}

/// <summary>Step 2: component checklist for the inspected package, with manifest presets.</summary>
public sealed partial class ComponentsStepViewModel : ObservableObject
{
    private bool _applyingPreset;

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
        foreach (var scan in inspection.Components)
        {
            var item = new ComponentItemViewModel(scan);
            item.PropertyChanged += OnItemPropertyChanged;
            Items.Add(item);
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
                item.IsIncluded = item.IsRequired || !excluded.Contains(item.Definition.Id);
            }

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

    public IReadOnlySet<string> GetExcludedIds() =>
        Items.Where(i => !i.IsIncluded).Select(i => i.Definition.Id).ToHashSet(StringComparer.Ordinal);

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(ComponentItemViewModel.IsIncluded) || _applyingPreset)
        {
            return;
        }

        // A manual change means the selection no longer matches a preset.
        foreach (var option in Presets)
        {
            option.IsSelected = false;
        }

        ActivePresetDescription = string.Empty;
        SelectionChanged?.Invoke(this, EventArgs.Empty);
    }
}
