using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.SwapCenter.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ClassIsland.SwapCenter.Services;

/// <summary>
/// 后台宿主：把「调课中心…」挂到 ClassIsland 托盘主菜单的一级菜单，
/// 并定时还原到期的“仅本次”调课。
/// </summary>
public sealed class SwapCenterHost : IHostedService
{
    private const string HeaderText = "调课中心…";

    private readonly IServiceProvider _services;
    private readonly SwapEngine _engine;
    private readonly SwapRecordStore _store;
    private Timer? _timer;
    private DispatcherTimer? _menuTimer;
    private SwapCenterWindow? _window;

    private NativeMenu? _menu;
    private NativeMenuItem? _mainMenuItem;
    private bool _moreOptionsAdded;

    public SwapCenterHost(
        IServiceProvider services,
        SwapEngine engine,
        SwapRecordStore store)
    {
        _services = services;
        _engine = engine;
        _store = store;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        // 启动时先还掉已经过期的调课
        _engine.RestoreExpired(DateTime.Now);
        _store.Prune(TimeSpan.FromDays(90));

        // 每分钟检查一次到期记录
        _timer = new Timer(_ =>
        {
            try
            {
                _engine.RestoreExpired(DateTime.Now);
            }
            catch (Exception ex)
            {
                Log.Write($"定时还原异常：{ex.Message}");
            }

            try
            {
                CheckLessonReminders();
            }
            catch (Exception ex)
            {
                Log.Write($"上课提醒检查异常：{ex.Message}");
            }
        }, null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));

        // 主菜单可能在启动后重建，定时确保入口还在
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                _menuTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
                _menuTimer.Tick += (_, _) => EnsureMainMenuItem();
                _menuTimer.Start();
                EnsureMainMenuItem();
            }
            catch (Exception ex)
            {
                Log.Write($"初始化主菜单入口失败：{ex}");
            }
        });

        Log.Write("调课中心已启动。");
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _timer?.Dispose();
        _timer = null;
        _menuTimer?.Stop();
        _menuTimer = null;
        return Task.CompletedTask;
    }

    /// <summary>被调换的课在上课前几分钟提醒一次。</summary>
    private void CheckLessonReminders()
    {
        var now = DateTime.Now;
        var changed = false;

        foreach (var record in _store.Records.Where(r => !r.IsUndone && !r.IsPermanent))
        {
            for (var i = 0; i < record.Restores.Count; i++)
            {
                var side = record.Restores[i];
                if (side.Notified || side.Date.Date != now.Date || side.Date == DateTime.MinValue)
                {
                    continue;
                }

                var day = _engine.GetDay(side.Date);
                if (day == null || side.Index < 0 || side.Index >= day.TimeLabels.Count)
                {
                    continue;
                }

                if (!TimeSpan.TryParse(day.TimeLabels[side.Index], out var start))
                {
                    continue;
                }

                var delta = now.Date + start - now;
                if (delta > TimeSpan.FromMinutes(5) || delta < TimeSpan.Zero)
                {
                    continue;
                }

                side.Notified = true;
                changed = true;

                var other = record.Restores.Count == 2 ? record.Restores[1 - i] : null;
                var text = $"调课提醒：{_engine.Describe(side.Date, side.Index)} 是 {Show(_engine.GetSubjectName(side.WrittenSubjectId))}" +
                           (other != null
                               ? $"（与{_engine.Describe(other.Date, other.Index)}对调）"
                               : "");
                SwapNotificationProvider.Notify(text);
            }
        }

        if (changed)
        {
            _store.Save();
        }
    }

    private static string Show(string name) => string.IsNullOrEmpty(name) ? "（空）" : name;

    /// <summary>确保「调课中心…」出现在托盘主菜单的一级位置（紧跟「换课…」之后）。</summary>
    private void EnsureMainMenuItem()
    {
        try
        {
            var taskBarIconService = _services.GetService<ITaskBarIconService>();
            var tray = taskBarIconService?.MainTaskBarIcon;
            var menu = tray?.Menu;

            if (menu == null)
            {
                // 主菜单不可扩展时才退回「更多选项…」
                if (!_moreOptionsAdded && taskBarIconService != null)
                {
                    AddToMoreOptions(taskBarIconService);
                }

                return;
            }

            if (!ReferenceEquals(menu, _menu))
            {
                _menu = menu;
                menu.NeedsUpdate += (_, _) => EnsureMainMenuItem();
                Log.Write($"已接管托盘主菜单（现有 {menu.Items.Count} 项）。");
            }

            var existing = menu.Items
                .OfType<NativeMenuItem>()
                .FirstOrDefault(i => i.Header?.ToString() == HeaderText);
            if (existing != null)
            {
                _mainMenuItem = existing;
                return;
            }

            var item = CreateMenuItem();
            _mainMenuItem = item;
            var index = FindInsertIndex(menu);
            menu.Items.Insert(index, item);
            Log.Write($"已在一级菜单插入「{HeaderText}」（第 {index} 位，共 {menu.Items.Count} 项）。");
        }
        catch (Exception ex)
        {
            Log.Write($"注册一级菜单项失败：{ex}");
        }
    }

    /// <summary>插到「换课…」后面；找不到时插到「编辑主界面…」之前；都没有就追加。</summary>
    private static int FindInsertIndex(NativeMenu menu)
    {
        int afterSwap = -1;
        int beforeEdit = -1;

        for (var i = 0; i < menu.Items.Count; i++)
        {
            if (menu.Items[i] is not NativeMenuItem mi)
            {
                continue;
            }

            var header = mi.Header?.ToString() ?? string.Empty;
            if (afterSwap < 0 && header.Contains("换课"))
            {
                afterSwap = i + 1;
            }
            else if (beforeEdit < 0 && (header.Contains("编辑主界面") || header.Contains("应用设置")))
            {
                beforeEdit = i;
            }
        }

        if (afterSwap >= 0)
        {
            return Math.Min(afterSwap, menu.Items.Count);
        }

        return beforeEdit >= 0 ? beforeEdit : menu.Items.Count;
    }

    private NativeMenuItem CreateMenuItem()
    {
        var item = new NativeMenuItem { Header = HeaderText };
        item.Click += (_, _) => OpenWindow();
        return item;
    }

    private void AddToMoreOptions(ITaskBarIconService taskBarIconService)
    {
        var item = CreateMenuItem();
        taskBarIconService.MoreOptionsMenuItems.Add(item);
        _moreOptionsAdded = true;
        Log.Write("主菜单不可直接扩展，已退回「更多选项…」。");
    }

    /// <summary>打开调课中心窗口（单实例）。</summary>
    public void OpenWindow()
    {
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                if (_window is { IsVisible: true })
                {
                    _window.Activate();
                    return;
                }

                _window = _services.GetRequiredService<SwapCenterWindow>();
                _window.Closed += (_, _) => _window = null;
                _window.Show();
            }
            catch (Exception ex)
            {
                Log.Write($"打开调课中心失败：{ex}");
            }
        });
    }
}
