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
    private int _catalogLoadVersion;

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

    // ---- AMD publishes separate packages for RX 5000 / RX 6000 and RX 7000 / RX 9000 ----

    public bool HasDetectedAmdGpu => Gpus.Any(gpu => gpu.IsAmd);

    /// <summary>True when no AMD GPU was identified (common after DDU): offer the branch switch.</summary>
    public bool ShowManualBranchChoice => !HasDetectedAmdGpu;

    [ObservableProperty]
    private bool _manualRx5000Rx6000Branch;

    partial void OnManualRx5000Rx6000BranchChanged(bool value)
    {
        OnPropertyChanged(nameof(GpuBranch));
        OnPropertyChanged(nameof(IsRx5000Or6000Gpu));
        OnPropertyChanged(nameof(CatalogBranchNote));
        _ = LoadCatalogAsync();
    }

    public AmdDriverBranch GpuBranch =>
        ManualRx5000Rx6000Branch
            ? AmdDriverBranch.Rx5000Rx6000
            : DriverCompatibility.BranchForGpus(Gpus);

    public bool IsRx5000Or6000Gpu => GpuBranch == AmdDriverBranch.Rx5000Rx6000;

    public string CatalogBranchNote
    {
        get
        {
            if (ShowManualBranchChoice)
            {
                return ManualRx5000Rx6000Branch
                    ? "Using AMD's Radeon RX 5000 / RX 6000 driver branch (RX 6600 page) as selected."
                    : "No AMD GPU model detected (normal after DDU). Using the Radeon RX 7000 / RX 9000 branch (RX 7600 page) by default; turn on the RX 5000 / RX 6000 switch if that is your card.";
            }

            if (IsRx5000Or6000Gpu)
            {
                return Gpus.Any(DriverCompatibility.IsRx5000Or6000)
                    ? "Showing AMD's Radeon RX 5000 / RX 6000 driver branch (RX 6600 page). AMD publishes a separate package for these cards with the same Adrenalin version numbers."
                    : "Showing AMD's Radeon RX 5000 / RX 6000 driver branch (RX 6600 page), which also covers Ryzen 6000 / 7000 series integrated graphics.";
            }

            return "Showing AMD's Radeon RX 7000 / RX 9000 driver branch (RX 7600 page).";
        }
    }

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
        : BestRelease.Recommended
            ? $"Recommended for your hardware  ·  {BestRelease.MetaText}"
            : BestRelease.MetaText;

    public bool CanProceed => Kind switch
    {
        DriverSourceKind.Auto => BestRelease is not null,
        DriverSourceKind.Catalog => SelectedRelease is not null,
        _ => HasSource && (File.Exists(SourcePath) || Directory.Exists(SourcePath)),
    };

    public async Task LoadCatalogAsync()
    {
        // Branch toggles can start a new load while an older request is still running; only the
        // newest request may update the list.
        var version = ++_catalogLoadVersion;
        var branch = GpuBranch;
        IsCatalogLoading = true;
        BestRelease = null;
        SelectedRelease = null;
        CatalogError = null;
        HasCatalogError = false;
        CatalogStatus = "Loading available drivers from amd.com…";
        try
        {
            var releases = await _catalog.GetReleasesAsync(branch);
            if (version != _catalogLoadVersion)
            {
                return;
            }

            Releases.Clear();
            foreach (var release in releases)
            {
                Releases.Add(new DriverReleaseItemViewModel(release));
            }

            BestRelease = Releases.FirstOrDefault(r => r.Recommended && r.Release.Channel == DriverChannel.Whql)
                ?? Releases.FirstOrDefault(r => r.Release.Channel == DriverChannel.Whql)
                ?? Releases.FirstOrDefault();
            SelectedRelease = BestRelease ?? Releases.FirstOrDefault();
            CatalogStatus = Releases.Count == 0
                ? "amd.com did not list any Adrenalin packages. Use 'Browse for drivers on my PC' instead."
                : $"Loaded {Releases.Count} driver releases from amd.com.";
        }
        catch (Exception ex)
        {
            if (version != _catalogLoadVersion)
            {
                return;
            }

            CatalogError = "Could not load the AMD driver catalog: " + ex.Message + " Check your internet connection, press Refresh, or browse for a driver on this PC.";
            HasCatalogError = true;
            CatalogStatus = "Catalog unavailable.";
        }
        finally
        {
            if (version == _catalogLoadVersion)
            {
                IsCatalogLoading = false;
                OnPropertyChanged(nameof(CanProceed));
            }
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
