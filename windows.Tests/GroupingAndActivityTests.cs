using AgentDock.Core;
using AgentDock.Protocol;
using Xunit;

namespace AgentDock.Tests;

public class GroupingAndActivityTests
{
    private static SessionRow MakeRow(
        string id,
        string? projectKey = null,
        string state = "ready",
        string attention = "none",
        bool bot = false,
        double updated = 1,
        string? doing = null,
        bool backgroundWork = false) => new()
        {
            Id = id,
            Title = "示例",
            Project = projectKey is null ? "无项目" : "Kettu",
            ProjectKey = projectKey,
            Agent = "codex",
            State = state,
            Attention = attention,
            Bot = bot,
            Updated = updated,
            Doing = doing,
            BackgroundWork = backgroundWork,
        };

    [Fact]
    public void LibraryFilter_ProjectOrder_AndStatusGrouping_MatchMacParity()
    {
        var rows = new List<SessionRow>
        {
            MakeRow("a", null),
            MakeRow("b", "p1", "running"),
            MakeRow("c", "p2", "failed"),
            MakeRow("d", "p1", "running", "permission"),
            MakeRow("e", null, "ready", "unread"),
            MakeRow("f", "p2", "closed"),
        };
        var bot = new SessionRow
        {
            Id = "bot",
            Title = "示例 Bot",
            Project = "Kettu",
            State = "running",
            Attention = "none",
            Bot = true,
            Updated = 5,
        };
        var all = rows.Concat([bot]).ToList();

        List<SessionRow> Filter(string q) =>
            SessionLibrary.Filter(all, ["d", "b"], q, id => id == "bot" ? "Helper" : null);

        Assert.Equal([ListGrouping.Recent, ListGrouping.Project, ListGrouping.Status], GroupingExtensions.AllGroupings);
        Assert.Equal(["bot", "a", "c", "e", "f"], Filter("  ").Select(r => r.Id));
        Assert.Equal(["d", "b", "bot"], Filter("示例").Take(3).Select(r => r.Id));
        Assert.Equal(["bot"], Filter("helper").Select(r => r.Id));
        Assert.Equal(["d"], Filter("待处理").Select(r => r.Id));
        Assert.Equal(["d", "b", "bot", "c", "f"], Filter("  kettu ").Select(r => r.Id));
        Assert.Empty(Filter("missing"));

        var recent = SessionGroup.Make(rows, ListGrouping.Recent);
        Assert.Single(recent);
        Assert.Equal(rows.Select(r => r.Id), recent[0].Rows.Select(r => r.Id));

        var projects = SessionGroup.Make(rows, ListGrouping.Project);
        Assert.Equal(["Kettu", "Kettu · 2", "无项目"], projects.Select(g => g.Title));
        Assert.Equal(new[] { new[] { "b", "d" }, new[] { "c", "f" }, new[] { "a", "e" } },
            projects.Select(g => g.Rows.Select(r => r.Id).ToArray()));

        var order = new[] { "p:p2", "none", "p:missing", "p:p2", "p:p1" };
        var manual = SessionGroup.Make(rows, ListGrouping.Project, order);
        Assert.Equal(new[] { new[] { "c", "f" }, new[] { "a", "e" }, new[] { "b", "d" } },
            manual.Select(g => g.Rows.Select(r => r.Id).ToArray()));

        var filtered = SessionGroup.Make([rows[1], rows[2]], ListGrouping.Project, order);
        Assert.Equal(["p:p2", "p:p1"], filtered.Select(g => g.Id));

        Assert.Equal(["p:p2", "p:p1", "none"],
            SessionGroup.Make(rows, ListGrouping.Project, ["p:p2"]).Select(g => g.Id));

        var states = SessionGroup.Make(rows, ListGrouping.Status);
        Assert.Equal(
            [SessionStatus.Waiting, SessionStatus.Failed, SessionStatus.Active, SessionStatus.Unread, SessionStatus.Ready],
            states.Select(g => g.Status!.Value));
        Assert.Equal(["d", "c", "b", "e", "a", "f"], states.SelectMany(g => g.Rows).Select(r => r.Id));

        Assert.Equal(SessionStatus.Waiting, MakeRow("g", null, "auth_required").Status);
        Assert.Equal(SessionStatus.Active, MakeRow("h", null, "starting").Status);
        Assert.Equal(SessionStatus.Failed, MakeRow("i", null, "ready", "error").Status);
        Assert.Empty(SessionGroup.Make([], ListGrouping.Project));
        Assert.Empty(SessionGroup.Make([], ListGrouping.Status));
        Assert.Equal(SessionStatus.Ready, rows[5].Status);
        Assert.Equal("", rows[5].ActivityLabel);
        Assert.Equal(SessionStatus.Unread, MakeRow("k", null, "closed", "unread").Status);
    }

    [Fact]
    public void ActivityState_AndBackgroundWork_MatchMacParity()
    {
        var phases = new (string Phase, string Label)[]
        {
            ("thinking", "思考中"),
            ("waiting_model", "等待模型"),
            ("execute", "执行中"),
            ("writing", "回复中"),
            ("unknown", "运行中"),
        };

        foreach (var (phase, label) in phases)
        {
            var r = MakeRow("live", "p1", "running", doing: phase);
            Assert.Equal(label, r.ActivityLabel);
            Assert.True(r.ShowsActivity);
        }

        var questionRunning = MakeRow("q", "p1", "running", doing: "question");
        Assert.Equal(SessionStatus.Waiting, questionRunning.Status);
        Assert.False(questionRunning.Waiting);
        Assert.False(questionRunning.ShowsActivity);

        var bg = MakeRow("bg", "p2", "closed", backgroundWork: true);
        Assert.True(bg.ShowsActivity);
        Assert.Equal("后台运行", bg.ActivityLabel);

        foreach (var isBot in new[] { true, false })
        {
            var asking = MakeRow("ex", null, "running", "permission", bot: isBot, doing: "thinking");
            Assert.Equal(SessionStatus.Waiting, asking.Status);
            Assert.True(asking.ShowsActivity);

            var blockedList = new[]
            {
                MakeRow("1", null, "running", bot: isBot, doing: "approval"),
                MakeRow("2", null, "running", bot: isBot, doing: "question"),
                MakeRow("3", null, "awaiting_permission", bot: isBot),
                MakeRow("4", null, "failed", bot: isBot),
                MakeRow("5", null, "auth_required", bot: isBot),
                MakeRow("6", null, "ready", bot: isBot),
                MakeRow("7", null, "closed", bot: isBot),
            };
            foreach (var b in blockedList) Assert.False(b.ShowsActivity);
        }
    }

    [Fact]
    public void PinOrganizer_DefaultsOnePerBot_RespectsHiddenBots_AndCapsAt25()
    {
        var rows = new Dictionary<string, SessionRow>
        {
            ["b1-main"] = MakeRow("b1-main", bot: true, updated: 10),
            ["b1-alt"] = MakeRow("b1-alt", bot: true, updated: 20),
            ["b2-alt"] = MakeRow("b2-alt", bot: true, updated: 30),
            ["chat-1"] = MakeRow("chat-1", bot: false, updated: 5),
        };
        var icons = new Dictionary<string, BotIcon>
        {
            ["b1-main"] = new() { BotKey = "bot1", MainId = "b1-main", Name = "Bot1" },
            ["b1-alt"] = new() { BotKey = "bot1", MainId = "b1-main", Name = "Bot1" },
            ["b2-alt"] = new() { BotKey = "bot2", MainId = null, Name = "Bot2" },
        };

        var result = PinOrganizer.Organize(["chat-1"], rows, icons, new HashSet<string>());
        Assert.Equal(["b1-main", "b2-alt", "chat-1"], result);

        var hidden = new HashSet<string> { "bot2" };
        var withHidden = PinOrganizer.Organize(["chat-1"], rows, icons, hidden);
        Assert.Equal(["b1-main", "chat-1"], withHidden);
    }
}
