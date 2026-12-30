using System.Windows;
using System.Windows.Media;

namespace AgentDock.Core;

/// <summary>
/// Exact WPF PathGeometry port of macOS native/SurfacePath.swift:
/// renders the unified screen-edge rail shoulders, floating panel rounded rect,
/// and 60 DIP liquid connector neck into a single seamless silhouette.
/// </summary>
public static class SurfacePathBuilder
{
    public const double RailWidth = 64.0;
    public const double GapBetweenRailAndPanel = 18.0;

    public static PathGeometry Build(
        double boundsWidth,
        double boundsHeight,
        bool left,
        RectD band,
        double stretch,
        RectD? panelRect,
        double panelRadius,
        double connection,
        double neckY)
    {
        var geometry = new PathGeometry { FillRule = FillRule.Nonzero };
        if (band.Height < 64 || boundsWidth <= 0 || boundsHeight <= 0)
        {
            geometry.Freeze();
            return geometry;
        }

        double edge = boundsWidth;
        double x = edge - RailWidth;
        const double k = 59.0 / 84.8;
        double t = band.Top - Math.Max(0, stretch);
        double b = band.Bottom - Math.Min(0, stretch);

        Point Map(double px, double py) => left ? new Point(boundsWidth - px, py) : new Point(px, py);

        Point Shoulder(double width, double distance, bool lower = false) =>
            Map(edge - 5.0 - width * k, lower ? b + (distance - 30.0) * k : t - (distance - 30.0) * k);

        // 1. Rail with top & bottom screen-edge Bezier shoulders
        var railFig = new PathFigure
        {
            StartPoint = Map(edge, b + 34.0 * k + 20.0),
            IsClosed = true,
            IsFilled = true,
        };
        railFig.Segments.Add(new LineSegment(Shoulder(0, 64.0 + 20.0 / k, true), false));
        railFig.Segments.Add(new LineSegment(Shoulder(0, 64.0, true), false));
        railFig.Segments.Add(new BezierSegment(Shoulder(2, 54, true), Shoulder(11, 43.5, true), Shoulder(19, 38, true), false));
        railFig.Segments.Add(new BezierSegment(Shoulder(24, 34.5, true), Shoulder(36, 30, true), Shoulder(54, 30, true), false));
        railFig.Segments.Add(new BezierSegment(Shoulder(70, 30, true), Shoulder(84.8, 15, true), Shoulder(84.8, 0, true), false));
        railFig.Segments.Add(new LineSegment(Shoulder(84.8, 0, false), false));
        railFig.Segments.Add(new BezierSegment(Shoulder(84.8, 15, false), Shoulder(70, 30, false), Shoulder(54, 30, false), false));
        railFig.Segments.Add(new BezierSegment(Shoulder(36, 30, false), Shoulder(24, 34.5, false), Shoulder(19, 38, false), false));
        railFig.Segments.Add(new BezierSegment(Shoulder(11, 43.5, false), Shoulder(2, 54, false), Shoulder(0, 64, false), false));
        railFig.Segments.Add(new LineSegment(Shoulder(0, 64.0 + 20.0 / k, false), false));
        railFig.Segments.Add(new LineSegment(Map(edge, t - 34.0 * k - 20.0), false));
        geometry.Figures.Add(railFig);

        // 2. Panel rounded rectangle + 3. Liquid connector neck
        if (panelRect is { } pr && !pr.IsEmpty)
        {
            var boxX = x - GapBetweenRailAndPanel - pr.Width;
            var mappedLeft = left ? (boundsWidth - (boxX + pr.Width)) : boxX;
            var rectGeom = new RectangleGeometry(new Rect(mappedLeft, pr.Top, pr.Width, pr.Height), panelRadius, panelRadius);
            var rectPath = PathGeometry.CreateFromGeometry(rectGeom);
            foreach (var f in rectPath.Figures)
            {
                geometry.Figures.Add(f);
            }

            double s = MotionMath.Unit(connection);
            if (s > 0.001)
            {
                double y = Math.Min(b - 30.0 * s, Math.Max(t + 30.0 * s, neckY));
                double upper = MotionMath.Unit((t + 51.0 * s - y) / 19.0);
                double lower = MotionMath.Unit((y + 51.0 * s - b) / 19.0);

                var a = new Point(x + 0.5 + 4.0 * upper, y - (30.0 - 9.0 * upper) * s);
                var z = new Point(x + 0.5 + 4.0 * lower, y + (30.0 - 9.0 * lower) * s);

                var neckFig = new PathFigure
                {
                    StartPoint = Map(x - 19.0, y - 30.0 * s),
                    IsClosed = true,
                    IsFilled = true,
                };
                neckFig.Segments.Add(new BezierSegment(
                    Map(x - 18.0, y - 17.0 * s),
                    Map(x - 14.4, y - 10.0 * s),
                    Map(x - 9.0, y - 10.0 * s),
                    false));
                neckFig.Segments.Add(new BezierSegment(
                    Map(x - 3.6, y - 10.0 * s),
                    Map(x - 0.6 * upper, y - (17.0 - 3.0 * upper) * s),
                    Map(a.X, a.Y),
                    false));
                neckFig.Segments.Add(new LineSegment(Map(x + 12.0, a.Y), false));
                neckFig.Segments.Add(new LineSegment(Map(x + 12.0, z.Y), false));
                neckFig.Segments.Add(new LineSegment(Map(z.X, z.Y), false));
                neckFig.Segments.Add(new BezierSegment(
                    Map(x - 0.6 * lower, y + (17.0 - 3.0 * lower) * s),
                    Map(x - 3.6, y + 10.0 * s),
                    Map(x - 9.0, y + 10.0 * s),
                    false));
                neckFig.Segments.Add(new BezierSegment(
                    Map(x - 14.4, y + 10.0 * s),
                    Map(x - 18.0, y + 17.0 * s),
                    Map(x - 19.0, y + 30.0 * s),
                    false));
                geometry.Figures.Add(neckFig);
            }
        }

        geometry.Freeze();
        return geometry;
    }
}
