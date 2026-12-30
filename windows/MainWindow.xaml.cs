using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using AgentDock.Core;
using AgentDock.Platform;
using AgentDock.Protocol;
using AgentDock.UI;

namespace AgentDock;

public partial class MainWindow : Window
{
    private const double RailWidthDip = 64.0;
    private const double ChatPanelWidthDip = 380.0;
    private const double ChatPanelHeightDip = 560.0;
    private const double PickerPanelWidthDip = 320.0;
    private const double PickerPanelHeightDip = 468.0;

    private readonly DockState _state;
    private readonly BackingWindow _backing;
    private readonly PanelWindow _panel;
    private readonly NoticeWindow _notice;
    private readonly DispatcherTimer _edgeTimer;
    private readonly DispatcherTimer _syncTimer;
    private DispatcherTimer? _tipDismissTimer;

    private bool _isDark = true;
    private bool _visualTucked;
    private bool _draggingHandle;
    private double _dragStartCursorY;
    private double _dragStartOffset;
    private bool _wasMouseDown;
    private string? _draggedPinId;
    private Point _pinDragStart;
    private DisplayInfo? _currentDisplay;
    private RectD _railRectDip;

    public MainWindow(DockState state, BackingWindow backing, PanelWindow panel, NoticeWindow notice)
    {
        InitializeComponent();
        _state = state;
        _backing = backing;
        _panel = panel;
        _notice = notice;

        _edgeTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(60),
        };
        _edgeTimer.Tick += (_, _) => OnEdgePoll();

        _syncTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(60),
        };
        _syncTimer.Tick += (_, _) => _state.Sync();

        _state.StateChanged += () => Dispatcher.BeginInvoke(RefreshAll);
        _state.PanelVisibilityRequested += activate => Dispatcher.BeginInvoke(() => UpdatePanelVisibility(activate));
        _state.DockStarted += () => Dispatcher.BeginInvoke(OnDockStarted);
        _state.DockStopped += () => Dispatcher.BeginInvoke(OnDockStopped);
        _state.TipShown += row => Dispatcher.BeginInvoke(() => ScheduleTipDismiss(row));
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        Win32.ApplyDockWindowStyles(hwnd, noActivate: true);
        ApplyLayout();
    }

    public void SetTheme(bool isDark)
    {
        _isDark = isDark;
        _backing.SetTheme(isDark);
        _panel.SetTheme(isDark);
        _notice.SetTheme(isDark);
        RefreshAll();
    }

    private void OnDockStarted()
    {
        if (!IsVisible) Show();
        ApplyLayout();
        ApplyTuckedVisual(_state.Edge.Tucked, animated: false);
        if (!_edgeTimer.IsEnabled) _edgeTimer.Start();
        if (!_syncTimer.IsEnabled) _syncTimer.Start();
    }

    private void OnDockStopped()
    {
        _edgeTimer.Stop();
        _syncTimer.Stop();
        _tipDismissTimer?.Stop();
        _panel.Dismiss();
        _backing.HideSurface();
        if (_notice.IsVisible) _notice.Hide();
        if (IsVisible) Hide();
    }

    private void ScheduleTipDismiss(SessionRow row)
    {
        _tipDismissTimer?.Stop();
        _tipDismissTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
        _tipDismissTimer.Tick += (_, _) =>
        {
            _tipDismissTimer.Stop();
            if (_state.Tip?.Id == row.Id && _state.Tip?.Updated == row.Updated)
            {
                _state.DismissTip();
            }
        };
        _tipDismissTimer.Start();
    }

    private void UpdatePanelVisibility(bool activate)
    {
        if (string.IsNullOrEmpty(_state.Selected))
        {
            _panel.Dismiss();
            ApplyLayout();
        }
        else
        {
            _state.Edge.Evaluate(0, 0, _railRectDip, _state.Prefs.Left, keepOpen: true, Environment.TickCount64 / 1000.0);
            ApplyTuckedVisual(false, animated: true);
            ApplyLayout();
            _panel.Refresh();
            _panel.Present(activate);
        }
        UpdateNoticeWindow();
    }

    public void RefreshAll()
    {
        if (!_state.Running) return;
        RebuildRailAvatars();
        UpdatePlusButtonVisual();
        ApplyLayout();
        if (!string.IsNullOrEmpty(_state.Selected))
        {
            _panel.Refresh();
        }
        UpdateNoticeWindow();
    }

    private void UpdatePlusButtonVisual()
    {
        bool open = _state.Selected == "+";
        PlusDivider.Visibility = _state.VisiblePins.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        PlusButtonBorder.Background = open
            ? (Brush)Application.Current.Resources["DockSlateBrush"]
            : (Brush)Application.Current.Resources["DockWashBrush"];
        PlusGlyph.Stroke = open
            ? (Brush)Application.Current.Resources["DockSlateInverseBrush"]
            : (Brush)Application.Current.Resources["DockSlateBrush"];

        if (ThemeHelper.AnimationsEnabled)
        {
            PlusRotate.BeginAnimation(RotateTransform.AngleProperty,
                new DoubleAnimation(open ? 45 : 0, TimeSpan.FromMilliseconds(160))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                });
        }
        else
        {
            PlusRotate.Angle = open ? 45 : 0;
        }
    }

    private void RebuildRailAvatars()
    {
        AvatarStack.Children.Clear();
        var visible = _state.VisiblePins;

        foreach (var row in visible)
        {
            _state.Avatars.TryGetValue(row.Id, out var icon);
            var badge = AvatarFactory.CreateBadge(
                row,
                icon,
                _isDark,
                size: 40,
                showActivityOverlay: true,
                tucked: _state.Edge.Tucked);

            bool selected = _state.Selected == row.Id;
            var seat = new Border
            {
                Width = 46,
                Height = 46,
                Margin = new Thickness(0, 3, 0, 3),
                CornerRadius = new CornerRadius(12),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Child = badge,
                AllowDrop = true,
                RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(selected ? 1.1 : 1.0, selected ? 1.1 : 1.0),
                Tag = row.Id,
            };

            var displayName = !string.IsNullOrEmpty(icon?.Name) ? icon.Name : row.Title;
            var sub = !string.IsNullOrEmpty(row.ActivityLabel)
                ? row.ActivityLabel
                : (row.Bot && row.Title != displayName ? row.Title : row.Project);
            seat.ToolTip = string.IsNullOrEmpty(sub) ? displayName : $"{displayName} · {sub}";

            var rowId = row.Id;
            var isBot = row.Bot;

            seat.MouseEnter += (_, _) =>
            {
                if (_state.Selected != rowId)
                {
                    seat.RenderTransform = new ScaleTransform(1.06, 1.06);
                }
                _state.Prefetch(rowId);
            };
            seat.MouseLeave += (_, _) =>
            {
                seat.RenderTransform = _state.Selected == rowId
                    ? new ScaleTransform(1.1, 1.1)
                    : new ScaleTransform(1.0, 1.0);
            };

            // Click & Drag-to-reorder
            seat.PreviewMouseLeftButtonDown += (_, e) =>
            {
                _draggedPinId = rowId;
                _pinDragStart = e.GetPosition(this);
            };
            seat.PreviewMouseMove += (_, e) =>
            {
                if (e.LeftButton == MouseButtonState.Pressed && _draggedPinId == rowId)
                {
                    var pos = e.GetPosition(this);
                    if (Math.Abs(pos.Y - _pinDragStart.Y) > 10)
                    {
                        _draggedPinId = null;
                        DragDrop.DoDragDrop(seat, new DataObject("AgentDockPin", rowId), DragDropEffects.Move);
                    }
                }
            };
            seat.MouseLeftButtonUp += (_, e) =>
            {
                if (_draggedPinId == rowId)
                {
                    _draggedPinId = null;
                    e.Handled = true;
                    _state.Show(rowId);
                }
            };
            seat.Drop += (_, e) =>
            {
                if (e.Data.GetDataPresent("AgentDockPin") && e.Data.GetData("AgentDockPin") is string fromId)
                {
                    _state.ReorderPin(fromId, rowId);
                }
            };

            // Right-click context menu
            var menu = new ContextMenu();
            var openItem = new MenuItem { Header = "在 Kettu 打开" };
            openItem.Click += (_, _) => _state.OpenInKettu(rowId);
            var topItem = new MenuItem { Header = isBot ? "移到首位" : "移到会话首位" };
            topItem.Click += (_, _) => _state.MovePinToTop(rowId);
            var unpinItem = new MenuItem { Header = "取消固定" };
            unpinItem.Click += (_, _) => _state.TogglePin(rowId);
            menu.Items.Add(openItem);
            menu.Items.Add(topItem);
            menu.Items.Add(unpinItem);
            seat.ContextMenu = menu;

            AvatarStack.Children.Add(seat);
        }

        // Apply top/bottom fade mask when avatars overflow the rail height
        var maxVisibleHeight = Math.Max(60, Height - 110);
        bool overflows = visible.Count * 52 > maxVisibleHeight;
        if (overflows)
        {
            AvatarScroller.OpacityMask = new LinearGradientBrush(
                new GradientStopCollection
                {
                    new(Colors.Transparent, 0.0),
                    new(Colors.Black, 0.06),
                    new(Colors.Black, 0.94),
                    new(Colors.Transparent, 1.0),
                },
                new Point(0, 0),
                new Point(0, 1));
        }
        else
        {
            AvatarScroller.OpacityMask = null;
        }
    }

    public void ApplyLayout()
    {
        var displays = Win32.GetDisplays();
        var display = Win32.SelectDisplay(displays, _state.Prefs.Display);
        if (display is null) return;
        _currentDisplay = display;

        bool left = _state.Prefs.Left;
        var scaleX = display.ScaleX;
        var scaleY = display.ScaleY;

        // Safe vertical lane (reserve small top/bottom margins)
        var laneTop = display.DipTop + 10;
        var laneHeight = Math.Max(220, display.DipHeight - Math.Min(96, display.DipHeight * 0.12));
        var laneLeft = display.DipLeft;
        var laneWidth = display.DipWidth;
        var lane = new RectD(laneLeft, laneTop, laneWidth, laneHeight);

        // Adaptive rail height up to lane height (includes 88 DIP for top/bottom shoulders & drag handle)
        var desiredRailHeight = Math.Min(laneHeight, Math.Max(152, _state.VisiblePins.Count * 52 + 152));
        var offsetKey = display.DeviceName;
        var offset = _state.Prefs.Offsets.TryGetValue(offsetKey, out var savedOffset)
            ? Math.Clamp(savedOffset, 0.0, 1.0)
            : 0.5;
        var railTop = laneTop + (laneHeight - desiredRailHeight) * offset;
        var railLeft = left ? laneLeft : (laneLeft + laneWidth - RailWidthDip);
        _railRectDip = new RectD(railLeft, railTop, RailWidthDip, desiredRailHeight);

        EdgeStrip.HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        EdgeStrip.CornerRadius = left ? new CornerRadius(0, 5, 5, 0) : new CornerRadius(5, 0, 0, 5);
        DragArc.RenderTransformOrigin = new Point(0.5, 0.5);
        DragArc.RenderTransform = left ? new ScaleTransform(-1, 1) : Transform.Identity;

        // Panel geometry (18 DIP gap between rail and panel, matching SurfacePathBuilder)
        bool isPicker = _state.Selected == "+";
        bool hasPanel = !string.IsNullOrEmpty(_state.Selected);
        var panelW = Math.Min(isPicker ? PickerPanelWidthDip : ChatPanelWidthDip, laneWidth - RailWidthDip - 26);
        var panelH = Math.Min(isPicker ? PickerPanelHeightDip : ChatPanelHeightDip, laneHeight);
        var railMidY = railTop + desiredRailHeight / 2.0;
        var panelX = left ? (laneLeft + RailWidthDip + 18) : (laneLeft + laneWidth - RailWidthDip - 18 - panelW);
        var panelY = Math.Clamp(railMidY - panelH / 2.0, laneTop, laneTop + laneHeight - panelH);
        var panelRect = new RectD(panelX, panelY, panelW, panelH);

        // Sync visual tucked state whenever Edge.Tucked changed (e.g. via config { auto: false })
        if (_visualTucked != _state.Edge.Tucked)
        {
            ApplyTuckedVisual(_state.Edge.Tucked, animated: false);
        }

        // Unified BackingWindow geometry (renders Rail shoulders + Liquid Connector Neck + Panel silhouette)
        var backingW = Math.Min(laneWidth, Math.Max(ChatPanelWidthDip, panelW) + 110);
        var backingTop = Math.Max(display.DipTop, Math.Min(railTop, panelY - 28));
        var backingBottom = Math.Min(display.DipBottom, Math.Max(railTop + desiredRailHeight, panelY + panelH + 28));
        var backingH = Math.Max(desiredRailHeight, backingBottom - backingTop);
        var backingLeft = left ? laneLeft : (laneLeft + laneWidth - backingW);

        var bandLocal = new RectD(0, (railTop - backingTop) + 44, RailWidthDip, desiredRailHeight - 88);
        RectD? panelLocal = hasPanel ? new RectD(0, panelY - backingTop, panelW, panelH) : null;
        double neckY = ComputeConnectorNeckY(bandLocal);

        _backing.Width = backingW;
        _backing.Height = backingH;
        _backing.UpdateSurface(backingW, backingH, left, bandLocal, panelLocal, neckY, _state.Edge.Tucked);
        var backingHwnd = new WindowInteropHelper(_backing).Handle;
        if (backingHwnd != IntPtr.Zero)
        {
            Win32.MoveWindowPhysical(
                backingHwnd,
                (int)Math.Round(backingLeft * scaleX),
                (int)Math.Round(backingTop * scaleY),
                (int)Math.Round(backingW * scaleX),
                (int)Math.Round(backingH * scaleY));
        }
        else
        {
            _backing.Left = backingLeft;
            _backing.Top = backingTop;
        }

        // Keep Rail & Panel cleanly on top of BackingWindow
        Width = RailWidthDip;
        Height = desiredRailHeight;
        var railHwnd = new WindowInteropHelper(this).Handle;
        if (railHwnd != IntPtr.Zero)
        {
            Win32.MoveWindowPhysical(
                railHwnd,
                (int)Math.Round(railLeft * scaleX),
                (int)Math.Round(railTop * scaleY),
                (int)Math.Round(RailWidthDip * scaleX),
                (int)Math.Round(desiredRailHeight * scaleY));
        }
        else
        {
            Left = railLeft;
            Top = railTop;
        }

        _panel.Width = panelW;
        _panel.Height = panelH;
        var panelHwnd = new WindowInteropHelper(_panel).Handle;
        if (panelHwnd != IntPtr.Zero)
        {
            Win32.MoveWindowPhysical(
                panelHwnd,
                (int)Math.Round(panelX * scaleX),
                (int)Math.Round(panelY * scaleY),
                (int)Math.Round(panelW * scaleX),
                (int)Math.Round(panelH * scaleY));
        }
        else
        {
            _panel.Left = panelX;
            _panel.Top = panelY;
        }

        // Notice geometry via NoticeLayout
        var noticeW = Math.Min(350, laneWidth - RailWidthDip - 26);
        var noticeH = Math.Min(laneHeight, _notice.DesiredHeight);
        var initialNoticeX = left ? (laneLeft + RailWidthDip + 18) : (laneLeft + laneWidth - RailWidthDip - 18 - noticeW);
        var initialNoticeY = Math.Clamp(railMidY - noticeH / 2.0, laneTop, laneTop + laneHeight - noticeH);
        var noticeRect = NoticeLayout.ComputeFrame(
            new RectD(initialNoticeX, initialNoticeY, noticeW, noticeH),
            hasPanel ? panelRect : null,
            lane,
            left);

        _notice.Width = noticeRect.Width;
        _notice.Height = noticeRect.Height;
        var noticeHwnd = new WindowInteropHelper(_notice).Handle;
        if (noticeHwnd != IntPtr.Zero)
        {
            Win32.MoveWindowPhysical(
                noticeHwnd,
                (int)Math.Round(noticeRect.X * scaleX),
                (int)Math.Round(noticeRect.Y * scaleY),
                (int)Math.Round(noticeRect.Width * scaleX),
                (int)Math.Round(noticeRect.Height * scaleY));
        }
        else
        {
            _notice.Left = noticeRect.X;
            _notice.Top = noticeRect.Y;
        }
    }

    private void UpdateNoticeWindow()
    {
        _notice.Refresh();
        if (_notice.HasNoticeContent && _state.Running)
        {
            ApplyLayout();
            if (!_notice.IsVisible) _notice.Show();
            var hwnd = new WindowInteropHelper(_notice).Handle;
            if (hwnd != IntPtr.Zero) Win32.EnsureTopmostNoActivate(hwnd);
        }
        else if (_notice.IsVisible)
        {
            _notice.Hide();
        }
    }

    private void OnEdgePoll()
    {
        if (!_state.Running || !IsVisible) return;
        if (!Win32.GetCursorPos(out var pt)) return;

        // 1. Dismiss panel if user clicks outside Rail / Panel / Notice
        bool mouseDown = Win32.IsMouseButtonDown();
        if (mouseDown && !_wasMouseDown && !string.IsNullOrEmpty(_state.Selected))
        {
            bool insideAny = ContainsScreenPoint(this, pt.X, pt.Y)
                || _panel.ContainsScreenPoint(pt.X, pt.Y)
                || ContainsScreenPoint(_notice, pt.X, pt.Y);
            if (!insideAny)
            {
                _state.ClosePanel();
            }
        }
        _wasMouseDown = mouseDown;

        // 2. Auto-hide edge strip evaluation
        var display = _currentDisplay ?? Win32.SelectDisplay(Win32.GetDisplays(), _state.Prefs.Display);
        if (display is null) return;
        var mouseDipX = pt.X / display.ScaleX;
        var mouseDipY = pt.Y / display.ScaleY;
        var now = Environment.TickCount64 / 1000.0;

        bool changed = _state.Edge.Evaluate(
            mouseDipX,
            mouseDipY,
            _railRectDip,
            _state.Prefs.Left,
            _state.KeepEdgeOpen,
            now);

        if (changed || _visualTucked != _state.Edge.Tucked)
        {
            ApplyTuckedVisual(_state.Edge.Tucked, animated: true);
            RebuildRailAvatars();
            ApplyLayout();
        }
        else if (_state.Edge.Tucked)
        {
            // Subtle edge strip growth as cursor approaches
            EdgeStrip.Width = 6 + 8 * _state.Edge.Proximity;
            EdgeStrip.Height = Math.Max(48, (_railRectDip.Height - 40) * (0.35 + 0.65 * _state.Edge.Proximity));
        }
    }

    private void ApplyTuckedVisual(bool tucked, bool animated)
    {
        _visualTucked = tucked;
        EdgeStrip.Visibility = tucked ? Visibility.Visible : Visibility.Collapsed;
        var targetX = tucked ? (_state.Prefs.Left ? -RailWidthDip - 10 : RailWidthDip + 10) : 0.0;
        RailContainer.IsHitTestVisible = !tucked;

        if (animated && ThemeHelper.AnimationsEnabled)
        {
            var slide = new DoubleAnimation(targetX, TimeSpan.FromMilliseconds(180))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            };
            RailSlideTransform.BeginAnimation(TranslateTransform.XProperty, slide);
        }
        else
        {
            RailSlideTransform.BeginAnimation(TranslateTransform.XProperty, null);
            RailSlideTransform.X = targetX;
        }
    }

    private static bool ContainsScreenPoint(Window win, int screenX, int screenY)
    {
        if (!win.IsVisible) return false;
        var hwnd = new WindowInteropHelper(win).Handle;
        return Win32.WindowContainsScreenPoint(hwnd, screenX, screenY);
    }

    private double ComputeConnectorNeckY(RectD bandLocal)
    {
        if (_state.Selected == "+")
        {
            return bandLocal.Bottom - 26;
        }
        var visible = _state.VisiblePins;
        for (int i = 0; i < visible.Count; i++)
        {
            if (visible[i].Id == _state.Selected)
            {
                // Seat height = 46 + 6 margin = 52 DIP; top padding = 8 DIP
                var seatCenter = bandLocal.Top + 8 + i * 52.0 + 26.0 - AvatarScroller.VerticalOffset;
                return Math.Clamp(seatCenter, bandLocal.Top + 30.0, bandLocal.Bottom - 76.0);
            }
        }
        return bandLocal.Bottom - 26;
    }

    private void OnAvatarWheel(object sender, MouseWheelEventArgs e)
    {
        AvatarScroller.ScrollToVerticalOffset(AvatarScroller.VerticalOffset - e.Delta * 0.4);
        if (!string.IsNullOrEmpty(_state.Selected) && _state.Selected != "+")
        {
            ApplyLayout();
        }
        e.Handled = true;
    }

    private void OnPlusClicked(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        _state.Show("+");
    }

    private void OnDragHandleDown(object sender, MouseButtonEventArgs e)
    {
        if (_currentDisplay is null) return;
        _draggingHandle = true;
        _state.Dragging = true;
        Win32.GetCursorPos(out var pt);
        _dragStartCursorY = pt.Y / _currentDisplay.ScaleY;
        _dragStartOffset = _state.Prefs.Offsets.TryGetValue(_currentDisplay.DeviceName, out var v) ? v : 0.5;
        DragHandle.CaptureMouse();
        e.Handled = true;
    }

    private void OnDragHandleMove(object sender, MouseEventArgs e)
    {
        if (!_draggingHandle || _currentDisplay is null) return;
        Win32.GetCursorPos(out var pt);
        var currentY = pt.Y / _currentDisplay.ScaleY;
        var laneHeight = Math.Max(220, _currentDisplay.DipHeight - Math.Min(96, _currentDisplay.DipHeight * 0.12));
        var travel = Math.Max(1.0, laneHeight - Height);
        var nextOffset = Math.Clamp(_dragStartOffset + (currentY - _dragStartCursorY) / travel, 0.0, 1.0);
        _state.Prefs.Offsets[_currentDisplay.DeviceName] = nextOffset;
        ApplyLayout();
    }

    private void OnDragHandleUp(object sender, MouseButtonEventArgs e)
    {
        if (!_draggingHandle) return;
        _draggingHandle = false;
        _state.Dragging = false;
        DragHandle.ReleaseMouseCapture();
        _state.SaveAndPublishPrefs();
        _state.AdvanceApproval();
        e.Handled = true;
    }
}
