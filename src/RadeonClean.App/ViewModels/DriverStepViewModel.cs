using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using RadeonClean.Core.Models;
using RadeonClean.Core.Platform;

namespace RadeonClean.App.ViewModels;

/// <summary>Step 1: detected GPUs and the local driver package source.</summary>
public sealed partial class DriverStepViewModel : ObservableObject
{
    public DriverStepViewModel(IGpuDetector gpuDetector)
    {
        ArgumentNullException.ThrowIfNull(gpuDetector);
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
        ? $"{AmdGpuCount} AMD display adapter(s) detected."
        : "No AMD display adapter detected — you can still prepare a package for another machine.";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSource))]
    [NotifyPropertyChangedFor(nameof(SourceDisplayName))]
    private string? _sourcePath;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SourceKindLabel))]
    private bool _sourceIsInstaller;

    public bool HasSource => !string.IsNullOrWhiteSpace(SourcePath);

    public string SourceDisplayName =>
        HasSource ? Path.GetFileName(SourcePath!.TrimEnd('\\', '/')) : string.Empty;

    public string SourceKindLabel => SourceIsInstaller
        ? "Installer (.exe) — will be unpacked with 7-Zip"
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
