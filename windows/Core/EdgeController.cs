namespace AgentDock.Core;

/// <summary>
/// Pure state machine for the auto-hide edge strip ("显示小条" / "保持展开").
/// Matches macOS Edge.swift / main.swift:
/// - Expands when pointer is within 28 DIP of the screen edge along the rail band.
/// - Stays expanded when panel is open, dragging, or a notice/tip is showing.
/// - Tucks back 0.9 seconds after pointer leaves the rail rect.
/// </summary>
public sealed class EdgeController
{
    public const double RevealThresholdDip = 28.0;
    public const double ApproachRangeDip = 160.0;
    public const double LeaveDelaySeconds = 0.9;

    public bool AutoHide { get; private set; }
    public bool Tucked { get; private set; }
    public double Proximity { get; private set; }
    private double? _leaveStartedAt;

    public EdgeController(bool autoHide = true)
    {
        AutoHide = autoHide;
        Tucked = autoHide;
    }

    public bool SetAutoHide(bool autoHide)
    {
        AutoHide = autoHide;
        if (!autoHide)
        {
            _leaveStartedAt = null;
            var changed = Tucked;
            Tucked = false;
            Proximity = 0;
            return changed;
        }
        return false;
    }

    public bool Evaluate(
        double mouseX,
        double mouseY,
        RectD railFrame,
        bool leftEdge,
        bool keepOpen,
        double nowSeconds)
    {
        if (!AutoHide || keepOpen)
        {
            _leaveStartedAt = null;
            var changed = Tucked;
            Tucked = false;
            Proximity = 0;
            return changed;
        }

        var edgeX = leftEdge ? railFrame.Left : railFrame.Right;
        var dx = Math.Abs(mouseX - edgeX);
        var halfBand = Math.Max(20, railFrame.Height / 2.0);
        var dy = Math.Max(0, Math.Abs(mouseY - railFrame.MidY) - halfBand);
        var distance = Math.Sqrt(dx * dx + dy * dy);

        var insideExpanded =
            mouseX >= railFrame.Left - 4 && mouseX <= railFrame.Right + 4
            && mouseY >= railFrame.Top - 6 && mouseY <= railFrame.Bottom + 6;

        if (Tucked ? distance <= RevealThresholdDip : insideExpanded)
        {
            _leaveStartedAt = null;
            var changed = Tucked;
            Tucked = false;
            Proximity = 1.0;
            return changed;
        }

        if (Tucked)
        {
            Proximity = Math.Round(MotionMath.Unit((ApproachRangeDip - distance) / (ApproachRangeDip - RevealThresholdDip)) * 100.0) / 100.0;
            return false;
        }

        if (_leaveStartedAt is null)
        {
            _leaveStartedAt = nowSeconds;
            return false;
        }

        if (nowSeconds - _leaveStartedAt.Value >= LeaveDelaySeconds)
        {
            _leaveStartedAt = null;
            Tucked = true;
            Proximity = Math.Round(MotionMath.Unit((ApproachRangeDip - distance) / (ApproachRangeDip - RevealThresholdDip)) * 100.0) / 100.0;
            return true;
        }

        return false;
    }
}
