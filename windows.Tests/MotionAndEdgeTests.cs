using System.Text.Json;
using AgentDock.Core;
using AgentDock.Protocol;
using Xunit;

namespace AgentDock.Tests;

public class MotionAndEdgeTests
{
    [Fact]
    public void Oscillator_Morph_AndTracks_SettleCleanlyAcrossRefreshRates()
    {
        foreach (var fps in new[] { 60.0, 90.0, 120.0 })
        {
            var dt = 1.0 / fps;
            foreach (var (k, c) in new[] { (190.0, 19.0), (280.0, 33.0), (210.0, 13.0), (520.0, 40.0) })
            {
                var spring = new Oscillator(0) { Target = 1 };
                for (int i = 0; i < (int)(fps * 2); i++) spring.Step(dt, k, c);
                Assert.False(spring.Active);
                Assert.Equal(1.0, spring.Value);
            }

            var page = new Oscillator(0) { Target = 1 };
            double last = 0;
            for (int i = 1; i <= (int)fps; i++)
            {
                page.StepPage(dt);
                var op = page.PageReveal;
                Assert.True(op >= last);
                last = op;
            }
            Assert.False(page.Active);
        }

        var seat = new Oscillator(82) { Target = 470 };
        var menu = new Oscillator(1) { Target = 0 };
        var track = new SwitchTrack(menu, seat);
        Assert.True(track.Duration > 0 && track.Duration < 0.75);
        Assert.Equal(470, track.FrameAt(track.Duration).Seat.Value);

        var open = new Oscillator(0) { Target = 1 };
        var pTrack = new PanelTrack(open, new Oscillator(0), new Oscillator(0), new Oscillator(150));
        Assert.True(pTrack.Duration > 0.1 && pTrack.Duration < 0.75);
        Assert.Equal(1.0, pTrack.FrameAt(pTrack.Duration).Open.Value);
    }

    [Fact]
    public void SurfacePathBuilder_FusesRailConnectorAndPanelWithoutHoles()
    {
        var band = new RectD(0, 58, 64, 404);
        var panel = new RectD(0, 32, 380, 560);
        foreach (var left in new[] { false, true })
        {
            foreach (var neckY in new[] { band.Top + 32, band.MidY, band.Bottom - 32 })
            {
                var fused = SurfacePathBuilder.Build(490, 624, left, band, 0, panel, 24, 1.0, neckY);
                var closed = SurfacePathBuilder.Build(490, 624, left, band, 0, null, 24, 0.0, neckY);

                System.Windows.Point Pt(double fromEdge, double y) =>
                    new(left ? fromEdge : 490 - fromEdge, y);

                Assert.True(closed.FillContains(Pt(30, neckY)));
                Assert.False(closed.FillContains(Pt(110, neckY)));
                // Seam across Rail -> Connector Neck -> Panel must be completely solid
                for (int d = 25; d <= 120; d += 5)
                {
                    Assert.True(fused.FillContains(Pt(d, neckY)));
                }
                Assert.False(fused.FillContains(Pt(73, neckY + 42)));
                Assert.True(fused.FillContains(Pt(120, panel.Top + 6)));
                Assert.False(fused.FillContains(Pt(120, panel.Top - 6)));
            }
        }
    }

    [Fact]
    public void EdgeController_RevealLeaveDelayAndKeepOpen_MatchMacBehavior()
    {
        var rail = new RectD(1848, 200, 72, 400);
        var edge = new EdgeController(autoHide: true);
        Assert.True(edge.Tucked);

        // Far from edge stays tucked
        Assert.False(edge.Evaluate(1700, 400, rail, leftEdge: false, keepOpen: false, nowSeconds: 1.0));
        Assert.True(edge.Tucked);

        // Within 28 DIP of right edge expands immediately
        Assert.True(edge.Evaluate(1900, 400, rail, leftEdge: false, keepOpen: false, nowSeconds: 1.1));
        Assert.False(edge.Tucked);

        // Leave starts 0.9s timer; still open at +0.5s
        Assert.False(edge.Evaluate(1600, 400, rail, leftEdge: false, keepOpen: false, nowSeconds: 1.2));
        Assert.False(edge.Evaluate(1600, 400, rail, leftEdge: false, keepOpen: false, nowSeconds: 1.7));
        Assert.False(edge.Tucked);

        // Reaches >= 0.9s -> tucks back
        Assert.True(edge.Evaluate(1600, 400, rail, leftEdge: false, keepOpen: false, nowSeconds: 2.15));
        Assert.True(edge.Tucked);

        // keepOpen forces expanded
        Assert.True(edge.Evaluate(100, 100, rail, leftEdge: false, keepOpen: true, nowSeconds: 2.5));
        Assert.False(edge.Tucked);

        // AutoHide false stays expanded
        edge.SetAutoHide(false);
        Assert.False(edge.Evaluate(100, 100, rail, leftEdge: false, keepOpen: false, nowSeconds: 5.0));
        Assert.False(edge.Tucked);
    }

    [Fact]
    public void DockState_FullProtocolLifecycle_QuickHistory_Pagination_Send_AndRequest()
    {
        var outbound = new List<string>();
        double now = 100;
        var state = new DockState(
            new LocalPrefs(),
            msg => outbound.Add(JsonSerializer.Serialize(msg, JsonDefaults.Options)),
            now: () => now,
            getScreens: () => [@"\\.\DISPLAY1"],
            readCards: _ => []);

        state.SendBoot();
        Assert.Contains(outbound, s => s.Contains("\"type\":\"boot\""));

        state.Accept(new InboundMessage { Type = "start", ColorMode = "dark" });
        Assert.True(state.Running);
        Assert.Contains(outbound, s => s.Contains("\"type\":\"hello\""));
        Assert.Contains(outbound, s => s.Contains("\"type\":\"prefs\""));

        var s1 = new SessionRow { Id = "s1", Title = "Chat 1", State = "ready", Updated = 10 };
        state.Accept(new InboundMessage { Type = "list", Rows = [s1], ProjectOrder = ["none"] });
        Assert.Single(state.Rows);

        // Open s1 -> sends quick: true history
        state.Show("s1");
        Assert.Contains(outbound, s => s.Contains("\"type\":\"history\"") && s.Contains("\"quick\":true"));

        // Receive quick preview then full page
        var tok = state.LatestToken;
        state.Accept(new InboundMessage
        {
            Type = "history",
            Id = "s1",
            Token = tok,
            Preview = true,
            Turns = [new TurnItem { Number = 5, User = "hi", Assistant = "preview" }],
        });
        Assert.Single(state.Turns);
        Assert.False(state.AwaitingHistory);

        state.Accept(new InboundMessage
        {
            Type = "history",
            Id = "s1",
            Token = tok,
            First = 3,
            MoreBefore = true,
            Turns =
            [
                new TurnItem { Number = 3, User = "u3", Assistant = "a3" },
                new TurnItem { Number = 5, User = "hi", Assistant = "full" },
            ],
        });
        Assert.Equal(2, state.Turns.Count);
        Assert.Equal(3, state.MoreBefore);

        // Load older
        state.LoadOlder();
        Assert.Contains(outbound, s => s.Contains("\"before\":3"));

        // Send reply
        state.Drafts["s1"] = "follow up";
        Assert.True(state.SubmitReply("s1"));
        Assert.Contains(outbound, s => s.Contains("\"type\":\"send\"") && s.Contains("follow up"));

        state.Accept(new InboundMessage { Type = "sent", Id = "s1", Queued = false });
        Assert.Equal("", state.Drafts["s1"]);
        Assert.DoesNotContain("s1", state.Busy);

        // Permission request + answer
        state.Accept(new InboundMessage { Type = "request", Id = "req-1", Title = "Run cmd", Tool = "execute", Command = "ls" });
        Assert.Single(state.FloatingNotices);
        state.AnswerPermission("req-1", "allow_once");
        Assert.Contains(outbound, s => s.Contains("\"type\":\"answer\"") && s.Contains("\"allow_once\""));
        state.Accept(new InboundMessage { Type = "answered", Id = "req-1" });
        Assert.Empty(state.FloatingNotices);

        // Close dock sends close and clears cache
        state.StopDock();
        Assert.False(state.Running);
        Assert.Contains(outbound, s => s.Contains("\"type\":\"close\""));
    }
}
