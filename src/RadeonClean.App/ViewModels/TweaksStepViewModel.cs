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
        _isEnabled = definition.DefaultEnabled;
    }

    public TweakDefinition Definition { get; }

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
            TweakActionKind.ScheduledTaskDisable =>
                "Applied during build: the matching AMD scheduled-task XML files in the staged package are set to disabled.",
            _ => $"Recorded in the build plan only (action: {Definition.Action}).",
        };

    [ObservableProperty]
    private bool _isEnabled;
}

/// <summary>Step 3: optional tweaks offered by the matched manifest.</summary>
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

    public IReadOnlySet<string> GetEnabledIds() =>
        Items.Where(i => i.IsEnabled).Select(i => i.Definition.Id).ToHashSet(StringComparer.Ordinal);

    private void OnItemPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(TweakItemViewModel.IsEnabled))
        {
            SelectionChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
