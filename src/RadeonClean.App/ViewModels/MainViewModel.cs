using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadeonClean.Core.Catalog;
using RadeonClean.Core.Download;
using RadeonClean.Core.Inspection;
using RadeonClean.Core.Manifests;
using RadeonClean.Core.Models;
using RadeonClean.Core.Packaging;
using RadeonClean.Core.Platform;
using RadeonClean.Core.Planning;
using RadeonClean.Core.Util;

namespace RadeonClean.App.ViewModels;

public sealed partial class StepIndicator(string icon, string title) : ObservableObject
{
    /// <summary>Icon name from Themes/Icons.xaml (for example "arrow_download", "rocket").</summary>
    public string Icon { get; } = icon;

    public string Title { get; } = title;

    [ObservableProperty]
    private bool _isCurrent;

    [ObservableProperty]
    private bool _isDone;
}

/// <summary>Wizard shell: driver source, package preparation, plan preview, build and run/save.</summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly string _manifestsDirectory;
    private readonly SevenZipOptions? _sevenZip;
    private readonly SevenZipRunner _sevenZipRunner;
    private readonly InstallerBuilder _installerBuilder;
    private readonly DriverDownloader _downloader;
    private readonly BuildPlanner _planner = new();
    private readonly PackageInspector _inspector = new();
    private readonly CancellationTokenSource _lifetime = new();
    private readonly string _cacheRoot;
    private ComponentManifest? _manifest;
    private PackageInspection? _inspection;
    private BuildPlan? _lastPlan;
    private string? _packageRoot;
    private string? _preparedSource;
    private string? _lastBuiltOutput;
    private readonly HashSet<string> _pendingStageDirectories = new(StringComparer.OrdinalIgnoreCase);
    private static readonly string[] AmdInstallerProcessNames =
    [
        "AMDSoftwareInstaller", "InstallManagerApp", "AMDCleanupUtility", "AMDSplashScreen", "ATISetup",
    ];

    public MainViewModel(
        IGpuDetector gpuDetector,
        string manifestsDirectory,
        SevenZipOptions? sevenZip,
        IDriverCatalog catalog,
        DriverDownloader downloader)
    {
        ArgumentNullException.ThrowIfNull(gpuDetector);
        ArgumentNullException.ThrowIfNull(catalog);
        _manifestsDirectory = manifestsDirectory;
        _sevenZip = sevenZip;
        _downloader = downloader ?? throw new ArgumentNullException(nameof(downloader));
        _sevenZipRunner = new SevenZipRunner();
        _installerBuilder = new InstallerBuilder(_sevenZipRunner);

        // Portable first: downloads, extracted drivers, staging and created installer files all
        // stay inside the RadeonClean folder ("cache" and "output" next to RadeonClean.exe).
        // Only fall back to %LOCALAPPDATA%\RadeonClean if the program folder cannot be written to.
        var fallbackRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RadeonClean");
        _cacheRoot = CacheLocations.Resolve(AppContext.BaseDirectory, fallbackRoot);
        var outputDirectory = CacheLocations.ResolveOutputDirectory(AppContext.BaseDirectory, _cacheRoot, fallbackRoot);
        try
        {
            Directory.CreateDirectory(outputDirectory);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        DriverStep = new DriverStepViewModel(gpuDetector, catalog);
        ComponentsStep = new ComponentsStepViewModel();
        TweaksStep = new TweaksStepViewModel();
        BuildStep = new BuildStepViewModel
        {
            OutputPath = Path.Combine(outputDirectory, "RadeonClean_AMD_Setup.exe"),
            StagingRootPath = Path.Combine(_cacheRoot, "stage"),
        };
        Steps =
        [
            new StepIndicator("arrow_download", "Driver") { IsCurrent = true },
            new StepIndicator("cube", "Components"),
            new StepIndicator("wrench", "Tweaks"),
            new StepIndicator("rocket", "Build & install"),
        ];
        SevenZipStatus = sevenZip is null
            ? "7-Zip tools missing: run scripts/fetch-7zip.ps1"
            : "7-Zip tools ready";

        ComponentsStep.SelectionChanged += (_, _) => RefreshPlanPreview();
        TweaksStep.SelectionChanged += (_, _) => RefreshPlanPreview();
        DriverStep.PropertyChanged += OnDriverStepPropertyChanged;
        BuildStep.PropertyChanged += OnBuildStepPropertyChanged;

        RefreshPlanPreview();
        RefreshPendingRebootWarning();
        _ = DriverStep.LoadCatalogAsync();
    }

    public DriverStepViewModel DriverStep { get; }

    public ComponentsStepViewModel ComponentsStep { get; }

    public TweaksStepViewModel TweaksStep { get; }

    public BuildStepViewModel BuildStep { get; }

    public ObservableCollection<StepIndicator> Steps { get; }

    /// <summary>Folder holding downloads, extracted drivers and staging (cache next to the exe when writable).</summary>
    public string CacheRoot => _cacheRoot;

    public string SevenZipStatus { get; }

    public bool SevenZipReady => _sevenZip is not null;

    [ObservableProperty]
    private int _currentStep;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string? _errorMessage;

    [ObservableProperty]
    private string _statusMessage = string.Empty;

    /// <summary>Shows the footer progress bar while a driver is downloaded or unpacked.</summary>
    [ObservableProperty]
    private bool _isBusyProgressVisible;

    /// <summary>True when the current download or unpack step has no known percentage yet.</summary>
    [ObservableProperty]
    private bool _isBusyIndeterminate;

    [ObservableProperty]
    private double _busyProgressPercent;

    [ObservableProperty]
    private string _planPreview = string.Empty;

    /// <summary>Warns when Windows has a pending update/restart, which makes AMD Setup fail with Error 206.</summary>
    [ObservableProperty]
    private bool _hasPendingRebootWarning;

    [ObservableProperty]
    private string _pendingRebootWarning = string.Empty;

    /// <summary>Starts in dark mode (the default); the header moon/sun button switches live.</summary>
    [ObservableProperty]
    private bool _isDarkTheme = ThemeManager.IsDark;

    /// <summary>Moon while dark mode is active, sun while light mode is active.</summary>
    public string ThemeIcon => IsDarkTheme ? "weather_moon" : "weather_sunny";

    public string ThemeToolTip => IsDarkTheme ? "Switch to light mode" : "Switch to dark mode";

    partial void OnIsDarkThemeChanged(bool value)
    {
        ThemeManager.Apply(value ? AppTheme.Dark : AppTheme.Light);
        OnPropertyChanged(nameof(ThemeIcon));
        OnPropertyChanged(nameof(ThemeToolTip));
    }

    [RelayCommand]
    private void ToggleTheme() => IsDarkTheme = !IsDarkTheme;

    public object CurrentStepContent => CurrentStep switch
    {
        0 => DriverStep,
        1 => ComponentsStep,
        2 => TweaksStep,
        _ => BuildStep,
    };

    public bool IsLastStep => CurrentStep >= 3;

    public string StepCounterText => $"Step {CurrentStep + 1} of 4";

    public string BuildButtonText => BuildStep.IsRunMode ? "Build & run installer" : "Create installer file";

    partial void OnCurrentStepChanged(int value)
    {
        for (var i = 0; i < Steps.Count; i++)
        {
            Steps[i].IsCurrent = i == value;
            Steps[i].IsDone = i < value;
        }

        ErrorMessage = null;
        StatusMessage = string.Empty;
        OnPropertyChanged(nameof(CurrentStepContent));
        OnPropertyChanged(nameof(IsLastStep));
        OnPropertyChanged(nameof(StepCounterText));
        if (value == 3)
        {
            RefreshPendingRebootWarning();
        }

        NotifyCommandStates();
    }

    private void RefreshPendingRebootWarning()
    {
        var pending = WindowsRebootState.IsPending();
        HasPendingRebootWarning = pending;
        PendingRebootWarning = pending
            ? "Windows has a pending update or restart. AMD Setup will stop with Error 206 (\"pending Windows install or update\") until you restart Windows. Save your work, restart Windows, then run RadeonClean again."
            : string.Empty;
    }

    partial void OnIsBusyChanged(bool value) => NotifyCommandStates();

    private void OnDriverStepPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DriverStepViewModel.SourcePath))
        {
            _preparedSource = null;
            StatusMessage = string.Empty;
        }

        NotifyCommandStates();
    }

    private void OnBuildStepPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(BuildStepViewModel.IsRunMode) or nameof(BuildStepViewModel.IsSaveMode))
        {
            ResetResultForModeChange();
            OnPropertyChanged(nameof(BuildButtonText));
        }

        NotifyCommandStates();
    }

    /// <summary>
    /// Switching between fast staging and slow installer-file mode makes an existing build
    /// result stale, so clear it and start that mode fresh.
    /// </summary>
    private void ResetResultForModeChange()
    {
        if (!BuildStep.HasResult && string.IsNullOrWhiteSpace(BuildStep.LastOutputPath) && !BuildStep.PromptVisible)
        {
            return;
        }

        _lastBuiltOutput = null;
        BuildStep.HasResult = false;
        BuildStep.ResultTitle = string.Empty;
        BuildStep.ResultDetails = string.Empty;
        BuildStep.ResultSha256 = string.Empty;
        BuildStep.PromptVisible = false;
        BuildStep.OutcomeText = string.Empty;
        BuildStep.LastOutputPath = null;
        RefreshCleanupInfo();
        BuildStep.CleanupVisible = BuildStep.CanCleanup;
    }

    private void NotifyCommandStates()
    {
        NextCommand.NotifyCanExecuteChanged();
        BackCommand.NotifyCanExecuteChanged();
        BuildCommand.NotifyCanExecuteChanged();
        BuildAndShowCommand.NotifyCanExecuteChanged();
    }

    private bool CanNext() => !IsBusy && CurrentStep switch
    {
        0 => DriverStep.CanProceed,
        1 or 2 => _inspection is not null,
        _ => false,
    };

    private bool CanBack() => !IsBusy && CurrentStep > 0;

    private bool CanBuild() =>
        !IsBusy &&
        CurrentStep == 3 &&
        _lastPlan is not null &&
        _manifest is not null &&
        _packageRoot is not null &&
        !string.IsNullOrWhiteSpace(BuildStep.OutputPath) &&
        (BuildStep.IsRunMode || _sevenZip is not null);

    [RelayCommand(CanExecute = nameof(CanNext))]
    private async Task NextAsync()
    {
        ErrorMessage = null;
        switch (CurrentStep)
        {
            case 0:
                await PreparePackageAsync();
                break;
            case 1:
            case 2:
                if (_lastPlan is null)
                {
                    ErrorMessage = BuildStep.Issues.Count > 0
                        ? string.Join("  ", BuildStep.Issues)
                        : "Resolve the current selection before continuing.";
                    return;
                }

                CurrentStep++;
                break;
        }
    }

    [RelayCommand(CanExecute = nameof(CanBack))]
    private void Back()
    {
        if (CurrentStep > 0)
        {
            CurrentStep--;
        }
    }

    [RelayCommand(CanExecute = nameof(CanBuild))]
    private Task BuildAsync() => BuildCoreAsync(showOutputFolder: false);

    /// <summary>
    /// Slow mode: creates the installer file and opens Explorer with it selected. Fast mode:
    /// stages the trimmed package and opens the staging folder without launching Setup. Once a
    /// result exists, either mode just opens the existing result in Explorer without rebuilding.
    /// </summary>
    [RelayCommand(CanExecute = nameof(CanBuildAndShow))]
    private Task BuildAndShowAsync()
    {
        if (!IsBusy && BuildStep.HasExistingOutput)
        {
            BuildStep.OpenOutputFolderCommand.Execute(null);
            return Task.CompletedTask;
        }

        return BuildCoreAsync(showOutputFolder: true);
    }

    private bool CanBuildAndShow() =>
        CurrentStep == 3 && !IsBusy && (BuildStep.HasExistingOutput || CanBuild());

    private async Task BuildCoreAsync(bool showOutputFolder)
    {
        if (_manifest is null || _packageRoot is null)
        {
            return;
        }

        ErrorMessage = null;
        RefreshPendingRebootWarning();
        IsBusyProgressVisible = false;
        _lastBuiltOutput = null;
        BuildStep.HasResult = false;
        BuildStep.PromptVisible = false;
        BuildStep.CleanupVisible = false;
        BuildStep.OutcomeText = string.Empty;
        BuildStep.LastOutputPath = null;
        BuildStep.ResultSha256 = string.Empty;
        BuildStep.IsBuilding = true;
        IsBusy = true;
        BuildStep.ProgressFraction = 0;
        BuildStep.ProgressMessage = "Starting build…";

        try
        {
            var progress = new Progress<BuildProgress>(p =>
            {
                BuildStep.ProgressFraction = Math.Clamp(p.Fraction * 100, 0, 100);
                BuildStep.ProgressMessage = p.Message;
            });

            if (BuildStep.IsRunMode)
            {
                await BuildAndStageDirectAsync(CurrentSelection(), launchSetup: !showOutputFolder, progress);
            }
            else
            {
                if (_sevenZip is null)
                {
                    throw new InvalidOperationException("7-Zip tools were not found. Run scripts/fetch-7zip.ps1 and restart RadeonClean, or choose 'Run installer when ready (fast)'.");
                }

                var result = await _installerBuilder.BuildAsync(
                    new BuildRequest
                    {
                        Manifest = _manifest,
                        SourceDirectory = _packageRoot,
                        OutputExePath = BuildStep.OutputPath,
                        SevenZip = _sevenZip,
                        Selection = CurrentSelection(),
                        Sfx = new SfxConfig
                        {
                            Title = "RadeonClean - AMD Radeon Drivers",
                            BeginPrompt = "Do you want to install the trimmed AMD Radeon graphics drivers?",
                            RunProgram = "Setup.exe",
                            ExtractTitle = "Extracting AMD driver package",
                        },
                        // Brand the SFX wrapper with RadeonClean's own icon (never AMD's logo).
                        SfxIconBytes = SfxIconBrander.RadeonCleanIcon,
                        // Fast compression: the driver payload is already compressed, so a high
                        // level costs a lot of CPU time and RAM for very little size gain.
                        CompressionLevel = 1,
                    },
                    progress,
                    _lifetime.Token);

                _lastBuiltOutput = result.OutputPath;
                BuildStep.LastOutputPath = result.OutputPath;
                BuildStep.HasResult = true;
                BuildStep.ResultTitle = "Installer created";
                BuildStep.ResultDetails = $"{result.OutputPath}  ·  {InstallerBuilder.FormatBytes(result.OutputBytes)}";
                BuildStep.ResultSha256 = result.OutputSha256;
                BuildStep.PromptVisible = true;
                RefreshCleanupInfo();
                BuildStep.ProgressFraction = 100;
                BuildStep.ProgressMessage = "Done";
                Steps[3].IsDone = true;

                if (showOutputFolder)
                {
                    BuildStep.OpenOutputFolderCommand.Execute(null);
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is BuildFailedException or SevenZipException or IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or HttpRequestException or System.ComponentModel.Win32Exception)
        {
            ErrorMessage = ex.Message;
            BuildStep.ProgressMessage = "Build failed";
        }
        finally
        {
            BuildStep.IsBuilding = false;
            IsBusy = false;
        }
    }

    private async Task BuildAndStageDirectAsync(
        ComponentSelection selection,
        bool launchSetup,
        IProgress<BuildProgress> progress)
    {
        var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
        var stageRoot = Path.Combine(_cacheRoot, "stage");
        var stagingDirectory = Path.Combine(stageRoot, "run-" + stamp);
        for (var suffix = 2; Directory.Exists(stagingDirectory); suffix++)
        {
            stagingDirectory = Path.Combine(stageRoot, $"run-{stamp}-{suffix}");
        }

        var preparation = await _installerBuilder.PrepareDirectRunAsync(
            new DirectRunRequest
            {
                Manifest = _manifest!,
                SourceDirectory = _packageRoot!,
                StagingDirectory = stagingDirectory,
                Selection = selection,
            },
            progress,
            _lifetime.Token);

        // Keep the staging folder until the user cleans up. AMD Setup is a chain of processes
        // (bootstrap Setup.exe, elevated AMDSoftwareInstaller.exe, helpers) and the bootstrap can
        // exit before the installation is done, so cleanup never runs automatically behind it.
        // The same guard applies when the user runs Setup.exe manually after "Build & show in folder".
        _pendingStageDirectories.Add(preparation.StagingDirectory);
        BuildStep.ResultSha256 = string.Empty;
        BuildStep.PromptVisible = false;
        BuildStep.CleanupVisible = true;
        Steps[3].IsDone = true;

        if (launchSetup)
        {
            BuildStep.ProgressFraction = 100;
            BuildStep.ProgressMessage = "Launching AMD Setup…";
            Process.Start(new ProcessStartInfo(preparation.SetupExecutablePath)
            {
                UseShellExecute = true,
                WorkingDirectory = preparation.StagingDirectory,
            });

            BuildStep.LastOutputPath = preparation.StagingDirectory;
            BuildStep.HasResult = true;
            BuildStep.ResultTitle = "AMD Setup launched";
            BuildStep.ResultDetails = $"Running directly from the trimmed staging folder (no repack, no .exe created):{Environment.NewLine}{preparation.StagingDirectory}";
            RefreshCleanupInfo();
            BuildStep.OutcomeText = "AMD Setup is starting from the trimmed staging folder. When the installation has finished, click 'Clean up now' below to remove the temporary files. 'Show in folder' opens this staging folder at any time.";
        }
        else
        {
            BuildStep.ProgressFraction = 100;
            BuildStep.ProgressMessage = "Ready to run";
            BuildStep.LastOutputPath = preparation.StagingDirectory;
            BuildStep.HasResult = true;
            BuildStep.ResultTitle = "Trimmed installer staged";
            BuildStep.ResultDetails = $"The trimmed installer folder is ready (no repack, no .exe created):{Environment.NewLine}{preparation.StagingDirectory}";
            RefreshCleanupInfo();
            BuildStep.OutcomeText = "AMD Setup was not started automatically in 'Build & show in folder'. The folder is open in Explorer: run Setup.exe there when you are ready, then click 'Clean up now' after the installation finishes.";
            BuildStep.OpenOutputFolderCommand.Execute(null);
        }
    }

    [RelayCommand]
    private async Task RunInstallerAsync()
    {
        if (string.IsNullOrWhiteSpace(_lastBuiltOutput) || !File.Exists(_lastBuiltOutput))
        {
            ErrorMessage = "The installer file could not be found. Create it again or check the output path.";
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo(_lastBuiltOutput) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            ErrorMessage = ex.Message;
            return;
        }

        BuildStep.PromptVisible = false;
        var cleanupNote = await FinishCleanupIfRequestedAsync();
        BuildStep.OutcomeText = "The installer is starting. You can close RadeonClean once AMD Setup is running." + cleanupNote;
    }

    [RelayCommand]
    private async Task KeepInstallerAsync()
    {
        BuildStep.PromptVisible = false;
        var cleanupNote = await FinishCleanupIfRequestedAsync();
        BuildStep.OutcomeText = "Created installer kept. Nothing else to do: the file stays where it is." + cleanupNote;
    }

    /// <summary>Runs the end-of-flow cleanup when the switch is on and returns a sentence for the outcome banner.</summary>
    private async Task<string> FinishCleanupIfRequestedAsync()
    {
        var usage = CacheCleanup.Measure(_cacheRoot);
        if (BuildStep.CleanupOnFinish && usage.Files > 0)
        {
            var inUse = StageDirectoriesInUse();
            var result = await Task.Run(() => CacheCleanup.Clean(_cacheRoot, inUse.Length > 0 ? inUse : null));
            PrunePendingStageDirectories();
            RefreshCleanupInfo();
            BuildStep.CleanupVisible = BuildStep.CanCleanup;
            var cleaned = result.BytesFreed > 0
                ? $" Cleaned up {InstallerBuilder.FormatBytes(result.BytesFreed)} of temporary files."
                : string.Empty;
            return cleaned + (inUse.Length > 0 ? " AMD Setup is still running, so its staging folder was kept." : string.Empty);
        }

        PrunePendingStageDirectories();
        RefreshCleanupInfo();
        BuildStep.CleanupVisible = BuildStep.CanCleanup;
        return BuildStep.CanCleanup
            ? " Temporary files were kept; you can clean them up below."
            : string.Empty;
    }

    [RelayCommand]
    private async Task CleanupNowAsync()
    {
        ErrorMessage = null;
        var inUse = StageDirectoriesInUse();
        var result = await Task.Run(() => CacheCleanup.Clean(_cacheRoot, inUse.Length > 0 ? inUse : null));
        PrunePendingStageDirectories();
        RefreshCleanupInfo();
        if (inUse.Length > 0)
        {
            BuildStep.CleanupVisible = true;
            BuildStep.OutcomeText = result.BytesFreed > 0
                ? $"Cleaned up {InstallerBuilder.FormatBytes(result.BytesFreed)} of temporary files. AMD Setup is still running, so its staging folder was kept; click Clean up now again after the installation finishes."
                : "AMD Setup is still running, so its staging folder was kept; click Clean up now again after the installation finishes.";
        }
        else
        {
            BuildStep.CleanupVisible = BuildStep.CanCleanup;
            BuildStep.OutcomeText = result.BytesFreed > 0
                ? $"Cleaned up {InstallerBuilder.FormatBytes(result.BytesFreed)} of temporary files."
                : "Nothing to clean up.";
        }
    }

    private void RefreshCleanupInfo()
    {
        PrunePendingStageDirectories();
        var usage = CacheCleanup.Measure(_cacheRoot);
        BuildStep.CanCleanup = usage.Files > 0;
        BuildStep.SetupRunning = _pendingStageDirectories.Count > 0;
        BuildStep.CleanupSummary = usage.Files == 0
            ? $"No temporary files left in {_cacheRoot}."
            : $"{InstallerBuilder.FormatBytes(usage.Bytes)} of temporary files in {_cacheRoot}: downloaded installers, unpacked driver files and staging folders. Your created installer file is not affected.";
    }

    private void PrunePendingStageDirectories()
    {
        foreach (var directory in _pendingStageDirectories.Where(directory => !Directory.Exists(directory)).ToArray())
        {
            _pendingStageDirectories.Remove(directory);
        }
    }

    /// <summary>
    /// Direct-run staging folders that must not be deleted right now. AMD Setup is a chain of
    /// processes and the bootstrap Setup.exe can exit before AMDSoftwareInstaller.exe finishes;
    /// deleting the staging folder while any of them runs makes the installer fail with
    /// "Error 186: Config folder Not Found". A staging folder counts as in use while its Setup.exe
    /// or AMDSoftwareInstaller.exe is still locked or an AMD installer process is running.
    /// </summary>
    private string[] StageDirectoriesInUse()
    {
        PrunePendingStageDirectories();
        if (_pendingStageDirectories.Count == 0)
        {
            return [];
        }

        if (IsAmdInstallerRunning())
        {
            return _pendingStageDirectories.ToArray();
        }

        return _pendingStageDirectories.Where(IsStagingFolderLocked).ToArray();
    }

    private static bool IsAmdInstallerRunning()
    {
        foreach (var name in AmdInstallerProcessNames)
        {
            try
            {
                if (Process.GetProcessesByName(name).Length > 0)
                {
                    return true;
                }
            }
            catch (InvalidOperationException)
            {
            }
        }

        return false;
    }

    private static bool IsStagingFolderLocked(string stagingDirectory) =>
        IsFileLocked(Path.Combine(stagingDirectory, "Setup.exe"))
        || IsFileLocked(Path.Combine(stagingDirectory, "Bin64", "AMDSoftwareInstaller.exe"));

    private static bool IsFileLocked(string path)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (IOException)
        {
            return true;
        }
        catch (UnauthorizedAccessException)
        {
            // Be conservative when the file cannot be checked.
            return true;
        }
    }

    // ---- driver acquisition ----

    private async Task PreparePackageAsync()
    {
        if (IsBusy)
        {
            return;
        }

        ErrorMessage = null;
        var useLocal = DriverStep.Kind == DriverSourceKind.Local;
        DriverRelease? release = null;
        string? localSource = null;
        string preparedKey;

        if (useLocal)
        {
            localSource = DriverStep.SourcePath?.Trim();
            if (string.IsNullOrWhiteSpace(localSource))
            {
                return;
            }

            preparedKey = "local:" + localSource;
        }
        else
        {
            release = DriverStep.Kind == DriverSourceKind.Auto
                ? DriverStep.BestRelease?.Release
                : DriverStep.SelectedRelease?.Release;
            if (release?.DownloadUri is null)
            {
                ErrorMessage = "No driver release is available. Wait for the catalog to load, press Refresh, or browse for a driver on this PC.";
                return;
            }

            preparedKey = "online:" + release.Id;
        }

        if (_inspection is not null && string.Equals(_preparedSource, preparedKey, StringComparison.OrdinalIgnoreCase))
        {
            CurrentStep = 1;
            return;
        }

        _inspection = null;
        _manifest = null;
        _lastPlan = null;
        _packageRoot = null;
        RefreshPlanPreview();

        IsBusy = true;
        BusyProgressPercent = 0;
        IsBusyIndeterminate = true;
        IsBusyProgressVisible = true;
        StatusMessage = useLocal ? "Preparing driver package…" : $"Preparing {release!.DisplayName}…";
        try
        {
            var packageRoot = useLocal
                ? await ResolveLocalSourceAsync(localSource!)
                : await ObtainOnlinePackageAsync(release!);

            var (manifests, manifestErrors) = await LoadManifestsAsync();
            if (manifests.Count == 0)
            {
                ErrorMessage = manifestErrors.Count > 0
                    ? "Manifest errors: " + string.Join(" | ", manifestErrors)
                    : $"No layout manifests found in \"{_manifestsDirectory}\". Add a manifest JSON (see manifests/README.md).";
                return;
            }

            ComponentManifest? matchedManifest = null;
            PackageInspection? matchedInspection = null;
            var bestFileCount = -1;
            foreach (var manifest in manifests)
            {
                var inspection = _inspector.Inspect(packageRoot, manifest);
                if (inspection.LayoutApplies)
                {
                    matchedManifest = manifest;
                    matchedInspection = inspection;
                    break;
                }

                bestFileCount = Math.Max(bestFileCount, inspection.TotalFiles);
            }

            if (matchedInspection is null || matchedManifest is null)
            {
                ErrorMessage = $"No manifest matched this package layout (checked: {string.Join(", ", manifests.Select(m => m.Layout))}; files found: {bestFileCount}). See manifests/README.md for how layouts are detected.";
                return;
            }

            // AMD publishes separate win11-a (RX 5000 / RX 6000) and win11-b (RX 7000 / RX 9000)
            // packages. Stop before building if the chosen package has no driver for the card;
            // otherwise AMD Setup fails later with Error 182 (unsupported hardware).
            var compatibilityError = DriverPackageCompatibility.ValidateForGpus(packageRoot, DriverStep.Gpus);
            if (compatibilityError is not null)
            {
                ErrorMessage = compatibilityError;
                return;
            }

            _manifest = matchedManifest;
            _inspection = matchedInspection;
            _packageRoot = packageRoot;
            _preparedSource = preparedKey;
            ComponentsStep.Load(matchedInspection);
            TweaksStep.Load(matchedManifest);
            RefreshPlanPreview();
            CurrentStep = 1;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is ManifestException or SevenZipException or IOException or UnauthorizedAccessException or InvalidOperationException or InvalidDataException or HttpRequestException or System.ComponentModel.Win32Exception)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
            IsBusyProgressVisible = false;
            IsBusyIndeterminate = false;
            BusyProgressPercent = 0;
            StatusMessage = string.Empty;
        }
    }

    private async Task<string> ResolveLocalSourceAsync(string source)
    {
        if (Directory.Exists(source))
        {
            return Path.GetFullPath(source);
        }

        if (!File.Exists(source))
        {
            throw new InvalidOperationException($"Path not found: {source}");
        }

        return await ExtractInstallerCachedAsync(source);
    }

    private async Task<string> ObtainOnlinePackageAsync(DriverRelease release)
    {
        var uri = release.DownloadUri ?? throw new InvalidOperationException("This release has no download link.");
        var fileName = Path.GetFileName(uri.AbsolutePath);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            fileName = $"radeon-driver-{release.Version}.exe";
        }

        var downloadsDirectory = Path.Combine(_cacheRoot, "downloads");
        Directory.CreateDirectory(downloadsDirectory);
        var destination = Path.Combine(downloadsDirectory, fileName);

        var existingLength = File.Exists(destination) ? new FileInfo(destination).Length : 0;
        var canReuse = DownloadCache.IsReusableExecutable(destination, release.SizeBytes);
        if (!canReuse)
        {
            BusyProgressPercent = 0;
            IsBusyIndeterminate = true;
            StatusMessage = $"Downloading {release.DisplayName} from amd.com…";
            var downloadProgress = new Progress<DownloadProgress>(p =>
            {
                if (p.Fraction is { } fraction)
                {
                    IsBusyIndeterminate = false;
                    BusyProgressPercent = Math.Clamp(fraction * 100, 0, 100);
                }
                else
                {
                    IsBusyIndeterminate = true;
                }

                var percent = p.Fraction is { } value ? $" {value:P0}" : string.Empty;
                var total = p.TotalBytes is { } totalBytes ? $" of {InstallerBuilder.FormatBytes(totalBytes)}" : string.Empty;
                var speed = p.BytesPerSecond > 1 ? $", {InstallerBuilder.FormatBytes((long)p.BytesPerSecond)}/s" : string.Empty;
                StatusMessage = $"Downloading {release.DisplayName}…{percent} ({InstallerBuilder.FormatBytes(p.BytesReceived)}{total}{speed})";
            });
            await _downloader.DownloadAsync(uri, destination, release.Sha256, downloadProgress, _lifetime.Token);
        }
        else
        {
            BusyProgressPercent = 100;
            IsBusyIndeterminate = false;
            StatusMessage = $"Using existing download ({InstallerBuilder.FormatBytes(existingLength)})…";
        }

        EnsureLooksLikeExecutable(destination);
        BusyProgressPercent = 0;
        IsBusyIndeterminate = true;
        StatusMessage = "Checking the downloaded installer…";
        return await ExtractInstallerCachedAsync(destination);
    }

    private static void EnsureLooksLikeExecutable(string path)
    {
        if (!DownloadCache.HasExecutableHeader(path))
        {
            throw new InvalidDataException("The downloaded file is not a Windows executable. AMD may have rejected the download request; try again later or browse for a driver on this PC.");
        }
    }

    /// <summary>
    /// Extracts an installer .exe with 7-Zip into the extract folder of the portable cache
    /// (cache\extract next to the program, or the %LOCALAPPDATA% fallback) and reuses it on later runs.
    /// </summary>
    private async Task<string> ExtractInstallerCachedAsync(string installerPath)
    {
        if (_sevenZip is null)
        {
            throw new InvalidOperationException("7-Zip tools (7zr.exe / 7zSD.sfx) were not found. Run scripts/fetch-7zip.ps1 and restart RadeonClean, or select an already-extracted package folder.");
        }

        var info = new FileInfo(installerPath);
        var safeName = new string(Path.GetFileNameWithoutExtension(installerPath)
            .Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' or '.' ? ch : '_')
            .ToArray());
        if (safeName.Length > 80)
        {
            safeName = safeName[..80];
        }

        var extractRoot = Path.Combine(_cacheRoot, "extract", $"{safeName}-{info.Length:x}");

        if (Directory.Exists(extractRoot) && Directory.EnumerateFiles(extractRoot).Any())
        {
            StatusMessage = "Using the cached driver package…";
            BusyProgressPercent = 100;
            IsBusyIndeterminate = false;
            return ResolveExtractedRoot(extractRoot);
        }

        TryDeleteDirectory(extractRoot);
        BusyProgressPercent = 0;
        IsBusyIndeterminate = false;
        StatusMessage = "Unpacking driver installer with 7-Zip… 0%";
        var extractProgress = new Progress<double>(p =>
        {
            IsBusyIndeterminate = false;
            BusyProgressPercent = Math.Clamp(p * 100, 0, 100);
            StatusMessage = $"Unpacking driver installer with 7-Zip… {p:P0}";
        });
        try
        {
            await _sevenZipRunner.ExtractAsync(_sevenZip, installerPath, extractRoot, extractProgress, _lifetime.Token);
        }
        catch
        {
            TryDeleteDirectory(extractRoot);
            throw;
        }

        return ResolveExtractedRoot(extractRoot);
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
            {
                Directory.Delete(path, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private async Task<(List<ComponentManifest> Manifests, List<string> Errors)> LoadManifestsAsync()
    {
        var manifests = new List<ComponentManifest>();
        var errors = new List<string>();
        if (!Directory.Exists(_manifestsDirectory))
        {
            return (manifests, errors);
        }

        foreach (var file in Directory.EnumerateFiles(_manifestsDirectory, "*.json").OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                manifests.Add(await ManifestLoader.LoadFromFileAsync(file, _lifetime.Token));
            }
            catch (ManifestException ex)
            {
                errors.Add($"{Path.GetFileName(file)}: {string.Join("; ", ex.Errors)}");
            }
            catch (IOException ex)
            {
                errors.Add($"{Path.GetFileName(file)}: {ex.Message}");
            }
        }

        return (manifests, errors);
    }

    private void RefreshPlanPreview()
    {
        if (_inspection is null || _manifest is null)
        {
            _lastPlan = null;
            PlanPreview = string.Empty;
            BuildStep.Issues.Clear();
            BuildStep.HasIssues = false;
            BuildStep.PlanSummary = "Choose a driver package first.";
            BuildStep.KeptSummary = string.Empty;
            BuildStep.ExcludedSummary = string.Empty;
            BuildStep.TweaksSummary = string.Empty;
            NotifyCommandStates();
            return;
        }

        var result = _planner.Plan(_inspection, CurrentSelection());
        _lastPlan = result.Plan;
        BuildStep.Issues.Clear();
        foreach (var issue in result.Issues)
        {
            BuildStep.Issues.Add(issue.Message);
        }

        BuildStep.HasIssues = result.Issues.Count > 0;
        if (result.Plan is not { } plan)
        {
            PlanPreview = "Resolve the issues below to continue.";
            BuildStep.PlanSummary = PlanPreview;
            BuildStep.KeptSummary = string.Empty;
            BuildStep.ExcludedSummary = string.Empty;
            BuildStep.TweaksSummary = string.Empty;
            NotifyCommandStates();
            return;
        }

        // Use the same parent-first order as the components step so grouped parts read naturally.
        IReadOnlyList<(string Id, string Title)> orderedTitles = ComponentsStep.Items.Count > 0
            ? ComponentsStep.Items.Select(i => (i.Id, i.Title)).ToList()
            : _manifest.Components.Select(c => (c.Id, c.Title)).ToList();
        var kept = plan.KeptComponentIds.ToHashSet(StringComparer.Ordinal);
        var excluded = plan.ExcludedComponentIds.ToHashSet(StringComparer.Ordinal);
        PlanPreview =
            $"Removing {plan.FilesRemoved:N0} file(s) ({InstallerBuilder.FormatBytes(plan.BytesRemoved)}) · keeping {plan.FilesRemaining:N0} file(s) ({InstallerBuilder.FormatBytes(plan.BytesRemaining)})";
        BuildStep.PlanSummary = PlanPreview;
        BuildStep.KeptSummary = "Keeping: " + string.Join(", ", orderedTitles.Where(t => kept.Contains(t.Id)).Select(t => t.Title));
        BuildStep.ExcludedSummary = excluded.Count == 0
            ? "Removing: nothing"
            : "Removing: " + string.Join(", ", orderedTitles.Where(t => excluded.Contains(t.Id)).Select(t => t.Title));
        BuildStep.TweaksSummary = plan.EnabledTweaks.Count == 0
            ? "Tweaks: none (all AMD background tasks kept)"
            : "Tweaks turned off: " + string.Join(", ", plan.EnabledTweaks.Select(t => t.Title));
        NotifyCommandStates();
    }

    private ComponentSelection CurrentSelection() => new()
    {
        ExcludedComponentIds = ComponentsStep.GetExcludedIds(),
        EnabledTweakIds = TweaksStep.GetEnabledIds(),
    };

    private static string ResolveExtractedRoot(string directory)
    {
        if (Directory.EnumerateFiles(directory).Any())
        {
            return directory;
        }

        var subdirectories = Directory.GetDirectories(directory);
        return subdirectories.Length == 1 ? subdirectories[0] : directory;
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
