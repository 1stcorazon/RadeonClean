using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

namespace RadeonClean.App;

public sealed class InverseBoolToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

public sealed class NotEmptyToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is string text && !string.IsNullOrWhiteSpace(text) ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>Renders a toggle switch state as "On" / "Off", like the WinUI ToggleSwitch label.</summary>
public sealed class OnOffConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? "On" : "Off";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}

/// <summary>
/// Maps a manifest icon name (for example "usb_plug") to the matching IconUsbPlug geometry
/// resource in Themes/Icons.xaml. Unknown or empty names fall back to a neutral cube icon.
/// </summary>
public sealed class IconNameToGeometryConverter : IValueConverter
{
    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        var resources = Application.Current?.Resources;
        if (resources is null)
        {
            return null;
        }

        if (value is string name && !string.IsNullOrWhiteSpace(name))
        {
            var key = "Icon" + string.Concat(name
                .Split(['_', '-', ' '], StringSplitOptions.RemoveEmptyEntries)
                .Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
            if (resources[key] is Geometry geometry)
            {
                return geometry;
            }
        }

        return resources["IconCube"] as Geometry;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Binding.DoNothing;
}
