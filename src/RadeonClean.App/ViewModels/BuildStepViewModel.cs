using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace RadeonClean.App.ViewModels;

/// <summary>Step 4: summary, output path, build mode, progress, the final run/keep prompt and cleanup.</summary>
public sealed partial class BuildStepViewModel : ObservableObject
{
    public ObservableCollection<string> Issues { get; } = [];

    [ObservableProperty]
    private string _outputPath = string.Empty;

    /// <summary>Folder where fast-mode staging folders (run-*) are created inside the RadeonClean cache.</summary>
    [ObservableProperty]
    private string _stagingRootPath = string.Empty;

    [ObservableProperty]
    private string _planSummary = "Choose a driver package first.";

    [ObservableProperty]
    private string _keptSummary = string.Empty;

    [ObservableProperty]
    private string _excludedSummary = string.Empty;

    [ObservableProperty]
    private string _tweaksSummary = string.Empty;

    [ObservableProperty]
    private bool _hasIssues;

    [ObservableProperty]
    private bool _isBuilding;

    [ObservableProperty]
    private double _progressFraction;

    [ObservableProperty]
    private string _progressMessage = string.Empty;

    [ObservableProperty]
    private bool _hasResult;

    [ObservableProperty]
    private string _resultTitle = string.Empty;

    [ObservableProperty]
    private string _resultDetails = string.Empty;

    [ObservableProperty]
    private string _resultSha256 = string.Empty;

    /// <summary>True after an installer file was created: asks the user to run it or keep the file.</summary>
    [ObservableProperty]
    private bool _promptVisible;

    [ObservableProperty]
    private string _outcomeText = string.Empty;

    [ObservableProperty]
    private string? _lastOutputPath;

    /// <summary>The fast direct-run path is the default; creating an installer file is opt-in.</summary>
    [ObservableProperty]
    private bool _isSaveMode;

    [ObservableProperty]
    private bool _isRunMode = true;

    /// <summary>Shows the cleanup card (direct runs right away, created installers after the prompt).</summary>
    [ObservableProperty]
    private bool _cleanupVisible;

    /// <summary>Cleanup is enabled by default; the switch lets the user keep the cache instead.</summary>
    [ObservableProperty]
    private bool _cleanupOnFinish = true;

    [ObservableProperty]
    private string _cleanupSummary = string.Empty;

    [ObservableProperty]
    private bool _canCleanup;

    /// <summary>True while a direct-run AMD Setup launched by RadeonClean is still running.</summary>
    [ObservableProperty]
    private bool _setupRunning;

    public bool HasPlanDetails => !string.IsNullOrWhiteSpace(KeptSummary);

    partial void OnKeptSummaryChanged(string value) => OnPropertyChanged(nameof(HasPlanDetails));

    public bool HasOutcome => !string.IsNullOrWhiteSpace(OutcomeText);

    partial void OnOutcomeTextChanged(string value) => OnPropertyChanged(nameof(HasOutcome));

    /// <summary>True when LastOutputPath points at an existing created installer or staged folder.</summary>
    public bool HasExistingOutput =>
        !string.IsNullOrWhiteSpace(LastOutputPath)
        && (File.Exists(LastOutputPath) || Directory.Exists(LastOutputPath));

    /// <summary>
    /// Before a build this names the build-and-show action for the selected mode; after a build
    /// it turns into "Show in folder" and opens the existing result without rebuilding.
    /// </summary>
    public string BuildAndShowButtonText
    {
        get
        {
            if (HasExistingOutput)
            {
                return "Show in folder";
            }

            return IsRunMode ? "Build & show in folder" : "Create & show in folder";
        }
    }

    partial void OnLastOutputPathChanged(string? value)
    {
        OnPropertyChanged(nameof(HasExistingOutput));
        OnPropertyChanged(nameof(BuildAndShowButtonText));
    }

    partial void OnIsSaveModeChanged(bool value)
    {
        if (value)
        {
            IsRunMode = false;
        }

        OnPropertyChanged(nameof(BuildAndShowButtonText));
    }

    partial void OnIsRunModeChanged(bool value)
    {
        if (value)
        {
            IsSaveMode = false;
        }

        OnPropertyChanged(nameof(BuildAndShowButtonText));
    }

    [RelayCommand]
    private void BrowseOutput()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Create the self-extracting installer file as",
            Filter = "Executable (*.exe)|*.exe",
            FileName = string.IsNullOrWhiteSpace(OutputPath) ? "RadeonClean_AMD_Setup.exe" : Path.GetFileName(OutputPath),
            OverwritePrompt = true,
        };
        var directory = Path.GetDirectoryName(OutputPath);
        if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
        {
            dialog.InitialDirectory = directory;
        }

        if (dialog.ShowDialog() == true)
        {
            OutputPath = dialog.FileName;
        }
    }

    [RelayCommand]
    private void OpenOutputFolder()
    {
        var lastExists = !string.IsNullOrWhiteSpace(LastOutputPath)
            && (File.Exists(LastOutputPath) || Directory.Exists(LastOutputPath));
        var path = lastExists ? LastOutputPath! : OutputPath;
        try
        {
            if (!string.IsNullOrWhiteSpace(path) && Directory.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
            }
            else if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
            }
            else if (!string.IsNullOrWhiteSpace(path))
            {
                var directory = Path.GetDirectoryName(path);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                    Process.Start(new ProcessStartInfo("explorer.exe", $"\"{directory}\"") { UseShellExecute = true });
                }
            }
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            // Opening Explorer is best-effort.
        }
    }
}
