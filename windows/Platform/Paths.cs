using System.Diagnostics;
using System.IO;
using System.Text.Json;
using AgentDock.Protocol;

namespace AgentDock.Platform;

public static class Paths
{
    public static string KettuDataRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Kettu");

    public static string BotsDirectory => Path.Combine(KettuDataRoot, "bots");

    /// <summary>
    /// Kettu stores threads.db under state\threads.db on both macOS and Windows.
    /// Fall back to root threads.db only if the state path does not exist.
    /// </summary>
    public static string ThreadsDbPath
    {
        get
        {
            var statePath = Path.Combine(KettuDataRoot, "state", "threads.db");
            if (File.Exists(statePath)) return statePath;
            var rootPath = Path.Combine(KettuDataRoot, "threads.db");
            return File.Exists(rootPath) ? rootPath : statePath;
        }
    }

    public static string PrefsFilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AgentDock", "prefs.json");

    public static LocalPrefs LoadPrefs()
    {
        try
        {
            if (File.Exists(PrefsFilePath))
            {
                var json = File.ReadAllText(PrefsFilePath);
                var loaded = JsonSerializer.Deserialize<LocalPrefs>(json, JsonDefaults.Options);
                if (loaded is not null)
                {
                    loaded.Pins ??= [];
                    loaded.HiddenBots ??= [];
                    loaded.Offsets ??= new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                    if (loaded.Grouping is not ("最近" or "按项目" or "按状态"))
                    {
                        loaded.Grouping = "最近";
                    }
                    return loaded;
                }
            }
        }
        catch (Exception ex)
        {
            StdioClient.LogError($"Failed to load prefs: {ex.Message}");
        }
        return new LocalPrefs();
    }

    public static void SavePrefs(LocalPrefs prefs)
    {
        try
        {
            var dir = Path.GetDirectoryName(PrefsFilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(PrefsFilePath, JsonSerializer.Serialize(prefs, JsonDefaults.Options));
        }
        catch (Exception ex)
        {
            StdioClient.LogError($"Failed to save prefs: {ex.Message}");
        }
    }

    public static string BuildSessionUri(string sessionId) =>
        $"kettu://session/{Uri.EscapeDataString(sessionId)}";

    public static bool OpenSession(string sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId)) return false;
        var uri = BuildSessionUri(sessionId);
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            StdioClient.LogError($"Failed to open deep link {uri}: {ex.Message}");
            return false;
        }
    }

    public static bool OpenExternalUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme is not ("http" or "https")) return false;
        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            return true;
        }
        catch (Exception ex)
        {
            StdioClient.LogError($"Failed to open URL {url}: {ex.Message}");
            return false;
        }
    }
}
