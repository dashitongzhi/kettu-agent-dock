using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace AgentDock.Platform;

public static class ThemeHelper
{
    public static bool ResolveIsDark(string? colorMode)
    {
        if (string.Equals(colorMode, "dark", StringComparison.OrdinalIgnoreCase)) return true;
        if (string.Equals(colorMode, "light", StringComparison.OrdinalIgnoreCase)) return false;

        try
        {
            var raw = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme",
                1);
            return raw is int value && value == 0;
        }
        catch
        {
            return true;
        }
    }

    public static void ApplyPalette(ResourceDictionary resources, bool isDark)
    {
        resources["DockSurfaceBrush"] = new SolidColorBrush(isDark
            ? Color.FromRgb(0x1D, 0x1F, 0x25)
            : Color.FromRgb(0xFC, 0xFC, 0xFE));
        resources["DockBorderBrush"] = new SolidColorBrush(isDark
            ? Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)
            : Color.FromArgb(0x1F, 0x00, 0x00, 0x00));
        resources["DockTextBrush"] = new SolidColorBrush(isDark
            ? Color.FromRgb(0xF2, 0xF3, 0xF5)
            : Color.FromRgb(0x1A, 0x1C, 0x22));
        resources["DockSubtextBrush"] = new SolidColorBrush(isDark
            ? Color.FromRgb(0x9E, 0xA3, 0xAE)
            : Color.FromRgb(0x5E, 0x64, 0x70));
        resources["DockStripBrush"] = new SolidColorBrush(isDark
            ? Color.FromArgb(0xCC, 0x3A, 0x3F, 0x4B)
            : Color.FromArgb(0xCC, 0x60, 0x65, 0x72));
    }
}
