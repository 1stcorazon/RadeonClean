using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using RadeonClean.Core.Models;

namespace RadeonClean.App.ViewModels;

public sealed partial class TweakItemViewModel : ObservableObject
{
    public TweakItemViewModel(TweakDefinition definition)
    {
        Definition = definition;
        // Tweaks use the same switch meaning as Components: On keeps the AMD task, Off disables
        // it in the installer. A manifest tweak with defaultEnabled=true would mean the task is
        // not kept by default.
        _isKept = !definition.DefaultEnabled;
    }

    public TweakDefinition Definition { get; }

    public string Icon => Definition.Icon;

    public string Title => Definition.Title;

    public string Description => Definition.Description;

    public string Group => Definition.Group;

    public bool Recommended => Definition.Recommended;

    public bool HasDescription => !string.IsNullOrWhiteSpace(Definition.Description);

    public bool IsPlannedOnly => Definition.Action == TweakActionKind.NotImplemented;

    public string ActionNote => IsPlannedOnly
        ? "Recorded in the build plan only. Automatic application lands with a future manifest update."
        : Definition.Action switch
        {
            TweakActionKind.ScheduledTaskDisable => "Applied automatically while building when turned off.",
            _ => $"Recorded in the build plan only (action: {Definition.Action}).",
        };

    /// <summary>On = the AMD task is kept; Off = it is disabled in the staged package.</summary>
    [ObservableProperty]
    private bool _isKept;
}

/// <summary>Step 3: optional AMD background tasks the user can keep (switch on) or disable (switch off).</summary>
public sealed partial class TweaksStepViewModel : ObservableObject
{
    public event EventHandler? SelectionChanged;

    public ObservableCollection<TweakItemViewModel> Items { get; } = [];

    [ObservableProperty]
    private bool _hasItems;

    public void Load(ComponentManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        foreach (var old in Items)
        {
            old.PropertyChanged -= OnItemPropertyChanged;
        }

        Items.Clear();
        foreach (var tweak in manifest.Tweaks)
        {
            var item = new TweakItemViewModel(tweak);
            item.PropertyChanged += OnItemPropertyChanged;
            Items.Add(item);
        }

        HasItems = Items.Count > 0;
    }

    /// <summary>Tweaks whose switch is off: these tasks are disabled in the installer.</summary>
    public IReadOnlySet<string> GetEnabledIds() =>
        Items.Where(i => !i.IsKept).Select(i => i.Definition.Id).ToHashSet(StringComparer.Ordinal);

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TweakItemViewModel.IsKept))
        {
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
