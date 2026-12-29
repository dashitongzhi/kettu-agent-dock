using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;

namespace AgentDock.Core;

public sealed record ReplyCard(string Title, IReadOnlyList<string> Columns, IReadOnlyList<IReadOnlyList<string>> Rows)
{
    private static readonly string[] LinkColumnNames = ["链接", "地址", "网址", "url", "link", "href"];
    private static readonly Regex BareDomainRegex = new(@"^(?:[a-zA-Z0-9-]+\.)+[a-zA-Z]{2,}(/|$)", RegexOptions.Compiled);
    private static readonly Regex KeyPrefixRegex = new(@"^[a-zA-Z]+:", RegexOptions.Compiled);

    public int? LinkIndex
    {
        get
        {
            for (int i = 0; i < Columns.Count; i++)
            {
                if (LinkColumnNames.Contains(Columns[i].ToLowerInvariant())) return i;
            }
            for (int i = 1; i < Columns.Count; i++)
            {
                if (Rows.Count > 0 && Rows.All(r => i < r.Count && ParseSafeUrl(r[i]) is not null))
                {
                    return i;
                }
            }
            return null;
        }
    }

    public static Uri? ParseSafeUrl(string? cell)
    {
        if (string.IsNullOrWhiteSpace(cell)) return null;
        var address = cell.Trim();
        var mark = address.IndexOf("](", StringComparison.Ordinal);
        if (mark >= 0 && address.EndsWith(')'))
        {
            address = address[(mark + 2)..^1];
        }
        if (address.StartsWith('<') && address.EndsWith('>') && address.Length >= 2)
        {
            address = address[1..^1];
        }
        if (BareDomainRegex.IsMatch(address))
        {
            address = "https://" + address;
        }
        if (!Uri.TryCreate(address, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme is not ("https" or "http")) return null;
        if (string.IsNullOrEmpty(uri.Host)) return null;
        if (!string.IsNullOrEmpty(uri.UserInfo)) return null;
        return uri;
    }

    public static List<string> ParseCells(string line)
    {
        var s = line.Trim();
        if (!s.StartsWith('|') && !s.Contains(" | ", StringComparison.Ordinal)) return [];
        if (s.StartsWith("- ", StringComparison.Ordinal) || s.StartsWith("* ", StringComparison.Ordinal))
        {
            s = s[2..];
        }
        if (s.StartsWith('|')) s = s[1..];

        var result = new List<string>();
        var field = new StringBuilder();
        foreach (var c in s)
        {
            if (c == '|' && field.Length > 0 && field[^1] == '\\')
            {
                field[^1] = '|';
            }
            else if (c == '|')
            {
                result.Add(field.ToString().Trim());
                field.Clear();
            }
            else
            {
                field.Append(c);
            }
        }
        if (field.Length > 0)
        {
            result.Add(field.ToString().Trim());
        }
        return result;
    }

    public static ReplyCard? TryParse(IReadOnlyList<string> lines)
    {
        var headings = new List<string>();
        var data = new List<IReadOnlyList<string>>();
        var title = "";

        foreach (var raw in lines)
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.StartsWith("title:", StringComparison.OrdinalIgnoreCase))
            {
                title = line[6..].Trim();
                if (title.Length > 1 && title[0] == '"' && title[^1] == '"')
                {
                    title = title[1..^1];
                }
                continue;
            }

            var cells = ParseCells(line);
            if (cells.Count == 0)
            {
                if (KeyPrefixRegex.IsMatch(line)) continue;
                return null;
            }

            if (cells.All(c => c.Contains('-') && c.All(ch => ch is '-' or ':'))) continue;
            if (headings.Count == 0)
            {
                headings = cells;
                continue;
            }
            if (cells.Count > headings.Count) return null;
            while (cells.Count < headings.Count) cells.Add("");
            data.Add(cells);
        }

        return data.Count > 0 ? new ReplyCard(title, headings, data) : null;
    }
}

public abstract record ReplyPart;
public sealed record ProsePart(string Text, IReadOnlyList<ReplyLine> Lines) : ReplyPart;
public sealed record CardPart(ReplyCard Card) : ReplyPart;

public enum ReplyLineKind
{
    Normal,
    Heading,
    Code,
}

public sealed record ReplyInline(
    string Text,
    bool Bold = false,
    bool Italic = false,
    bool Code = false,
    Uri? Link = null);

public sealed record ReplyLine(
    ReplyLineKind Kind,
    int HeadingLevel,
    IReadOnlyList<ReplyInline> Inlines,
    string PlainText);

public sealed class PreparedReply
{
    public IReadOnlyList<ReplyPart> Parts { get; }

    public PreparedReply(string text)
    {
        Parts = ReplyParser.ParseParts(text);
    }

    private static readonly ConcurrentDictionary<string, PreparedReply> Cache = new(StringComparer.Ordinal);
    private const int MaxCacheEntries = 96;

    public static PreparedReply Load(string text)
    {
        if (Cache.TryGetValue(text, out var hit)) return hit;
        if (Cache.Count >= MaxCacheEntries) Cache.Clear();
        var built = new PreparedReply(text);
        return Cache.GetOrAdd(text, built);
    }

    public static void Prepare(string text)
    {
        if (!string.IsNullOrEmpty(text)) _ = Load(text);
    }
}

public static class ReplyParser
{
    private static readonly HashSet<string> SkippedUiKinds = new(StringComparer.OrdinalIgnoreCase)
    {
        "app", "code", "draft",
    };

    private static readonly Regex InlineTokenRegex = new(
        @"`([^`]+)`|\[([^\]]+)\]\(([^)]+)\)|\*\*(.+?)\*\*|(?<!\*)\*([^*]+)\*(?!\*)|(https?://[^\s<>()]+)",
        RegexOptions.Compiled);

    public static List<ReplyPart> ParseParts(string text)
    {
        var normalized = text.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = normalized.Split('\n');
        var parts = new List<ReplyPart>();
        int start = 0, i = 0;

        void Flush(int end)
        {
            if (end <= start) return;
            var value = string.Join('\n', lines[start..end]).Trim('\n');
            if (value.Length > 0)
            {
                parts.Add(new ProsePart(value, FormatLines(value)));
            }
        }

        while (i < lines.Length)
        {
            var trimmed = lines[i].Trim();
            if (!trimmed.StartsWith("```", StringComparison.Ordinal) && !trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                i++;
                continue;
            }

            var fenceChar = trimmed[0];
            int fenceLen = 0;
            while (fenceLen < trimmed.Length && trimmed[fenceLen] == fenceChar) fenceLen++;
            var fence = trimmed[..fenceLen];

            int end = -1;
            for (int j = i + 1; j < lines.Length; j++)
            {
                var closing = lines[j].Trim();
                if (closing.StartsWith(fence, StringComparison.Ordinal) && closing.All(c => c == fenceChar))
                {
                    end = j;
                    break;
                }
            }

            if (end < 0)
            {
                i++;
                continue;
            }

            var info = trimmed[fenceLen..].ToLowerInvariant()
                .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (info.Length > 0 && info[0] == "ui" && (info.Length < 2 || !SkippedUiKinds.Contains(info[1])))
            {
                var body = lines[(i + 1)..end];
                var card = ReplyCard.TryParse(body);
                if (card is not null)
                {
                    Flush(i);
                    parts.Add(new CardPart(card));
                    start = end + 1;
                }
            }

            i = end + 1;
        }

        Flush(lines.Length);
        return parts;
    }

    public static List<ReplyLine> FormatLines(string text)
    {
        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        var output = new List<ReplyLine>(lines.Length);
        int? closing = null;

        for (int i = 0; i < lines.Length; i++)
        {
            var raw = lines[i];
            var trimmed = raw.Trim();

            if (closing == i)
            {
                closing = null;
                continue;
            }

            // Either end can be truncated by the history API. Never let a lone
            // opening/closing fence turn the rest of the reply into a code block.
            if (closing is null && (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal)))
            {
                var fc = trimmed[0];
                int fl = 0;
                while (fl < trimmed.Length && trimmed[fl] == fc) fl++;
                var marker = trimmed[..fl];
                for (int j = i + 1; j < lines.Length; j++)
                {
                    var tail = lines[j].Trim();
                    if (tail.StartsWith(marker, StringComparison.Ordinal) && tail.All(c => c == fc))
                    {
                        closing = j;
                        break;
                    }
                }
                continue;
            }

            if (closing is not null)
            {
                output.Add(new ReplyLine(ReplyLineKind.Code, 0, [new ReplyInline(raw, Code: true)], raw));
                continue;
            }

            var line = raw;
            int level = 0;
            while (level < line.Length && line[level] == '#') level++;
            bool isHeading = level is > 0 and <= 6 && line.Length > level && line[level] == ' ';
            if (isHeading) line = line[(level + 1)..];
            if (line.StartsWith("- ", StringComparison.Ordinal) || line.StartsWith("* ", StringComparison.Ordinal))
            {
                line = "• " + line[2..];
            }

            var needsMarkdown = line.IndexOfAny(['*', '_', '`', '[', '~', '\\', '<', '>']) >= 0
                || line.Contains("://", StringComparison.Ordinal);

            if (!needsMarkdown)
            {
                output.Add(new ReplyLine(
                    isHeading ? ReplyLineKind.Heading : ReplyLineKind.Normal,
                    isHeading ? level : 0,
                    [new ReplyInline(line)],
                    line));
                continue;
            }

            var inlines = ParseInlines(line);
            var plain = string.Concat(inlines.Select(x => x.Text));
            output.Add(new ReplyLine(
                isHeading ? ReplyLineKind.Heading : ReplyLineKind.Normal,
                isHeading ? level : 0,
                inlines,
                plain));
        }

        return output;
    }

    public static string ToPlainText(string text) =>
        string.Join('\n', FormatLines(text).Select(l => l.PlainText));

    public static List<ReplyInline> ParseInlines(string line)
    {
        var result = new List<ReplyInline>();
        int pos = 0;

        foreach (Match m in InlineTokenRegex.Matches(line))
        {
            if (m.Index > pos)
            {
                result.Add(new ReplyInline(line[pos..m.Index]));
            }

            if (m.Groups[1].Success)
            {
                // Inline code `...`
                result.Add(new ReplyInline(m.Groups[1].Value, Code: true));
            }
            else if (m.Groups[2].Success)
            {
                // Markdown link [label](url)
                var label = m.Groups[2].Value;
                var urlStr = m.Groups[3].Value.Trim();
                var safeUri = ReplyCard.ParseSafeUrl(urlStr);
                result.Add(new ReplyInline(label, Link: safeUri));
            }
            else if (m.Groups[4].Success)
            {
                // Bold **...** (handle nested inline code like **`+`**)
                var inner = m.Groups[4].Value;
                if (inner.StartsWith('`') && inner.EndsWith('`') && inner.Length >= 2)
                {
                    result.Add(new ReplyInline(inner[1..^1], Bold: true, Code: true));
                }
                else
                {
                    result.Add(new ReplyInline(inner, Bold: true));
                }
            }
            else if (m.Groups[5].Success)
            {
                // Italic *...*
                result.Add(new ReplyInline(m.Groups[5].Value, Italic: true));
            }
            else if (m.Groups[6].Success)
            {
                // Bare http/https URL
                var rawUrl = m.Groups[6].Value;
                var safeUri = ReplyCard.ParseSafeUrl(rawUrl);
                result.Add(new ReplyInline(rawUrl, Link: safeUri));
            }

            pos = m.Index + m.Length;
        }

        if (pos < line.Length)
        {
            result.Add(new ReplyInline(line[pos..]));
        }
        if (result.Count == 0)
        {
            result.Add(new ReplyInline(""));
        }
        return result;
    }
}
