using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;

namespace AgentDock.Core;

public enum PendingCardKind
{
    Permission,
    Question,
    Original,
}

public sealed record PendingChoice(
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("description")] string? Description = null)
{
    [JsonIgnore]
    public string AccessibleName =>
        string.IsNullOrEmpty(Description) ? Label : $"{Label}, {Description}";
}

public sealed record PendingQuestion(
    [property: JsonPropertyName("question")] string Question,
    [property: JsonPropertyName("options")] IReadOnlyList<PendingChoice> Options,
    [property: JsonPropertyName("multiSelect")] bool MultiSelect,
    [property: JsonPropertyName("allowsText")] bool AllowsText,
    [property: JsonPropertyName("secret")] bool Secret)
{
    [JsonIgnore]
    public string Title =>
        Question.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries)
            .Select(s => s.Trim())
            .FirstOrDefault(s => s.Length > 0) ?? Question;

    [JsonIgnore]
    public bool AcceptsText => AllowsText || Options.Count == 0;
}

public sealed record PendingCard(
    string Session,
    string Entry,
    string Id,
    PendingCardKind Kind,
    PendingQuestion? Question = null,
    string? OriginalMessage = null);

/// <summary>
/// Strictly read-only inspector for Kettu's local threads.db.
/// Never writes, migrates, creates, or locks Kettu's database.
/// </summary>
public static class PendingStore
{
    private const int MaxBytes = 512 * 1024;
    private const int MaxToolRows = 96;

    private sealed class EntryRecordDto
    {
        [JsonPropertyName("id")] public string? Id { get; set; }
        [JsonPropertyName("kind")] public string? Kind { get; set; }
        [JsonPropertyName("permission")] public PermissionDto? Permission { get; set; }
        [JsonPropertyName("question")] public string? Question { get; set; }
        [JsonPropertyName("permissionResult")] public JsonElement? PermissionResult { get; set; }
    }

    private sealed class PermissionDto
    {
        [JsonPropertyName("requestId")] public string? RequestId { get; set; }
        [JsonPropertyName("questions")] public List<PendingQuestion>? Questions { get; set; }
        [JsonPropertyName("plan")] public JsonElement? Plan { get; set; }
        [JsonPropertyName("elicitation")] public JsonElement? Elicitation { get; set; }
    }

    public static List<PendingCard>? Load(string sessionId, string? dbPath = null)
    {
        if (string.IsNullOrEmpty(sessionId) || sessionId.Contains('\0')) return null;
        var path = dbPath ?? Platform.Paths.ThreadsDbPath;
        if (!File.Exists(path)) return null;

        try
        {
            var csb = new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false,
                DefaultTimeout = 1,
            };

            using var conn = new SqliteConnection(csb.ConnectionString);
            conn.Open();

            using (var pragma = conn.CreateCommand())
            {
                pragma.CommandText = "PRAGMA busy_timeout = 80;";
                pragma.ExecuteNonQuery();
            }

            using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""
                SELECT entry_id, json FROM entries
                WHERE session_id = $sid AND kind = 'tool'
                ORDER BY pos DESC LIMIT {MaxToolRows}
                """;
            cmd.Parameters.AddWithValue("$sid", sessionId);

            var result = new List<PendingCard>();
            using var reader = cmd.ExecuteReader();
            while (reader.Read())
            {
                if (reader.IsDBNull(0) || reader.IsDBNull(1)) continue;
                var entryId = reader.GetString(0);
                var raw = reader.GetString(1);
                var data = Unpack(raw);
                if (data is null) continue;
                var card = Parse(data, sessionId, entryId);
                if (card is not null) result.Add(card);
            }

            result.Reverse();
            return result;
        }
        catch
        {
            return null;
        }
    }

    public static byte[]? Unpack(string value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        if (Encoding.UTF8.GetByteCount(value) >= MaxBytes) return null;

        if (!value.StartsWith("KTGZ:", StringComparison.Ordinal))
        {
            return value.Contains("\"requestId\"", StringComparison.Ordinal)
                ? Encoding.UTF8.GetBytes(value)
                : null;
        }

        byte[] compressed;
        try
        {
            compressed = Convert.FromBase64String(value[5..]);
        }
        catch
        {
            return null;
        }

        try
        {
            using var input = new MemoryStream(compressed, writable: false);
            using var gzip = new GZipStream(input, CompressionMode.Decompress);
            using var output = new MemoryStream();
            var buffer = new byte[8192];
            int total = 0;
            int read;
            while ((read = gzip.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += read;
                if (total >= MaxBytes) return null;
                output.Write(buffer, 0, read);
            }
            var bytes = output.ToArray();
            var text = Encoding.UTF8.GetString(bytes);
            return text.Contains("\"requestId\"", StringComparison.Ordinal) ? bytes : null;
        }
        catch
        {
            return null;
        }
    }

    public static PendingCard? Parse(byte[] data, string sessionId, string entryId)
    {
        EntryRecordDto? record;
        try
        {
            record = JsonSerializer.Deserialize<EntryRecordDto>(data);
        }
        catch
        {
            return null;
        }

        if (record is null
            || record.Kind != "tool"
            || record.Id != entryId
            || (record.PermissionResult.HasValue && record.PermissionResult.Value.ValueKind != JsonValueKind.Null)
            || record.Permission is null
            || string.IsNullOrEmpty(record.Permission.RequestId))
        {
            return null;
        }

        var p = record.Permission;
        bool hasPlan = p.Plan.HasValue && p.Plan.Value.ValueKind != JsonValueKind.Null;
        bool hasElicitation = p.Elicitation.HasValue && p.Elicitation.Value.ValueKind != JsonValueKind.Null;

        if (hasPlan || hasElicitation)
        {
            return new PendingCard(sessionId, entryId, p.RequestId, PendingCardKind.Original,
                OriginalMessage: "请在原会话确认这张卡片");
        }

        if (p.Questions is not null)
        {
            if (p.Questions.Any(q => q.Secret))
            {
                return new PendingCard(sessionId, entryId, p.RequestId, PendingCardKind.Original,
                    OriginalMessage: "敏感问题仅在原会话回答");
            }

            if (p.Questions.Count == 1)
            {
                var q = p.Questions[0];
                var opts = q.Options ?? [];
                if (!string.IsNullOrEmpty(q.Title)
                    && opts.Count <= 48
                    && opts.Select(o => o.AccessibleName).Distinct(StringComparer.Ordinal).Count() == opts.Count)
                {
                    return new PendingCard(sessionId, entryId, p.RequestId, PendingCardKind.Question, Question: q);
                }
            }

            return new PendingCard(sessionId, entryId, p.RequestId, PendingCardKind.Original,
                OriginalMessage: "请在原会话回答整组问题");
        }

        if (record.Question is not null)
        {
            return new PendingCard(sessionId, entryId, p.RequestId, PendingCardKind.Original,
                OriginalMessage: "请在原会话选择答案");
        }

        return new PendingCard(sessionId, entryId, p.RequestId, PendingCardKind.Permission);
    }
}
