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

    public static string ThreadsDbPath => Path.Combine(KettuDataRoot, "threads.db");

    public static string PrefsFilePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AgentDock", "prefs.json");

    public static LocalPrefs LoadPrefs()
    {
        try
        {
            if (File.Exists(PrefsFilePath))
            {
                var json = File.ReadAllText(PrefsFilePath);
                return JsonSerializer.Deserialize<LocalPrefs>(json, JsonDefaults.Options) ?? new LocalPrefs();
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

    public static void OpenSession(string sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId)) return;
        var uri = $"kettu://session/{Uri.EscapeDataString(sessionId)}";
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            StdioClient.LogError($"Failed to open deep link {uri}: {ex.Message}");
        }
    }
}
