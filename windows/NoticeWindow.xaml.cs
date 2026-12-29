using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using AgentDock.Core;
using AgentDock.Platform;
using AgentDock.UI;

namespace AgentDock;

public partial class NoticeWindow : Window
{
    private readonly DockState _state;
    private bool _isDark = true;

    public NoticeWindow(DockState state)
    {
        InitializeComponent();
        _state = state;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        Win32.ApplyDockWindowStyles(hwnd, noActivate: true);
    }

    public void SetTheme(bool isDark)
    {
        _isDark = isDark;
        Refresh();
    }

    public bool HasNoticeContent => _state.FloatingNotices.Count > 0 || _state.Tip is not null;

    public double DesiredHeight => _state.FloatingNotices.Count > 0 ? 238 : 82;

    public void Refresh()
    {
        ContentHost.Children.Clear();
        var floating = _state.FloatingNotices;

        if (floating.Count > 0)
        {
            CardBorder.CornerRadius = new CornerRadius(20);
            CardBorder.Padding = new Thickness(14);
            var notice = floating[0];
            var stack = new StackPanel { Orientation = Orientation.Vertical };

            var header = new Grid { Margin = new Thickness(0, 0, 0, 6) };
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var warnBrush = Res("DockWarningBrush");
            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var shield = Icons.Make(Icons.ShieldAlert, warnBrush, 14, 1.6);
            shield.Margin = new Thickness(0, 0, 6, 0);
            titleRow.Children.Add(shield);
            titleRow.Children.Add(new TextBlock
            {
                Text = "权限请求",
                FontSize = 13.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = warnBrush,
                VerticalAlignment = VerticalAlignment.Center,
            });
            header.Children.Add(titleRow);

            if (floating.Count > 1)
            {
                var countTb = new TextBlock
                {
                    Text = $"共 {floating.Count} 项",
                    FontSize = 11,
                    Foreground = Res("DockSubtextBrush"),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 6, 0),
                };
                Grid.SetColumn(countTb, 1);
                header.Children.Add(countTb);
            }

            var closeBtn = Icons.CreateIconButton(
                Icons.Close,
                Res("DockSubtextBrush"),
                () => _state.DismissNotice(notice.Id),
                size: 24,
                iconSize: 11,
                cornerRadius: 7,
                tooltip: "关闭提醒，保留原请求");
            Grid.SetColumn(closeBtn, 2);
            header.Children.Add(closeBtn);
            stack.Children.Add(header);

            stack.Children.Add(new TextBlock
            {
                Text = notice.Title,
                FontSize = 12.5,
                FontWeight = FontWeights.Medium,
                Foreground = Res("DockTextBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                MaxHeight = 36,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 8),
            });

            var lines = new List<string>();
            if (!string.IsNullOrEmpty(notice.Tool)) lines.Add(notice.Tool);
            if (!string.IsNullOrEmpty(notice.Command)) lines.Add(notice.Command);
            if (notice.Paths is not null) lines.AddRange(notice.Paths);

            var detailScroll = new ScrollViewer
            {
                MaxHeight = 82,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                Content = new TextBlock
                {
                    Text = string.Join('\n', lines),
                    FontFamily = new FontFamily("Cascadia Code, Consolas, Courier New"),
                    FontSize = 11.5,
                    Foreground = Res("DockTextBrush"),
                    TextWrapping = TextWrapping.Wrap,
                },
            };
            stack.Children.Add(new Border
            {
                Background = Res("DockCodeBgBrush"),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(9, 7, 9, 7),
                Margin = new Thickness(0, 0, 0, 10),
                Child = detailScroll,
            });

            if (!string.IsNullOrEmpty(notice.Detail))
            {
                stack.Children.Add(new TextBlock
                {
                    Text = notice.Detail,
                    FontSize = 12,
                    Foreground = warnBrush,
                    TextWrapping = TextWrapping.Wrap,
                });
            }
            else
            {
                var busy = _state.PendingAnswers.Contains(notice.Id);
                var btnRow = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right,
                };
                var denyBtn = Icons.CreatePillButton(
                    "拒绝",
                    () => _state.AnswerPermission(notice.Id, "deny"),
                    prominent: false,
                    enabled: !busy,
                    cornerRadius: 8,
                    height: 29);
                denyBtn.Margin = new Thickness(0, 0, 8, 0);

                var allowBtn = Icons.CreatePillButton(
                    "允许一次",
                    () => _state.AnswerPermission(notice.Id, "allow_once"),
                    prominent: true,
                    enabled: !busy,
                    cornerRadius: 8,
                    height: 29);

                btnRow.Children.Add(denyBtn);
                btnRow.Children.Add(allowBtn);
                stack.Children.Add(btnRow);
            }

            ContentHost.Children.Add(stack);
            return;
        }

        if (_state.Tip is { } tip)
        {
            CardBorder.CornerRadius = new CornerRadius(18);
            CardBorder.Padding = new Thickness(10);

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _state.Avatars.TryGetValue(tip.Id, out var icon);
            var badge = AvatarFactory.CreateBadge(tip, icon, _isDark, 34);
            badge.Margin = new Thickness(0, 0, 10, 0);
            grid.Children.Add(badge);

            var textStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var subText = tip.Waiting ? "等你处理" : tip.Attention == "error" ? "任务失败" : "有新回复";
            textStack.Children.Add(new TextBlock
            {
                Text = subText,
                FontSize = 11,
                Foreground = Res("DockSubtextBrush"),
            });
            textStack.Children.Add(new TextBlock
            {
                Text = tip.Title,
                FontSize = 13,
                FontWeight = FontWeights.SemiBold,
                Foreground = Res("DockTextBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            Grid.SetColumn(textStack, 1);
            grid.Children.Add(textStack);

            var dismissBtn = Icons.CreateIconButton(
                Icons.Close,
                Res("DockSubtextBrush"),
                () => _state.DismissTip(),
                size: 24,
                iconSize: 11,
                cornerRadius: 7);
            Grid.SetColumn(dismissBtn, 2);
            grid.Children.Add(dismissBtn);

            var clickTarget = new Border
            {
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Child = grid,
            };
            clickTarget.MouseLeftButtonUp += (_, _) => _state.Show(tip.Id);
            ContentHost.Children.Add(clickTarget);
        }
    }

    private static Brush Res(string key) =>
        Application.Current.Resources.Contains(key) && Application.Current.Resources[key] is Brush b
            ? b
            : Brushes.Gray;
}
