using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using ClassIsland.SwapCenter.Models;
using ClassIsland.SwapCenter.Services;

namespace ClassIsland.SwapCenter.Views;

/// <summary>
/// 调课中心窗口：以“本周 + 节次”的网格展示课表，点两个格子即完成一次双向对调。
/// </summary>
public sealed class SwapCenterWindow : Window
{
    private static readonly IBrush AccentBrush = new SolidColorBrush(Color.FromRgb(0x3D, 0x7B, 0xE8));
    private static readonly IBrush CellBrush = new SolidColorBrush(Color.FromRgb(0x2B, 0x2B, 0x2B));
    private static readonly IBrush CellHoverBrush = new SolidColorBrush(Color.FromRgb(0x36, 0x36, 0x36));
    private static readonly IBrush CellEmptyBrush = new SolidColorBrush(Color.FromRgb(0x23, 0x23, 0x23));
    private static readonly IBrush BorderBrushNormal = new SolidColorBrush(Color.FromRgb(0x44, 0x44, 0x44));
    private static readonly IBrush TextBrush = new SolidColorBrush(Color.FromRgb(0xEE, 0xEE, 0xEE));
    private static readonly IBrush TextDimBrush = new SolidColorBrush(Color.FromRgb(0x9A, 0x9A, 0x9A));

    private readonly SwapEngine _engine;
    private readonly SwapRecordStore _store;
    private readonly Grid _grid = new();
    private readonly TextBlock _statusText = new();
    private readonly TextBlock _rangeText = new();
    private readonly TextBlock _historyText = new();
    private readonly ComboBox _scopeBox = new();
    private readonly Button _undoButton = new();

    private DateTime _startDate = SwapEngine.StartOfWeek(DateTime.Today);
    private CellRef? _selectedRef;
    private Button? _selectedButton;

    public SwapCenterWindow(SwapEngine engine, SwapRecordStore store)
    {
        _engine = engine;
        _store = store;

        Title = "调课中心";
        Width = 1040;
        Height = 720;
        MinWidth = 760;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        Content = BuildLayout();
        RebuildGrid();
    }

    private Control BuildLayout()
    {
        var root = new DockPanel { LastChildFill = true, Margin = new Thickness(0) };

        // ——— 顶栏 ———
        var toolbar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(16, 14, 16, 6),
            VerticalAlignment = VerticalAlignment.Center
        };

        toolbar.Children.Add(MakeButton("◀ 上一周", (_, _) =>
        {
            _startDate = _startDate.AddDays(-7);
            RebuildGrid();
        }));
        toolbar.Children.Add(MakeButton("今天", (_, _) =>
        {
            _startDate = SwapEngine.StartOfWeek(DateTime.Today);
            RebuildGrid();
        }));
        toolbar.Children.Add(MakeButton("下一周 ▶", (_, _) =>
        {
            _startDate = _startDate.AddDays(7);
            RebuildGrid();
        }));

        toolbar.Children.Add(new Border { Width = 12 });

        var scopeLabel = new TextBlock
        {
            Text = "生效范围",
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = TextDimBrush,
            FontSize = 13
        };
        toolbar.Children.Add(scopeLabel);

        _scopeBox.Items.Add(new ComboBoxItem { Content = "仅本次（默认，过期自动恢复）" });
        _scopeBox.Items.Add(new ComboBoxItem { Content = "永久写入课表" });
        _scopeBox.SelectedIndex = 0;
        _scopeBox.Width = 230;
        _scopeBox.VerticalAlignment = VerticalAlignment.Center;
        toolbar.Children.Add(_scopeBox);

        _undoButton.Content = "撤销上一步";
        _undoButton.Margin = new Thickness(8, 0, 0, 0);
        _undoButton.Click += (_, _) =>
        {
            var result = _engine.UndoLast();
            _statusText.Text = result.Message;
            RebuildGrid();
        };
        toolbar.Children.Add(_undoButton);

        _rangeText.Foreground = TextDimBrush;
        _rangeText.FontSize = 13;
        _rangeText.VerticalAlignment = VerticalAlignment.Center;
        _rangeText.Margin = new Thickness(12, 0, 0, 0);
        toolbar.Children.Add(_rangeText);

        DockPanel.SetDock(toolbar, Dock.Top);
        root.Children.Add(toolbar);

        // ——— 底部状态 ———
        var bottom = new StackPanel
        {
            Margin = new Thickness(16, 6, 16, 12),
            Spacing = 4
        };
        _statusText.Text = "点击两个格子即可对调（可以跨天、跨周，先去另一周点一个格子再翻回来也行）。";
        _statusText.Foreground = TextBrush;
        _statusText.FontSize = 13;
        _statusText.TextWrapping = TextWrapping.Wrap;
        bottom.Children.Add(_statusText);

        _historyText.Foreground = TextDimBrush;
        _historyText.FontSize = 12;
        _historyText.TextWrapping = TextWrapping.Wrap;
        bottom.Children.Add(_historyText);

        DockPanel.SetDock(bottom, Dock.Bottom);
        root.Children.Add(bottom);

        // ——— 中间网格 ———
        var scroll = new ScrollViewer
        {
            Content = _grid,
            Margin = new Thickness(16, 0, 16, 0),
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        root.Children.Add(scroll);

        return root;
    }

    private static Button MakeButton(string text, EventHandler<RoutedEventArgs> handler)
    {
        var button = new Button
        {
            Content = text,
            Padding = new Thickness(12, 6),
            FontSize = 13
        };
        button.Click += handler;
        return button;
    }

    private void RebuildGrid()
    {
        _grid.Children.Clear();
        _grid.ColumnDefinitions.Clear();
        _grid.RowDefinitions.Clear();

        _selectedButton = null;

        var days = _engine.GetDays(_startDate, 7);
        var maxSlots = days.Where(d => d != null).Select(d => d!.Slots.Count).DefaultIfEmpty(0).Max();

        var weeks = (int)Math.Round((_startDate.Date - SwapEngine.StartOfWeek(DateTime.Today)).TotalDays / 7);
        var weekHint = weeks == 0 ? "本周" : weeks > 0 ? $"{weeks} 周后" : $"{-weeks} 周前";
        _rangeText.Text = $"{_startDate:MM/dd} – {_startDate.AddDays(6):MM/dd} · {weekHint}";

        if (maxSlots == 0)
        {
            _statusText.Text = "这段时间没有可用的课表，请检查档案中的课表与时间表配置。";
            UpdateHistory();
            return;
        }

        // 列：节次 + 7 天
        _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(104) });
        for (var i = 0; i < 7; i++)
        {
            _grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        // 行：表头 + 节次
        _grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(52) });
        for (var i = 0; i < maxSlots; i++)
        {
            _grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(56) });
        }

        // 左上角
        var corner = new TextBlock
        {
            Text = "节次 \\ 日期",
            Foreground = TextDimBrush,
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        Grid.SetRow(corner, 0);
        Grid.SetColumn(corner, 0);
        _grid.Children.Add(corner);

        // 表头
        for (var c = 0; c < 7; c++)
        {
            var date = _startDate.AddDays(c);
            var day = days[c];
            var isToday = date.Date == DateTime.Today;

            var panel = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Spacing = 2
            };
            panel.Children.Add(new TextBlock
            {
                Text = WeekdayName(date),
                FontSize = 14,
                FontWeight = FontWeight.SemiBold,
                Foreground = isToday ? AccentBrush : TextBrush,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            panel.Children.Add(new TextBlock
            {
                Text = $"{date:MM/dd}{(isToday ? " · 今天" : "")}",
                FontSize = 11,
                Foreground = TextDimBrush,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            if (day != null)
            {
                panel.Children.Add(new TextBlock
                {
                    Text = day.PlanName,
                    FontSize = 10,
                    Foreground = TextDimBrush,
                    Opacity = 0.8,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    MaxWidth = 120
                });
            }

            Grid.SetRow(panel, 0);
            Grid.SetColumn(panel, c + 1);
            _grid.Children.Add(panel);
        }

        // 节次列 + 课程格子
        var labels = days.FirstOrDefault(d => d is { TimeLabels.Count: > 0 })?.TimeLabels
                     ?? new List<string>();

        for (var r = 0; r < maxSlots; r++)
        {
            var time = r < labels.Count ? labels[r] : "";
            var labelPanel = new StackPanel
            {
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center,
                Spacing = 1
            };
            labelPanel.Children.Add(new TextBlock
            {
                Text = $"第{r + 1}节",
                FontSize = 12,
                Foreground = TextBrush,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            labelPanel.Children.Add(new TextBlock
            {
                Text = time,
                FontSize = 10,
                Foreground = TextDimBrush,
                HorizontalAlignment = HorizontalAlignment.Center
            });

            Grid.SetRow(labelPanel, r + 1);
            Grid.SetColumn(labelPanel, 0);
            _grid.Children.Add(labelPanel);

            for (var c = 0; c < 7; c++)
            {
                var date = _startDate.AddDays(c);
                var day = days[c];
                Control cell;

                if (day == null)
                {
                    cell = MakeStaticCell("无课表", r == 0);
                }
                else if (r >= day.Slots.Count)
                {
                    cell = MakeStaticCell("—", false);
                }
                else
                {
                    var slot = day.Slots[r];
                    cell = MakeLessonCell(date, slot);
                }

                Grid.SetRow(cell, r + 1);
                Grid.SetColumn(cell, c + 1);
                _grid.Children.Add(cell);
            }
        }

        // 翻动星期后保留已选中的格子（可以在另一周点第二个格子完成跨周对调）
        if (_selectedRef is { } kept)
        {
            var button = _grid.Children
                .OfType<Button>()
                .FirstOrDefault(b => b.Tag is CellRef cr && cr.Equals(kept));
            if (button != null)
            {
                Select(button, kept);
            }
            else
            {
                _statusText.Text = $"已选择 {_engine.Describe(kept.Date, kept.Index)}（{kept.Date:MM/dd}），翻到对应周再点第二个格子。";
            }
        }

        UpdateHistory();
    }

    private static Control MakeStaticCell(string text, bool first)
    {
        return new Border
        {
            Background = CellEmptyBrush,
            BorderBrush = BorderBrushNormal,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(3),
            Child = new TextBlock
            {
                Text = text,
                FontSize = first ? 12 : 11,
                Foreground = TextDimBrush,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Opacity = 0.55
            }
        };
    }

    private Control MakeLessonCell(DateTime date, SlotSubject slot)
    {
        var hasSubject = slot.SubjectId != Guid.Empty;
        var text = hasSubject ? slot.SubjectName : "（空）";

        var content = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
            Spacing = 1
        };
        content.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 13,
            Foreground = hasSubject ? TextBrush : TextDimBrush,
            HorizontalAlignment = HorizontalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        if (slot.IsChangedClass && hasSubject)
        {
            content.Children.Add(new TextBlock
            {
                Text = "已调课",
                FontSize = 9,
                Foreground = AccentBrush,
                HorizontalAlignment = HorizontalAlignment.Center
            });
        }

        var button = new Button
        {
            Content = content,
            Tag = new CellRef(date, slot.Index),
            Background = hasSubject ? CellBrush : CellEmptyBrush,
            BorderBrush = BorderBrushNormal,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Margin = new Thickness(3),
            Padding = new Thickness(4),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center
        };

        ToolTip.SetTip(button,
            $"{date:yyyy-MM-dd} {WeekdayName(date)} 第{slot.Index + 1}节 · {(hasSubject ? slot.SubjectName : "空课")}");

        button.Click += (_, _) => OnCellClicked(button, new CellRef(date, slot.Index));
        return button;
    }

    private void OnCellClicked(Button button, CellRef cellRef)
    {
        if (_selectedRef is not { } first)
        {
            Select(button, cellRef);
            _statusText.Text = $"已选择 {_engine.Describe(cellRef.Date, cellRef.Index)}，再点一个格子完成对调。";
            return;
        }

        if (first.Equals(cellRef))
        {
            ClearSelection();
            _statusText.Text = "已取消选择。";
            return;
        }

        ClearSelection();

        var permanent = _scopeBox.SelectedIndex == 1;
        var result = _engine.Swap(first.Date, first.Index, cellRef.Date, cellRef.Index, permanent);
        _statusText.Text = result.Message;

        RebuildGrid();
    }

    private void Select(Button button, CellRef cellRef)
    {
        _selectedRef = cellRef;
        _selectedButton = button;
        button.BorderBrush = AccentBrush;
        button.BorderThickness = new Thickness(2);
        button.Background = CellHoverBrush;
    }

    private void ClearSelection()
    {
        if (_selectedButton != null)
        {
            _selectedButton.BorderBrush = BorderBrushNormal;
            _selectedButton.BorderThickness = new Thickness(1);
        }

        _selectedRef = null;
        _selectedButton = null;
    }

    private void UpdateHistory()
    {
        var records = _store.Records
            .Where(r => r.CreatedAt >= DateTime.Now.AddDays(-14))
            .OrderByDescending(r => r.CreatedAt)
            .Take(4)
            .ToList();

        _undoButton.IsEnabled = _store.Records.Any(r => !r.IsUndone);

        if (records.Count == 0)
        {
            _historyText.Text = "最近两周没有调课记录。";
            return;
        }

        var lines = records.Select(r =>
        {
            var state = r.IsUndone ? (r.IsAutoRestored ? "已自动恢复" : "已撤销") : (r.IsPermanent ? "永久" : "仅本次");
            return $"{r.CreatedAt:MM-dd HH:mm} [{state}] {r.Summary}";
        });

        _historyText.Text = "最近调课：\n" + string.Join("\n", lines);
    }

    private static string WeekdayName(DateTime date) => date.DayOfWeek switch
    {
        DayOfWeek.Monday => "周一",
        DayOfWeek.Tuesday => "周二",
        DayOfWeek.Wednesday => "周三",
        DayOfWeek.Thursday => "周四",
        DayOfWeek.Friday => "周五",
        DayOfWeek.Saturday => "周六",
        _ => "周日"
    };

    private readonly record struct CellRef(DateTime Date, int Index);
}
