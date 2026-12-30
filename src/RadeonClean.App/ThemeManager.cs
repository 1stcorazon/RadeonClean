using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace RadeonClean.App;

public enum AppTheme
{
    Dark,
    Light,
}

/// <summary>Swaps the palette dictionary at runtime and keeps the window title bar in sync.</summary>
public static class ThemeManager
{
    private const string DarkUri = "pack://application:,,,/RadeonClean;component/Themes/Dark.xaml";
    private const string LightUri = "pack://application:,,,/RadeonClean;component/Themes/Light.xaml";

    public static AppTheme Current { get; private set; } = AppTheme.Dark;

    public static bool IsDark => Current == AppTheme.Dark;

    public static event EventHandler? ThemeChanged;

    public static void Apply(AppTheme theme)
    {
        Current = theme;
        if (Application.Current?.Resources is ResourceDictionary resources && resources.MergedDictionaries.Count > 0)
        {
            var source = new Uri(theme == AppTheme.Dark ? DarkUri : LightUri, UriKind.Absolute);
            resources.MergedDictionaries[0] = new ResourceDictionary { Source = source };
        }

        ThemeChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>Enables or disables the dark window title bar (Windows 10 2004+ / Windows 11).</summary>
    public static void ApplyWindowChrome(Window window)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            var handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero)
            {
                return;
            }

            var value = IsDark ? 1 : 0;
            const int UseImmersiveDarkMode = 20; // DWMWA_USE_IMMERSIVE_DARK_MODE
            const int UseImmersiveDarkModeBefore20H1 = 19;
            if (DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref value, sizeof(int)) != 0)
            {
                _ = DwmSetWindowAttribute(handle, UseImmersiveDarkModeBefore20H1, ref value, sizeof(int));
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
        }
    }

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
