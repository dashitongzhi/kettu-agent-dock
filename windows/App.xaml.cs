using System.Windows;
using AgentDock.Core;
using AgentDock.Platform;
using AgentDock.Protocol;
using Microsoft.Win32;

namespace AgentDock;

public partial class App : Application
{
    private StdioClient? _stdio;
    private DockState? _state;
    private MainWindow? _railWindow;
    private BackingWindow? _backingWindow;
    private PanelWindow? _panelWindow;
    private NoticeWindow? _noticeWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var prefs = Paths.LoadPrefs();
        var isDark = ThemeHelper.ResolveIsDark("system");
        ThemeHelper.ApplyPalette(Resources, isDark);

        _stdio = new StdioClient();
        _state = new DockState(
            prefs: prefs,
            send: payload => _ = _stdio.SendAsync(payload),
            savePrefs: Paths.SavePrefs,
            getScreens: () => Win32.GetDisplays().Select(d => d.DeviceName).ToList(),
            openSessionUrl: Paths.OpenSession,
            readCards: id => PendingStore.Load(id),
            readBotIcons: ids => BotIconStore.Read(ids, Paths.BotsDirectory));

        _backingWindow = new BackingWindow();
        _panelWindow = new PanelWindow(_state);
        _noticeWindow = new NoticeWindow(_state);
        _railWindow = new MainWindow(_state, _backingWindow, _panelWindow, _noticeWindow);
        _railWindow.SetTheme(isDark);

        _state.ColorModeChanged += mode => Dispatcher.BeginInvoke(() =>
        {
            var dark = ThemeHelper.ResolveIsDark(mode);
            ThemeHelper.ApplyPalette(Resources, dark);
            _railWindow?.SetTheme(dark);
        });

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;

        _stdio.MessageReceived += OnInboundMessage;
        _stdio.EndOfInput += () => Dispatcher.BeginInvoke(() => Shutdown(0));
        _stdio.StartReading();

        _state.SendBoot();
    }

    private void OnInboundMessage(InboundMessage msg)
    {
        // Pre-parse latest replies on the background stdio thread before dispatching to UI.
        if (msg.Type is "history" or "live" or "prefetch" && msg.Turns is { Count: > 0 } turns)
        {
            int tailStart = Math.Max(0, turns.Count - 2);
            for (int i = tailStart; i < turns.Count; i++)
            {
                if (!string.IsNullOrEmpty(turns[i].Assistant))
                {
                    PreparedReply.Prepare(turns[i].Assistant);
                }
            }
            Dispatcher.BeginInvoke(() => _state?.Accept(msg));
            if (tailStart > 0)
            {
                Task.Run(() =>
                {
                    for (int i = tailStart - 1; i >= 0; i--)
                    {
                        if (!string.IsNullOrEmpty(turns[i].Assistant))
                        {
                            PreparedReply.Prepare(turns[i].Assistant);
                        }
                    }
                });
            }
            return;
        }

        Dispatcher.BeginInvoke(() => _state?.Accept(msg));
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e)
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (_state?.Running == true)
            {
                _railWindow?.ApplyLayout();
                _state.SendPrefs();
            }
        });
    }

    protected override void OnExit(ExitEventArgs e)
    {
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        _stdio?.Dispose();
        base.OnExit(e);
    }
}
