using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;

namespace AgentDock.UI;

/// <summary>
/// 3x3 nine-dot activity indicator matching macOS Views.swift ActivityIndicator.
/// Respects Windows animation settings (SystemParameters.ClientAreaAnimation).
/// </summary>
public sealed class ActivityIndicator : FrameworkElement
{
    private static readonly int[] Ring = [0, 1, 2, 7, -1, 3, 6, 5, 4];
    private static readonly double[] Twinkle = [0.0, 0.53, 0.21, 0.78, 0.37, 0.91, 0.12, 0.66, 0.45];

    private DispatcherTimer? _timer;
    private double _time;

    public bool IsThinking { get; set; }
    public bool IsDark { get; set; } = true;

    public ActivityIndicator()
    {
        Width = 12;
        Height = 12;
        IsHitTestVisible = false;
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
        IsVisibleChanged += (_, _) => UpdateTimer();
    }

    private void OnLoaded(object sender, RoutedEventArgs e) => UpdateTimer();

    private void OnUnloaded(object sender, RoutedEventArgs e)
    {
        if (_timer is not null)
        {
            _timer.Stop();
            _timer = null;
        }
    }

    private void UpdateTimer()
    {
        bool shouldRun = IsLoaded && IsVisible && Platform.ThemeHelper.AnimationsEnabled;
        if (shouldRun)
        {
            if (_timer is null)
            {
                _timer = new DispatcherTimer(DispatcherPriority.Render)
                {
                    Interval = TimeSpan.FromMilliseconds(33),
                };
                _timer.Tick += (_, _) =>
                {
                    _time = Environment.TickCount64 / 1000.0;
                    InvalidateVisual();
                };
            }
            if (!_timer.IsEnabled) _timer.Start();
        }
        else
        {
            _timer?.Stop();
            InvalidateVisual();
        }
    }

    protected override void OnRender(DrawingContext dc)
    {
        var reduced = !Platform.ThemeHelper.AnimationsEnabled;
        var baseColor = IsDark
            ? Color.FromRgb(0x5C, 0xDB, 0xA1)
            : Color.FromRgb(0x08, 0x75, 0x4A);
        var time = reduced ? 0.0 : _time;

        for (int i = 0; i < 9; i++)
        {
            var offset = IsThinking ? Twinkle[i] : -Ring[i] / 8.0;
            var period = IsThinking ? 2.0 : 0.96;
            var raw = (time / period + 1.0 + offset) % 1.0;
            if (raw < 0) raw += 1.0;
            var glow = IsThinking
                ? 1.0 - Math.Abs(raw - 0.15) / 0.15
                : (i == 4 ? 0.0 : 1.0 - raw / 0.4);
            var opacity = reduced ? 0.85 : 0.25 + 0.75 * Math.Max(0.0, glow);
            var alpha = (byte)Math.Clamp((int)(opacity * 255), 0, 255);
            var brush = new SolidColorBrush(Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B));
            var x = (i % 3) * 4.0 + 0.5;
            var y = (i / 3) * 4.0 + 0.5;
            dc.DrawEllipse(brush, null, new Point(x + 1.5, y + 1.5), 1.5, 1.5);
        }
    }
}
