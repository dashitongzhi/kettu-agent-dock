using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using AgentDock.Core;
using AgentDock.Platform;

namespace AgentDock;

/// <summary>
/// Click-through backdrop window rendering the unified macOS-style Rail + Liquid Connector Neck + Panel silhouette.
/// </summary>
public partial class BackingWindow : Window
{
    private double _boundsW;
    private double _boundsH;
    private bool _left;
    private RectD _band;
    private RectD? _panelRect;
    private Oscillator _neck = new(0);
    private bool _neckInitialized;
    private DispatcherTimer? _animTimer;
    private double _lastTick;

    public BackingWindow()
    {
        InitializeComponent();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        Win32.ApplyDockWindowStyles(hwnd, noActivate: true);
        Win32.SetClickThrough(hwnd, clickThrough: true);
    }

    public void SetTheme(bool isDark)
    {
        ShellShadow.Opacity = isDark ? 0.34 : 0.16;
    }

    public void UpdateSurface(
        double boundsWidth,
        double boundsHeight,
        bool left,
        RectD band,
        RectD? panelRect,
        double targetNeckY,
        bool tucked)
    {
        _boundsW = boundsWidth;
        _boundsH = boundsHeight;
        _left = left;
        _band = band;
        _panelRect = panelRect;

        if (tucked)
        {
            StopAnimation();
            SilhouettePath.Data = null;
            if (IsVisible) Hide();
            return;
        }

        if (!IsVisible) Show();

        if (!_neckInitialized || !ThemeHelper.AnimationsEnabled || panelRect is null)
        {
            _neck = new Oscillator(targetNeckY);
            _neckInitialized = true;
            StopAnimation();
            Redraw();
            return;
        }

        if (Math.Abs(_neck.Target - targetNeckY) > 0.5)
        {
            _neck.Target = targetNeckY;
            StartAnimation();
        }
        Redraw();
    }

    public void HideSurface()
    {
        StopAnimation();
        SilhouettePath.Data = null;
        if (IsVisible) Hide();
    }

    private void StartAnimation()
    {
        if (_animTimer is null)
        {
            _animTimer = new DispatcherTimer(DispatcherPriority.Render)
            {
                Interval = TimeSpan.FromMilliseconds(16),
            };
            _animTimer.Tick += OnAnimTick;
        }
        _lastTick = Environment.TickCount64 / 1000.0;
        if (!_animTimer.IsEnabled) _animTimer.Start();
    }

    private void StopAnimation()
    {
        _animTimer?.Stop();
    }

    private void OnAnimTick(object? sender, EventArgs e)
    {
        var now = Environment.TickCount64 / 1000.0;
        var dt = Math.Clamp(now - _lastTick, 0.001, 0.05);
        _lastTick = now;

        _neck.FollowSeat(dt);
        Redraw();

        if (!_neck.Active)
        {
            StopAnimation();
        }
    }

    private void Redraw()
    {
        SilhouettePath.Data = SurfacePathBuilder.Build(
            _boundsW,
            _boundsH,
            _left,
            _band,
            stretch: 0,
            panelRect: _panelRect,
            panelRadius: 24,
            connection: _panelRect is not null ? 1.0 : 0.0,
            neckY: _neck.Value);
    }
}
