using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace ClassIsland.SwapCenter.Services;

/// <summary>
/// 轻量提示条：调课完成后在屏幕右下角浮一条小卡片，几秒后自动消失，不打断上课画面。
/// </summary>
public static class SwapToast
{
    private static Window? _current;

    public static void Show(string text, double seconds = 3.5)
    {
        Dispatcher.UIThread.Post(() =>
        {
            try
            {
                _current?.Close();

                var label = new TextBlock
                {
                    Text = text,
                    Foreground = Brushes.White,
                    FontSize = 13,
                    TextWrapping = TextWrapping.Wrap,
                    MaxWidth = 380
                };

                var border = new Border
                {
                    CornerRadius = new CornerRadius(8),
                    Background = new SolidColorBrush(Color.FromArgb(0xF0, 0x2B, 0x2B, 0x2B)),
                    BorderBrush = new SolidColorBrush(Color.FromRgb(0x4A, 0x4A, 0x4A)),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(14, 10),
                    Child = label
                };

                var window = new Window
                {
                    SystemDecorations = SystemDecorations.None,
                    CanResize = false,
                    ShowInTaskbar = false,
                    Topmost = true,
                    ShowActivated = false,
                    Background = Brushes.Transparent,
                    TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent },
                    SizeToContent = SizeToContent.WidthAndHeight,
                    Content = border,
                    WindowStartupLocation = WindowStartupLocation.Manual
                };

                window.PointerPressed += (_, _) => window.Close();
                _current = window;

                window.Opened += (_, _) => PlaceAtCorner(window);

                var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
                timer.Tick += (_, _) =>
                {
                    timer.Stop();
                    window.Close();
                };
                timer.Start();

                window.Closed += (_, _) =>
                {
                    timer.Stop();
                    if (ReferenceEquals(_current, window))
                    {
                        _current = null;
                    }
                };

                window.Show();
                Log.Write($"提示条：{text}");
            }
            catch (Exception ex)
            {
                Log.Write($"显示提示条失败：{ex.Message}");
            }
        });
    }

    private static void PlaceAtCorner(Window window)
    {
        try
        {
            var screen = window.Screens.ScreenFromWindow(window) ?? window.Screens.Primary;
            if (screen == null)
            {
                return;
            }

            var area = screen.WorkingArea;
            var width = (int)Math.Ceiling(window.Bounds.Width > 0 ? window.ClientSize.Width : 380);
            var height = (int)Math.Ceiling(window.ClientSize.Height);
            window.Position = new PixelPoint(
                area.X + area.Width - width - 24,
                area.Y + area.Height - height - 24);
        }
        catch
        {
            // 定位失败就让它留在默认位置，不影响提示本身
        }
    }
}
