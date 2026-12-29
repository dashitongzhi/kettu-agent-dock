using System.IO;
using System.IO.Compression;
using System.Text;
using AgentDock.Core;
using AgentDock.Protocol;
using Microsoft.Data.Sqlite;
using Xunit;

namespace AgentDock.Tests;

public class PendingCardAndRoutingTests
{
    [Fact]
    public void PendingStore_ReadsSqliteReadOnly_UnpacksKtgz_AndGuardsSecretCards()
    {
        var json =
            """{"id":"row","kind":"tool","permission":{"requestId":"a","questions":[{"question":"Which?","multiSelect":false,"allowsText":true,"secret":false,"options":[{"label":"A"},{"label":"B"}]}]}}""";
        var dbPath = Path.Combine(Path.GetTempPath(), "AgentDockThreads_" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            using (var conn = new SqliteConnection($"Data Source={dbPath};Pooling=False"))
            {
                conn.Open();
                using var cmd = conn.CreateCommand();
                cmd.CommandText = "CREATE TABLE entries(session_id TEXT, kind TEXT, entry_id TEXT, pos INTEGER, json TEXT)";
                cmd.ExecuteNonQuery();

                void Insert(string sid, string eid, int pos, string payload)
                {
                    using var ins = conn.CreateCommand();
                    ins.CommandText = "INSERT INTO entries VALUES ($s, 'tool', $e, $p, $j)";
                    ins.Parameters.AddWithValue("$s", sid);
                    ins.Parameters.AddWithValue("$e", eid);
                    ins.Parameters.AddWithValue("$p", pos);
                    ins.Parameters.AddWithValue("$j", payload);
                    ins.ExecuteNonQuery();
                }

                Insert("main", "row", 1, json);

                // Also test KTGZ: gzip-compressed entry
                using var ms = new MemoryStream();
                using (var gz = new GZipStream(ms, CompressionMode.Compress, leaveOpen: true))
                {
                    var bytes = Encoding.UTF8.GetBytes(json.Replace("\"a\"", "\"b\""));
                    gz.Write(bytes, 0, bytes.Length);
                }
                var ktgz = "KTGZ:" + Convert.ToBase64String(ms.ToArray());
                Insert("other", "row", 1, ktgz);
            }

            var cards = PendingStore.Load("main", dbPath);
            Assert.NotNull(cards);
            Assert.Single(cards);
            Assert.Equal("a", cards[0].Id);
            Assert.Equal(PendingCardKind.Question, cards[0].Kind);

            var otherCards = PendingStore.Load("other", dbPath);
            Assert.NotNull(otherCards);
            Assert.Single(otherCards);
            Assert.Equal("b", otherCards[0].Id);

            Assert.Empty(PendingStore.Load("unknown", dbPath)!);
            Assert.Null(PendingStore.Parse(Encoding.UTF8.GetBytes(json), "main", "different"));

            var sensitive = json.Replace("\"secret\":false", "\"secret\":true");
            var sensCard = PendingStore.Parse(Encoding.UTF8.GetBytes(sensitive), "main", "row");
            Assert.NotNull(sensCard);
            Assert.Equal(PendingCardKind.Original, sensCard.Kind);
            Assert.Null(sensCard.Question);
        }
        finally
        {
            try { File.Delete(dbPath); } catch { }
        }
    }

    [Fact]
    public void DockState_QuestionRouting_NeverStealsFocus_AndPreservesDrafts()
    {
        var sent = new List<object>();
        var opened = new List<string>();
        bool openSucceeds = false;

        var row = new SessionRow
        {
            Id = "chat/?#1",
            Title = "Example",
            Project = "Demo",
            State = "awaiting_permission",
            Attention = "permission",
            Doing = "question",
            Updated = 1,
        };
        var q = new PendingQuestion("Which?", [new("A"), new("B")], false, true, false);
        var card = new PendingCard(row.Id, "row", "q-1", PendingCardKind.Question, Question: q);

        bool? lastActivate = null;
        var state = new DockState(
            new LocalPrefs(),
            m => sent.Add(m),
            openSessionUrl: id => { opened.Add(id); return openSucceeds; },
            readCards: id => id == row.Id ? [card] : []);
        state.PanelVisibilityRequested += act => lastActivate = act;

        state.Accept(new InboundMessage { Type = "start", ColorMode = "dark" });
        state.Accept(new InboundMessage { Type = "approval", Row = row });

        // Auto-opened without stealing focus
        Assert.Equal(row.Id, state.Selected);
        Assert.Equal(row.Id, state.AutomaticId);
        Assert.False(lastActivate);
        Assert.Single(state.Cards[row.Id]);

        // Open fails -> keeps panel open and sets error
        Assert.False(state.OpenInKettu(row.Id));
        Assert.Equal(row.Id, state.Selected);
        Assert.NotEmpty(state.ErrorText);
        Assert.Single(opened);

        // Open succeeds -> closes panel
        openSucceeds = true;
        Assert.True(state.OpenInKettu(row.Id));
        Assert.Equal("", state.Selected);
        Assert.Equal(2, opened.Count);
    }

    [Fact]
    public void NoticeLayout_KeepsGapBesidePanel_OrMovesAboveComposer()
    {
        int count = 0;
        foreach (var width in new[] { 480.0, 768.0, 823.0, 824.0, 865.0, 1728.0 })
        {
            foreach (var height in new[] { 420.0, 560.0, 960.0 })
            {
                foreach (var left in new[] { true, false })
                {
                    foreach (var origin in new[] { -1920.0, 0.0, 1728.0 })
                    {
                        var lane = new RectD(origin, 0, width, height);
                        var x = left ? lane.Left + 82 : lane.Right - 462;
                        var h = Math.Min(lane.Height, 560);
                        foreach (var y in new[] { lane.Top, lane.MidY - h / 2, lane.Bottom - h })
                        {
                            var panel = new RectD(x, y, 380, h);
                            var composer = new RectD(x, y + h - 164, 380, 164);
                            foreach (var th in new[] { 94.0, 236.0 })
                            {
                                var card = new RectD(left ? x : x + 30, panel.MidY - th / 2, 350, th);
                                var result = NoticeLayout.ComputeFrame(card, panel, lane, left);
                                Assert.True(lane.Contains(result));
                                Assert.False(composer.Intersects(result));
                                if (width >= 824) Assert.False(panel.Intersects(result));
                                Assert.Equal(card, NoticeLayout.ComputeFrame(card, null, lane, left));
                                count++;
                            }
                        }
                    }
                }
            }
        }
        Assert.True(count > 0);
    }
}
