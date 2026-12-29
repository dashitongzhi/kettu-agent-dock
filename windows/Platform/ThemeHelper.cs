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

    public static bool AnimationsEnabled => SystemParameters.ClientAreaAnimation;

    public static void ApplyPalette(ResourceDictionary resources, bool isDark)
    {
        void SetBrush(string key, Color c)
        {
            var brush = new SolidColorBrush(c);
            brush.Freeze();
            resources[key] = brush;
        }

        // Match macOS dockInk / slate / wash / toolRun / semantic colors
        SetBrush("DockSurfaceBrush", isDark ? Color.FromRgb(0x1D, 0x1F, 0x25) : Color.FromRgb(0xFC, 0xFC, 0xFE));
        SetBrush("DockBorderBrush", isDark ? Color.FromArgb(0x28, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x18, 0x00, 0x00, 0x00));
        SetBrush("DockDividerBrush", isDark ? Color.FromArgb(0x1E, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x16, 0x00, 0x00, 0x00));
        SetBrush("DockTextBrush", isDark ? Color.FromRgb(0xF2, 0xF3, 0xF5) : Color.FromRgb(0x1D, 0x24, 0x30));
        SetBrush("DockSubtextBrush", isDark ? Color.FromRgb(0x9E, 0xA3, 0xAE) : Color.FromRgb(0x5E, 0x64, 0x70));
        SetBrush("DockWashBrush", isDark ? Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF) : Color.FromRgb(0xF1, 0xF3, 0xF7));
        SetBrush("DockHoverBrush", isDark ? Color.FromArgb(0x1A, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x12, 0x00, 0x00, 0x00));
        SetBrush("DockSlateBrush", isDark ? Color.FromRgb(0xF2, 0xF2, 0xF2) : Color.FromRgb(0x1D, 0x24, 0x30));
        SetBrush("DockSlateInverseBrush", isDark ? Color.FromRgb(0x1D, 0x1F, 0x25) : Color.FromRgb(0xFC, 0xFC, 0xFE));
        SetBrush("DockStripBrush", isDark ? Color.FromRgb(0x25, 0x28, 0x31) : Color.FromRgb(0xF2, 0xF3, 0xF7));
        SetBrush("DockToolBgBrush", isDark ? Color.FromRgb(0x2E, 0x30, 0x38) : Color.FromRgb(0xF2, 0xF3, 0xF6));
        SetBrush("DockCodeBgBrush", isDark ? Color.FromRgb(0x15, 0x17, 0x1C) : Color.FromRgb(0xEC, 0xEE, 0xF3));
        SetBrush("DockAccentBrush", isDark ? Color.FromRgb(0x5B, 0x9B, 0xF8) : Color.FromRgb(0x0A, 0x66, 0xE6));
        SetBrush("DockWarningBrush", isDark ? Color.FromRgb(0xFF, 0x9F, 0x0A) : Color.FromRgb(0xD9, 0x77, 0x06));
        SetBrush("DockWarningWashBrush", isDark ? Color.FromArgb(0x24, 0xFF, 0x9F, 0x0A) : Color.FromArgb(0x1C, 0xD9, 0x77, 0x06));
        SetBrush("DockErrorBrush", isDark ? Color.FromRgb(0xFF, 0x5A, 0x5F) : Color.FromRgb(0xDC, 0x26, 0x26));
        SetBrush("DockActivityBrush", isDark ? Color.FromRgb(0x5C, 0xDB, 0xA1) : Color.FromRgb(0x08, 0x75, 0x4A));
        SetBrush("DockUnreadBrush", isDark ? Color.FromRgb(0x5B, 0x9B, 0xF8) : Color.FromRgb(0x25, 0x63, 0xEB));
        SetBrush("DockHighlightBrush", isDark ? Color.FromArgb(0x30, 0x5B, 0x9B, 0xF8) : Color.FromArgb(0x24, 0x0A, 0x66, 0xE6));
        SetBrush("DockCardBgBrush", isDark ? Color.FromArgb(0x16, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x0D, 0x00, 0x00, 0x00));
        SetBrush("DockShadowColorBrush", isDark ? Color.FromArgb(0x88, 0x00, 0x00, 0x00) : Color.FromArgb(0x38, 0x00, 0x00, 0x00));
    }
}
