using System.Text.Json;
using System.Text.Json.Serialization;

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
}

public sealed record LocalPrefs
{
    [JsonPropertyName("left")] public bool Left { get; set; }
    [JsonPropertyName("auto")] public bool Auto { get; set; } = true;
    [JsonPropertyName("quiet")] public bool Quiet { get; set; }
    [JsonPropertyName("display")] public string Display { get; set; } = "";
    [JsonPropertyName("grouping")] public string Grouping { get; set; } = "最近";
    [JsonPropertyName("pins")] public List<string> Pins { get; set; } = [];
}
