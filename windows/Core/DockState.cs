using AgentDock.Protocol;

namespace AgentDock.Core;

public sealed class NoticePacket
{
    public string Id { get; init; } = "";
    public string Title { get; init; } = "Kettu";
    public string? Tool { get; init; }
    public string? Command { get; init; }
    public List<string>? Paths { get; init; }
    public string? Detail { get; set; }
}

/// <summary>
/// Full protocol &amp; UI state machine matching macOS native/main.swift + CardActions.swift.
/// Decoupled from WPF so all transitions are deterministically unit-testable.
/// </summary>
public sealed class DockState
{
    public const int MaxSendLength = 100_000;

    private readonly Action<object> _send;
    private readonly Func<double> _now;
    private readonly Action<LocalPrefs> _savePrefs;
    private readonly Func<IReadOnlyList<string>> _getScreens;
    private readonly Func<string, bool> _openSessionUrl;
    private readonly Func<string, List<PendingCard>?> _readCards;
    private readonly Func<ISet<string>, Dictionary<string, BotIcon>> _readBotIcons;

    private readonly RecentPages<TurnItem> _recent = new(maxEntries: 12, maxAgeSeconds: 180);
    private readonly Dictionary<string, double> _prefetchedAt = new(StringComparer.Ordinal);
    private readonly HashSet<string> _seenApprovals = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Guid> _cardLoads = new(StringComparer.Ordinal);

    public LocalPrefs Prefs { get; }
    public EdgeController Edge { get; }

    public bool Running { get; private set; }
    public bool Loading { get; private set; } = true;
    public string? ColorMode { get; private set; }
    public string Selected { get; private set; } = "";
    public bool ShowSettings { get; set; }
    public bool SearchingLibrary { get; set; }
    public bool Dragging { get; set; }
    public string? AutomaticId { get; private set; }
    public string ErrorText { get; set; } = "";

    public Dictionary<string, SessionRow> Rows { get; } = new(StringComparer.Ordinal);
    public List<string> ProjectOrder { get; private set; } = [];
    public Dictionary<string, BotIcon> Avatars { get; private set; } = new(StringComparer.Ordinal);
    public HashSet<string> HiddenBots { get; }

    public List<TurnItem> Turns { get; private set; } = [];
    public bool AwaitingHistory { get; private set; }
    public int? MoreBefore { get; private set; }
    public bool FetchingOlder { get; private set; }
    public int? PageStart { get; private set; }
    public int LatestToken { get; private set; }
    public int OlderToken { get; private set; }

    public Dictionary<string, string> Drafts { get; } = new(StringComparer.Ordinal);
    public HashSet<string> Busy { get; } = new(StringComparer.Ordinal);
    public HashSet<string> PendingAnswers { get; } = new(StringComparer.Ordinal);
    public List<string> ApprovalQueue { get; } = [];
    public List<NoticePacket> Notices { get; } = [];
    public Dictionary<string, List<PendingCard>> Cards { get; } = new(StringComparer.Ordinal);
    public SessionRow? Tip { get; private set; }

    public IReadOnlyList<SessionRow> VisiblePins =>
        Prefs.Pins.Where(Rows.ContainsKey).Select(id => Rows[id]).ToList();

    public HashSet<string> InlinePermissionIds
    {
        get
        {
            var set = new HashSet<string>(StringComparer.Ordinal);
            if (string.IsNullOrEmpty(Selected) || Selected == "+") return set;
            if (Cards.TryGetValue(Selected, out var list))
            {
                foreach (var c in list)
                {
                    if (c.Kind == PendingCardKind.Permission) set.Add(c.Id);
                }
            }
            return set;
        }
    }

    public IReadOnlyList<NoticePacket> FloatingNotices
    {
        get
        {
            var inline = InlinePermissionIds;
            return Notices.Where(n => !inline.Contains(n.Id)).ToList();
        }
    }

    public bool KeepEdgeOpen =>
        !Prefs.Auto || Dragging || !string.IsNullOrEmpty(Selected) || Tip is not null || Notices.Count > 0;

    public bool HasUnsavedDrafts =>
        Drafts.Values.Any(v => !string.IsNullOrWhiteSpace(v)) || Busy.Count > 0;

    public event Action? StateChanged;
    public event Action<string>? ColorModeChanged;
    public event Action<bool>? PanelVisibilityRequested; // arg: activate (false for automatic approval)
    public event Action? DockStarted;
    public event Action? DockStopped;
    public event Action<SessionRow>? TipShown;

    public DockState(
        LocalPrefs prefs,
        Action<object> send,
        Func<double>? now = null,
        Action<LocalPrefs>? savePrefs = null,
        Func<IReadOnlyList<string>>? getScreens = null,
        Func<string, bool>? openSessionUrl = null,
        Func<string, List<PendingCard>?>? readCards = null,
        Func<ISet<string>, Dictionary<string, BotIcon>>? readBotIcons = null)
    {
        Prefs = prefs;
        Edge = new EdgeController(prefs.Auto);
        HiddenBots = new HashSet<string>(prefs.HiddenBots ?? [], StringComparer.Ordinal);
        _send = send;
        _now = now ?? (() => Environment.TickCount64 / 1000.0);
        _savePrefs = savePrefs ?? (_ => { });
        _getScreens = getScreens ?? (() => []);
        _openSessionUrl = openSessionUrl ?? (_ => false);
        _readCards = readCards ?? (id => PendingStore.Load(id));
        _readBotIcons = readBotIcons ?? (ids => BotIconStore.Read(ids, Platform.Paths.BotsDirectory));
    }

    public void SendBoot() => _send(new { type = "boot" });

    public void Accept(InboundMessage msg)
    {
        if (!string.IsNullOrEmpty(msg.ColorMode))
        {
            ApplyColorMode(msg.ColorMode);
        }

        if (msg.Type is "start" or "show")
        {
            StartDock();
        }

        if (!Running) return;

        if (msg.ProjectOrder is not null)
        {
            ProjectOrder = msg.ProjectOrder;
        }

        var id = msg.Id ?? "";
        switch (msg.Type)
        {
            case "start":
            case "colorMode":
                break;

            case "show":
                if (Selected != "+") Show("+");
                else PanelVisibilityRequested?.Invoke(true);
                break;

            case "config":
                ApplyConfig(msg);
                break;

            case "projects":
                NotifyChanged();
                break;

            case "list":
                HandleList(msg.Rows ?? []);
                break;

            case "remove":
                if (msg.Row is not null) HandleRemove(msg.Row);
                break;

            case "update":
            case "finished":
            case "approval":
                if (msg.Row is not null) HandleRowEvent(msg.Type, msg.Row);
                break;

            case "live":
                HandleLive(id, msg.Token, msg.Turns);
                break;

            case "prefetch":
                HandlePrefetch(id, msg.Updated, msg.Turns);
                break;

            case "history":
                HandleHistory(msg);
                break;

            case "sent":
                HandleSent(id, msg.Queued == true);
                break;

            case "request":
                HandleRequest(msg);
                break;

            case "answered":
                HandleAnswered(id);
                break;

            case "error":
                HandleError(msg);
                break;
        }
    }

    private void StartDock()
    {
        if (Running) return;
        Running = true;
        DockStarted?.Invoke();
        Sync();
        SendPrefs();
        NotifyChanged();
    }

    public void StopDock()
    {
        if (!Running) return;
        Running = false;
        _recent.Clear();
        _prefetchedAt.Clear();
        Selected = "";
        ShowSettings = false;
        SearchingLibrary = false;
        AutomaticId = null;
        Tip = null;
        Notices.Clear();
        _send(new { type = "close" });
        DockStopped?.Invoke();
        NotifyChanged();
    }

    public void ApplyColorMode(string? mode)
    {
        if (mode is not ("light" or "dark" or "system")) return;
        if (string.Equals(ColorMode, mode, StringComparison.Ordinal)) return;
        ColorMode = mode;
        ColorModeChanged?.Invoke(mode);
    }

    public void ApplyConfig(InboundMessage msg)
    {
        if (msg.Left is bool left) Prefs.Left = left;
        if (msg.Auto is bool auto)
        {
            Prefs.Auto = auto;
            Edge.SetAutoHide(auto);
        }
        if (msg.Quiet is bool quiet) Prefs.Quiet = quiet;
        if (msg.Display is string display)
        {
            var screens = _getScreens();
            if (string.IsNullOrEmpty(display))
            {
                Prefs.Display = "";
            }
            else if (screens.Count == 0 || screens.Contains(display, StringComparer.OrdinalIgnoreCase))
            {
                Prefs.Display = display;
            }
        }
        if (msg.Grouping is string grouping && grouping is "最近" or "按项目" or "按状态")
        {
            Prefs.Grouping = grouping;
        }
        SaveAndPublishPrefs();
    }

    public void SetEdgeSide(bool left)
    {
        if (Prefs.Left == left) return;
        Prefs.Left = left;
        SaveAndPublishPrefs();
    }

    public void SetAutoHide(bool auto)
    {
        if (Prefs.Auto == auto) return;
        Prefs.Auto = auto;
        Edge.SetAutoHide(auto);
        SaveAndPublishPrefs();
    }

    public void SetQuiet(bool quiet)
    {
        if (Prefs.Quiet == quiet) return;
        Prefs.Quiet = quiet;
        SaveAndPublishPrefs();
    }

    public void SetDisplay(string deviceName)
    {
        if (string.Equals(Prefs.Display, deviceName, StringComparison.Ordinal)) return;
        Prefs.Display = deviceName;
        SaveAndPublishPrefs();
    }

    public void SetGrouping(ListGrouping grouping)
    {
        var value = grouping.ToProtocolValue();
        if (Prefs.Grouping == value) return;
        Prefs.Grouping = value;
        SaveAndPublishPrefs();
    }

    public void Sync()
    {
        if (!Running) return;
        _send(new { type = "hello", pins = Prefs.Pins.Take(PinOrganizer.MaxPins).ToArray() });
    }

    public void SendPrefs()
    {
        if (!Running) return;
        var screens = _getScreens()
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.Ordinal)
            .Take(12)
            .ToArray();
        var ver = typeof(DockState).Assembly.GetName().Version;
        var version = ver is null ? "0.8.12" : $"{ver.Major}.{ver.Minor}.{ver.Build}";
        _send(new
        {
            type = "prefs",
            left = Prefs.Left,
            auto = Prefs.Auto,
            quiet = Prefs.Quiet,
            display = Prefs.Display,
            screens,
            grouping = Prefs.Grouping,
            pinnedCount = Math.Min(PinOrganizer.MaxPins, Prefs.Pins.Count),
            version,
        });
    }

    public void SaveAndPublishPrefs()
    {
        Prefs.HiddenBots = HiddenBots.ToList();
        _savePrefs(Prefs);
        SendPrefs();
        NotifyChanged();
    }

    private void HandleList(List<SessionRow> list)
    {
        var refreshed = new Dictionary<string, SessionRow>(StringComparer.Ordinal);
        foreach (var r in list)
        {
            refreshed.TryAdd(r.Id, r);
        }
        // Keep waiting chats that may be older than the list limit or subagent-originated.
        foreach (var waitingId in _seenApprovals)
        {
            if (!refreshed.ContainsKey(waitingId) && Rows.TryGetValue(waitingId, out var existing))
            {
                refreshed[waitingId] = existing;
            }
        }

        Rows.Clear();
        foreach (var kv in refreshed) Rows[kv.Key] = kv.Value;

        foreach (var waitingId in _seenApprovals.ToList())
        {
            if (!Rows.TryGetValue(waitingId, out var r) || !r.Waiting)
            {
                ResolveApproval(waitingId);
            }
        }

        if (!string.IsNullOrEmpty(Selected) && Rows.TryGetValue(Selected, out var sel) && sel.Waiting && !_cardLoads.ContainsKey(Selected))
        {
            RefreshCards(Selected);
        }

        var botIds = new HashSet<string>(list.Where(r => r.Bot).Select(r => r.Id), StringComparer.Ordinal);
        var icons = _readBotIcons(botIds);
        OrganizePins(icons);

        Loading = false;
        NotifyChanged();
    }

    public void OrganizePins(Dictionary<string, BotIcon> icons)
    {
        Avatars = icons;
        var next = PinOrganizer.Organize(
            Prefs.Pins,
            Rows,
            icons,
            HiddenBots,
            isLegacyUnmigrated: !Prefs.MigratedRailPins);

        var changed = !next.SequenceEqual(Prefs.Pins, StringComparer.Ordinal);
        if (changed)
        {
            Prefs.Pins = next;
        }
        if (Rows.Count > 0 && (!Prefs.MigratedRailPins || changed))
        {
            Prefs.MigratedRailPins = true;
            _savePrefs(Prefs);
            SendPrefs();
        }
    }

    private void HandleRemove(SessionRow row)
    {
        _recent.Remove(row.Id);
        Rows.Remove(row.Id);
        Prefs.Pins.RemoveAll(p => string.Equals(p, row.Id, StringComparison.Ordinal));
        if (Selected == row.Id) ClosePanel();
        ResolveApproval(row.Id);
        SaveAndPublishPrefs();
        if (row.Bot) Sync();
    }

    private void HandleRowEvent(string type, SessionRow row)
    {
        var hadBefore = Rows.TryGetValue(row.Id, out var before);
        if (!hadBefore || before != row)
        {
            if (!hadBefore || before!.Updated != row.Updated || before.Active != row.Active)
            {
                _recent.Remove(row.Id);
            }
            Rows[row.Id] = row;
        }

        if (row.Waiting && (type == "approval" || before?.Waiting != true))
        {
            EnqueueApproval(row.Id);
        }
        else if (row.Waiting && before?.Waiting == true && type != "approval" && before.WaitingCount != row.WaitingCount)
        {
            RefreshCards(row.Id);
        }

        if (!row.Waiting)
        {
            ResolveApproval(row.Id);
        }

        if (!row.Waiting && type == "finished" && Prefs.Pins.Contains(row.Id) && !Prefs.Quiet)
        {
            FlashTip(row);
        }

        if (Selected == row.Id && (type == "finished" || before?.Active != row.Active))
        {
            ReadHistory();
        }

        if (!hadBefore && row.Bot)
        {
            Sync();
        }

        NotifyChanged();
    }

    public void TogglePin(string id)
    {
        if (Prefs.Pins.Contains(id))
        {
            Prefs.Pins.RemoveAll(p => string.Equals(p, id, StringComparison.Ordinal));
            if (Avatars.TryGetValue(id, out var icon) && !string.IsNullOrEmpty(icon.BotKey))
            {
                HiddenBots.Add(icon.BotKey);
            }
        }
        else if (Prefs.Pins.Count < PinOrganizer.MaxPins)
        {
            if (Avatars.TryGetValue(id, out var icon) && !string.IsNullOrEmpty(icon.BotKey))
            {
                HiddenBots.Remove(icon.BotKey);
            }
            Prefs.Pins.Add(id);
        }

        Prefs.Pins = PinOrganizer.SortBotsFirst(Prefs.Pins, Rows);
        SaveAndPublishPrefs();
    }

    public void MovePinToTop(string id)
    {
        if (!Prefs.Pins.Contains(id)) return;
        Prefs.Pins.RemoveAll(p => string.Equals(p, id, StringComparison.Ordinal));
        Prefs.Pins.Insert(0, id);
        Prefs.Pins = PinOrganizer.SortBotsFirst(Prefs.Pins, Rows);
        SaveAndPublishPrefs();
    }

    public void ReorderPin(string draggedId, string targetId)
    {
        if (string.Equals(draggedId, targetId, StringComparison.Ordinal)) return;
        var from = Prefs.Pins.IndexOf(draggedId);
        var to = Prefs.Pins.IndexOf(targetId);
        if (from < 0 || to < 0) return;
        Prefs.Pins.RemoveAt(from);
        Prefs.Pins.Insert(to, draggedId);
        SaveAndPublishPrefs();
    }

    public void Show(string id, bool automatic = false)
    {
        if (Selected == id)
        {
            if (!automatic) ClosePanel();
            return;
        }

        ApprovalQueue.RemoveAll(x => string.Equals(x, id, StringComparison.Ordinal));
        AutomaticId = automatic ? id : null;
        SearchingLibrary = false;
        ShowSettings = false;
        Selected = id;
        ErrorText = "";
        Tip = null;
        ResetHistory();

        if (id == "+")
        {
            _send(new { type = "unwatch" });
            Sync();
        }
        else
        {
            ReadHistory();
            if (Rows.TryGetValue(id, out var row) && row.Waiting && !_cardLoads.ContainsKey(id))
            {
                RefreshCards(id);
            }
        }

        PanelVisibilityRequested?.Invoke(!automatic);
        NotifyChanged();
    }

    public void ClosePanel()
    {
        if (string.IsNullOrEmpty(Selected)) return;
        var wasOpen = Selected;
        AutomaticId = null;
        Selected = "";
        ShowSettings = false;
        SearchingLibrary = false;
        ErrorText = "";
        if (wasOpen != "+") _send(new { type = "unwatch" });
        ResetHistory();
        PanelVisibilityRequested?.Invoke(false);
        NotifyChanged();
        if (ApprovalQueue.Count > 0) AdvanceApproval();
    }

    public void ResetHistory()
    {
        IReadOnlyList<TurnItem>? preview = null;
        if (!string.IsNullOrEmpty(Selected) && Selected != "+" && Rows.TryGetValue(Selected, out var row))
        {
            preview = _recent.Preview(row.Id, row.Updated, _now());
        }
        Turns = preview is not null ? new List<TurnItem>(preview) : [];
        AwaitingHistory = !string.IsNullOrEmpty(Selected) && Selected != "+" && preview is null;
        MoreBefore = null;
        FetchingOlder = false;
        PageStart = null;
        LatestToken++;
        OlderToken++;
    }

    public void ReadHistory()
    {
        if (string.IsNullOrEmpty(Selected) || Selected == "+") return;
        LatestToken++;
        if (Turns.Count == 0)
        {
            _send(new { type = "history", id = Selected, token = LatestToken, quick = true });
        }
        else
        {
            _send(new { type = "history", id = Selected, token = LatestToken });
        }
    }

    public void LoadOlder()
    {
        if (MoreBefore is not int before || before <= 1 || FetchingOlder || string.IsNullOrEmpty(Selected) || Selected == "+")
        {
            return;
        }
        FetchingOlder = true;
        OlderToken++;
        _send(new { type = "history", id = Selected, before, token = OlderToken });
        NotifyChanged();
    }

    public void Prefetch(string id)
    {
        if (!Running || string.IsNullOrEmpty(id) || id == "+" || id == Selected) return;
        if (!Rows.TryGetValue(id, out var row)) return;
        var now = _now();
        if (_recent.Preview(id, row.Updated, now) is not null) return;
        if (_prefetchedAt.TryGetValue(id, out var last) && now - last < 10) return;
        _prefetchedAt[id] = now;
        _send(new { type = "prefetch", id, updated = row.Updated });
    }

    private void HandleHistory(InboundMessage msg)
    {
        if (Selected != msg.Id) return;
        var batch = msg.Turns ?? [];

        if (msg.Before is int before)
        {
            if (msg.Token != OlderToken) return;
            FetchingOlder = false;
            if (before != MoreBefore) return;
            MoreBefore = msg.MoreBefore == true && msg.First is int f && f > 1 ? f : null;
            if (msg.First is int firstNum) PageStart = firstNum;
            Turns = batch.Where(t => t.Number < before).Concat(Turns).ToList();
        }
        else
        {
            if (msg.Token != LatestToken) return;
            if (msg.Preview == true)
            {
                if (Turns.Count == 0 && batch.Count > 0)
                {
                    Turns = new List<TurnItem>(batch);
                    AwaitingHistory = false;
                    NotifyChanged();
                }
                return;
            }

            AwaitingHistory = false;
            if (Rows.TryGetValue(Selected, out var row))
            {
                _recent.Store(batch, Selected, row.Updated, _now());
            }

            var first = msg.First ?? int.MaxValue;
            var keepEarlier = PageStart.HasValue && PageStart.Value < first;
            if (!keepEarlier)
            {
                PageStart = msg.First;
                MoreBefore = msg.MoreBefore == true && msg.First is int f && f > 1 ? f : null;
            }
            Turns = (keepEarlier ? Turns.Where(t => t.Number < first) : Enumerable.Empty<TurnItem>())
                .Concat(batch)
                .ToList();
        }

        NotifyChanged();
    }

    private void HandleLive(string id, int? token, List<TurnItem>? turns)
    {
        if (id != Selected || token != LatestToken || turns is null || turns.Count == 0) return;
        var next = turns[^1];
        if (Turns.Count > 0 && Turns[^1].Number == next.Number)
        {
            Turns[^1] = next;
        }
        else if (next.Number > (Turns.Count > 0 ? Turns[^1].Number : 0))
        {
            Turns.Add(next);
        }

        if (Rows.TryGetValue(id, out var row))
        {
            _recent.Store(Turns, id, row.Updated, _now());
        }
        NotifyChanged();
    }

    private void HandlePrefetch(string id, double? updated, List<TurnItem>? batch)
    {
        if (updated is null || batch is null || batch.Count == 0) return;
        if (!Rows.TryGetValue(id, out var row) || row.Updated != updated.Value) return;
        if (_recent.Preview(id, updated.Value, _now()) is not null) return;
        _recent.Store(batch, id, updated.Value, _now());
    }

    public bool SubmitReply(string id)
    {
        if (Rows.TryGetValue(id, out var row) && row.Waiting) return false;
        if (!Drafts.TryGetValue(id, out var text) || string.IsNullOrWhiteSpace(text)) return false;
        if (text.Length > MaxSendLength)
        {
            ErrorText = $"消息超过 {MaxSendLength} 字符";
            NotifyChanged();
            return false;
        }
        if (Busy.Contains(id)) return false;

        Busy.Add(id);
        ErrorText = "";
        _send(new { type = "send", id, text });
        NotifyChanged();
        return true;
    }

    private void HandleSent(string id, bool queued)
    {
        Busy.Remove(id);
        Drafts[id] = "";
        if (Selected == id)
        {
            ErrorText = queued ? "已排队" : "已发送";
            ReadHistory();
        }
        NotifyChanged();
    }

    public bool OpenInKettu(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        if (!_openSessionUrl(id))
        {
            ErrorText = "无法打开原会话，请在 Kettu 中查看";
            NotifyChanged();
            return false;
        }
        ClosePanel();
        DismissTip();
        return true;
    }

    public void EnqueueApproval(string id)
    {
        RefreshCards(id);
        if (!_seenApprovals.Add(id)) return;
        if (Selected == id)
        {
            ReadHistory();
            return;
        }
        ApprovalQueue.Add(id);
        AdvanceApproval();
    }

    public void AdvanceApproval()
    {
        if (AutomaticId is not null || SearchingLibrary || ShowSettings || Dragging) return;
        if (!string.IsNullOrEmpty(Selected) && Drafts.TryGetValue(Selected, out var draft) && !string.IsNullOrEmpty(draft)) return;
        if (!string.IsNullOrEmpty(Selected) && Rows.TryGetValue(Selected, out var cur) && cur.Waiting) return;
        if (ApprovalQueue.Count == 0) return;
        Show(ApprovalQueue[0], automatic: true);
    }

    public void ResolveApproval(string id)
    {
        ClearCards(id);
        if (!_seenApprovals.Remove(id)) return;
        ApprovalQueue.RemoveAll(x => string.Equals(x, id, StringComparison.Ordinal));
        if (AutomaticId == id)
        {
            AutomaticId = null;
            if (Drafts.TryGetValue(id, out var d) && !string.IsNullOrEmpty(d)) return;
            if (ApprovalQueue.Count == 0)
            {
                ClosePanel();
                return;
            }
        }
        AdvanceApproval();
    }

    public void RefreshCards(string sessionId)
    {
        if (!Running || !Rows.TryGetValue(sessionId, out var row) || !row.Waiting) return;
        var rev = Guid.NewGuid();
        _cardLoads[sessionId] = rev;
        var next = _readCards(sessionId);
        if (!_cardLoads.TryGetValue(sessionId, out var current) || current != rev) return;
        _cardLoads.Remove(sessionId);
        if (next is null) return;

        var old = Cards.TryGetValue(sessionId, out var prev) ? prev : [];
        Cards[sessionId] = next;
        var nextIds = new HashSet<string>(next.Select(c => c.Id), StringComparer.Ordinal);
        var gone = old.Where(c => !nextIds.Contains(c.Id)).ToList();
        if (gone.Count > 0) DiscardCards(gone);
        NotifyChanged();
    }

    public void ClearCards(string sessionId)
    {
        _cardLoads.Remove(sessionId);
        if (Cards.Remove(sessionId, out var old))
        {
            DiscardCards(old);
        }
    }

    private void DiscardCards(List<PendingCard> old)
    {
        var ids = new HashSet<string>(old.Select(c => c.Id), StringComparer.Ordinal);
        foreach (var cid in ids) PendingAnswers.Remove(cid);
        Notices.RemoveAll(n => ids.Contains(n.Id));
    }

    private void HandleRequest(InboundMessage msg)
    {
        var id = msg.Id ?? "";
        if (string.IsNullOrEmpty(id)) return;
        if (Notices.Any(n => string.Equals(n.Id, id, StringComparison.Ordinal))) return;
        Tip = null;
        Notices.Add(new NoticePacket
        {
            Id = id,
            Title = msg.Title ?? "Kettu",
            Tool = msg.Tool,
            Command = msg.Command,
            Paths = msg.Paths,
        });
        if (!string.IsNullOrEmpty(Selected)
            && Rows.TryGetValue(Selected, out var sel) && sel.Waiting
            && !InlinePermissionIds.Contains(id))
        {
            RefreshCards(Selected);
        }
        NotifyChanged();
    }

    public void AnswerPermission(string id, string decision)
    {
        if (!Running || decision is not ("allow_once" or "deny")) return;
        var notice = Notices.FirstOrDefault(n => string.Equals(n.Id, id, StringComparison.Ordinal) && n.Detail is null);
        if (notice is null || PendingAnswers.Contains(id)) return;
        PendingAnswers.Add(id);
        _send(new { type = "answer", id, decision });
        NotifyChanged();
    }

    public void DismissNotice(string id)
    {
        if (Notices.RemoveAll(n => string.Equals(n.Id, id, StringComparison.Ordinal)) > 0)
        {
            NotifyChanged();
        }
    }

    private void HandleAnswered(string id)
    {
        foreach (var kv in Cards)
        {
            kv.Value.RemoveAll(c => string.Equals(c.Id, id, StringComparison.Ordinal));
        }
        PendingAnswers.Remove(id);
        Notices.RemoveAll(n => string.Equals(n.Id, id, StringComparison.Ordinal));
        Sync();
        NotifyChanged();
    }

    private void HandleError(InboundMessage msg)
    {
        var id = msg.Id ?? "";
        if (msg.Operation == "history")
        {
            var expectedToken = msg.Before is null ? LatestToken : OlderToken;
            if (id != Selected || msg.Token != expectedToken) return;
            if (msg.Before is not null)
            {
                FetchingOlder = false;
            }
            else
            {
                AwaitingHistory = false;
                _recent.Remove(id);
            }
            ErrorText = "暂时无法读取会话记录";
            NotifyChanged();
            return;
        }

        if (msg.Operation == "answer")
        {
            PendingAnswers.Remove(id);
            var notice = Notices.FirstOrDefault(n => string.Equals(n.Id, id, StringComparison.Ordinal));
            if (notice is not null)
            {
                notice.Detail = "请求可能已处理，请回 Kettu 确认。";
            }
            NotifyChanged();
            return;
        }

        Busy.Remove(id);
        Loading = false;
        if (Selected == id || string.IsNullOrEmpty(id))
        {
            ErrorText = msg.Detail ?? "操作失败";
        }
        NotifyChanged();
    }

    public void FlashTip(SessionRow row)
    {
        if (Selected == row.Id || Notices.Count > 0) return;
        Tip = row;
        TipShown?.Invoke(row);
        NotifyChanged();
    }

    public void DismissTip()
    {
        if (Tip is null) return;
        Tip = null;
        NotifyChanged();
    }

    private void NotifyChanged() => StateChanged?.Invoke();
}
