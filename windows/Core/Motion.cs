namespace AgentDock.Core;

/// <summary>
/// Deterministic damped-spring physics and panel morph geometry adapted from macOS Fluid.swift.
/// </summary>
public struct Oscillator
{
    public double Value;
    public double Velocity;
    public double Target;

    public Oscillator(double start)
    {
        Value = start;
        Velocity = 0;
        Target = start;
    }

    public readonly bool Active => Value != Target || Velocity != 0;

    public void Step(double seconds, double stiffness, double damping)
    {
        if (!Active) return;
        var h = Math.Min(seconds, 1.0 / 30.0) / 4.0;
        for (int i = 0; i < 4; i++)
        {
            Velocity += ((Target - Value) * stiffness - Velocity * damping) * h;
            Value += Velocity * h;
        }
        if (Math.Abs(Velocity) < 0.01 && Math.Abs(Value - Target) < 0.005)
        {
            Value = Target;
            Velocity = 0;
        }
    }

    public void StepPanel(double dt)
    {
        if (Target == 1) Step(dt, 550, 40);
        else Step(dt, 280, 33);
    }

    public void StepPage(double dt) => Step(dt, 520, 40);

    public readonly double PageReveal => MotionMath.Unit((0.80 - Math.Abs(Value - Target)) / 0.76);

    public void FollowSeat(double dt)
    {
        Step(dt, 340, 31);
        if (Math.Abs(Value - Target) < 0.15 && Math.Abs(Velocity) < 3)
        {
            Value = Target;
            Velocity = 0;
        }
    }
}

public static class MotionMath
{
    public static double Unit(double x) => Math.Max(0, Math.Min(1, x));
}

public readonly struct Morph
{
    public RectD Box { get; }
    public double Reveal { get; }
    public double Connection { get; }
    public double Radius { get; }

    public static double Edge(double t, double a, double b, double c)
    {
        var tail = (c - b) / 0.58;
        if (t >= 1) return c + tail * (t - 1);
        var span = t < 0.42 ? 0.42 : 0.58;
        var v = t < 0.42 ? t / span : (t - 0.42) / span;
        var slope = (c < a ? -1.0 : 1.0) * Math.Min(Math.Abs(c - a), Math.Min(3 * Math.Abs(tail), 3 * Math.Abs(b - a) / 0.42));
        var from = t < 0.42 ? a : b;
        var to = t < 0.42 ? b : c;
        var u = 1 - v;
        return from + (to - from) * v * v * (3 - 2 * v) + span * v * u
            * (u * (t < 0.42 ? 0 : slope) - v * (t < 0.42 ? slope : tail));
    }

    public Morph(double progress, double closing, double seat, RectD band, double width, double height)
    {
        var t = Math.Max(0, progress);
        var c = MotionMath.Unit(closing);
        var y = seat;
        var a = band.Top + 10;
        var b = band.Bottom - 10;
        var upper = Edge(t, y - 22, a + c * Math.Max(0, y - 48.4 - a), 0);
        var lower = Edge(t, y + 22, b - c * Math.Max(0, b - y - 48.4), height);
        var boxWidth = 44 + (width - 44) * Math.Pow(t, 1 + 0.7 * c);
        var slide = 1 - MotionMath.Unit(t / 0.42);
        var right = width + 72 * slide * slide;
        Box = new RectD(right - boxWidth, upper, boxWidth, Math.Max(1, lower - upper));
        var vertical = (Box.Height - 44) / Math.Max(1, height - 44);
        var content = MotionMath.Unit(1 - (1 - Math.Min(t, vertical)) * 5);
        Reveal = content * content;
        Connection = MotionMath.Unit((1 - c) * (t - 0.336) / 0.3 + c * (t - 0.16) / 0.2);
        Radius = 22 + 2 * MotionMath.Unit(vertical);
    }
}

public sealed class SwitchTrack
{
    public readonly record struct Frame(Oscillator Page, Oscillator Seat);

    public const double Rate = 120.0;
    public IReadOnlyList<Frame> Frames { get; }
    public double Duration => (Frames.Count - 1) / Rate;

    public SwitchTrack(Oscillator page, Oscillator seat)
    {
        var p = page;
        var s = seat;
        var samples = new List<Frame> { new(p, s) };
        while ((p.Active || s.Active) && samples.Count <= (int)Rate)
        {
            p.StepPage(1.0 / Rate);
            s.FollowSeat(1.0 / Rate);
            samples.Add(new Frame(p, s));
        }
        Frames = samples;
    }

    public Frame FrameAt(double elapsed)
    {
        var offset = Math.Max(0, Math.Min(Duration, elapsed)) * Rate;
        var index = Math.Min(Frames.Count - 1, (int)offset);
        var frame = Frames[index];
        if (index + 1 >= Frames.Count) return frame;
        var next = Frames[index + 1];
        var part = offset - index;
        var p = frame.Page;
        var s = frame.Seat;
        p.Value += (next.Page.Value - p.Value) * part;
        s.Value += (next.Seat.Value - s.Value) * part;
        return new Frame(p, s);
    }
}

public sealed class PanelTrack
{
    public readonly record struct Frame(Oscillator Open, Oscillator Mode, Oscillator Page, Oscillator Seat);

    public const double Rate = 120.0;
    public IReadOnlyList<Frame> Frames { get; }
    public double Duration => (Frames.Count - 1) / Rate;

    public PanelTrack(Oscillator open, Oscillator mode, Oscillator page, Oscillator seat)
    {
        var o = open;
        var m = mode;
        var p = page;
        var s = seat;
        var samples = new List<Frame> { new(o, m, p, s) };
        while ((o.Active || m.Active || p.Active || s.Active) && samples.Count <= (int)(Rate * 1.2))
        {
            o.StepPanel(1.0 / Rate);
            m.Step(1.0 / Rate, 170, 19);
            p.StepPage(1.0 / Rate);
            s.FollowSeat(1.0 / Rate);
            samples.Add(new Frame(o, m, p, s));
        }
        Frames = samples;
    }

    public Frame FrameAt(double elapsed)
    {
        var offset = Math.Max(0, Math.Min(Duration, elapsed)) * Rate;
        var index = Math.Min(Frames.Count - 1, (int)offset);
        var frame = Frames[index];
        if (index + 1 >= Frames.Count) return frame;
        var next = Frames[index + 1];
        var part = offset - index;
        var o = frame.Open;
        var m = frame.Mode;
        var p = frame.Page;
        var s = frame.Seat;
        o.Value += (next.Open.Value - o.Value) * part;
        m.Value += (next.Mode.Value - m.Value) * part;
        p.Value += (next.Page.Value - p.Value) * part;
        s.Value += (next.Seat.Value - s.Value) * part;
        return new Frame(o, m, p, s);
    }
}
