using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using AgentDock.Core;
using AgentDock.Platform;
using AgentDock.Protocol;

namespace AgentDock.UI;

public static class AvatarFactory
{
    public static FrameworkElement CreateBadge(
        SessionRow row,
        BotIcon? icon,
        bool isDark,
        double size = 40,
        bool showActivityOverlay = false,
        bool tucked = false)
    {
        var root = new Grid
        {
            Width = size,
            Height = size,
        };

        if (row.Bot || icon is not null)
        {
            root.Children.Add(CreateBotTile(row, icon, isDark, size));
        }
        else
        {
            root.Children.Add(CreateAgentMark(row.Agent, isDark, size));
        }

        // Status dot when not active and status != ready
        if (row.Status != SessionStatus.Active && row.Status != SessionStatus.Ready)
        {
            var dotColor = row.Status switch
            {
                SessionStatus.Waiting => isDark ? Color.FromRgb(0xFF, 0x9F, 0x0A) : Color.FromRgb(0xD9, 0x77, 0x06),
                SessionStatus.Failed => isDark ? Color.FromRgb(0xFF, 0x5A, 0x5F) : Color.FromRgb(0xDC, 0x26, 0x26),
                SessionStatus.Unread => isDark ? Color.FromRgb(0x5B, 0x9B, 0xF8) : Color.FromRgb(0x25, 0x63, 0xEB),
                _ => Colors.Transparent,
            };

            if (dotColor != Colors.Transparent)
            {
                var diameter = Math.Max(5.0, Math.Round(size * 0.25));
                var ring = Math.Min(2.0, diameter / 4.0);
                var surfaceColor = isDark ? Color.FromRgb(0x1D, 0x1F, 0x25) : Color.FromRgb(0xFC, 0xFC, 0xFE);
                var dot = new Ellipse
                {
                    Width = diameter + ring * 2,
                    Height = diameter + ring * 2,
                    Fill = new SolidColorBrush(dotColor),
                    Stroke = new SolidColorBrush(surfaceColor),
                    StrokeThickness = ring,
                    HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, -1, -1),
                    IsHitTestVisible = false,
                };
                root.Children.Add(dot);
            }
        }

        // Nine-dot activity badge on rail seat
        if (showActivityOverlay && row.ShowsActivity && !tucked)
        {
            var surfaceColor = isDark ? Color.FromRgb(0x1D, 0x1F, 0x25) : Color.FromRgb(0xFC, 0xFC, 0xFE);
            var indicator = new ActivityIndicator
            {
                IsDark = isDark,
                IsThinking = row.Doing == "thinking" || (row.Doing?.StartsWith("waiting_", StringComparison.Ordinal) == true),
            };
            var pill = new Border
            {
                Background = new SolidColorBrush(surfaceColor),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(3),
                Child = indicator,
                HorizontalAlignment = HorizontalAlignment.Right,
                VerticalAlignment = row.Waiting ? VerticalAlignment.Top : VerticalAlignment.Bottom,
                Margin = new Thickness(0, -2, -2, -2),
                IsHitTestVisible = false,
            };
            root.Children.Add(pill);
        }

        return root;
    }

    private static FrameworkElement CreateBotTile(SessionRow row, BotIcon? icon, bool isDark, double size)
    {
        var palette = icon?.Palette ?? BotIconStore.FallbackPaletteForId(row.Id);
        var bgRgb = BotIconStore.ResolvePaletteRgb(palette, "bg", isDark);
        var fgRgb = BotIconStore.ResolvePaletteRgb(palette, "fg", isDark);

        var bgBrush = bgRgb.HasValue
            ? new SolidColorBrush(AssetLoader.IntToColor(bgRgb.Value))
            : new SolidColorBrush(isDark ? Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x1A, 0x00, 0x00, 0x00));
        var fgBrush = fgRgb.HasValue
            ? new SolidColorBrush(AssetLoader.IntToColor(fgRgb.Value))
            : new SolidColorBrush(isDark ? Colors.White : Color.FromRgb(0x1D, 0x24, 0x30));

        var radius = size * 0.26;
        var border = new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(radius),
            Background = bgBrush,
            BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x14, 0x00, 0x00, 0x00)),
            BorderThickness = new Thickness(0.7),
            ClipToBounds = true,
            Clip = new RectangleGeometry(new Rect(0, 0, size, size), radius, radius),
        };

        BitmapSource? bmp = null;
        if (icon?.ImageBytes is { Length: > 0 })
        {
            bmp = AssetLoader.LoadLocalImageBytes(icon.ImageBytes, 256);
        }
        else if (!string.IsNullOrEmpty(icon?.Preset))
        {
            bmp = AssetLoader.LoadPresetImage(icon.Preset, palette);
        }

        if (bmp is not null)
        {
            var img = new Image
            {
                Source = bmp,
                Width = size,
                Height = size,
                Stretch = Stretch.UniformToFill,
                RenderTransformOrigin = new Point(0.5, 0.5),
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            if (icon?.Crop is { } crop)
            {
                var scale = Math.Clamp(crop.Scale, 1.0, 10.0);
                var group = new TransformGroup();
                group.Children.Add(new ScaleTransform(scale, scale));
                group.Children.Add(new TranslateTransform(crop.X * size / 100.0, crop.Y * size / 100.0));
                img.RenderTransform = group;
            }
            border.Child = img;
        }
        else
        {
            var labelSource = !string.IsNullOrEmpty(icon?.Monogram)
                ? icon.Monogram
                : (!string.IsNullOrEmpty(icon?.Name) ? icon.Name : row.Title);
            var text = string.IsNullOrEmpty(labelSource) ? "B" : (labelSource.Length > 2 && string.IsNullOrEmpty(icon?.Monogram) ? labelSource[..1] : labelSource);
            border.Child = new TextBlock
            {
                Text = text,
                Foreground = fgBrush,
                FontSize = Math.Max(9, size * 0.42),
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = TextAlignment.Center,
            };
        }

        return border;
    }

    private static FrameworkElement CreateAgentMark(string agent, bool isDark, double size)
    {
        var bmp = AssetLoader.LoadAgentMark(agent, isDark);
        if (bmp is not null)
        {
            var img = new Image
            {
                Source = bmp,
                Width = size,
                Height = size,
                Stretch = Stretch.Uniform,
            };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            return img;
        }

        var fallbackBg = isDark ? Color.FromArgb(0x20, 0xFF, 0xFF, 0xFF) : Color.FromArgb(0x14, 0x00, 0x00, 0x00);
        var fallbackFg = isDark ? Color.FromRgb(0xC4, 0xC9, 0xD4) : Color.FromRgb(0x4B, 0x55, 0x63);
        var ch = string.IsNullOrEmpty(agent) ? "A" : agent[..1].ToUpperInvariant();
        return new Border
        {
            Width = size,
            Height = size,
            CornerRadius = new CornerRadius(size * 0.26),
            Background = new SolidColorBrush(fallbackBg),
            Child = new TextBlock
            {
                Text = ch,
                Foreground = new SolidColorBrush(fallbackFg),
                FontSize = Math.Max(9, size * 0.44),
                FontWeight = FontWeights.SemiBold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
    }
}
