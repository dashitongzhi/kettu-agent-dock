using System.IO;
using AgentDock.Core;
using Xunit;

namespace AgentDock.Tests;

public class AvatarAndCacheTests
{
    [Fact]
    public void BotIconStore_MatchesMainAndSecondary_RejectsTraversalAndBrokenJson()
    {
        var root = Path.Combine(Path.GetTempPath(), "AgentDockAvatarTest_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            void Fixture(string dir, string json)
            {
                var p = Path.Combine(root, dir);
                Directory.CreateDirectory(p);
                File.WriteAllText(Path.Combine(p, "bot.json"), json);
            }

            Fixture("first", """{"name":"Bot","mainSessionId":"a","chats":[{"sessionId":"secondary"}],"avatar":{"kind":"monogram","text":"ab"}}""");
            Fixture("other", """{"name":"Bot2","mainSessionId":null,"chats":[{"sessionId":"b"}],"avatar":{"kind":"image","file":"avatar.png"}}""");
            Fixture("outside", """{"mainSessionId":"c","avatar":{"kind":"image","file":"../avatar.png"}}""");
            Fixture("legacy", """{"mainSessionId":"d","avatar":{"kind":"preset","preset":"architect","palette":"amber"}}""");
            Fixture("broken", "{");

            var fakePng = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 0 };
            File.WriteAllBytes(Path.Combine(root, "avatar.png"), fakePng);
            File.WriteAllBytes(Path.Combine(root, "other", "avatar.png"), fakePng);

            var colors = new Dictionary<string, Dictionary<string, int[]>>
            {
                ["fox"] = new() { ["bg"] = [1, 2], ["fg"] = [3, 4] },
                ["amber"] = new() { ["bg"] = [5, 6], ["fg"] = [7, 8] },
            };

            var icons = BotIconStore.Read(
                new HashSet<string> { "a", "b", "c", "d", "secondary", "unrelated" },
                root,
                colors);

            Assert.Equal(5, icons.Count);
            Assert.Equal("AB", icons["a"].Monogram);
            Assert.Equal("AB", icons["secondary"].Monogram);
            Assert.NotNull(icons["b"].ImageBytes);
            Assert.Null(icons["c"].ImageBytes); // path traversal rejected
            Assert.Equal("fox", icons["d"].Preset); // legacy architect -> fox
            Assert.Equal("amber", icons["d"].Palette);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public void NormalizeAgentMarkKey_StripsSuffixAndValidatesChars()
    {
        Assert.Equal("codex", BotIconStore.NormalizeAgentMarkKey("codex~plus-20"));
        Assert.Equal("claude-code", BotIconStore.NormalizeAgentMarkKey("Claude-Code~main"));
        Assert.Null(BotIconStore.NormalizeAgentMarkKey(""));
        Assert.Null(BotIconStore.NormalizeAgentMarkKey("../bad"));
    }

    [Fact]
    public void RecentPages_EnforcesBoundsFreshnessAndEviction()
    {
        var pages = new RecentPages<int>(maxEntries: 4, maxAgeSeconds: 45);
        pages.Store(Enumerable.Range(1, 20).ToList(), "a", updated: 1, now: 0);
        pages.Store([22], "b", updated: 2, now: 1);

        Assert.Equal(Enumerable.Range(11, 10).ToList(), pages.Preview("a", updated: 1, now: 2));
        Assert.Null(pages.Preview("a", updated: 2, now: 2));
        Assert.Null(pages.Preview("a", updated: 1, now: 45));

        pages.Store([], "a", updated: 1, now: 3);
        Assert.Null(pages.Preview("a", updated: 1, now: 4));

        for (int i = 1; i <= 4; i++) pages.Store([i], i.ToString(), updated: 1, now: 6);
        Assert.Null(pages.Preview("b", updated: 2, now: 7));

        pages.Remove("1");
        Assert.Null(pages.Preview("1", updated: 1, now: 7));

        pages.Clear();
        Assert.Null(pages.Preview("4", updated: 1, now: 7));
    }
}
