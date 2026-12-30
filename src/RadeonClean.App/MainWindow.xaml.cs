using System.Windows;

namespace RadeonClean.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Closed += OnClosed;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        ThemeManager.ThemeChanged += OnThemeChanged;
        ThemeManager.ApplyWindowChrome(this);
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        ThemeManager.ThemeChanged -= OnThemeChanged;
        (DataContext as IDisposable)?.Dispose();
    }

    private void OnThemeChanged(object? sender, EventArgs e) => ThemeManager.ApplyWindowChrome(this);
}
