using System.IO;
using System.Windows;
using System.Windows.Threading;
using RadeonClean.App.ViewModels;
using RadeonClean.Core.Packaging;
using RadeonClean.Core.Platform;

namespace RadeonClean.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        var manifestsDirectory = Path.Combine(AppContext.BaseDirectory, "manifests");
        var sevenZip = SevenZipLocator.Find();
        var viewModel = new MainViewModel(new WindowsGpuDetector(), manifestsDirectory, sevenZip);
        var window = new MainWindow { DataContext = viewModel };
        MainWindow = window;
        window.Show();
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "RadeonClean — unexpected error", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
