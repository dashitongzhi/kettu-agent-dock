using AgentDock.Protocol;

namespace AgentDock.Core;

public enum ListGrouping
{
    Recent,
    Project,
    Status,
}

public enum SessionStatus
{
    Waiting,
    Failed,
    Active,
    Unread,
    Ready,
}

public static class GroupingExtensions
{
    public static readonly ListGrouping[] AllGroupings =
        [ListGrouping.Recent, ListGrouping.Project, ListGrouping.Status];

    public static readonly SessionStatus[] AllStatuses =
        [SessionStatus.Waiting, SessionStatus.Failed, SessionStatus.Active, SessionStatus.Unread, SessionStatus.Ready];

    public static string ToProtocolValue(this ListGrouping mode) => mode switch
    {
        ListGrouping.Recent => "最近",
        ListGrouping.Project => "按项目",
        ListGrouping.Status => "按状态",
        _ => "最近",
    };

    public static ListGrouping ParseGrouping(string? value) => value switch
    {
        "按项目" => ListGrouping.Project,
        "按状态" => ListGrouping.Status,
        _ => ListGrouping.Recent,
    };

    public static string ToDisplayName(this SessionStatus status) => status switch
    {
        SessionStatus.Waiting => "待处理",
        SessionStatus.Failed => "失败",
        SessionStatus.Active => "运行中",
        SessionStatus.Unread => "新回复",
        SessionStatus.Ready => "空闲",
        _ => "空闲",
    };
}

public sealed record SessionGroup(
    string Id,
    string Title,
    IReadOnlyList<SessionRow> Rows,
    SessionStatus? Status = null)
{
    public static IReadOnlyList<SessionGroup> Make(
        IReadOnlyList<SessionRow> rows,
        ListGrouping mode,
        IReadOnlyList<string>? projectOrder = null)
    {
        switch (mode)
        {
            case ListGrouping.Recent:
                return [new SessionGroup("recent", "", rows)];

            case ListGrouping.Status:
            {
                var groups = rows.GroupBy(r => r.Status).ToDictionary(g => g.Key, g => (IReadOnlyList<SessionRow>)g.ToList());
                var result = new List<SessionGroup>();
                foreach (var state in GroupingExtensions.AllStatuses)
                {
                    if (groups.TryGetValue(state, out var items))
                    {
                        result.Add(new SessionGroup("s:" + state.ToDisplayName(), state.ToDisplayName(), items, state));
                    }
                }
                return result;
            }

            case ListGrouping.Project:
            {
                static string ProjectKeyOf(SessionRow row)
                {
                    if (!string.IsNullOrEmpty(row.ProjectKey)) return "p:" + row.ProjectKey;
                    return row.Project == "无项目" ? "none" : "name:" + row.Project;
                }

                var groups = rows.GroupBy(ProjectKeyOf)
                    .ToDictionary(g => g.Key, g => (IReadOnlyList<SessionRow>)g.ToList(), StringComparer.Ordinal);
                var seen = new HashSet<string>(StringComparer.Ordinal);
                var keys = new List<string>();

                if (projectOrder is not null)
                {
                    foreach (var key in projectOrder)
                    {
                        if (groups.ContainsKey(key) && seen.Add(key)) keys.Add(key);
                    }
                }

                foreach (var row in rows)
                {
                    var key = ProjectKeyOf(row);
                    if (key != "none" && seen.Add(key)) keys.Add(key);
                }

                if (groups.ContainsKey("none") && seen.Add("none")) keys.Add("none");

                var names = new Dictionary<string, int>(StringComparer.Ordinal);
                var result = new List<SessionGroup>(keys.Count);
                foreach (var key in keys)
                {
                    var items = groups[key];
                    if (items.Count == 0) continue;
                    var first = items[0];
                    names[first.Project] = names.GetValueOrDefault(first.Project) + 1;
                    var count = names[first.Project];
                    var title = count > 1 ? $"{first.Project} · {count}" : first.Project;
                    result.Add(new SessionGroup(key, title, items));
                }
                return result;
            }

            default:
                return [new SessionGroup("recent", "", rows)];
        }
    }
}

public static class SessionLibrary
{
    /// <summary>
    /// Pinned rows are already on the rail. Empty query excludes them; non-empty query
    /// includes them first in rail order, matching title, project, agent, status, or bot name.
    /// </summary>
    public static List<SessionRow> Filter(
        IEnumerable<SessionRow> rows,
        IReadOnlyList<string> pins,
        string? query,
        Func<string, string?> botNameLookup)
    {
        var q = (query ?? "").Trim();
        var pinned = new HashSet<string>(pins, StringComparer.Ordinal);
        var pinIndex = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < pins.Count; i++) pinIndex.TryAdd(pins[i], i);

        var filtered = rows.Where(row =>
        {
            if (q.Length == 0) return !pinned.Contains(row.Id);
            var haystack = string.Join(" ",
                row.Title,
                row.Project,
                row.Agent ?? "",
                row.Status.ToDisplayName(),
                botNameLookup(row.Id) ?? "");
            return haystack.Contains(q, StringComparison.CurrentCultureIgnoreCase);
        }).ToList();

        filtered.Sort((a, b) =>
        {
            if (q.Length > 0)
            {
                var i = pinIndex.TryGetValue(a.Id, out var ai) ? ai : pins.Count;
                var j = pinIndex.TryGetValue(b.Id, out var bi) ? bi : pins.Count;
                if (i != j) return i.CompareTo(j);
            }
            if (a.Updated == b.Updated) return string.CompareOrdinal(a.Id, b.Id);
            return b.Updated.CompareTo(a.Updated);
        });

        return filtered;
    }
}

public static class PinOrganizer
{
    public const int MaxPins = 25;

    /// <summary>
    /// Default each local Bot with sessions to one avatar (preferring mainSessionId,
    /// otherwise most recently updated), excluding hiddenBots. Manual non-bot chats follow bots.
    /// </summary>
    public static List<string> Organize(
        IReadOnlyList<string> currentPins,
        IReadOnlyDictionary<string, SessionRow> rows,
        IReadOnlyDictionary<string, BotIcon> icons,
        ISet<string> hiddenBots,
        bool isLegacyUnmigrated = false)
    {
        var botGroups = icons.Keys
            .Where(id => rows.TryGetValue(id, out var r) && r.Bot)
            .GroupBy(id => icons[id].BotKey, StringComparer.Ordinal);

        var defaults = new List<string>();
        foreach (var group in botGroups)
        {
            var ids = group.ToList();
            if (ids.Count == 0) continue;
            var icon = icons[ids[0]];
            if (hiddenBots.Contains(icon.BotKey)) continue;
            if (!string.IsNullOrEmpty(icon.MainId) && ids.Contains(icon.MainId))
            {
                defaults.Add(icon.MainId);
            }
            else
            {
                ids.Sort((a, b) =>
                {
                    var x = rows.TryGetValue(a, out var ra) ? ra.Updated : 0;
                    var y = rows.TryGetValue(b, out var rb) ? rb.Updated : 0;
                    return x == y ? string.CompareOrdinal(a, b) : y.CompareTo(x);
                });
                defaults.Add(ids[0]);
            }
        }

        // Legacy migration: old first-run sample was 2 bots + 1 regular chat.
        var isSample = isLegacyUnmigrated
            && currentPins.Count == 3
            && rows.TryGetValue(currentPins[0], out var p0) && p0.Bot
            && rows.TryGetValue(currentPins[1], out var p1) && p1.Bot
            && rows.TryGetValue(currentPins[2], out var p2) && !p2.Bot;

        var bots = currentPins.Where(id => rows.TryGetValue(id, out var r) && r.Bot).ToList();
        if (isSample)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var deduped = new List<string>();
            foreach (var id in bots)
            {
                if (!icons.TryGetValue(id, out var icon))
                {
                    deduped.Add(id);
                    continue;
                }
                if (!seen.Add(icon.BotKey)) continue;
                var replacement = defaults.FirstOrDefault(d => icons.TryGetValue(d, out var di) && di.BotKey == icon.BotKey);
                deduped.Add(replacement ?? id);
            }
            bots = deduped;
        }

        var chats = isSample
            ? new List<string>()
            : currentPins.Where(id => !rows.TryGetValue(id, out var r) || !r.Bot).ToList();

        var keys = new HashSet<string>(
            bots.Where(icons.ContainsKey).Select(id => icons[id].BotKey),
            StringComparer.Ordinal);

        defaults.Sort(StringComparer.Ordinal);
        foreach (var id in defaults)
        {
            if (bots.Count + chats.Count >= MaxPins) break;
            if (icons.TryGetValue(id, out var icon) && keys.Add(icon.BotKey))
            {
                bots.Add(id);
            }
        }

        var next = new List<string>(Math.Min(MaxPins, bots.Count + chats.Count));
        next.AddRange(bots);
        next.AddRange(chats);
        if (next.Count > MaxPins) next.RemoveRange(MaxPins, next.Count - MaxPins);
        return next;
    }

    public static List<string> SortBotsFirst(IReadOnlyList<string> pins, IReadOnlyDictionary<string, SessionRow> rows)
    {
        var bots = pins.Where(id => rows.TryGetValue(id, out var r) && r.Bot);
        var chats = pins.Where(id => !rows.TryGetValue(id, out var r) || !r.Bot);
        return bots.Concat(chats).Distinct(StringComparer.Ordinal).Take(MaxPins).ToList();
    }
}
