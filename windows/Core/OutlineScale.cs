namespace AgentDock.Core;

/// <summary>
/// Equal pitch for normal threads. Long threads share marks without losing
/// any question from the full hover list.
/// </summary>
public readonly struct OutlineScale
{
    public int Count { get; }
    public int Marks { get; }

    public OutlineScale(int count, double height)
    {
        Count = count;
        Marks = Math.Min(count, Math.Max(1, (int)((height / 2.0 + 8.0) / 10.0)));
    }

    public int Mark(int index) =>
        Math.Min(Marks - 1, Math.Max(0, index * Marks / Math.Max(Count, 1)));

    public double Offset(int mark, int? anchor)
    {
        var baseOffset = (mark - (Marks - 1) / 2.0) * 5.0;
        return baseOffset + (mark - (anchor ?? mark)) * 5.0;
    }

    public int Nearest(double y) =>
        Math.Min(Marks - 1, Math.Max(0, (int)Math.Round(y / 5.0 + (Marks - 1) / 2.0, MidpointRounding.AwayFromZero)));

    public int Question(double y, int anchor)
    {
        var progress = (y - Offset(0, anchor) + 5.0) / (10.0 * Math.Max(1, Marks));
        return Math.Min(Count - 1, Math.Max(0, (int)Math.Floor(progress * Count)));
    }
}
