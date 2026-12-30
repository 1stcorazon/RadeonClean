using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;

namespace RadeonClean.App.ViewModels;

/// <summary>Step 4: summary, output path, progress and result.</summary>
public sealed partial class BuildStepViewModel : ObservableObject
{
    public ObservableCollection<string> Issues { get; } = [];

    [ObservableProperty]
    private string _outputPath = string.Empty;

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

    public bool HasPlanDetails => !string.IsNullOrWhiteSpace(KeptSummary);

    partial void OnKeptSummaryChanged(string value) => OnPropertyChanged(nameof(HasPlanDetails));

    [RelayCommand]
    private void BrowseOutput()
    {
        var dialog = new SaveFileDialog
        {
            Title = "Save the self-extracting installer as",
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
        try
        {
            if (!string.IsNullOrWhiteSpace(OutputPath) && File.Exists(OutputPath))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{OutputPath}\"") { UseShellExecute = true });
            }
            else if (!string.IsNullOrWhiteSpace(OutputPath))
            {
                var directory = Path.GetDirectoryName(OutputPath);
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
