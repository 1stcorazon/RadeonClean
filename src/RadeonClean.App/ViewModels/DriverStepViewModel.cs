using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using RadeonClean.Core.Catalog;
using RadeonClean.Core.Models;
using RadeonClean.Core.Packaging;
using RadeonClean.Core.Platform;

namespace RadeonClean.App.ViewModels;

public enum DriverSourceKind
{
    Auto,
    Catalog,
    Local,
}

/// <summary>One selectable release in the online driver list.</summary>
public sealed class DriverReleaseItemViewModel(DriverRelease release)
{
    public DriverRelease Release { get; } = release;

    public string Title => $"Adrenalin {Release.Version}";

    public string ChannelLabel => Release.Channel == DriverChannel.Optional ? "Optional" : "WHQL";

    public bool Recommended => Release.Recommended;

    public string DateText => Release.ReleaseDate is { } date ? date.ToString("yyyy-MM-dd") : string.Empty;

    public string SizeText => Release.SizeBytes is { } size ? InstallerBuilder.FormatBytes(size) : string.Empty;

    public string MetaText => string.Join("  ·  ", new[] { DateText, SizeText }.Where(part => !string.IsNullOrEmpty(part)));

    public string FileName => Path.GetFileName(Release.DownloadUri?.AbsolutePath ?? string.Empty);
}

/// <summary>
/// Step 1: choose how to get the driver package. Three sources are offered like NVCleanstall:
/// the best driver for this hardware (automatic download), a manual pick from the AMD catalog,
/// or a local installer/folder on this PC.
/// </summary>
public sealed partial class DriverStepViewModel : ObservableObject
{
    private readonly IDriverCatalog _catalog;

    public DriverStepViewModel(IGpuDetector gpuDetector, IDriverCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(gpuDetector);
        _catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
        foreach (var gpu in gpuDetector.Detect())
        {
            Gpus.Add(gpu);
        }

        HasGpus = Gpus.Count > 0;
        AmdGpuCount = Gpus.Count(g => g.IsAmd);
    }

    public ObservableCollection<GpuDevice> Gpus { get; } = [];

    public bool HasGpus { get; }

    public int AmdGpuCount { get; }

    public string GpuSectionNote => AmdGpuCount > 0
        ? $"{AmdGpuCount} AMD display adapter(s) detected. The best-driver option picks the recommended package for your hardware."
        : "No AMD display adapter detected. The best-driver option still picks the current AMD package for this Windows version.";

    // ---- RX 5000 / RX 6000 support policy (from AMD display INF files) ----

    public bool IsRx5000Or6000Gpu => Gpus.Any(gpu => DriverCompatibility.IsRx5000Or6000(gpu.Name));

    public bool HasLegacyGpuNote => IsRx5000Or6000Gpu;

    public string LegacyGpuNote => IsRx5000Or6000Gpu
        ? "RX 5000 / RX 6000 cards are supported up to Adrenalin 25.9.2. Newer drivers (25.10.2 and later) no longer include them, so the best-driver option picks the newest WHQL release that still does."
        : string.Empty;

    // ---- source modes ----

    [ObservableProperty]
    private bool _isAutoMode = true;

    [ObservableProperty]
    private bool _isCatalogMode;

    [ObservableProperty]
    private bool _isLocalMode;

    public DriverSourceKind Kind => IsAutoMode ? DriverSourceKind.Auto : IsCatalogMode ? DriverSourceKind.Catalog : DriverSourceKind.Local;

    partial void OnIsAutoModeChanged(bool value)
    {
        if (value)
        {
            IsCatalogMode = false;
            IsLocalMode = false;
            OnPropertyChanged(nameof(Kind));
            OnPropertyChanged(nameof(CanProceed));
        }
    }

    partial void OnIsCatalogModeChanged(bool value)
    {
        if (value)
        {
            IsAutoMode = false;
            IsLocalMode = false;
            OnPropertyChanged(nameof(Kind));
            OnPropertyChanged(nameof(CanProceed));
        }
    }

    partial void OnIsLocalModeChanged(bool value)
    {
        if (value)
        {
            IsAutoMode = false;
            IsCatalogMode = false;
            OnPropertyChanged(nameof(Kind));
            OnPropertyChanged(nameof(CanProceed));
        }
    }

    // ---- online catalog ----

    public ObservableCollection<DriverReleaseItemViewModel> Releases { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanProceed))]
    private DriverReleaseItemViewModel? _selectedRelease;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasBestRelease))]
    [NotifyPropertyChangedFor(nameof(BestReleaseTitle))]
    [NotifyPropertyChangedFor(nameof(BestReleaseMeta))]
    [NotifyPropertyChangedFor(nameof(CanProceed))]
    private DriverReleaseItemViewModel? _bestRelease;

    [ObservableProperty]
    private bool _isCatalogLoading;

    [ObservableProperty]
    private string _catalogStatus = "Loading available drivers from amd.com…";

    [ObservableProperty]
    private string? _catalogError;

    [ObservableProperty]
    private bool _hasCatalogError;

    public bool HasBestRelease => BestRelease is not null;

    public string BestReleaseTitle => BestRelease is null ? string.Empty : BestRelease.Title + " " + BestRelease.ChannelLabel;

    public string BestReleaseMeta => BestRelease is null
        ? string.Empty
        : IsRx5000Or6000Gpu && DriverCompatibility.SupportsRx5000And6000(BestRelease.Release.Version)
            ? $"Newest WHQL release with RX 5000 / RX 6000 support  ·  {BestRelease.MetaText}"
            : BestRelease.Recommended
                ? $"Recommended for your hardware  ·  {BestRelease.MetaText}"
                : BestRelease.MetaText;

    /// <summary>Warns when an RX 5000 / RX 6000 card is paired with a release newer than 25.9.2.</summary>
    public string CatalogCompatibilityWarning => IsRx5000Or6000Gpu && SelectedRelease is not null
        && !DriverCompatibility.SupportsRx5000And6000(SelectedRelease.Release.Version)
            ? $"Your detected GPU is a Radeon RX 5000 / RX 6000 card, which Adrenalin {SelectedRelease.Release.Version} no longer includes. Choose Adrenalin 25.9.1 (WHQL) or 25.9.2, or older, for these cards."
            : string.Empty;

    public bool HasCatalogCompatibilityWarning => !string.IsNullOrEmpty(CatalogCompatibilityWarning);

    partial void OnSelectedReleaseChanged(DriverReleaseItemViewModel? value)
    {
        OnPropertyChanged(nameof(CatalogCompatibilityWarning));
        OnPropertyChanged(nameof(HasCatalogCompatibilityWarning));
    }

    public bool CanProceed => Kind switch
    {
        DriverSourceKind.Auto => BestRelease is not null,
        DriverSourceKind.Catalog => SelectedRelease is not null,
        _ => HasSource && (File.Exists(SourcePath) || Directory.Exists(SourcePath)),
    };

    public async Task LoadCatalogAsync()
    {
        if (IsCatalogLoading)
        {
            return;
        }

        IsCatalogLoading = true;
        CatalogError = null;
        HasCatalogError = false;
        CatalogStatus = "Loading available drivers from amd.com…";
        try
        {
            var releases = await _catalog.GetReleasesAsync();
            Releases.Clear();
            foreach (var release in releases)
            {
                Releases.Add(new DriverReleaseItemViewModel(release));
            }

            // RX 5000 / RX 6000 GPUs only get drivers up to 25.9.2; newer 25.10.2+ packages no
            // longer include them, so the best-driver pick is capped for those cards.
            var best = DriverCompatibility.PickBestRelease(releases, Gpus);
            BestRelease = best is null ? null : Releases.FirstOrDefault(r => r.Release.Id == best.Id);
            SelectedRelease = BestRelease
                ?? Releases.FirstOrDefault(r => r.Recommended && r.Release.Channel == DriverChannel.Whql)
                ?? Releases.FirstOrDefault(r => r.Release.Channel == DriverChannel.Whql)
                ?? Releases.FirstOrDefault();
            CatalogStatus = Releases.Count == 0
                ? "amd.com did not list any Adrenalin packages. Use 'Browse for drivers on my PC' instead."
                : $"Loaded {Releases.Count} driver releases from amd.com.";
        }
        catch (Exception ex)
        {
            CatalogError = "Could not load the AMD driver catalog: " + ex.Message + " Check your internet connection, press Refresh, or browse for a driver on this PC.";
            HasCatalogError = true;
            CatalogStatus = "Catalog unavailable.";
        }
        finally
        {
            IsCatalogLoading = false;
            OnPropertyChanged(nameof(CanProceed));
        }
    }

    [RelayCommand]
    private Task RefreshCatalogAsync() => LoadCatalogAsync();

    // ---- official links (only first-party pages, never mirrors) ----

    public const string OfficialAmdDriversUrl = "https://www.amd.com/en/support/download/drivers.html";

    public const string OfficialDduUrl = "https://www.wagnardsoft.com/display-driver-uninstaller-ddu";

    [RelayCommand]
    private void OpenAmdDriversPage() => OpenExternalUrl(OfficialAmdDriversUrl);

    [RelayCommand]
    private void OpenDduPage() => OpenExternalUrl(OfficialDduUrl);

    private static void OpenExternalUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // Opening the default browser is best-effort.
        }
    }

    // ---- local source ----

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSource))]
    [NotifyPropertyChangedFor(nameof(SourceDisplayName))]
    [NotifyPropertyChangedFor(nameof(CanProceed))]
    private string? _sourcePath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SourceKindLabel))]
    private bool _sourceIsInstaller;

    public bool HasSource => !string.IsNullOrWhiteSpace(SourcePath);

    public string SourceDisplayName =>
        HasSource ? Path.GetFileName(SourcePath!.TrimEnd('\\', '/')) : string.Empty;

    public string SourceKindLabel => SourceIsInstaller
        ? "Installer (.exe): will be unpacked with 7-Zip"
        : "Already-extracted package folder";

    [RelayCommand]
    private void BrowseFolder()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select an extracted AMD driver package folder",
            Multiselect = false,
        };
        if (dialog.ShowDialog() == true)
        {
            SourcePath = dialog.FolderName;
            SourceIsInstaller = false;
        }
    }

    [RelayCommand]
    private void BrowseInstaller()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Select an AMD driver installer",
            Filter = "Driver installer (*.exe)|*.exe|All files (*.*)|*.*",
            CheckFileExists = true,
            Multiselect = false,
        };
        if (dialog.ShowDialog() == true)
        {
            SourcePath = dialog.FileName;
            SourceIsInstaller = true;
        }
    }

    [RelayCommand]
    private void ClearSource()
    {
        SourcePath = null;
        SourceIsInstaller = false;
    }
}
