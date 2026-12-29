using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using AgentDock.Core;
using AgentDock.Platform;
using AgentDock.Protocol;

namespace AgentDock.UI;

public static class ReplyRenderer
{
    public static FrameworkElement BuildReplyView(string source, ResourceDictionary resources, bool isDark)
    {
        var prepared = PreparedReply.Load(source);
        var stack = new StackPanel { Orientation = Orientation.Vertical };

        for (int idx = 0; idx < prepared.Parts.Count; idx++)
        {
            var part = prepared.Parts[idx];
            FrameworkElement element = part switch
            {
                ProsePart prose => BuildProse(prose, resources, isDark),
                CardPart card => BuildCard(card.Card, resources, isDark),
                _ => new TextBlock(),
            };
            if (idx > 0) element.Margin = new Thickness(0, 10, 0, 0);
            stack.Children.Add(element);
        }

        return stack;
    }

    private static FrameworkElement BuildProse(ProsePart prose, ResourceDictionary resources, bool isDark)
    {
        var container = new StackPanel { Orientation = Orientation.Vertical };
        var textBrush = GetBrush(resources, "DockTextBrush", isDark ? Colors.White : Colors.Black);
        var accentBrush = GetBrush(resources, "DockAccentBrush", Colors.DodgerBlue);
        var codeBgBrush = GetBrush(resources, "DockCodeBgBrush", isDark ? Color.FromRgb(0x15, 0x17, 0x1C) : Color.FromRgb(0xEC, 0xEE, 0xF3));

        var codeLines = new List<string>();
        TextBlock? activeParagraph = null;

        void FlushCode()
        {
            if (codeLines.Count == 0) return;
            var codeBlock = new Border
            {
                Background = codeBgBrush,
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 4, 0, 4),
                Child = new TextBox
                {
                    Text = string.Join('\n', codeLines),
                    FontFamily = new FontFamily("Cascadia Code, Consolas, Courier New"),
                    FontSize = 11.5,
                    Foreground = textBrush,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    IsReadOnly = true,
                    TextWrapping = TextWrapping.Wrap,
                    Padding = new Thickness(0),
                },
            };
            container.Children.Add(codeBlock);
            codeLines.Clear();
        }

        void FlushParagraph()
        {
            if (activeParagraph is not null)
            {
                container.Children.Add(activeParagraph);
                activeParagraph = null;
            }
        }

        foreach (var line in prose.Lines)
        {
            if (line.Kind == ReplyLineKind.Code)
            {
                FlushParagraph();
                codeLines.Add(line.PlainText);
                continue;
            }

            FlushCode();

            if (line.Kind == ReplyLineKind.Heading)
            {
                FlushParagraph();
                var heading = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = textBrush,
                    FontSize = line.HeadingLevel <= 2 ? 15 : 13.5,
                    FontWeight = FontWeights.SemiBold,
                    Margin = new Thickness(0, 6, 0, 2),
                };
                AppendInlines(heading.Inlines, line.Inlines, accentBrush, codeBgBrush);
                container.Children.Add(heading);
                continue;
            }

            if (activeParagraph is null)
            {
                activeParagraph = new TextBlock
                {
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = textBrush,
                    FontSize = 13,
                    LineHeight = 19,
                };
            }
            else
            {
                activeParagraph.Inlines.Add(new LineBreak());
            }

            AppendInlines(activeParagraph.Inlines, line.Inlines, accentBrush, codeBgBrush);
        }

        FlushCode();
        FlushParagraph();
        return container;
    }

    private static void AppendInlines(
        InlineCollection target,
        IReadOnlyList<ReplyInline> inlines,
        Brush accentBrush,
        Brush codeBgBrush)
    {
        foreach (var seg in inlines)
        {
            if (seg.Link is not null)
            {
                var uri = seg.Link;
                var link = new Hyperlink(new Run(seg.Text))
                {
                    NavigateUri = uri,
                    Foreground = accentBrush,
                    TextDecorations = null,
                    Cursor = Cursors.Hand,
                };
                link.Click += (_, _) => Paths.OpenExternalUrl(uri.AbsoluteUri);
                target.Add(link);
            }
            else
            {
                var run = new Run(seg.Text);
                if (seg.Bold) run.FontWeight = FontWeights.SemiBold;
                if (seg.Italic) run.FontStyle = FontStyles.Italic;
                if (seg.Code)
                {
                    run.FontFamily = new FontFamily("Cascadia Code, Consolas, Courier New");
                    run.FontSize = 12;
                    run.Background = codeBgBrush;
                }
                target.Add(run);
            }
        }
    }

    private static FrameworkElement BuildCard(ReplyCard card, ResourceDictionary resources, bool isDark)
    {
        var textBrush = GetBrush(resources, "DockTextBrush", isDark ? Colors.White : Colors.Black);
        var subBrush = GetBrush(resources, "DockSubtextBrush", Colors.Gray);
        var cardBg = GetBrush(resources, "DockCardBgBrush", Color.FromArgb(0x16, 0x80, 0x80, 0x80));
        var borderBrush = GetBrush(resources, "DockBorderBrush", Color.FromArgb(0x20, 0x80, 0x80, 0x80));
        var dividerBrush = GetBrush(resources, "DockDividerBrush", Color.FromArgb(0x1E, 0x80, 0x80, 0x80));
        var accentBrush = GetBrush(resources, "DockAccentBrush", Colors.DodgerBlue);

        var stack = new StackPanel { Orientation = Orientation.Vertical };
        if (!string.IsNullOrEmpty(card.Title))
        {
            stack.Children.Add(new TextBlock
            {
                Text = card.Title,
                FontSize = 12.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = textBrush,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 0, 0, 6),
            });
        }

        var linkIdx = card.LinkIndex;
        int nameIdx = 0;
        int stateIdx = -1;
        for (int c = 0; c < card.Columns.Count; c++)
        {
            var lower = card.Columns[c].ToLowerInvariant();
            if (lower == "name") nameIdx = c;
            if (lower is "state" or "status" or "状态") stateIdx = c;
        }

        for (int r = 0; r < card.Rows.Count; r++)
        {
            if (r > 0 || !string.IsNullOrEmpty(card.Title))
            {
                stack.Children.Add(new Border
                {
                    Height = 1,
                    Background = dividerBrush,
                    Margin = new Thickness(0, 4, 0, 6),
                });
            }

            var row = card.Rows[r];
            var rowUrl = linkIdx.HasValue && linkIdx.Value < row.Count
                ? ReplyCard.ParseSafeUrl(row[linkIdx.Value])
                : null;

            if (rowUrl is not null)
            {
                var titleText = nameIdx < row.Count && !string.IsNullOrEmpty(row[nameIdx]) ? row[nameIdx] : rowUrl.Host;
                var stateText = stateIdx >= 0 && stateIdx < row.Count ? row[stateIdx] : "";
                var details = new List<string>();
                for (int c = 0; c < row.Count; c++)
                {
                    if (c == nameIdx || c == linkIdx || c == stateIdx) continue;
                    if (!string.IsNullOrWhiteSpace(row[c])) details.Add(row[c]);
                }

                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var left = new StackPanel { Orientation = Orientation.Vertical };
                var linkTb = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12.5, FontWeight = FontWeights.Medium };
                var hl = new Hyperlink(new Run($"{titleText} ↗"))
                {
                    NavigateUri = rowUrl,
                    Foreground = accentBrush,
                    TextDecorations = null,
                    Cursor = Cursors.Hand,
                };
                hl.Click += (_, _) => Paths.OpenExternalUrl(rowUrl.AbsoluteUri);
                linkTb.Inlines.Add(hl);
                left.Children.Add(linkTb);

                var desc = details.Count > 0 ? $"{rowUrl.Host} · {string.Join(" · ", details)}" : rowUrl.Host;
                left.Children.Add(new TextBlock
                {
                    Text = desc,
                    FontSize = 11,
                    Foreground = subBrush,
                    TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 2, 0, 0),
                });
                grid.Children.Add(left);

                if (!string.IsNullOrEmpty(stateText))
                {
                    var st = new TextBlock
                    {
                        Text = stateText,
                        FontSize = 11,
                        FontWeight = FontWeights.Medium,
                        Foreground = subBrush,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(8, 0, 0, 0),
                    };
                    Grid.SetColumn(st, 1);
                    grid.Children.Add(st);
                }

                stack.Children.Add(grid);
            }
            else
            {
                for (int c = 0; c < row.Count && c < card.Columns.Count; c++)
                {
                    if (string.IsNullOrWhiteSpace(row[c])) continue;
                    var rowGrid = new Grid { Margin = new Thickness(0, 1, 0, 1) };
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(68) });
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

                    rowGrid.Children.Add(new TextBlock
                    {
                        Text = card.Columns[c],
                        FontSize = 11,
                        Foreground = subBrush,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                    });
                    var val = new TextBlock
                    {
                        Text = row[c],
                        FontSize = 12,
                        Foreground = textBrush,
                        TextWrapping = TextWrapping.Wrap,
                    };
                    Grid.SetColumn(val, 1);
                    rowGrid.Children.Add(val);
                    stack.Children.Add(rowGrid);
                }
            }
        }

        return new Border
        {
            Background = cardBg,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(11),
            Child = stack,
        };
    }

    public static FrameworkElement? BuildToolRunView(TurnItem turn, ResourceDictionary resources, bool isDark)
    {
        var steps = turn.Steps;
        if (steps is null || steps.Count == 0) return null;

        var last = steps[^1];
        var active = steps.LastOrDefault(s => s.Working);
        var failed = steps.Count(s => s.Status == "failed");
        var total = steps.Count + turn.Omitted;

        var textBrush = GetBrush(resources, "DockTextBrush", isDark ? Colors.White : Colors.Black);
        var subBrush = GetBrush(resources, "DockSubtextBrush", Colors.Gray);
        var toolBg = GetBrush(resources, "DockToolBgBrush", isDark ? Color.FromRgb(0x2E, 0x30, 0x38) : Color.FromRgb(0xF2, 0xF3, 0xF6));
        var codeBg = GetBrush(resources, "DockCodeBgBrush", isDark ? Color.FromRgb(0x15, 0x17, 0x1C) : Color.FromRgb(0xEC, 0xEE, 0xF3));
        var errBrush = GetBrush(resources, "DockErrorBrush", Colors.Red);
        var accentBrush = GetBrush(resources, "DockAccentBrush", Colors.DodgerBlue);
        var dividerBrush = GetBrush(resources, "DockDividerBrush", Color.FromArgb(0x1E, 0x80, 0x80, 0x80));

        var outer = new StackPanel { Orientation = Orientation.Vertical };
        var bodyPanel = new StackPanel
        {
            Orientation = Orientation.Vertical,
            Visibility = Visibility.Collapsed,
            Margin = new Thickness(10, 0, 10, 6),
        };

        var chevronHost = new ContentControl
        {
            Content = Icons.Make(Icons.ChevronRight, subBrush, 10, 1.6),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 7, 0),
        };

        var headerGrid = new Grid { Margin = new Thickness(10, 7, 10, 7) };
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        headerGrid.Children.Add(chevronHost);

        var kindIcon = Icons.Make(Icons.ForToolKind(last.Kind), subBrush, 13, 1.45);
        kindIcon.Margin = new Thickness(0, 0, 6, 0);
        Grid.SetColumn(kindIcon, 1);
        headerGrid.Children.Add(kindIcon);

        var label = new TextBlock
        {
            Text = $"工具步骤 · {total}",
            FontSize = 12,
            FontWeight = FontWeights.Medium,
            Foreground = textBrush,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 7, 0),
        };
        Grid.SetColumn(label, 2);
        headerGrid.Children.Add(label);

        if (failed > 0)
        {
            var failTb = new TextBlock
            {
                Text = $"{failed} 失败",
                FontSize = 11.5,
                Foreground = errBrush,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 6, 0),
            };
            Grid.SetColumn(failTb, 3);
            headerGrid.Children.Add(failTb);
        }

        var summary = new TextBlock
        {
            Text = active?.Title ?? last.Title,
            FontSize = 11.5,
            Foreground = subBrush,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(summary, 4);
        headerGrid.Children.Add(summary);

        var headerBtn = new Border
        {
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = headerGrid,
        };
        headerBtn.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            var open = bodyPanel.Visibility != Visibility.Visible;
            bodyPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            chevronHost.Content = Icons.Make(open ? Icons.ChevronDown : Icons.ChevronRight, subBrush, 10, 1.6);
        };
        outer.Children.Add(headerBtn);

        bodyPanel.Children.Add(new Border
        {
            Height = 1,
            Background = dividerBrush,
            Margin = new Thickness(0, 0, 0, 6),
        });

        if (turn.Omitted > 0)
        {
            bodyPanel.Children.Add(new TextBlock
            {
                Text = $"另有 {turn.Omitted} 步可在原会话查看",
                FontSize = 11,
                Foreground = subBrush,
                Margin = new Thickness(0, 0, 0, 4),
            });
        }

        foreach (var step in steps)
        {
            var stepTint = step.Working ? accentBrush : step.Status == "failed" ? errBrush : subBrush;
            var outputBox = new Border
            {
                Background = codeBg,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(8, 6, 8, 6),
                Margin = new Thickness(0, 2, 0, 6),
                Visibility = Visibility.Collapsed,
                Child = new TextBox
                {
                    Text = string.IsNullOrEmpty(step.Output) ? step.Title : step.Output,
                    FontFamily = new FontFamily("Cascadia Code, Consolas, Courier New"),
                    FontSize = 11,
                    Foreground = textBrush,
                    Background = Brushes.Transparent,
                    BorderThickness = new Thickness(0),
                    IsReadOnly = true,
                    TextWrapping = TextWrapping.Wrap,
                    Padding = new Thickness(0),
                },
            };

            var rowChevronHost = new ContentControl
            {
                Content = Icons.Make(Icons.ChevronRight, subBrush, 9, 1.5),
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0),
            };

            var rowGrid = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            rowGrid.Children.Add(Icons.Make(Icons.ForToolKind(step.Kind), stepTint, 12, 1.45));
            var titleTb = new TextBlock
            {
                Text = step.Title,
                FontSize = 12,
                Foreground = textBrush,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(titleTb, 1);
            rowGrid.Children.Add(titleTb);

            var statusTb = new TextBlock
            {
                Text = step.StatusLabel,
                FontSize = 11,
                Foreground = stepTint,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(6, 0, 0, 0),
            };
            Grid.SetColumn(statusTb, 2);
            rowGrid.Children.Add(statusTb);

            Grid.SetColumn(rowChevronHost, 3);
            rowGrid.Children.Add(rowChevronHost);

            var rowBtn = new Border
            {
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Child = rowGrid,
            };
            rowBtn.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                var show = outputBox.Visibility != Visibility.Visible;
                outputBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                rowChevronHost.Content = Icons.Make(show ? Icons.ChevronDown : Icons.ChevronRight, subBrush, 9, 1.5);
            };

            bodyPanel.Children.Add(rowBtn);
            bodyPanel.Children.Add(outputBox);
        }

        outer.Children.Add(bodyPanel);

        return new Border
        {
            Background = toolBg,
            CornerRadius = new CornerRadius(9),
            Child = outer,
            Margin = new Thickness(0, 2, 0, 2),
        };
    }

    private static Brush GetBrush(ResourceDictionary resources, string key, Color fallback)
    {
        if (resources.Contains(key) && resources[key] is Brush b) return b;
        return new SolidColorBrush(fallback);
    }
}
