using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ClassIsland.Core.Abstractions.Controls;
using ClassIsland.Core.Attributes;
using ClassIsland.Shared;
using ClassIsland.SwapCenter.Services;

namespace ClassIsland.SwapCenter.Views;

/// <summary>
/// 设置页：说明 + 打开调课中心 + 调课记录概览。
/// 为避免不同版本对设置页构造方式的差异，这里用无参构造，服务通过 <see cref="IAppHost"/> 取。
/// </summary>
[SettingsPageInfo("com.classisland.swapcenter.settings", "调课中心", "\uE8AB", "\uE8AB")]
public class SwapCenterSettingsPage : SettingsPageBase
{
    private readonly TextBlock _recordText = new()
    {
        TextWrapping = TextWrapping.Wrap,
        FontSize = 12,
        Opacity = 0.8
    };

    public SwapCenterSettingsPage()
    {
        var panel = new StackPanel
        {
            Spacing = 12
        };

        panel.Children.Add(new TextBlock
        {
            Text = "调课中心",
            FontSize = 22,
            FontWeight = FontWeight.SemiBold
        });

        panel.Children.Add(new TextBlock
        {
            Text = "把“换课”升级为跨天双向对调：一次操作同时修改两天的课表。" +
                   "默认「仅本次」，过了涉及的最后一天会自动恢复原课表；也可以选择永久写入。",
            TextWrapping = TextWrapping.Wrap,
            Opacity = 0.85
        });

        var buttonRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8
        };

        var openButton = new Button
        {
            Content = "打开调课中心",
            Padding = new Thickness(16, 8)
        };
        openButton.Click += (_, _) => OpenSwapCenter();
        buttonRow.Children.Add(openButton);

        var refreshButton = new Button
        {
            Content = "刷新记录",
            Padding = new Thickness(16, 8)
        };
        refreshButton.Click += (_, _) => RefreshRecords();
        buttonRow.Children.Add(refreshButton);

        panel.Children.Add(buttonRow);

        panel.Children.Add(new TextBlock
        {
            Text = "最近调课记录",
            FontSize = 16,
            FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(0, 8, 0, 0)
        });

        panel.Children.Add(_recordText);

        Content = new ScrollViewer { Content = panel };
        RefreshRecords();
    }

    private static void OpenSwapCenter()
    {
        try
        {
            IAppHost.GetService<SwapCenterHost>().OpenWindow();
        }
        catch (Exception ex)
        {
            Log.Write($"从设置页打开调课中心失败：{ex}");
        }
    }

    private void RefreshRecords()
    {
        try
        {
            var store = IAppHost.GetService<SwapRecordStore>();
            var records = store.Records
                .OrderByDescending(r => r.CreatedAt)
                .Take(10)
                .ToList();

            if (records.Count == 0)
            {
                _recordText.Text = "暂无记录。";
                return;
            }

            _recordText.Text = string.Join(Environment.NewLine, records.Select(r =>
            {
                var state = r.IsUndone
                    ? (r.IsAutoRestored ? "已自动恢复" : "已撤销")
                    : (r.IsPermanent ? "永久" : "生效中");
                return $"{r.CreatedAt:yyyy-MM-dd HH:mm} [{state}] {r.Summary}";
            }));
        }
        catch (Exception ex)
        {
            _recordText.Text = $"读取调课记录失败：{ex.Message}";
        }
    }
}
