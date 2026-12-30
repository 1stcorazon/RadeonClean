using System.IO;
using System.Net;
using System.Net.Http;
using System.Windows;
using System.Windows.Threading;
using RadeonClean.App.ViewModels;
using RadeonClean.Core.Catalog;
using RadeonClean.Core.Download;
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
        var http = CreateHttpClient();
        var catalog = new AmdDriverCatalog(http);
        var downloader = new DriverDownloader(http);
        var viewModel = new MainViewModel(new WindowsGpuDetector(), manifestsDirectory, sevenZip, catalog, downloader);
        var window = new MainWindow { DataContext = viewModel };
        MainWindow = window;
        window.Show();
    }

    private static HttpClient CreateHttpClient()
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = DecompressionMethods.All,
            AllowAutoRedirect = true,
        };
        var client = new HttpClient(handler) { Timeout = TimeSpan.FromHours(2) };

        // amd.com only serves its driver pages quickly to browser-like user agents.
        client.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("en-US,en;q=0.9");

        // drivers.amd.com rejects downloads without an amd.com referer (it redirects to an error page).
        client.DefaultRequestHeaders.Referrer = new Uri("https://www.amd.com/");
        return client;
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.Message, "RadeonClean: unexpected error", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
