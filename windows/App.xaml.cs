using System.Windows;
using AgentDock.Platform;
using AgentDock.Protocol;

namespace AgentDock;

public partial class App : Application
{
    private StdioClient? _stdio;
    private MainWindow? _window;
    private LocalPrefs _prefs = new();
    private bool _running;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _prefs = Paths.LoadPrefs();
        ThemeHelper.ApplyPalette(Resources, ThemeHelper.ResolveIsDark("system"));

        _stdio = new StdioClient();
        _stdio.MessageReceived += msg => Dispatcher.BeginInvoke(() => HandleMessage(msg));
        _stdio.EndOfInput += () => Dispatcher.BeginInvoke(() => Shutdown());
        _stdio.StartReading();

        _window = new MainWindow(_prefs, _stdio, SendPrefsAsync, RequestCloseAsync);
        await _stdio.SendAsync(new { type = "boot" });
    }

    private void HandleMessage(InboundMessage msg)
    {
        if (_window is null || _stdio is null) return;

        switch (msg.Type)
        {
            case "start":
            case "show":
                _running = true;
                if (msg.ColorMode is not null)
                {
                    ThemeHelper.ApplyPalette(Resources, ThemeHelper.ResolveIsDark(msg.ColorMode));
                }
                _window.ShowDock(activate: msg.Type == "show");
                _ = _stdio.SendAsync(new { type = "hello", pins = _prefs.Pins.Take(25).ToArray() });
                _ = SendPrefsAsync();
                break;

            case "colorMode":
                ThemeHelper.ApplyPalette(Resources, ThemeHelper.ResolveIsDark(msg.ColorMode));
                break;

            case "config":
                if (msg.Left is bool left) _prefs.Left = left;
                if (msg.Auto is bool auto) _prefs.Auto = auto;
                if (msg.Quiet is bool quiet) _prefs.Quiet = quiet;
                if (msg.Display is string display) _prefs.Display = display;
                if (msg.Grouping is string grouping && grouping is "最近" or "按项目" or "按状态")
                {
                    _prefs.Grouping = grouping;
                }
                Paths.SavePrefs(_prefs);
                _window.ApplyLayout(_prefs);
                break;

            case "list":
                if (msg.ColorMode is not null)
                {
                    ThemeHelper.ApplyPalette(Resources, ThemeHelper.ResolveIsDark(msg.ColorMode));
                }
                _window.SetRows(msg.Rows ?? [], msg.ProjectOrder ?? []);
                break;

            case "projects":
                _window.SetProjectOrder(msg.ProjectOrder ?? []);
                break;

            case "update":
            case "finished":
            case "approval":
                if (msg.Row is not null) _window.UpsertRow(msg.Row, isApproval: msg.Type == "approval");
                break;

            case "remove":
                if (msg.Row is not null) _window.RemoveRow(msg.Row.Id);
                break;

            case "request":
                // TODO(windows-mvp): render inline permission request actions (allow_once / deny)
                // matched strictly by session approval state, never by request title.
                break;

            case "answered":
            case "history":
            case "prefetch":
            case "live":
            case "sent":
                // TODO(windows-mvp): bind chat preview, streaming output, and reply composer.
                break;

            case "error":
                StdioClient.LogError($"Host error ({msg.Operation}): {msg.Detail}");
                break;
        }
    }

    private Task SendPrefsAsync()
    {
        if (!_running || _stdio is null) return Task.CompletedTask;
        var screens = Win32.GetDisplays()
            .Select(d => d.DeviceName)
            .Distinct(StringComparer.Ordinal)
            .Take(12)
            .ToArray();
        var ver = typeof(App).Assembly.GetName().Version;
        var version = ver is null ? "0.8.11" : $"{ver.Major}.{ver.Minor}.{ver.Build}";
        return _stdio.SendAsync(new
        {
            type = "prefs",
            left = _prefs.Left,
            auto = _prefs.Auto,
            quiet = _prefs.Quiet,
            display = _prefs.Display,
            screens,
            grouping = _prefs.Grouping,
            pinnedCount = Math.Min(25, _prefs.Pins.Count),
            version,
        });
    }

    private async Task RequestCloseAsync()
    {
        _running = false;
        _window?.Hide();
        if (_stdio is not null)
        {
            await _stdio.SendAsync(new { type = "close" });
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _stdio?.Dispose();
        base.OnExit(e);
    }
}
