using System;
using Avalonia.Threading;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Abstractions.Services.NotificationProviders;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Models.Notification;
using ClassIsland.Shared;
using NotificationSettings = ClassIsland.Shared.Models.Notification.NotificationSettings;

namespace ClassIsland.SwapCenter.Services;

/// <summary>
/// 调课提醒：调课成功、上课前通过 ClassIsland 的提醒系统弹一条提示。
/// </summary>
[NotificationProviderInfo(
    "7F3D5A62-9C4B-4F6E-9A1D-2B8E5C7A1F30",
    "调课提醒",
    "\uE7C1",
    "调课完成后、以及被调换的课即将开始时给出提醒。")]
public sealed class SwapNotificationProvider : NotificationProviderBase
{
    /// <summary>当前已注册的提供方实例（由宿主通过依赖注入创建）。</summary>
    public static SwapNotificationProvider? Instance { get; private set; }

    public SwapNotificationProvider()
    {
        Instance = this;
    }

    /// <summary>发一条调课提醒。未注册时只写日志，不影响调课本身。</summary>
    public static void Notify(string text)
    {
        var provider = Instance;
        if (provider == null)
        {
            Log.Write($"提醒服务未就绪，跳过提醒：{text}");
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                var content = NotificationContent.CreateSimpleTextContent(text);
                var request = new NotificationRequest
                {
                    MaskContent = content,
                    OverlayContent = NotificationContent.CreateSimpleTextContent(text),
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
                Log.Write($"已发出提醒：{text}");
            }
            catch (Exception ex)
            {
                Log.Write($"发送提醒失败：{ex.Message}");
            }
        });
    }

}
