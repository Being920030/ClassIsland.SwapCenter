using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
using ClassIsland.SwapCenter.Services;
using ClassIsland.SwapCenter.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace ClassIsland.SwapCenter;

/// <summary>
/// 调课中心插件入口。
/// </summary>
[PluginEntrance]
public class Plugin : PluginBase
{
    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        Log.Initialize(PluginConfigFolder);

        // 调课记录存储（放在插件配置目录，随档案一起备份由 ClassIsland 负责）
        services.AddSingleton(new SwapRecordStore(PluginConfigFolder));

        // 调课引擎与后台宿主
        services.AddSingleton<SwapEngine>();
        services.AddSingleton<SwapCenterHost>();
        services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<SwapCenterHost>());

        // 调课中心窗口（每次打开新实例）
        services.AddTransient<SwapCenterWindow>();

        // 应用设置 → 调课中心
        services.AddSettingsPage<SwapCenterSettingsPage>();

        // 调课提醒（提醒提供方），失败也不影响调课功能
        try
        {
            services.AddNotificationProvider<SwapNotificationProvider>();
        }
        catch (System.Exception ex)
        {
            Log.Write($"注册调课提醒失败：{ex.Message}");
        }

        Log.Write("插件初始化完成。");
    }
}
