using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using AgentDock.Platform;
using AgentDock.Protocol;

namespace AgentDock;

public partial class MainWindow : Window
{
    private readonly LocalPrefs _prefs;
    private readonly StdioClient _stdio;
    private readonly Func<Task> _sendPrefs;
    private readonly Func<Task> _requestClose;
    private readonly Dictionary<string, SessionRow> _rows = new(StringComparer.Ordinal);
    private List<string> _projectOrder = [];
    private readonly DispatcherTimer _edgeTimer;

    public MainWindow(
        LocalPrefs prefs,
        StdioClient stdio,
        Func<Task> sendPrefs,
        Func<Task> requestClose)
    {
        InitializeComponent();
        _prefs = prefs;
        _stdio = stdio;
        _sendPrefs = sendPrefs;
        _requestClose = requestClose;

        // Edge polling skeleton (GetCursorPos) for auto-hide & hover reveal.
        _edgeTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(250),
        };
        _edgeTimer.Tick += (_, _) => PollCursorEdge();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        Win32.ApplyDockWindowStyles(hwnd);
        ApplyLayout(_prefs);
    }

    public void ShowDock(bool activate)
    {
        ShowActivated = activate;
        if (!IsVisible) Show();
        ApplyLayout(_prefs);
        if (!_edgeTimer.IsEnabled) _edgeTimer.Start();
        if (activate) Activate();
    }

    public void ApplyLayout(LocalPrefs prefs)
    {
        var displays = Win32.GetDisplays();
        var target = displays.FirstOrDefault(d =>
                !string.IsNullOrEmpty(prefs.Display) &&
                string.Equals(d.DeviceName, prefs.Display, StringComparison.OrdinalIgnoreCase))
            ?? displays.FirstOrDefault(d => d.IsPrimary)
            ?? displays.FirstOrDefault();
        if (target is null) return;

        var source = PresentationSource.FromVisual(this);
        var scaleX = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        var scaleY = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;

        var workLeft = target.WorkLeft / scaleX;
        var workTop = target.WorkTop / scaleY;
        var workRight = target.WorkRight / scaleX;
        var workBottom = target.WorkBottom / scaleY;

        Left = prefs.Left ? workLeft : workRight - Width;
        Top = workTop + Math.Max(0, (workBottom - workTop - Height) / 2.0);
    }

    public void SetRows(List<SessionRow> rows, List<string> projectOrder)
    {
        _rows.Clear();
        foreach (var row in rows) _rows[row.Id] = row;
        _projectOrder = projectOrder;
        UpdateSummary();
    }

    public void SetProjectOrder(List<string> projectOrder)
    {
        _projectOrder = projectOrder;
    }

    public void UpsertRow(SessionRow row, bool isApproval)
    {
        _rows[row.Id] = row;
        UpdateSummary();
        if (isApproval)
        {
            // Never steal focus on automatic approval wake-up.
            ShowDock(activate: false);
        }
    }

    public void RemoveRow(string id)
    {
        if (_rows.Remove(id)) UpdateSummary();
    }

    private void UpdateSummary()
    {
        CountText.Text = _rows.Count.ToString();
    }

    private void PollCursorEdge()
    {
        if (!_prefs.Auto || !IsVisible) return;
        if (!Win32.GetCursorPos(out var pt)) return;
        // TODO(windows-mvp): implement tucked thin-strip vs expanded rail transition.
        _ = pt;
        _ = _stdio;
        _ = _sendPrefs;
        _ = _projectOrder;
    }

    private async void OnCloseClicked(object sender, RoutedEventArgs e)
    {
        _edgeTimer.Stop();
        await _requestClose();
    }
}
