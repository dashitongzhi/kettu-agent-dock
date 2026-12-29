using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using AgentDock.Core;
using AgentDock.Platform;
using AgentDock.Protocol;
using AgentDock.UI;

namespace AgentDock;

public partial class PanelWindow : Window
{
    private readonly DockState _state;
    private bool _isDark = true;
    private string _searchQuery = "";
    private readonly HashSet<string> _foldedGroups = new(StringComparer.Ordinal);
    private string? _pickedCardId;
    private int? _highlightedTurn;
    private int? _activeOutlineTurn;

    private TextBox? _activeSearchBox;
    private TextBox? _activeComposerBox;
    private ScrollViewer? _chatScroller;
    private readonly Dictionary<int, FrameworkElement> _turnElements = [];
    private Popup? _outlinePopup;
    private DispatcherTimer? _outlineCloseTimer;
    private bool _overOutlineRail;
    private bool _overOutlinePopup;
    private string _renderedKey = "";
    private int _renderedTurnCount = -1;
    private string _renderedLastAssistant = "";
    private int _renderedLastStepCount = -1;
    private int? _lastPageStart;

    public PanelWindow(DockState state)
    {
        InitializeComponent();
        _state = state;
        PreviewMouseDown += OnPanelMouseDown;
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var hwnd = new WindowInteropHelper(this).Handle;
        Win32.ApplyDockWindowStyles(hwnd, noActivate: true);
    }

    private void OnPanelMouseDown(object sender, MouseButtonEventArgs e)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            Win32.ApplyDockWindowStyles(hwnd, noActivate: false);
        }
    }

    public void SetTheme(bool isDark)
    {
        _isDark = isDark;
        _renderedKey = "";
        Refresh();
    }

    public void Present(bool activate)
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd != IntPtr.Zero)
        {
            Win32.ApplyDockWindowStyles(hwnd, noActivate: !activate);
        }

        ShowActivated = activate;
        if (!IsVisible)
        {
            if (ThemeHelper.AnimationsEnabled)
            {
                OuterBorder.Opacity = 0;
                Show();
                var anim = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                };
                OuterBorder.BeginAnimation(OpacityProperty, anim);
            }
            else
            {
                OuterBorder.Opacity = 1;
                Show();
            }
        }

        if (activate)
        {
            Activate();
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
            {
                if (_state.Selected == "+" && !_state.ShowSettings)
                {
                    _activeSearchBox?.Focus();
                }
                else if (_state.AutomaticId != _state.Selected)
                {
                    _activeComposerBox?.Focus();
                }
            });
        }
        else if (hwnd != IntPtr.Zero)
        {
            Win32.EnsureTopmostNoActivate(hwnd);
        }
    }

    public void Dismiss()
    {
        CloseOutlinePopup();
        if (IsVisible) Hide();
        _renderedKey = "";
    }

    public bool ContainsScreenPoint(int screenX, int screenY)
    {
        if (!IsVisible) return false;
        var source = PresentationSource.FromVisual(this);
        var sx = source?.CompositionTarget?.TransformToDevice.M11 ?? 1.0;
        var sy = source?.CompositionTarget?.TransformToDevice.M22 ?? 1.0;
        var leftPx = Left * sx;
        var topPx = Top * sy;
        var rightPx = (Left + ActualWidth) * sx;
        var bottomPx = (Top + ActualHeight) * sy;
        if (screenX >= leftPx && screenX <= rightPx && screenY >= topPx && screenY <= bottomPx)
        {
            return true;
        }
        if (_outlinePopup is { IsOpen: true, Child: FrameworkElement child })
        {
            try
            {
                var pt = child.PointFromScreen(new Point(screenX, screenY));
                if (pt.X >= 0 && pt.Y >= 0 && pt.X <= child.ActualWidth && pt.Y <= child.ActualHeight)
                {
                    return true;
                }
            }
            catch
            {
                // Ignore if visual disconnected
            }
        }
        return false;
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            if (_state.ShowSettings)
            {
                _state.ShowSettings = false;
                _state.AdvanceApproval();
                Refresh();
            }
            else
            {
                _state.ClosePanel();
            }
        }
        else if (e.Key == Key.K && Keyboard.Modifiers == ModifierKeys.Control && _state.Selected == "+" && !_state.ShowSettings)
        {
            e.Handled = true;
            _activeSearchBox?.Focus();
        }
    }

    private void OnApprovalBannerClick(object sender, MouseButtonEventArgs e)
    {
        if (_state.ApprovalQueue.Count > 0)
        {
            _state.Show(_state.ApprovalQueue[0]);
        }
    }

    public void Refresh()
    {
        if (_state.ApprovalQueue.Count > 0 && _state.Rows.TryGetValue(_state.ApprovalQueue[0], out var nextRow))
        {
            ApprovalBanner.Visibility = Visibility.Visible;
            ApprovalBannerText.Text = $"另有待处理会话 · {nextRow.Title}";
            ApprovalBannerCount.Text = _state.ApprovalQueue.Count > 1 ? $"{_state.ApprovalQueue.Count} ›" : "›";
        }
        else
        {
            ApprovalBanner.Visibility = Visibility.Collapsed;
        }

        if (!string.IsNullOrEmpty(_state.ErrorText))
        {
            ErrorBanner.Visibility = Visibility.Visible;
            ErrorBanner.Text = _state.ErrorText;
        }
        else
        {
            ErrorBanner.Visibility = Visibility.Collapsed;
        }

        if (string.IsNullOrEmpty(_state.Selected))
        {
            BodyHost.Children.Clear();
            _renderedKey = "";
            return;
        }

        if (_state.Selected == "+")
        {
            if (_state.ShowSettings)
            {
                RenderSettings();
            }
            else
            {
                RenderPicker();
            }
            return;
        }

        if (_state.Rows.TryGetValue(_state.Selected, out var row))
        {
            RenderChat(row);
        }
        else
        {
            BodyHost.Children.Clear();
            var unavailable = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
            };
            unavailable.Children.Add(new TextBlock
            {
                Text = "此对话暂不可用",
                Foreground = ResBrush("DockSubtextBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 0, 0, 10),
            });
            unavailable.Children.Add(Icons.CreatePillButton("关闭", () => _state.ClosePanel(), prominent: false));
            BodyHost.Children.Add(unavailable);
        }
    }

    // =========================================================================
    // PICKER ("+")
    // =========================================================================
    private void RenderPicker()
    {
        var preserveFocus = _activeSearchBox?.IsKeyboardFocusWithin == true;
        var caret = _activeSearchBox?.CaretIndex ?? _searchQuery.Length;

        BodyHost.Children.Clear();
        _activeComposerBox = null;
        _chatScroller = null;
        CloseOutlinePopup();

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Search + Gear
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Grouping bar
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // List
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Footer

        // Row 0: Search bar + rounded vector Settings gear
        var topRow = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var searchBorder = new Border
        {
            Background = ResBrush("DockWashBrush"),
            CornerRadius = new CornerRadius(11),
            Height = 34,
            Padding = new Thickness(10, 0, 8, 0),
            Margin = new Thickness(0, 0, 8, 0),
        };
        var searchInner = new Grid();
        searchInner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        searchInner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        searchInner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var searchIcon = Icons.Make(Icons.Search, ResBrush("DockSubtextBrush"), 13, 1.5);
        searchIcon.Margin = new Thickness(0, 0, 7, 0);
        searchInner.Children.Add(searchIcon);

        var searchBox = new TextBox
        {
            Text = _searchQuery,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = ResBrush("DockTextBrush"),
            CaretBrush = ResBrush("DockTextBrush"),
            FontSize = 12.5,
            VerticalContentAlignment = VerticalAlignment.Center,
        };
        _activeSearchBox = searchBox;

        var placeholder = new TextBlock
        {
            Text = "搜索 Bot、对话或项目",
            FontSize = 12.5,
            Foreground = ResBrush("DockSubtextBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Visibility = string.IsNullOrEmpty(_searchQuery) ? Visibility.Visible : Visibility.Collapsed,
        };
        var boxOverlay = new Grid();
        boxOverlay.Children.Add(placeholder);
        boxOverlay.Children.Add(searchBox);
        Grid.SetColumn(boxOverlay, 1);
        searchInner.Children.Add(boxOverlay);

        searchBox.TextChanged += (_, _) =>
        {
            _searchQuery = searchBox.Text;
            _state.SearchingLibrary = !string.IsNullOrEmpty(_searchQuery);
            placeholder.Visibility = string.IsNullOrEmpty(_searchQuery) ? Visibility.Visible : Visibility.Collapsed;
            RenderPickerListOnly();
        };

        if (string.IsNullOrEmpty(_searchQuery))
        {
            var hintPill = new Border
            {
                Background = ResBrush("DockSurfaceBrush"),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(5, 2, 5, 2),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = "Ctrl+K",
                    FontSize = 9.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = ResBrush("DockSubtextBrush"),
                },
            };
            Grid.SetColumn(hintPill, 2);
            searchInner.Children.Add(hintPill);
        }
        else
        {
            var clearBtn = Icons.CreateIconButton(
                Icons.Close,
                ResBrush("DockSubtextBrush"),
                () =>
                {
                    _searchQuery = "";
                    _state.SearchingLibrary = false;
                    RenderPicker();
                },
                size: 22,
                iconSize: 10,
                cornerRadius: 6);
            Grid.SetColumn(clearBtn, 2);
            searchInner.Children.Add(clearBtn);
        }

        searchBorder.Child = searchInner;
        topRow.Children.Add(searchBorder);

        var gearBtn = Icons.CreateIconButton(
            Icons.Gear,
            ResBrush("DockTextBrush"),
            () =>
            {
                _state.ShowSettings = true;
                Refresh();
            },
            size: 34,
            iconSize: 15,
            cornerRadius: 11,
            normalBg: ResBrush("DockWashBrush"),
            hoverBg: ResBrush("DockHoverBrush"),
            tooltip: "侧栏设置");
        Grid.SetColumn(gearBtn, 1);
        topRow.Children.Add(gearBtn);
        grid.Children.Add(topRow);

        // Row 1: Capsule Grouping bar with crisp vector icons (matching macOS GroupingBar)
        var currentGrouping = GroupingExtensions.ParseGrouping(_state.Prefs.Grouping);
        var groupBar = new UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 10) };
        foreach (var mode in GroupingExtensions.AllGroupings)
        {
            var selected = mode == currentGrouping;
            var fg = selected ? ResBrush("DockTextBrush") : ResBrush("DockSubtextBrush");
            var iconData = mode switch
            {
                ListGrouping.Recent => Icons.Clock,
                ListGrouping.Project => Icons.Folder,
                _ => Icons.StatusRing,
            };
            var tabContent = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var tabIcon = Icons.Make(iconData, fg, 12, 1.45);
            tabIcon.Margin = new Thickness(0, 0, 5, 0);
            tabContent.Children.Add(tabIcon);
            tabContent.Children.Add(new TextBlock
            {
                Text = mode.ToProtocolValue(),
                FontSize = 11.5,
                FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = fg,
                VerticalAlignment = VerticalAlignment.Center,
            });

            var normalBg = selected ? ResBrush("DockWashBrush") : Brushes.Transparent;
            var pill = new Border
            {
                Height = 26,
                CornerRadius = new CornerRadius(13),
                Background = normalBg,
                Cursor = Cursors.Hand,
                Margin = new Thickness(2, 0, 2, 0),
                Child = tabContent,
            };
            if (!selected)
            {
                pill.MouseEnter += (_, _) => pill.Background = ResBrush("DockHoverBrush");
                pill.MouseLeave += (_, _) => pill.Background = Brushes.Transparent;
            }
            var capturedMode = mode;
            pill.MouseLeftButtonUp += (_, _) =>
            {
                _foldedGroups.Clear();
                _state.SetGrouping(capturedMode);
            };
            groupBar.Children.Add(pill);
        }
        Grid.SetRow(groupBar, 1);
        grid.Children.Add(groupBar);

        // Row 2: Scrollable list container
        _pickerListHost = new StackPanel { Orientation = Orientation.Vertical };
        var scroller = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = _pickerListHost,
        };
        Grid.SetRow(scroller, 2);
        grid.Children.Add(scroller);

        RenderPickerListOnly();

        // Row 3: Footer
        var footer = new Grid { Margin = new Thickness(2, 10, 2, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        footer.Children.Add(new TextBlock
        {
            Text = $"已固定 {_state.Prefs.Pins.Count} / {PinOrganizer.MaxPins}",
            FontSize = 11,
            Foreground = ResBrush("DockSubtextBrush"),
        });
        var tipText = new TextBlock
        {
            Text = "点名称打开   Esc 收起",
            FontSize = 11,
            Foreground = ResBrush("DockSubtextBrush"),
        };
        Grid.SetColumn(tipText, 2);
        footer.Children.Add(tipText);

        Grid.SetRow(footer, 3);
        grid.Children.Add(footer);

        BodyHost.Children.Add(grid);

        if (preserveFocus)
        {
            searchBox.Focus();
            searchBox.CaretIndex = Math.Min(caret, searchBox.Text.Length);
        }
    }

    private StackPanel? _pickerListHost;

    private void RenderPickerListOnly()
    {
        if (_pickerListHost is null) return;
        _pickerListHost.Children.Clear();

        var mode = GroupingExtensions.ParseGrouping(_state.Prefs.Grouping);
        var results = SessionLibrary.Filter(
            _state.Rows.Values,
            _state.Prefs.Pins,
            _searchQuery,
            id => _state.Avatars.TryGetValue(id, out var av) ? av.Name : null);

        if (results.Count == 0)
        {
            _pickerListHost.Children.Add(new TextBlock
            {
                Text = _state.Loading ? "同步中…" : "暂无匹配的对话",
                FontSize = 12.5,
                Foreground = ResBrush("DockSubtextBrush"),
                Margin = new Thickness(8, 16, 8, 16),
            });
            return;
        }

        var groups = SessionGroup.Make(results, mode, _state.ProjectOrder);
        foreach (var group in groups)
        {
            bool folded = _foldedGroups.Contains(group.Id) && string.IsNullOrEmpty(_searchQuery);
            if (mode != ListGrouping.Recent)
            {
                var headerGrid = new Grid { Height = 30, Margin = new Thickness(4, 2, 4, 0) };
                headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                if (string.IsNullOrEmpty(_searchQuery))
                {
                    var chev = Icons.Make(folded ? Icons.ChevronRight : Icons.ChevronDown, ResBrush("DockSubtextBrush"), 9, 1.6);
                    chev.Margin = new Thickness(0, 0, 6, 0);
                    headerGrid.Children.Add(chev);
                }

                FrameworkElement groupIcon;
                if (group.Status is { } st)
                {
                    var dotBrush = st switch
                    {
                        SessionStatus.Waiting => ResBrush("DockWarningBrush"),
                        SessionStatus.Failed => ResBrush("DockErrorBrush"),
                        SessionStatus.Active => ResBrush("DockActivityBrush"),
                        SessionStatus.Unread => ResBrush("DockUnreadBrush"),
                        _ => ResBrush("DockSubtextBrush"),
                    };
                    groupIcon = new Ellipse { Width = 6, Height = 6, Fill = dotBrush, VerticalAlignment = VerticalAlignment.Center };
                }
                else
                {
                    groupIcon = Icons.Make(group.Id == "none" ? Icons.StatusRing : Icons.Folder, ResBrush("DockSubtextBrush"), 12, 1.4);
                }
                groupIcon.Margin = new Thickness(0, 0, 6, 0);
                Grid.SetColumn(groupIcon, 1);
                headerGrid.Children.Add(groupIcon);

                var titleTb = new TextBlock
                {
                    Text = group.Title,
                    FontSize = 12.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = ResBrush("DockTextBrush"),
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                Grid.SetColumn(titleTb, 2);
                headerGrid.Children.Add(titleTb);

                var countTb = new TextBlock
                {
                    Text = group.Rows.Count.ToString(),
                    FontSize = 11,
                    Foreground = ResBrush("DockSubtextBrush"),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                Grid.SetColumn(countTb, 3);
                headerGrid.Children.Add(countTb);

                var headerBtn = new Border
                {
                    Background = Brushes.Transparent,
                    CornerRadius = new CornerRadius(7),
                    Cursor = Cursors.Hand,
                    Child = headerGrid,
                };
                headerBtn.MouseEnter += (_, _) => headerBtn.Background = ResBrush("DockHoverBrush");
                headerBtn.MouseLeave += (_, _) => headerBtn.Background = Brushes.Transparent;
                headerBtn.MouseLeftButtonUp += (_, _) =>
                {
                    if (!string.IsNullOrEmpty(_searchQuery)) return;
                    if (!_foldedGroups.Add(group.Id)) _foldedGroups.Remove(group.Id);
                    RenderPickerListOnly();
                };
                _pickerListHost.Children.Add(headerBtn);
            }

            if (!folded)
            {
                foreach (var row in group.Rows)
                {
                    _pickerListHost.Children.Add(CreatePickerRow(row, indented: mode != ListGrouping.Recent));
                }
            }
        }
    }

    private FrameworkElement CreatePickerRow(SessionRow row, bool indented)
    {
        bool pinned = _state.Prefs.Pins.Contains(row.Id);
        bool canPin = pinned || _state.Prefs.Pins.Count < PinOrganizer.MaxPins;

        var rowGrid = new Grid { Height = 34 };
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var leftGrid = new Grid();
        leftGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        leftGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        leftGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _state.Avatars.TryGetValue(row.Id, out var icon);
        var badge = AvatarFactory.CreateBadge(row, icon, _isDark, 16);
        badge.Margin = new Thickness(0, 0, 10, 0);
        badge.VerticalAlignment = VerticalAlignment.Center;
        leftGrid.Children.Add(badge);

        var title = new TextBlock
        {
            Text = row.Title,
            FontSize = 13,
            Foreground = ResBrush("DockTextBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(title, 1);
        leftGrid.Children.Add(title);

        if (row.ShowsActivity)
        {
            var act = new ActivityIndicator
            {
                IsDark = _isDark,
                IsThinking = row.Doing == "thinking" || (row.Doing?.StartsWith("waiting_", StringComparison.Ordinal) == true),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 4, 0),
            };
            Grid.SetColumn(act, 2);
            leftGrid.Children.Add(act);
        }

        var openArea = new Border
        {
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = leftGrid,
            ToolTip = string.Join("  ·  ", new[] { row.Title, row.Project, row.Agent, row.ActivityLabel }.Where(s => !string.IsNullOrEmpty(s))),
        };
        openArea.MouseLeftButtonUp += (_, _) => _state.Show(row.Id);
        rowGrid.Children.Add(openArea);

        var pinBtn = Icons.CreateIconButton(
            pinned ? Icons.Pin : Icons.Plus,
            ResBrush("DockSubtextBrush"),
            () => { if (canPin) _state.TogglePin(row.Id); },
            size: 24,
            iconSize: 11,
            cornerRadius: 6,
            tooltip: pinned ? "取消固定" : "固定到桌面");
        pinBtn.Opacity = canPin ? 1.0 : 0.35;
        Grid.SetColumn(pinBtn, 1);
        rowGrid.Children.Add(pinBtn);

        var rowBorder = new Border
        {
            Padding = new Thickness(indented ? 24 : 8, 0, 4, 0),
            CornerRadius = new CornerRadius(8),
            Background = Brushes.Transparent,
            Child = rowGrid,
        };
        rowBorder.MouseEnter += (_, _) => rowBorder.Background = ResBrush("DockHoverBrush");
        rowBorder.MouseLeave += (_, _) => rowBorder.Background = Brushes.Transparent;
        return rowBorder;
    }

    // =========================================================================
    // SETTINGS (Matched closely to macOS 04-settings.png)
    // =========================================================================
    private void RenderSettings()
    {
        BodyHost.Children.Clear();
        _activeSearchBox = null;
        _activeComposerBox = null;
        _chatScroller = null;
        CloseOutlinePopup();

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        // Header
        var header = new Grid { Margin = new Thickness(0, 0, 0, 10) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var backRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var backIcon = Icons.Make(Icons.ChevronLeft, ResBrush("DockTextBrush"), 12, 1.6);
        backIcon.Margin = new Thickness(0, 0, 4, 0);
        backRow.Children.Add(backIcon);
        backRow.Children.Add(new TextBlock
        {
            Text = "返回",
            FontSize = 12.5,
            Foreground = ResBrush("DockTextBrush"),
            VerticalAlignment = VerticalAlignment.Center,
        });
        var backBtn = new Border
        {
            Background = Brushes.Transparent,
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(6, 4, 8, 4),
            Cursor = Cursors.Hand,
            Child = backRow,
        };
        backBtn.MouseEnter += (_, _) => backBtn.Background = ResBrush("DockHoverBrush");
        backBtn.MouseLeave += (_, _) => backBtn.Background = Brushes.Transparent;
        backBtn.MouseLeftButtonUp += (_, _) =>
        {
            _state.ShowSettings = false;
            Refresh();
        };
        header.Children.Add(backBtn);

        var title = new TextBlock
        {
            Text = "侧栏设置",
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ResBrush("DockTextBrush"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(title, 1);
        header.Children.Add(title);

        var syncBtn = Icons.CreateIconButton(
            Icons.Refresh,
            ResBrush("DockTextBrush"),
            () => _state.Sync(),
            size: 28,
            iconSize: 13,
            cornerRadius: 8,
            tooltip: "同步");
        Grid.SetColumn(syncBtn, 2);
        header.Children.Add(syncBtn);
        root.Children.Add(header);

        // Body
        var body = new StackPanel { Orientation = Orientation.Vertical };

        body.Children.Add(CreateSectionLabel("显示位置"));
        var edgeBar = new UniformGrid { Columns = 2 };
        edgeBar.Children.Add(CreateRoundedSegment("左侧", Icons.SidebarLeft, _state.Prefs.Left, () => _state.SetEdgeSide(true)));
        edgeBar.Children.Add(CreateRoundedSegment("右侧", Icons.SidebarRight, !_state.Prefs.Left, () => _state.SetEdgeSide(false)));
        body.Children.Add(new Border
        {
            Background = ResBrush("DockWashBrush"),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(3),
            Margin = new Thickness(0, 4, 0, 8),
            Child = edgeBar,
        });

        // Display selector pill (centered like macOS Menu)
        var displays = Win32.GetDisplays();
        var activeDisplayLabel = string.IsNullOrEmpty(_state.Prefs.Display)
            ? "跟随默认屏幕"
            : displays.FirstOrDefault(d => string.Equals(d.DeviceName, _state.Prefs.Display, StringComparison.OrdinalIgnoreCase)) is { IsPrimary: true } pd
                ? $"{pd.DeviceName} (主屏)"
                : _state.Prefs.Display;

        var displayMenu = new ContextMenu();
        var defaultItem = new MenuItem { Header = "跟随默认屏幕", IsCheckable = true, IsChecked = string.IsNullOrEmpty(_state.Prefs.Display) };
        defaultItem.Click += (_, _) => _state.SetDisplay("");
        displayMenu.Items.Add(defaultItem);
        foreach (var d in displays)
        {
            var dev = d.DeviceName;
            var lbl = d.IsPrimary ? $"{dev} (主屏)" : dev;
            var item = new MenuItem
            {
                Header = lbl,
                IsCheckable = true,
                IsChecked = string.Equals(_state.Prefs.Display, dev, StringComparison.OrdinalIgnoreCase),
            };
            item.Click += (_, _) => _state.SetDisplay(dev);
            displayMenu.Items.Add(item);
        }

        var displayInner = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var monIcon = Icons.Make(Icons.Monitor, ResBrush("DockTextBrush"), 13, 1.45);
        monIcon.Margin = new Thickness(0, 0, 6, 0);
        displayInner.Children.Add(monIcon);
        displayInner.Children.Add(new TextBlock
        {
            Text = activeDisplayLabel,
            FontSize = 12,
            Foreground = ResBrush("DockTextBrush"),
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        var caretIcon = Icons.Make(Icons.ChevronDown, ResBrush("DockSubtextBrush"), 10, 1.6);
        caretIcon.Margin = new Thickness(6, 1, 0, 0);
        displayInner.Children.Add(caretIcon);

        var displayBtn = new Border
        {
            Background = ResBrush("DockWashBrush"),
            CornerRadius = new CornerRadius(9),
            Height = 30,
            Padding = new Thickness(12, 0, 12, 0),
            Margin = new Thickness(0, 0, 0, 10),
            Cursor = Cursors.Hand,
            Child = displayInner,
        };
        displayBtn.MouseEnter += (_, _) => displayBtn.Background = ResBrush("DockHoverBrush");
        displayBtn.MouseLeave += (_, _) => displayBtn.Background = ResBrush("DockWashBrush");
        displayBtn.MouseLeftButtonUp += (_, _) =>
        {
            displayMenu.PlacementTarget = displayBtn;
            displayMenu.Placement = PlacementMode.Bottom;
            displayMenu.IsOpen = true;
        };
        body.Children.Add(displayBtn);

        body.Children.Add(CreateDivider());
        body.Children.Add(CreateSectionLabel("显示方式"));
        var autoBar = new UniformGrid { Columns = 2 };
        autoBar.Children.Add(CreateRoundedSegment("自动收起", null, _state.Prefs.Auto, () => _state.SetAutoHide(true), solidActive: true));
        autoBar.Children.Add(CreateRoundedSegment("保持展开", null, !_state.Prefs.Auto, () => _state.SetAutoHide(false), solidActive: true));
        body.Children.Add(new Border
        {
            Background = ResBrush("DockWashBrush"),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(3),
            Margin = new Thickness(0, 4, 0, 6),
            Child = autoBar,
        });

        body.Children.Add(new TextBlock
        {
            Text = _state.Prefs.Auto
                ? "移到屏幕边缘展开，离开约 0.9 秒后收回小条。"
                : "侧栏始终展开，移开鼠标也不会收起。",
            FontSize = 11,
            Foreground = ResBrush("DockSubtextBrush"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 0, 2, 10),
        });

        // Completion alerts toggle switch (macOS pill switch)
        bool alertsOn = !_state.Prefs.Quiet;
        var toggleRow = new Grid { Margin = new Thickness(2, 2, 2, 10), Cursor = Cursors.Hand };
        toggleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        toggleRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        toggleRow.Children.Add(new TextBlock
        {
            Text = "完成提醒",
            FontSize = 12.5,
            FontWeight = FontWeights.Medium,
            Foreground = ResBrush("DockTextBrush"),
            VerticalAlignment = VerticalAlignment.Center,
        });
        var knob = new Border
        {
            Width = 16,
            Height = 16,
            CornerRadius = new CornerRadius(8),
            Background = alertsOn ? ResBrush("DockSlateInverseBrush") : ResBrush("DockTextBrush"),
            HorizontalAlignment = alertsOn ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2),
        };
        var switchTrack = new Border
        {
            Width = 36,
            Height = 20,
            CornerRadius = new CornerRadius(10),
            Background = alertsOn ? ResBrush("DockSlateBrush") : ResBrush("DockWashBrush"),
            BorderBrush = ResBrush("DockBorderBrush"),
            BorderThickness = new Thickness(1),
            Child = knob,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(switchTrack, 1);
        toggleRow.Children.Add(switchTrack);
        toggleRow.MouseLeftButtonUp += (_, _) => _state.SetQuiet(alertsOn);
        body.Children.Add(toggleRow);

        body.Children.Add(CreateDivider());

        // Quit dock rounded button with Power vector icon
        var quitBtn = Icons.CreatePillButton(
            "完全关闭侧栏",
            () =>
            {
                if (_state.HasUnsavedDrafts)
                {
                    var confirm = MessageBox.Show(
                        "关闭后未发送的草稿会丢失，确定完全关闭 Agent Dock 吗？",
                        "仍有未发送的回复",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Warning);
                    if (confirm != MessageBoxResult.Yes) return;
                }
                _state.StopDock();
            },
            prominent: false,
            iconData: Icons.Power,
            cornerRadius: 10,
            height: 34,
            foregroundOverride: ResBrush("DockTextBrush"));
        quitBtn.Margin = new Thickness(0, 4, 0, 8);
        body.Children.Add(quitBtn);

        body.Children.Add(new TextBlock
        {
            Text = "关闭后不留小条，也不弹提醒。可在 Kettu 左侧栏「更多 → Agent Dock」重新开启，或搜索「显示 Agent Dock」。",
            FontSize = 10.5,
            LineHeight = 15,
            Foreground = ResBrush("DockSubtextBrush"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 0, 2, 5),
        });
        body.Children.Add(new TextBlock
        {
            Text = "拖动底部弧线可上下移动。可在「更多 → Agent Dock」同步调整设置；就地审批需在插件页开启「权限请求」通知。",
            FontSize = 10.5,
            LineHeight = 15,
            Foreground = ResBrush("DockSubtextBrush"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(2, 0, 2, 4),
        });

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            Content = body,
        };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);
        BodyHost.Children.Add(root);
    }

    // =========================================================================
    // CHAT VIEW
    // =========================================================================
    private void RenderChat(SessionRow row)
    {
        var lastTurn = _state.Turns.Count > 0 ? _state.Turns[^1] : null;
        var cardSig = _state.Cards.TryGetValue(row.Id, out var cList) ? string.Join(',', cList.Select(c => c.Id)) : "";
        var noticeSig = string.Join(',', _state.Notices.Select(n => n.Id + ":" + n.Detail));
        var key = $"{row.Id}|{row.State}|{row.Doing}|{row.Attention}|{row.BackgroundWork}|{_state.AwaitingHistory}|{_state.MoreBefore}|{_state.FetchingOlder}|{_state.Busy.Contains(row.Id)}|{cardSig}|{noticeSig}|{_pickedCardId}|{_highlightedTurn}";
        var lastAssistant = lastTurn?.Assistant ?? "";
        var lastSteps = lastTurn?.Steps?.Count ?? 0;

        bool composerFocused = _activeComposerBox?.IsKeyboardFocusWithin == true;
        int composerCaret = _activeComposerBox?.CaretIndex ?? 0;

        if (key == _renderedKey && _state.Turns.Count == _renderedTurnCount
            && lastAssistant == _renderedLastAssistant && lastSteps == _renderedLastStepCount)
        {
            return;
        }
        _renderedKey = key;
        _renderedTurnCount = _state.Turns.Count;
        _renderedLastAssistant = lastAssistant;
        _renderedLastStepCount = lastSteps;

        BodyHost.Children.Clear();
        _activeSearchBox = null;
        _turnElements.Clear();
        CloseOutlinePopup();

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Header
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // Divider
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // Transcript + Outline
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); // WaitingPanel or Composer

        // Row 0: Chat Header
        var header = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        _state.Avatars.TryGetValue(row.Id, out var icon);
        var badge = AvatarFactory.CreateBadge(row, icon, _isDark, 34);
        badge.Margin = new Thickness(0, 0, 10, 0);
        header.Children.Add(badge);

        var titleStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = !string.IsNullOrEmpty(icon?.Name) ? icon.Name : row.Title;
        var subtitle = row.Bot ? (name == row.Title ? "" : row.Title) : row.Project;

        var nameRow = new StackPanel { Orientation = Orientation.Horizontal };
        nameRow.Children.Add(new TextBlock
        {
            Text = name,
            FontSize = 13.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = ResBrush("DockTextBrush"),
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 205,
        });
        if (row.ShowsActivity)
        {
            nameRow.Children.Add(new ActivityIndicator
            {
                IsDark = _isDark,
                IsThinking = row.Doing == "thinking" || (row.Doing?.StartsWith("waiting_", StringComparison.Ordinal) == true),
                Margin = new Thickness(7, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        titleStack.Children.Add(nameRow);

        var subParts = new List<string>();
        if (!string.IsNullOrEmpty(subtitle)) subParts.Add(subtitle);
        if (!string.IsNullOrEmpty(row.ActivityLabel)) subParts.Add(row.ActivityLabel);
        if (subParts.Count > 0)
        {
            titleStack.Children.Add(new TextBlock
            {
                Text = string.Join(" · ", subParts),
                FontSize = 11,
                Foreground = ResBrush("DockSubtextBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 1, 0, 0),
            });
        }
        Grid.SetColumn(titleStack, 1);
        header.Children.Add(titleStack);

        var openBtn = Icons.CreateIconButton(
            Icons.OpenExternal,
            ResBrush("DockSubtextBrush"),
            () => _state.OpenInKettu(row.Id),
            size: 26,
            iconSize: 13,
            cornerRadius: 7,
            tooltip: "在 Kettu 打开");
        openBtn.Margin = new Thickness(0, 0, 2, 0);
        Grid.SetColumn(openBtn, 2);
        header.Children.Add(openBtn);

        var closeBtn = Icons.CreateIconButton(
            Icons.Close,
            ResBrush("DockSubtextBrush"),
            () => _state.ClosePanel(),
            size: 26,
            iconSize: 12,
            cornerRadius: 7,
            tooltip: "关闭");
        Grid.SetColumn(closeBtn, 3);
        header.Children.Add(closeBtn);

        root.Children.Add(header);

        var divider = CreateDivider();
        Grid.SetRow(divider, 1);
        root.Children.Add(divider);

        // Row 2: Transcript + Left Question Outline
        var transcriptArea = new Grid { Margin = new Thickness(0, 6, 0, 8) };
        if (_state.AwaitingHistory && _state.Turns.Count == 0)
        {
            transcriptArea.Children.Add(new TextBlock
            {
                Text = "正在加载对话…",
                FontSize = 12,
                Foreground = ResBrush("DockSubtextBrush"),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            });
        }
        else
        {
            var questions = _state.Turns.Where(t => !string.IsNullOrEmpty(t.User)).ToList();
            if (questions.Count > 0 && (_activeOutlineTurn is null || !questions.Any(q => q.Number == _activeOutlineTurn)))
            {
                _activeOutlineTurn = questions[^1].Number;
            }

            var turnStack = new StackPanel
            {
                Orientation = Orientation.Vertical,
                Margin = new Thickness(questions.Count > 0 ? 22 : 0, 0, 2, 0),
            };

            if (_state.MoreBefore is not null)
            {
                var olderBtn = Icons.CreatePillButton(
                    _state.FetchingOlder ? "正在加载…" : "加载更早的问题",
                    () => _state.LoadOlder(),
                    prominent: false,
                    enabled: !_state.FetchingOlder,
                    cornerRadius: 12,
                    height: 26,
                    foregroundOverride: ResBrush("DockSubtextBrush"));
                olderBtn.HorizontalAlignment = HorizontalAlignment.Center;
                olderBtn.Margin = new Thickness(0, 0, 0, 10);
                turnStack.Children.Add(olderBtn);
            }

            if (_state.Turns.Count == 0 && !row.ShowsActivity)
            {
                turnStack.Children.Add(new TextBlock
                {
                    Text = _state.MoreBefore is null ? "暂无对话内容" : "本页没有可显示的消息",
                    FontSize = 12.5,
                    Foreground = ResBrush("DockSubtextBrush"),
                    Margin = new Thickness(4, 12, 4, 12),
                });
            }

            var lastNumber = _state.Turns.Count > 0 ? _state.Turns[^1].Number : -1;
            foreach (var turn in _state.Turns)
            {
                var turnPanel = new StackPanel
                {
                    Orientation = Orientation.Vertical,
                    Margin = new Thickness(0, 0, 0, 14),
                };

                if (!string.IsNullOrEmpty(turn.User))
                {
                    var isHi = _highlightedTurn == turn.Number;
                    var bubble = new Border
                    {
                        Background = isHi ? ResBrush("DockHighlightBrush") : ResBrush("DockWashBrush"),
                        CornerRadius = new CornerRadius(13),
                        Padding = new Thickness(11, 8, 11, 8),
                        Margin = new Thickness(20, 0, 0, 9),
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Child = new TextBox
                        {
                            Text = turn.User,
                            FontSize = 12.5,
                            Foreground = ResBrush("DockTextBrush"),
                            Background = Brushes.Transparent,
                            BorderThickness = new Thickness(0),
                            IsReadOnly = true,
                            TextWrapping = TextWrapping.Wrap,
                            Padding = new Thickness(0),
                        },
                    };
                    turnPanel.Children.Add(bubble);
                }

                bool running = turn.Number == lastNumber && row.ShowsActivity;
                var toolView = ReplyRenderer.BuildToolRunView(turn, Application.Current.Resources, _isDark);

                if (!running && toolView is not null)
                {
                    toolView.Margin = new Thickness(0, 0, 0, 8);
                    turnPanel.Children.Add(toolView);
                }

                if (!string.IsNullOrEmpty(turn.Assistant))
                {
                    var replyView = ReplyRenderer.BuildReplyView(turn.Assistant, Application.Current.Resources, _isDark);
                    turnPanel.Children.Add(replyView);
                }

                if (running && toolView is not null)
                {
                    toolView.Margin = new Thickness(0, 8, 0, 0);
                    turnPanel.Children.Add(toolView);
                }

                _turnElements[turn.Number] = turnPanel;
                turnStack.Children.Add(turnPanel);
            }

            var scroller = new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = turnStack,
            };
            _chatScroller = scroller;
            transcriptArea.Children.Add(scroller);

            if (questions.Count > 0)
            {
                var rail = BuildQuestionOutlineRail(questions);
                transcriptArea.Children.Add(rail);
            }

            var prevStart = _lastPageStart;
            _lastPageStart = _state.PageStart;
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
            {
                if (prevStart.HasValue && _state.Turns.Count > 0 && _state.Turns[0].Number < prevStart.Value)
                {
                    var target = _state.Turns.LastOrDefault(t => t.Number < prevStart.Value && !string.IsNullOrEmpty(t.User))?.Number
                        ?? _state.Turns[0].Number;
                    ScrollToTurn(target);
                }
                else
                {
                    scroller.ScrollToEnd();
                }
            });
        }

        Grid.SetRow(transcriptArea, 2);
        root.Children.Add(transcriptArea);

        // Row 3: WaitingPanel or Reply Composer
        FrameworkElement bottom = row.Waiting
            ? BuildWaitingPanel(row)
            : BuildComposer(row);
        Grid.SetRow(bottom, 3);
        root.Children.Add(bottom);

        BodyHost.Children.Add(root);

        if (composerFocused && _activeComposerBox is not null)
        {
            _activeComposerBox.Focus();
            _activeComposerBox.CaretIndex = Math.Min(composerCaret, _activeComposerBox.Text.Length);
        }
    }

    private FrameworkElement BuildQuestionOutlineRail(List<TurnItem> questions)
    {
        var scale = new OutlineScale(questions.Count, 340);
        var activeIdx = questions.FindIndex(q => q.Number == (_highlightedTurn ?? _activeOutlineTurn));
        if (activeIdx < 0) activeIdx = questions.Count - 1;
        var currentMark = scale.Mark(activeIdx);

        var railPanel = new StackPanel
        {
            Orientation = Orientation.Vertical,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
            Width = 20,
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
        };

        var slateColor = _isDark ? Color.FromRgb(0xF2, 0xF2, 0xF2) : Color.FromRgb(0x1D, 0x24, 0x30);
        for (int i = 0; i < scale.Marks; i++)
        {
            bool isCurrent = i == currentMark;
            var alpha = (byte)(isCurrent ? 190 : 48);
            var bar = new Border
            {
                Width = isCurrent ? 12 : 7,
                Height = 2,
                CornerRadius = new CornerRadius(1),
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(2, 2, 0, 2),
                Background = new SolidColorBrush(Color.FromArgb(alpha, slateColor.R, slateColor.G, slateColor.B)),
            };
            railPanel.Children.Add(bar);
        }

        railPanel.MouseEnter += (_, _) =>
        {
            _overOutlineRail = true;
            ShowOutlinePopup(railPanel, questions);
        };
        railPanel.MouseLeave += (_, _) =>
        {
            _overOutlineRail = false;
            ScheduleOutlineClose();
        };

        return railPanel;
    }

    private void ShowOutlinePopup(FrameworkElement target, List<TurnItem> questions)
    {
        _outlineCloseTimer?.Stop();
        CloseOutlinePopup();

        var stack = new StackPanel { Orientation = Orientation.Vertical };
        if (_state.MoreBefore is not null)
        {
            var older = Icons.CreatePillButton(
                _state.FetchingOlder ? "正在加载…" : "加载更早的问题",
                () =>
                {
                    CloseOutlinePopup();
                    _state.LoadOlder();
                },
                prominent: false,
                enabled: !_state.FetchingOlder,
                cornerRadius: 8,
                height: 24,
                foregroundOverride: ResBrush("DockSubtextBrush"));
            older.Margin = new Thickness(0, 0, 0, 4);
            stack.Children.Add(older);
        }

        var listStack = new StackPanel { Orientation = Orientation.Vertical };
        foreach (var q in questions)
        {
            var singleLine = string.Join(' ', q.User.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            var isCur = q.Number == (_highlightedTurn ?? _activeOutlineTurn);
            var rowGrid = new Grid { Height = 30 };
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

            rowGrid.Children.Add(new TextBlock
            {
                Text = q.Number.ToString(),
                FontSize = 11,
                Foreground = ResBrush("DockSubtextBrush"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
            });
            var textTb = new TextBlock
            {
                Text = singleLine,
                FontSize = 12,
                FontWeight = isCur ? FontWeights.SemiBold : FontWeights.Normal,
                Foreground = ResBrush("DockTextBrush"),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(textTb, 1);
            rowGrid.Children.Add(textTb);

            var itemBorder = new Border
            {
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 0, 8, 0),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Child = rowGrid,
            };
            itemBorder.MouseEnter += (_, _) => itemBorder.Background = ResBrush("DockWashBrush");
            itemBorder.MouseLeave += (_, _) => itemBorder.Background = Brushes.Transparent;
            var turnNum = q.Number;
            itemBorder.MouseLeftButtonUp += (_, _) =>
            {
                CloseOutlinePopup();
                JumpToQuestion(turnNum);
            };
            listStack.Children.Add(itemBorder);
        }

        var scroller = new ScrollViewer
        {
            MaxHeight = 280,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            Content = listStack,
        };
        stack.Children.Add(scroller);

        var popupBorder = new Border
        {
            Width = 266,
            Background = ResBrush("DockSurfaceBrush"),
            BorderBrush = ResBrush("DockBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(5),
            Child = stack,
        };
        popupBorder.MouseEnter += (_, _) =>
        {
            _overOutlinePopup = true;
            _outlineCloseTimer?.Stop();
        };
        popupBorder.MouseLeave += (_, _) =>
        {
            _overOutlinePopup = false;
            ScheduleOutlineClose();
        };

        _outlinePopup = new Popup
        {
            PlacementTarget = target,
            Placement = PlacementMode.Right,
            HorizontalOffset = 4,
            AllowsTransparency = true,
            StaysOpen = true,
            Child = popupBorder,
            IsOpen = true,
        };
    }

    private void ScheduleOutlineClose()
    {
        _outlineCloseTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(160) };
        _outlineCloseTimer.Stop();
        _outlineCloseTimer.Tick += OnOutlineCloseTick;
        _outlineCloseTimer.Start();
    }

    private void OnOutlineCloseTick(object? sender, EventArgs e)
    {
        _outlineCloseTimer?.Stop();
        if (_outlineCloseTimer is not null) _outlineCloseTimer.Tick -= OnOutlineCloseTick;
        if (!_overOutlineRail && !_overOutlinePopup)
        {
            CloseOutlinePopup();
        }
    }

    private void CloseOutlinePopup()
    {
        if (_outlinePopup is not null)
        {
            _outlinePopup.IsOpen = false;
            _outlinePopup = null;
        }
        _overOutlinePopup = false;
    }

    private void JumpToQuestion(int turnNumber)
    {
        _activeOutlineTurn = turnNumber;
        _highlightedTurn = turnNumber;
        ScrollToTurn(turnNumber);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(850) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (_highlightedTurn == turnNumber)
            {
                _highlightedTurn = null;
                Refresh();
            }
        };
        timer.Start();
    }

    private void ScrollToTurn(int turnNumber)
    {
        if (_chatScroller is null || !_turnElements.TryGetValue(turnNumber, out var el)) return;
        try
        {
            var pt = el.TransformToAncestor(_chatScroller).Transform(new Point(0, 0));
            _chatScroller.ScrollToVerticalOffset(Math.Max(0, _chatScroller.VerticalOffset + pt.Y));
        }
        catch
        {
            // Ignore layout race
        }
    }

    private FrameworkElement BuildWaitingPanel(SessionRow row)
    {
        _activeComposerBox = null;
        var cards = _state.Cards.TryGetValue(row.Id, out var list) ? list : [];
        var current = cards.FirstOrDefault(c => c.Id == _pickedCardId) ?? cards.FirstOrDefault();

        var stack = new StackPanel { Orientation = Orientation.Vertical };

        // Header
        var header = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        bool asking = current?.Kind == PendingCardKind.Question || row.Doing == "question";
        var warnBrush = ResBrush("DockWarningBrush");
        var leftRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var headIcon = Icons.Make(asking ? Icons.QuestionBubble : Icons.ShieldAlert, warnBrush, 14, 1.55);
        headIcon.Margin = new Thickness(0, 0, 6, 0);
        leftRow.Children.Add(headIcon);
        leftRow.Children.Add(new TextBlock
        {
            Text = asking ? "等你回答" : "待处理",
            FontSize = 13,
            FontWeight = FontWeights.SemiBold,
            Foreground = warnBrush,
            VerticalAlignment = VerticalAlignment.Center,
        });

        if (cards.Count > 1 && current is not null)
        {
            var idx = cards.IndexOf(current);
            var prevBtn = Icons.CreateIconButton(Icons.ChevronLeft, ResBrush("DockSubtextBrush"),
                () => { _pickedCardId = cards[(idx + cards.Count - 1) % cards.Count].Id; Refresh(); },
                size: 22, iconSize: 10, cornerRadius: 6, tooltip: "上一项");
            prevBtn.Margin = new Thickness(6, 0, 0, 0);
            var nextBtn = Icons.CreateIconButton(Icons.ChevronRight, ResBrush("DockSubtextBrush"),
                () => { _pickedCardId = cards[(idx + 1) % cards.Count].Id; Refresh(); },
                size: 22, iconSize: 10, cornerRadius: 6, tooltip: "下一项");

            leftRow.Children.Add(prevBtn);
            leftRow.Children.Add(new TextBlock
            {
                Text = $"{idx + 1} / {cards.Count}",
                FontSize = 11,
                Foreground = ResBrush("DockSubtextBrush"),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(3, 0, 3, 0),
            });
            leftRow.Children.Add(nextBtn);
        }
        header.Children.Add(leftRow);

        var refreshBtn = Icons.CreateIconButton(
            Icons.Refresh,
            ResBrush("DockSubtextBrush"),
            () => _state.RefreshCards(row.Id),
            size: 24,
            iconSize: 12,
            cornerRadius: 6,
            tooltip: "刷新待处理项");
        Grid.SetColumn(refreshBtn, 1);
        header.Children.Add(refreshBtn);

        if (current?.Kind != PendingCardKind.Question)
        {
            var openPill = Icons.CreatePillButton(
                "原会话",
                () => _state.OpenInKettu(row.Id),
                prominent: false,
                iconData: Icons.OpenExternal,
                cornerRadius: 7,
                height: 24,
                padding: new Thickness(8, 0, 8, 0),
                foregroundOverride: ResBrush("DockSubtextBrush"));
            openPill.Margin = new Thickness(4, 0, 0, 0);
            Grid.SetColumn(openPill, 2);
            header.Children.Add(openPill);
        }
        stack.Children.Add(header);

        // Card body
        if (current is not null)
        {
            if (current.Kind == PendingCardKind.Question && current.Question is { } q)
            {
                var qStack = new StackPanel { Orientation = Orientation.Vertical };
                qStack.Children.Add(new TextBlock
                {
                    Text = q.Question,
                    FontSize = 12.5,
                    FontWeight = FontWeights.Medium,
                    Foreground = ResBrush("DockTextBrush"),
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 0, 0, 6),
                });
                if (q.MultiSelect)
                {
                    qStack.Children.Add(new TextBlock
                    {
                        Text = "可多选",
                        FontSize = 11,
                        Foreground = ResBrush("DockSubtextBrush"),
                        Margin = new Thickness(0, 0, 0, 4),
                    });
                }
                foreach (var opt in q.Options)
                {
                    var optPanel = new StackPanel { Orientation = Orientation.Vertical, Margin = new Thickness(0, 2, 0, 4) };
                    optPanel.Children.Add(new TextBlock
                    {
                        Text = "• " + opt.Label,
                        FontSize = 12,
                        Foreground = ResBrush("DockTextBrush"),
                        TextWrapping = TextWrapping.Wrap,
                    });
                    if (!string.IsNullOrEmpty(opt.Description))
                    {
                        optPanel.Children.Add(new TextBlock
                        {
                            Text = opt.Description,
                            FontSize = 11,
                            Foreground = ResBrush("DockSubtextBrush"),
                            TextWrapping = TextWrapping.Wrap,
                            Margin = new Thickness(12, 1, 0, 0),
                        });
                    }
                    qStack.Children.Add(optPanel);
                }

                stack.Children.Add(new ScrollViewer
                {
                    MaxHeight = 140,
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = qStack,
                    Margin = new Thickness(0, 0, 0, 8),
                });

                var answerBtn = Icons.CreatePillButton(
                    "在 Kettu 回答",
                    () => _state.OpenInKettu(current.Session),
                    prominent: true,
                    iconData: Icons.OpenExternal,
                    cornerRadius: 8,
                    height: 30,
                    tooltip: "打开原会话，在 Kettu 里作答");
                answerBtn.HorizontalAlignment = HorizontalAlignment.Right;
                stack.Children.Add(answerBtn);
            }
            else if (current.Kind == PendingCardKind.Permission)
            {
                var notice = _state.Notices.FirstOrDefault(n => n.Id == current.Id);
                if (notice is not null)
                {
                    var lines = new List<string>();
                    if (!string.IsNullOrEmpty(notice.Tool)) lines.Add(notice.Tool);
                    if (!string.IsNullOrEmpty(notice.Command)) lines.Add(notice.Command);
                    if (notice.Paths is not null) lines.AddRange(notice.Paths);

                    stack.Children.Add(new Border
                    {
                        Background = ResBrush("DockCodeBgBrush"),
                        CornerRadius = new CornerRadius(9),
                        Padding = new Thickness(9, 7, 9, 7),
                        Margin = new Thickness(0, 0, 0, 8),
                        Child = new ScrollViewer
                        {
                            MaxHeight = 100,
                            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                            Content = new TextBlock
                            {
                                Text = string.Join('\n', lines),
                                FontFamily = new FontFamily("Cascadia Code, Consolas, Courier New"),
                                FontSize = 11.5,
                                Foreground = ResBrush("DockTextBrush"),
                                TextWrapping = TextWrapping.Wrap,
                            },
                        },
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
                        bool busy = _state.PendingAnswers.Contains(current.Id);
                        var btns = new StackPanel
                        {
                            Orientation = Orientation.Horizontal,
                            HorizontalAlignment = HorizontalAlignment.Right,
                        };
                        var denyBtn = Icons.CreatePillButton(
                            "拒绝",
                            () => _state.AnswerPermission(current.Id, "deny"),
                            prominent: false,
                            enabled: !busy,
                            cornerRadius: 8,
                            height: 29);
                        denyBtn.Margin = new Thickness(0, 0, 8, 0);

                        var allowBtn = Icons.CreatePillButton(
                            "允许一次",
                            () => _state.AnswerPermission(current.Id, "allow_once"),
                            prominent: true,
                            enabled: !busy,
                            cornerRadius: 8,
                            height: 29);

                        btns.Children.Add(denyBtn);
                        btns.Children.Add(allowBtn);
                        stack.Children.Add(btns);
                    }
                }
                else
                {
                    stack.Children.Add(new TextBlock
                    {
                        Text = "尚未收到可审批的通知。请在 Agent Dock 插件页开启「权限请求」。复杂请求需在原会话确认。",
                        FontSize = 12,
                        Foreground = ResBrush("DockSubtextBrush"),
                        TextWrapping = TextWrapping.Wrap,
                    });
                }
            }
            else
            {
                stack.Children.Add(new TextBlock
                {
                    Text = current.OriginalMessage ?? "请在原会话确认这张卡片",
                    FontSize = 12,
                    Foreground = ResBrush("DockSubtextBrush"),
                    TextWrapping = TextWrapping.Wrap,
                });
            }
        }
        else
        {
            stack.Children.Add(new TextBlock
            {
                Text = "暂未找到可处理的卡片。可以刷新，或在原会话确认。",
                FontSize = 12,
                Foreground = ResBrush("DockSubtextBrush"),
                TextWrapping = TextWrapping.Wrap,
            });
        }

        return new Border
        {
            Background = ResBrush("DockWashBrush"),
            BorderBrush = ResBrush("DockBorderBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(14),
            Padding = new Thickness(12),
            Child = stack,
        };
    }

    private FrameworkElement BuildComposer(SessionRow row)
    {
        var draft = _state.Drafts.TryGetValue(row.Id, out var d) ? d : "";
        bool busy = _state.Busy.Contains(row.Id);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var box = new TextBox
        {
            Text = draft,
            IsEnabled = !busy,
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MaxHeight = 96,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Foreground = ResBrush("DockTextBrush"),
            CaretBrush = ResBrush("DockTextBrush"),
            FontSize = 12.5,
            Padding = new Thickness(4, 4, 4, 4),
        };
        _activeComposerBox = box;

        var placeholder = new TextBlock
        {
            Text = "回复…",
            FontSize = 12.5,
            Foreground = ResBrush("DockSubtextBrush"),
            Margin = new Thickness(6, 5, 0, 0),
            IsHitTestVisible = false,
            Visibility = string.IsNullOrEmpty(draft) ? Visibility.Visible : Visibility.Collapsed,
        };

        bool canSend = !busy && !string.IsNullOrWhiteSpace(draft);
        var sendPill = new Border
        {
            Width = 28,
            Height = 28,
            CornerRadius = new CornerRadius(14),
            Background = ResBrush("DockSlateBrush"),
            Opacity = canSend ? 1.0 : 0.35,
            Cursor = canSend ? Cursors.Hand : Cursors.Arrow,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(6, 0, 0, 1),
            ToolTip = "发送",
            Child = Icons.Make(Icons.ArrowUp, ResBrush("DockSlateInverseBrush"), 13, 2.0),
        };
        sendPill.MouseLeftButtonUp += (_, _) =>
        {
            if (!_state.Busy.Contains(row.Id) && !string.IsNullOrWhiteSpace(box.Text))
            {
                _state.SubmitReply(row.Id);
            }
        };

        box.TextChanged += (_, _) =>
        {
            _state.Drafts[row.Id] = box.Text;
            placeholder.Visibility = string.IsNullOrEmpty(box.Text) ? Visibility.Visible : Visibility.Collapsed;
            var ready = !_state.Busy.Contains(row.Id) && !string.IsNullOrWhiteSpace(box.Text);
            sendPill.Opacity = ready ? 1.0 : 0.35;
            sendPill.Cursor = ready ? Cursors.Hand : Cursors.Arrow;
        };
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
            {
                e.Handled = true;
                _state.SubmitReply(row.Id);
            }
        };

        var overlay = new Grid();
        overlay.Children.Add(placeholder);
        overlay.Children.Add(box);
        grid.Children.Add(overlay);

        Grid.SetColumn(sendPill, 1);
        grid.Children.Add(sendPill);

        return new Border
        {
            Background = ResBrush("DockWashBrush"),
            CornerRadius = new CornerRadius(15),
            Padding = new Thickness(9, 6, 8, 6),
            Child = grid,
        };
    }

    // =========================================================================
    // HELPERS
    // =========================================================================
    private static Brush ResBrush(string key) =>
        Application.Current.Resources.Contains(key) && Application.Current.Resources[key] is Brush b
            ? b
            : Brushes.Gray;

    private static TextBlock CreateSectionLabel(string text) => new()
    {
        Text = text,
        FontSize = 11,
        FontWeight = FontWeights.Medium,
        Foreground = ResBrush("DockSubtextBrush"),
        Margin = new Thickness(4, 2, 0, 2),
    };

    private static Border CreateDivider() => new()
    {
        Height = 1,
        Background = ResBrush("DockDividerBrush"),
        Margin = new Thickness(0, 4, 0, 6),
    };

    private static Border CreateRoundedSegment(
        string text,
        string? iconData,
        bool active,
        Action onClick,
        bool solidActive = false)
    {
        var fg = active
            ? (solidActive ? ResBrush("DockSlateInverseBrush") : ResBrush("DockTextBrush"))
            : ResBrush("DockSubtextBrush");
        var bg = active
            ? (solidActive ? ResBrush("DockSlateBrush") : ResBrush("DockSurfaceBrush"))
            : Brushes.Transparent;

        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (!string.IsNullOrEmpty(iconData))
        {
            var icon = Icons.Make(iconData, fg, 13, 1.45);
            icon.Margin = new Thickness(0, 0, 6, 0);
            content.Children.Add(icon);
        }
        content.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 12,
            FontWeight = active ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = fg,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var seg = new Border
        {
            Height = 30,
            CornerRadius = new CornerRadius(8),
            Background = bg,
            Cursor = Cursors.Hand,
            Child = content,
        };
        if (!active)
        {
            seg.MouseEnter += (_, _) => seg.Background = ResBrush("DockHoverBrush");
            seg.MouseLeave += (_, _) => seg.Background = Brushes.Transparent;
        }
        seg.MouseLeftButtonUp += (_, _) => onClick();
        return seg;
    }
}
