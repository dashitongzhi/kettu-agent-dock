using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AgentDock.Core;

public sealed record AvatarCrop(
    [property: JsonPropertyName("scale")] double Scale,
    [property: JsonPropertyName("x")] double X,
    [property: JsonPropertyName("y")] double Y);

public sealed class BotIcon
{
    public string BotKey { get; init; } = "";
    public string? MainId { get; init; }
    public string Name { get; init; } = "";
    public string Palette { get; init; } = "fox";
    public string? Monogram { get; init; }
    public string? Preset { get; init; }
    public byte[]? ImageBytes { get; init; }
    public AvatarCrop? Crop { get; init; }
}

public static class BotIconStore
{
    private const long MaxConfigBytes = 2_000_000;
    private const long MaxImageBytes = 12_000_000;

    private static readonly string[] AllowedAvatarFiles = ["avatar.png", "avatar.jpg", "avatar.webp"];
    private static readonly string[] FallbackPalettes = ["slate", "sage", "rose", "amber", "cyan", "plum", "indigo"];

    private static readonly Dictionary<string, string> LegacyPresets = new(StringComparer.Ordinal)
    {
        ["architect"] = "fox",
        ["sentinel"] = "penguin",
        ["scribe"] = "bear",
        ["courier"] = "rabbit",
        ["compass"] = "lion",
        ["anvil"] = "elephant",
        ["spark"] = "whale",
    };

    private sealed class BotConfigDto
    {
        [JsonPropertyName("mainSessionId")] public string? MainSessionId { get; set; }
        [JsonPropertyName("chats")] public List<BotChatDto>? Chats { get; set; }
        [JsonPropertyName("avatar")] public BotAvatarDto? Avatar { get; set; }
        [JsonPropertyName("name")] public string? Name { get; set; }
    }

    private sealed class BotChatDto
    {
        [JsonPropertyName("sessionId")] public string? SessionId { get; set; }
    }

    private sealed class BotAvatarDto
    {
        [JsonPropertyName("kind")] public string? Kind { get; set; }
        [JsonPropertyName("preset")] public string? Preset { get; set; }
        [JsonPropertyName("palette")] public string? Palette { get; set; }
        [JsonPropertyName("file")] public string? File { get; set; }
        [JsonPropertyName("text")] public string? Text { get; set; }
        [JsonPropertyName("crop")] public AvatarCrop? Crop { get; set; }
    }

    private static Dictionary<string, Dictionary<string, int[]>>? _colors;

    public static Dictionary<string, Dictionary<string, int[]>> LoadColors(string? jsonOverride = null)
    {
        if (jsonOverride is not null)
        {
            return ParseColors(jsonOverride);
        }
        if (_colors is not null) return _colors;
        var json = Platform.AssetLoader.ReadColorsJson();
        _colors = json is not null ? ParseColors(json) : new Dictionary<string, Dictionary<string, int[]>>(StringComparer.Ordinal);
        return _colors;
    }

    private static Dictionary<string, Dictionary<string, int[]>> ParseColors(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, int[]>>>(json)
                ?? new Dictionary<string, Dictionary<string, int[]>>(StringComparer.Ordinal);
        }
        catch
        {
            return new Dictionary<string, Dictionary<string, int[]>>(StringComparer.Ordinal);
        }
    }

    public static int? ResolvePaletteRgb(string palette, string part, bool isDark, Dictionary<string, Dictionary<string, int[]>>? colors = null)
    {
        var map = colors ?? LoadColors();
        if (map.TryGetValue(palette, out var parts) && parts.TryGetValue(part, out var pair) && pair.Length >= 2)
        {
            return pair[isDark ? 1 : 0];
        }
        return null;
    }

    public static string FallbackPaletteForId(string sessionId)
    {
        var hash = 0;
        foreach (var b in System.Text.Encoding.UTF8.GetBytes(sessionId))
        {
            hash = (hash * 31 + b) % FallbackPalettes.Length;
        }
        return FallbackPalettes[Math.Abs(hash) % FallbackPalettes.Length];
    }

    public static string? NormalizeAgentMarkKey(string? agent)
    {
        if (string.IsNullOrEmpty(agent)) return null;
        var tilde = agent.IndexOf('~');
        var raw = (tilde >= 0 ? agent[..tilde] : agent).ToLowerInvariant();
        if (raw.Length == 0) return null;
        foreach (var ch in raw)
        {
            var ok = (ch >= 'a' && ch <= 'z') || (ch >= '0' && ch <= '9') || ch == '-';
            if (!ok) return null;
        }
        return raw;
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            var attrs = File.GetAttributes(path);
            return (attrs & FileAttributes.ReparsePoint) != 0;
        }
        catch
        {
            return true;
        }
    }

    private static byte[]? ReadSafeFile(string path, long limit)
    {
        try
        {
            if (!File.Exists(path) || IsReparsePoint(path)) return null;
            var info = new FileInfo(path);
            if (info.Length <= 0 || info.Length > limit) return null;
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var buffer = new byte[info.Length];
            var total = 0;
            while (total < buffer.Length)
            {
                var read = fs.Read(buffer, total, buffer.Length - total);
                if (read <= 0) break;
                total += read;
            }
            return total == buffer.Length ? buffer : buffer[..total];
        }
        catch
        {
            return null;
        }
    }

    public static Dictionary<string, BotIcon> Read(
        ISet<string> sessions,
        string rootDirectory,
        Dictionary<string, Dictionary<string, int[]>>? colorsOverride = null)
    {
        var result = new Dictionary<string, BotIcon>(StringComparer.Ordinal);
        if (sessions.Count == 0 || string.IsNullOrEmpty(rootDirectory) || !Directory.Exists(rootDirectory))
        {
            return result;
        }

        var colors = colorsOverride ?? LoadColors();
        string[] dirs;
        try
        {
            dirs = Directory.GetDirectories(rootDirectory);
        }
        catch
        {
            return result;
        }

        foreach (var dir in dirs)
        {
            var name = Path.GetFileName(dir);
            if (string.IsNullOrEmpty(name) || name.StartsWith('.')) continue;
            if (IsReparsePoint(dir)) continue;

            var configBytes = ReadSafeFile(Path.Combine(dir, "bot.json"), MaxConfigBytes);
            if (configBytes is null) continue;

            BotConfigDto? bot;
            try
            {
                bot = JsonSerializer.Deserialize<BotConfigDto>(configBytes);
            }
            catch
            {
                continue;
            }
            if (bot is null) continue;

            var matched = new List<string>();
            if (!string.IsNullOrEmpty(bot.MainSessionId) && sessions.Contains(bot.MainSessionId))
            {
                matched.Add(bot.MainSessionId);
            }
            if (bot.Chats is not null)
            {
                foreach (var chat in bot.Chats)
                {
                    if (!string.IsNullOrEmpty(chat.SessionId) && sessions.Contains(chat.SessionId) && !matched.Contains(chat.SessionId))
                    {
                        matched.Add(chat.SessionId);
                    }
                }
            }
            if (matched.Count == 0) continue;

            var avatar = bot.Avatar ?? new BotAvatarDto { Kind = "preset" };
            var palette = !string.IsNullOrEmpty(avatar.Palette) && colors.ContainsKey(avatar.Palette)
                ? avatar.Palette
                : "fox";

            string? monogram = null;
            string? preset = null;
            byte[]? imageBytes = null;
            AvatarCrop? crop = null;

            switch (avatar.Kind)
            {
                case "image":
                    if (!string.IsNullOrEmpty(avatar.File) && AllowedAvatarFiles.Contains(avatar.File, StringComparer.Ordinal))
                    {
                        imageBytes = ReadSafeFile(Path.Combine(dir, avatar.File), MaxImageBytes);
                        if (imageBytes is not null) crop = avatar.Crop;
                    }
                    break;

                case "monogram":
                {
                    var trimmed = (avatar.Text ?? "").Trim();
                    if (trimmed.Length > 0)
                    {
                        monogram = (trimmed.Length > 2 ? trimmed[..2] : trimmed).ToUpperInvariant();
                    }
                    break;
                }

                default:
                {
                    var raw = string.IsNullOrEmpty(avatar.Preset) ? "fox" : avatar.Preset;
                    var mapped = LegacyPresets.TryGetValue(raw, out var leg) ? leg : raw;
                    if (mapped.Length > 0 && mapped.All(c => (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z')))
                    {
                        preset = mapped.ToLowerInvariant();
                    }
                    break;
                }
            }

            var icon = new BotIcon
            {
                BotKey = name,
                MainId = bot.MainSessionId,
                Name = bot.Name ?? "",
                Palette = palette,
                Monogram = monogram,
                Preset = preset,
                ImageBytes = imageBytes,
                Crop = crop,
            };

            foreach (var id in matched)
            {
                result[id] = icon;
            }
        }

        return result;
    }
}
