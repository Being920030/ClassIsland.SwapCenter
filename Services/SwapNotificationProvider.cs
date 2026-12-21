using System;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Services.NotificationProviders;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Models.Notification;
using NotificationSettings = ClassIsland.Shared.Models.Notification.NotificationSettings;

namespace ClassIsland.SwapCenter.Services;

/// <summary>
/// 调课提醒：被调换的课在正式上课时，弹一条和「上下课提醒」同款的通知。
/// </summary>
[NotificationProviderInfo(
    "7F3D5A62-9C4B-4F6E-9A1D-2B8E5C7A1F30",
    "调课提醒",
    "\uE958",
    "被调换的课程在上课时发出提醒。")]
public sealed class SwapNotificationProvider : NotificationProviderBase
{
    /// <summary>当前已注册的提供方实例（由宿主通过依赖注入创建）。</summary>
    public static SwapNotificationProvider? Instance { get; private set; }

    public SwapNotificationProvider()
    {
        Instance = this;
    }

    /// <summary>
    /// 上课时段的提醒：遮罩显示「上课」，同时浮一层说明这节课是从哪天换过来的。
    /// </summary>
    public static void NotifyOnClass(string detail)
    {
        var provider = Instance;
        if (provider == null)
        {
            Log.Write($"提醒服务未就绪，跳过上课提醒：{detail}");
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                var request = new NotificationRequest
                {
                    MaskContent = NotificationContent.CreateTwoIconsMask("上课", factory: x =>
                    {
                        x.IsSpeechEnabled = false;
                    }),
                    OverlayContent = NotificationContent.CreateSimpleTextContent(detail, x =>
                    {
                        x.Duration = TimeSpan.FromSeconds(10);
                        x.IsSpeechEnabled = false;
                    }),
                    RequestNotificationSettings = new NotificationSettings
                    {
                        IsNotificationEnabled = true,
                        IsNotificationEffectEnabled = true,
                        IsNotificationSoundEnabled = false,
                        IsNotificationTopmostEnabled = false,
                        IsSpeechEnabled = false,
                        IsSettingsEnabled = true
                    }
                };

                provider.ShowNotification(request);
                Log.Write($"已发出上课提醒：{detail}");
            }
            catch (Exception ex)
            {
                Log.Write($"发送上课提醒失败：{ex.Message}");
            }
        });
    }
}
