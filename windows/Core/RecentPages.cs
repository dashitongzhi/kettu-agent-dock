namespace AgentDock.Core;

/// <summary>
/// In-memory recent page preview for a handful of chats. Never persist
/// these previews, drafts, permissions, or the state of a pending request.
/// </summary>
public sealed class RecentPages<T>
{
    private sealed record Entry(string Id, double Updated, double Time, List<T> Rows);

    private readonly List<Entry> _entries = [];
    public int MaxEntries { get; }
    public double MaxAgeSeconds { get; }

    public RecentPages(int maxEntries = 12, double maxAgeSeconds = 180)
    {
        MaxEntries = Math.Max(1, maxEntries);
        MaxAgeSeconds = Math.Max(1, maxAgeSeconds);
    }

    public void Store(IReadOnlyList<T> rows, string id, double updated, double now)
    {
        Remove(id);
        if (rows.Count == 0) return;
        if (_entries.Count >= MaxEntries) _entries.RemoveAt(0);
        var tail = rows.Count > 10 ? rows.Skip(rows.Count - 10).ToList() : new List<T>(rows);
        _entries.Add(new Entry(id, updated, now, tail));
    }

    public IReadOnlyList<T>? Preview(string id, double updated, double now)
    {
        foreach (var entry in _entries)
        {
            if (string.Equals(entry.Id, id, StringComparison.Ordinal)
                && entry.Updated == updated
                && now - entry.Time < MaxAgeSeconds)
            {
                return entry.Rows;
            }
        }
        return null;
    }

    public void Remove(string id) =>
        _entries.RemoveAll(e => string.Equals(e.Id, id, StringComparison.Ordinal));

    public void Clear() => _entries.Clear();
}
