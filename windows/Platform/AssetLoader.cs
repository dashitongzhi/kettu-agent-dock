using System.Collections.Concurrent;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AgentDock.Platform;

/// <summary>
/// Loads bundled assets (colors.json, origami preset PNGs, agent mark PNGs) and
/// local read-only user avatar images safely in both normal and PublishSingleFile builds.
/// </summary>
public static class AssetLoader
{
    private static readonly ConcurrentDictionary<string, BitmapSource?> ImageCache = new(StringComparer.OrdinalIgnoreCase);

    public static string? ReadColorsJson()
    {
        try
        {
            var asm = typeof(AssetLoader).Assembly;
            using var stream = asm.GetManifestResourceStream("AgentDock.assets.colors.json");
            if (stream is not null)
            {
                using var reader = new StreamReader(stream);
                return reader.ReadToEnd();
            }
        }
        catch
        {
            // Fallback to file on disk
        }

        try
        {
            var diskPath = Path.Combine(AppContext.BaseDirectory, "assets", "colors.json");
            if (File.Exists(diskPath)) return File.ReadAllText(diskPath);
        }
        catch
        {
            // Ignore
        }
        return null;
    }

    public static BitmapSource? LoadPresetImage(string preset, string palette)
    {
        if (string.IsNullOrEmpty(preset) || string.IsNullOrEmpty(palette)) return null;
        var relative = $"assets/{preset}-{palette}.png";
        return LoadBundledPng(relative);
    }

    public static BitmapSource? LoadAgentMark(string agent, bool isDark)
    {
        var key = Core.BotIconStore.NormalizeAgentMarkKey(agent);
        if (key is null) return null;
        var relative = $"assets/marks/{key}-{(isDark ? "dark" : "light")}.png";
        return LoadBundledPng(relative);
    }

    public static BitmapSource? LoadBundledPng(string relativePath)
    {
        return ImageCache.GetOrAdd(relativePath, path =>
        {
            // 1. Try WPF packed Resource (works in PublishSingleFile=true)
            try
            {
                var uri = new Uri($"pack://application:,,,/AgentDock;component/{path}", UriKind.Absolute);
                var info = Application.GetResourceStream(uri);
                if (info?.Stream is not null)
                {
                    using var s = info.Stream;
                    return DecodeFrozen(s, 256);
                }
            }
            catch
            {
                // Fallback to disk
            }

            // 2. Try disk relative to AppContext.BaseDirectory
            try
            {
                var full = Path.Combine(AppContext.BaseDirectory, path.Replace('/', Path.DirectorySeparatorChar));
                if (File.Exists(full))
                {
                    using var fs = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    return DecodeFrozen(fs, 256);
                }
            }
            catch
            {
                // Ignore
            }
            return null;
        });
    }

    public static BitmapSource? LoadLocalImageBytes(byte[] bytes, int maxPixelSize = 512)
    {
        if (bytes.Length == 0) return null;
        try
        {
            using var ms = new MemoryStream(bytes, writable: false);
            return DecodeFrozen(ms, maxPixelSize);
        }
        catch
        {
            return null;
        }
    }

    private static BitmapSource DecodeFrozen(Stream stream, int decodePixelWidth)
    {
        var bmp = new BitmapImage();
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
        if (decodePixelWidth > 0) bmp.DecodePixelWidth = decodePixelWidth;
        bmp.StreamSource = stream;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    public static Color IntToColor(int rgb) =>
        Color.FromRgb((byte)((rgb >> 16) & 0xFF), (byte)((rgb >> 8) & 0xFF), (byte)(rgb & 0xFF));
}
