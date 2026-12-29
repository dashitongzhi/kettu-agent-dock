using System.Text.Json;
using System.Text.Json.Serialization;
using AgentDock.Core;

namespace AgentDock.Protocol;

public static class JsonDefaults
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };
}

public sealed record InboundMessage
{
    [JsonPropertyName("type")] public string Type { get; init; } = "";
    [JsonPropertyName("id")] public string? Id { get; init; }
    [JsonPropertyName("token")] public int? Token { get; init; }
    [JsonPropertyName("before")] public int? Before { get; init; }
    [JsonPropertyName("first")] public int? First { get; init; }
    [JsonPropertyName("moreBefore")] public bool? MoreBefore { get; init; }
    [JsonPropertyName("preview")] public bool? Preview { get; init; }
    [JsonPropertyName("queued")] public bool? Queued { get; init; }
    [JsonPropertyName("updated")] public double? Updated { get; init; }
    [JsonPropertyName("colorMode")] public string? ColorMode { get; init; }
    [JsonPropertyName("locale")] public string? Locale { get; init; }
    [JsonPropertyName("detail")] public string? Detail { get; init; }
    [JsonPropertyName("operation")] public string? Operation { get; init; }
    [JsonPropertyName("title")] public string? Title { get; init; }
    [JsonPropertyName("tool")] public string? Tool { get; init; }
    [JsonPropertyName("command")] public string? Command { get; init; }
    [JsonPropertyName("paths")] public List<string>? Paths { get; init; }
    [JsonPropertyName("projectOrder")] public List<string>? ProjectOrder { get; init; }
    [JsonPropertyName("rows")] public List<SessionRow>? Rows { get; init; }
    [JsonPropertyName("row")] public SessionRow? Row { get; init; }
    [JsonPropertyName("turns")] public List<TurnItem>? Turns { get; init; }
    [JsonPropertyName("left")] public bool? Left { get; init; }
    [JsonPropertyName("auto")] public bool? Auto { get; init; }
    [JsonPropertyName("quiet")] public bool? Quiet { get; init; }
    [JsonPropertyName("grouping")] public string? Grouping { get; init; }
    [JsonPropertyName("display")] public string? Display { get; init; }
}

public sealed record SessionRow
{
    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("title")] public string Title { get; init; } = "";
    [JsonPropertyName("bot")] public bool Bot { get; init; }
    [JsonPropertyName("project")] public string Project { get; init; } = "无项目";
    [JsonPropertyName("projectKey")] public string? ProjectKey { get; init; }
    [JsonPropertyName("agent")] public string Agent { get; init; } = "";
    [JsonPropertyName("state")] public string State { get; init; } = "";
    [JsonPropertyName("doing")] public string? Doing { get; init; }
    [JsonPropertyName("waitingCount")] public int WaitingCount { get; init; }
    [JsonPropertyName("backgroundWork")] public bool BackgroundWork { get; init; }
    [JsonPropertyName("updated")] public double Updated { get; init; }
    [JsonPropertyName("attention")] public string Attention { get; init; } = "none";

    [JsonIgnore]
    public bool Waiting =>
        string.Equals(Attention, "permission", StringComparison.Ordinal) ||
        string.Equals(State, "awaiting_permission", StringComparison.Ordinal);

    [JsonIgnore]
    public bool Active =>
        string.Equals(State, "running", StringComparison.Ordinal) ||
        string.Equals(State, "starting", StringComparison.Ordinal);

    // A nonblocking question may coexist with work. Keep its attention
    // badge and grouping without suppressing an ongoing turn.
    [JsonIgnore]
    public bool ShowsActivity
    {
        get
        {
            if (State is "failed" or "auth_required") return false;
            if (BackgroundWork) return true;
            if (!Active || Doing is "approval" or "question") return false;
            return !Waiting || Doing is not null;
        }
    }

    [JsonIgnore]
    public SessionStatus Status
    {
        get
        {
            if (Waiting || State == "auth_required" || (Active && Doing is "approval" or "question"))
                return SessionStatus.Waiting;
            if (ShowsActivity) return SessionStatus.Active;
            if (Attention == "error" || State == "failed") return SessionStatus.Failed;
            if (Attention == "unread") return SessionStatus.Unread;
            return SessionStatus.Ready;
        }
    }

    [JsonIgnore]
    public string Label
    {
        get
        {
            if (Waiting) return Doing == "question" ? "等你回答" : "等你处理";
            if (State == "auth_required") return "需要登录";
            return Status == SessionStatus.Ready ? "" : Status.ToDisplayName();
        }
    }

    [JsonIgnore]
    public string ActivityLabel
    {
        get
        {
            if (!ShowsActivity) return Label;
            if (State == "starting") return "启动中";
            if (!Active && BackgroundWork) return "后台运行";
            return Doing switch
            {
                "thinking" => "思考中",
                "execute" => "执行中",
                "read" => "读取中",
                "search" => "搜索中",
                "fetch" => "获取中",
                "edit" => "编辑中",
                "writing" => "回复中",
                "compacting" => "整理中",
                "waiting_background" => "等待后台",
                "waiting_model" => "等待模型",
                _ => "运行中",
            };
        }
    }
}

public sealed record TurnItem
{
    [JsonPropertyName("number")] public int Number { get; init; }
    [JsonPropertyName("user")] public string User { get; init; } = "";
    [JsonPropertyName("assistant")] public string Assistant { get; init; } = "";
    [JsonPropertyName("steps")] public List<ToolStep>? Steps { get; init; }
    [JsonPropertyName("omitted")] public int Omitted { get; init; }
}

public sealed record ToolStep
{
    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("kind")] public string Kind { get; init; } = "";
    [JsonPropertyName("status")] public string Status { get; init; } = "";
    [JsonPropertyName("title")] public string Title { get; init; } = "";
    [JsonPropertyName("output")] public string Output { get; init; } = "";

    [JsonIgnore]
    public bool Working => Status is "pending" or "in_progress";

    [JsonIgnore]
    public string StatusLabel => Status switch
    {
        "failed" => "失败",
        "cancelled" => "已取消",
        "pending" => "等待中",
        "in_progress" => "执行中",
        _ => "完成",
    };

    [JsonIgnore]
    public string KindGlyph => Kind switch
    {
        "execute" or "command" => "⌘",
        "edit" => "✎",
        "read" => "📄",
        "search" => "⌕",
        "fetch" => "🌐",
        _ => "⚙",
    };
}

public sealed class LocalPrefs
{
    [JsonPropertyName("left")] public bool Left { get; set; }
    [JsonPropertyName("auto")] public bool Auto { get; set; } = true;
    [JsonPropertyName("quiet")] public bool Quiet { get; set; }
    [JsonPropertyName("display")] public string Display { get; set; } = "";
    [JsonPropertyName("grouping")] public string Grouping { get; set; } = "最近";
    [JsonPropertyName("pins")] public List<string> Pins { get; set; } = [];
    [JsonPropertyName("hiddenBots")] public List<string> HiddenBots { get; set; } = [];
    [JsonPropertyName("offsets")] public Dictionary<string, double> Offsets { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    [JsonPropertyName("migratedRailPins")] public bool MigratedRailPins { get; set; }
}
