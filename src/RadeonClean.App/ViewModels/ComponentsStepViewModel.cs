using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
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

/// <summary>Step 2: component checklist for the inspected package.</summary>
public sealed partial class ComponentsStepViewModel : ObservableObject
{
    public event EventHandler? SelectionChanged;

    public ObservableCollection<ComponentItemViewModel> Items { get; } = [];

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

        LayoutName = inspection.Manifest.Layout;
        LayoutDescription = inspection.Manifest.Description;
        HasLayoutDescription = !string.IsNullOrWhiteSpace(inspection.Manifest.Description);
        PackageRoot = inspection.RootPath;
        TotalSummary = $"{inspection.TotalFiles:N0} files · {InstallerBuilder.FormatBytes(inspection.TotalBytes)}";
        UnmatchedSummary = inspection.UnmatchedFiles == 0
            ? "Every file in this package is mapped to a component."
            : $"{inspection.UnmatchedFiles:N0} file(s) are not mapped to any component ({InstallerBuilder.FormatBytes(inspection.UnmatchedBytes)}) and are always kept.";
        HasItems = Items.Count > 0;
    }

    public IReadOnlySet<string> GetExcludedIds() =>
        Items.Where(i => !i.IsIncluded).Select(i => i.Definition.Id).ToHashSet(StringComparer.Ordinal);

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ComponentItemViewModel.IsIncluded))
        {
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
