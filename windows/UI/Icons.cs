using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace AgentDock.UI;

/// <summary>
/// Crisp 16x16 vector Path icons (stroke-based) and rounded pill/card button helpers
/// matching macOS SF Symbols &amp; SwiftUI rounded aesthetics.
/// </summary>
public static class Icons
{
    public static FrameworkElement Make(string geometryData, Brush brush, double size = 14, double strokeThickness = 1.5, bool filled = false)
    {
        var path = new Path
        {
            Data = Geometry.Parse(geometryData),
            Stretch = Stretch.Uniform,
            Stroke = filled ? null : brush,
            Fill = filled ? brush : null,
            StrokeThickness = filled ? 0 : strokeThickness,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Width = size,
            Height = size,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            SnapsToDevicePixels = false,
            IsHitTestVisible = false,
        };
        return path;
    }

    // 16x16 coordinate space stroke paths
    public const string Search = "M 7,2 A 5,5 0 1 0 7,12 A 5,5 0 1 0 7,2 M 11,11 L 14.5,14.5";
    public const string Gear = "M 8,5.3 A 2.7,2.7 0 1 0 8,10.7 A 2.7,2.7 0 1 0 8,5.3 M 8,1.5 L 8,3.2 M 8,12.8 L 8,14.5 M 1.5,8 L 3.2,8 M 12.8,8 L 14.5,8 M 3.4,3.4 L 4.6,4.6 M 11.4,11.4 L 12.6,12.6 M 12.6,3.4 L 11.4,4.6 M 4.6,11.4 L 3.4,12.6";
    public const string OpenExternal = "M 9.5,2.5 L 13.5,2.5 L 13.5,6.5 M 7.5,8.5 L 13.5,2.5 M 12.5,9.5 L 12.5,12.5 C 12.5,13.1 12.1,13.5 11.5,13.5 L 3.5,13.5 C 2.9,13.5 2.5,13.1 2.5,12.5 L 2.5,4.5 C 2.5,3.9 2.9,3.5 3.5,3.5 L 6.5,3.5";
    public const string Close = "M 3.5,3.5 L 12.5,12.5 M 12.5,3.5 L 3.5,12.5";
    public const string Refresh = "M 13,8 A 5,5 0 1 1 11.5,4.4 M 11.5,2 L 11.5,4.6 L 8.9,4.6";
    public const string Clock = "M 8,2 A 6,6 0 1 0 8,14 A 6,6 0 1 0 8,2 M 8,4.6 L 8,8 L 10.4,9.6";
    public const string Folder = "M 2,4.5 C 2,3.7 2.7,3 3.5,3 L 6.4,3 L 7.8,4.5 L 12.5,4.5 C 13.3,4.5 14,5.2 14,6 L 14,12 C 14,12.8 13.3,13.5 12.5,13.5 L 3.5,13.5 C 2.7,13.5 2,12.8 2,12 Z";
    public const string StatusRing = "M 8,2.2 A 5.8,5.8 0 1 0 8,13.8 A 5.8,5.8 0 1 0 8,2.2";
    public const string ChevronRight = "M 6,3.5 L 10.5,8 L 6,12.5";
    public const string ChevronDown = "M 3.5,6 L 8,10.5 L 12.5,6";
    public const string ChevronLeft = "M 10,3.5 L 5.5,8 L 10,12.5";
    public const string Plus = "M 8,3 L 8,13 M 3,8 L 13,8";
    public const string ArrowUp = "M 8,12.5 L 8,3.5 M 4.2,7.2 L 8,3.4 L 11.8,7.2";
    public const string Terminal = "M 2.5,3.5 L 13.5,3.5 C 14,3.5 14.5,4 14.5,4.5 L 14.5,11.5 C 14.5,12 14,12.5 13.5,12.5 L 2.5,12.5 C 2,12.5 1.5,12 1.5,11.5 L 1.5,4.5 C 1.5,4 2,3.5 2.5,3.5 Z M 4.5,6.5 L 6.8,8.3 L 4.5,10 M 8.5,10 L 11.5,10";
    public const string Edit = "M 10.5,2.8 L 13.2,5.5 L 5.8,12.9 L 2.5,13.5 L 3.1,10.2 Z";
    public const string Document = "M 4,2 L 9.5,2 L 12.5,5 L 12.5,14 L 4,14 Z M 9.5,2 L 9.5,5 L 12.5,5";
    public const string Wrench = "M 10.5,2.5 A 3.2,3.2 0 0 0 6.8,6.7 L 3,10.5 A 1.4,1.4 0 0 0 5,12.5 L 8.8,8.7 A 3.2,3.2 0 0 0 13,5 L 11.2,6.8 L 9.2,4.8 Z";
    public const string Globe = "M 8,2 A 6,6 0 1 0 8,14 A 6,6 0 1 0 8,2 M 2.3,8 L 13.7,8 M 8,2 C 10,4 10,12 8,14 C 6,12 6,4 8,2";
    public const string ShieldAlert = "M 8,1.8 L 13.5,4 L 13.5,8.2 C 13.5,11.3 11.1,13.5 8,14.5 C 4.9,13.5 2.5,11.3 2.5,8.2 L 2.5,4 Z M 8,5.5 L 8,8.8 M 8,11 L 8,11.2";
    public const string QuestionBubble = "M 8,2.2 C 4.5,2.2 2,4.5 2,7.5 C 2,9 2.7,10.3 3.8,11.2 L 3,13.8 L 5.9,12.6 C 6.6,12.8 7.3,12.9 8,12.9 C 11.5,12.9 14,10.6 14,7.5 C 14,4.5 11.5,2.2 8,2.2 Z M 6.8,6.1 C 6.8,5.4 7.3,5 8,5 C 8.7,5 9.2,5.4 9.2,6.1 C 9.2,6.8 8.3,7 8,7.7 L 8,8.3 M 8,10.2 L 8,10.4";
    public const string Power = "M 8,2 L 8,7.5 M 4.8,3.8 A 5.2,5.2 0 1 0 11.2,3.8";
    public const string Monitor = "M 2,3 L 14,3 L 14,10.5 L 2,10.5 Z M 5.5,13.5 L 10.5,13.5 M 8,10.5 L 8,13.5";
    public const string SidebarLeft = "M 2,3 L 14,3 L 14,13 L 2,13 Z M 6,3 L 6,13";
    public const string SidebarRight = "M 2,3 L 14,3 L 14,13 L 2,13 Z M 10,3 L 10,13";
    public const string Pin = "M 6,2.5 L 10,2.5 L 9.5,6.5 L 11.5,8.5 L 4.5,8.5 L 6.5,6.5 Z M 8,8.5 L 8,13.5";

    public static string ForToolKind(string? kind) => kind switch
    {
        "execute" or "command" => Terminal,
        "edit" => Edit,
        "read" => Document,
        "search" => Search,
        "fetch" => Globe,
        _ => Wrench,
    };

    /// <summary>
    /// Rounded interactive Border button with smooth hover tint — avoids WPF's ugly square default Button chrome.
    /// </summary>
    public static Border CreateIconButton(
        string iconData,
        Brush iconBrush,
        Action onClick,
        double size = 28,
        double iconSize = 14,
        double cornerRadius = 8,
        Brush? normalBg = null,
        Brush? hoverBg = null,
        string? tooltip = null)
    {
        var bg = normalBg ?? Brushes.Transparent;
        var hover = hoverBg ?? Res("DockHoverBrush");
        var border = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(cornerRadius),
            Background = bg,
            Cursor = Cursors.Hand,
            ToolTip = tooltip,
            Child = Make(iconData, iconBrush, iconSize),
        };
        border.MouseEnter += (_, _) => border.Background = hover;
        border.MouseLeave += (_, _) => border.Background = bg;
        border.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            onClick();
        };
        return border;
    }

    public static Border CreatePillButton(
        string text,
        Action onClick,
        bool prominent = false,
        bool enabled = true,
        string? iconData = null,
        double cornerRadius = 9,
        double height = 30,
        Thickness? padding = null,
        Brush? foregroundOverride = null,
        string? tooltip = null)
    {
        var bg = prominent ? Res("DockAccentBrush") : Res("DockWashBrush");
        var fg = foregroundOverride ?? (prominent ? Brushes.White : Res("DockTextBrush"));
        var hoverBg = prominent ? Res("DockAccentHoverBrush") : Res("DockHoverBrush");

        var content = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };
        if (!string.IsNullOrEmpty(iconData))
        {
            var icon = Make(iconData, fg, 13);
            icon.Margin = new Thickness(0, 0, 6, 0);
            content.Children.Add(icon);
        }
        content.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 12,
            FontWeight = prominent ? FontWeights.SemiBold : FontWeights.Medium,
            Foreground = fg,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var border = new Border
        {
            Height = height,
            Padding = padding ?? new Thickness(13, 0, 13, 0),
            CornerRadius = new CornerRadius(cornerRadius),
            Background = bg,
            Cursor = enabled ? Cursors.Hand : Cursors.Arrow,
            Opacity = enabled ? 1.0 : 0.45,
            ToolTip = tooltip,
            Child = content,
        };

        if (enabled)
        {
            border.MouseEnter += (_, _) => border.Background = hoverBg;
            border.MouseLeave += (_, _) => border.Background = bg;
            border.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                onClick();
            };
        }

        return border;
    }

    private static Brush Res(string key) =>
        Application.Current.Resources.Contains(key) && Application.Current.Resources[key] is Brush b
            ? b
            : Brushes.Gray;
}
