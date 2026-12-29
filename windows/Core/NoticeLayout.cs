namespace AgentDock.Core;

public readonly record struct RectD(double X, double Y, double Width, double Height)
{
    public double Left => X;
    public double Top => Y;
    public double Right => X + Width;
    public double Bottom => Y + Height;
    public double MidX => X + Width / 2.0;
    public double MidY => Y + Height / 2.0;
    public bool IsEmpty => Width <= 0 || Height <= 0;

    public bool Contains(RectD other) =>
        other.Left >= Left - 0.001 && other.Top >= Top - 0.001
        && other.Right <= Right + 0.001 && other.Bottom <= Bottom + 0.001;

    public bool Intersects(RectD other) =>
        !IsEmpty && !other.IsEmpty
        && Left < other.Right && Right > other.Left
        && Top < other.Bottom && Bottom > other.Top;
}

/// <summary>
/// Screen coordinates in WPF increase downwards (top-left origin).
/// Keep a 12 DIP gap beside the panel when possible; otherwise place the card
/// at the top of the lane so it never overlaps the bottom composer.
/// </summary>
public static class NoticeLayout
{
    public static RectD ComputeFrame(RectD initial, RectD? panel, RectD lane, bool left)
    {
        if (panel is null) return initial;
        var p = panel.Value;
        var x = left ? p.Right + 12 : p.Left - 12 - initial.Width;
        if (x >= lane.Left && x + initial.Width <= lane.Right)
        {
            return initial with { X = x };
        }
        return initial with { Y = lane.Top };
    }
}
