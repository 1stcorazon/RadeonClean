using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using RadeonClean.Core.Inspection;
using RadeonClean.Core.Manifests;
using RadeonClean.Core.Models;
using RadeonClean.Core.Packaging;
using RadeonClean.Core.Platform;
using RadeonClean.Core.Planning;

namespace RadeonClean.App.ViewModels;

public sealed partial class StepIndicator(int number, string title) : ObservableObject
{
    public int Number { get; } = number;

    public string Title { get; } = title;

    [ObservableProperty]
    private bool _isCurrent;

    [ObservableProperty]
    private bool _isDone;
}

/// <summary>Wizard shell: step navigation, package preparation, plan preview and build.</summary>
public sealed partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly string _manifestsDirectory;
    private readonly SevenZipOptions? _sevenZip;
    private readonly SevenZipRunner _sevenZipRunner;
    private readonly InstallerBuilder _installerBuilder;
    private readonly BuildPlanner _planner = new();
    private readonly PackageInspector _inspector = new();
    private readonly CancellationTokenSource _lifetime = new();
    private ComponentManifest? _manifest;
    private PackageInspection? _inspection;
    private BuildPlan? _lastPlan;
    private string? _packageRoot;
    private string? _preparedSource;

    public MainViewModel(IGpuDetector gpuDetector, string manifestsDirectory, SevenZipOptions? sevenZip)
    {
        ArgumentNullException.ThrowIfNull(gpuDetector);
        _manifestsDirectory = manifestsDirectory;
        _sevenZip = sevenZip;
        _sevenZipRunner = new SevenZipRunner();
        _installerBuilder = new InstallerBuilder(_sevenZipRunner);

        DriverStep = new DriverStepViewModel(gpuDetector);
        ComponentsStep = new ComponentsStepViewModel();
        TweaksStep = new TweaksStepViewModel();
        BuildStep = new BuildStepViewModel { OutputPath = DefaultOutputPath() };
        Steps =
        [
            new StepIndicator(1, "Driver") { IsCurrent = true },
            new StepIndicator(2, "Components"),
            new StepIndicator(3, "Tweaks"),
            new StepIndicator(4, "Build & install"),
        ];
        SevenZipStatus = sevenZip is null
            ? "7-Zip tools missing — run scripts/fetch-7zip.ps1"
            : "7-Zip tools ready";

        ComponentsStep.SelectionChanged += (_, _) => RefreshPlanPreview();
        TweaksStep.SelectionChanged += (_, _) => RefreshPlanPreview();
        DriverStep.PropertyChanged += OnDriverStepPropertyChanged;
        BuildStep.PropertyChanged += OnBuildStepPropertyChanged;

        RefreshPlanPreview();
    }

    public DriverStepViewModel DriverStep { get; }

    public ComponentsStepViewModel ComponentsStep { get; }

    public TweaksStepViewModel TweaksStep { get; }

    public BuildStepViewModel BuildStep { get; }

    public ObservableCollection<StepIndicator> Steps { get; }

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

    [ObservableProperty]
    private string _planPreview = string.Empty;

    /// <summary>Starts in dark mode (the default); the header toggle switches live.</summary>
    [ObservableProperty]
    private bool _isDarkTheme = ThemeManager.IsDark;

    partial void OnIsDarkThemeChanged(bool value) =>
        ThemeManager.Apply(value ? AppTheme.Dark : AppTheme.Light);

    public object CurrentStepContent => CurrentStep switch
    {
        0 => DriverStep,
        1 => ComponentsStep,
        2 => TweaksStep,
        _ => BuildStep,
    };

    public bool IsLastStep => CurrentStep >= 3;

    public string StepCounterText => $"Step {CurrentStep + 1} of 4";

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
        NotifyCommandStates();
    }

    partial void OnIsBusyChanged(bool value) => NotifyCommandStates();

    private void OnDriverStepPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DriverStepViewModel.SourcePath))
        {
            _preparedSource = null;
            StatusMessage = string.Empty;
            NotifyCommandStates();
        }
    }

    private void OnBuildStepPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BuildStepViewModel.OutputPath))
        {
            NotifyCommandStates();
        }
    }

    private void NotifyCommandStates()
    {
        NextCommand.NotifyCanExecuteChanged();
        BackCommand.NotifyCanExecuteChanged();
        BuildCommand.NotifyCanExecuteChanged();
    }

    private bool CanNext() => !IsBusy && CurrentStep switch
    {
        0 => !string.IsNullOrWhiteSpace(DriverStep.SourcePath),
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
        _sevenZip is not null &&
        !string.IsNullOrWhiteSpace(BuildStep.OutputPath);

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
    private async Task BuildAsync()
    {
        if (_manifest is null || _packageRoot is null || _sevenZip is null)
        {
            return;
        }

        ErrorMessage = null;
        BuildStep.HasResult = false;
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
                    CompressionLevel = 5,
                },
                progress,
                _lifetime.Token);

            BuildStep.HasResult = true;
            BuildStep.ResultTitle = "Installer ready";
            BuildStep.ResultDetails = $"{result.OutputPath}  ·  {InstallerBuilder.FormatBytes(result.OutputBytes)}";
            BuildStep.ResultSha256 = result.OutputSha256;
            BuildStep.ProgressFraction = 100;
            BuildStep.ProgressMessage = "Done";
            Steps[3].IsDone = true;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is BuildFailedException or SevenZipException or IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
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

    private async Task PreparePackageAsync()
    {
        var source = DriverStep.SourcePath?.Trim();
        if (string.IsNullOrWhiteSpace(source))
        {
            return;
        }

        if (_inspection is not null && string.Equals(_preparedSource, source, StringComparison.OrdinalIgnoreCase))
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
        try
        {
            string packageRoot;
            if (Directory.Exists(source))
            {
                packageRoot = Path.GetFullPath(source);
            }
            else if (File.Exists(source))
            {
                if (_sevenZip is null)
                {
                    ErrorMessage = "7-Zip tools (7zr.exe / 7zSD.sfx) were not found. Run scripts/fetch-7zip.ps1 and restart RadeonClean, or select an already-extracted package folder.";
                    return;
                }

                var extractRoot = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "RadeonClean",
                    "extract",
                    Path.GetFileNameWithoutExtension(source) + "-" + Guid.NewGuid().ToString("N")[..8]);
                StatusMessage = "Unpacking driver installer with 7-Zip…";
                var extractProgress = new Progress<double>(p => StatusMessage = $"Unpacking driver installer… {p:P0}");
                await _sevenZipRunner.ExtractAsync(_sevenZip, source, extractRoot, extractProgress, _lifetime.Token);
                packageRoot = ResolveExtractedRoot(extractRoot);
            }
            else
            {
                ErrorMessage = $"Path not found: {source}";
                return;
            }

            var (manifests, manifestErrors) = await LoadManifestsAsync();
            if (manifests.Count == 0)
            {
                ErrorMessage = manifestErrors.Count > 0
                    ? "Manifest errors: " + string.Join(" | ", manifestErrors)
                    : $"No layout manifests found in \"{_manifestsDirectory}\". Add a manifest JSON — see manifests/README.md.";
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

            _manifest = matchedManifest;
            _inspection = matchedInspection;
            _packageRoot = packageRoot;
            _preparedSource = source;
            ComponentsStep.Load(matchedInspection);
            TweaksStep.Load(matchedManifest);
            RefreshPlanPreview();
            CurrentStep = 1;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex) when (ex is ManifestException or SevenZipException or IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            IsBusy = false;
            StatusMessage = string.Empty;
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

        var titles = _manifest.Components.ToDictionary(c => c.Id, c => c.Title, StringComparer.Ordinal);
        PlanPreview =
            $"Removing {plan.FilesRemoved:N0} file(s) ({InstallerBuilder.FormatBytes(plan.BytesRemoved)}) · keeping {plan.FilesRemaining:N0} file(s) ({InstallerBuilder.FormatBytes(plan.BytesRemaining)})";
        BuildStep.PlanSummary = PlanPreview;
        BuildStep.KeptSummary = "Keeping: " + string.Join(", ", plan.KeptComponentIds.Select(id => titles.GetValueOrDefault(id, id)));
        BuildStep.ExcludedSummary = plan.ExcludedComponentIds.Count == 0
            ? "Removing: nothing"
            : "Removing: " + string.Join(", ", plan.ExcludedComponentIds.Select(id => titles.GetValueOrDefault(id, id)));
        BuildStep.TweaksSummary = plan.EnabledTweaks.Count == 0
            ? "Tweaks: none selected"
            : "Tweaks: " + string.Join(", ", plan.EnabledTweaks.Select(t => t.Title));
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

    private static string DefaultOutputPath()
    {
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        var baseDirectory = Directory.Exists(downloads)
            ? downloads
            : Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Path.Combine(baseDirectory, "RadeonClean_AMD_Setup.exe");
    }

    public void Dispose()
    {
        _lifetime.Cancel();
        _lifetime.Dispose();
    }
}
