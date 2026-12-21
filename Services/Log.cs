using System;
using System.IO;
using ClassIsland.Core;

namespace ClassIsland.SwapCenter.Services;

/// <summary>极简日志：写到插件配置目录下的 SwapCenter.log，便于排查。</summary>
public static class Log
{
    private static string? _path;

    public static void Initialize(string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            _path = Path.Combine(folder, "SwapCenter.log");
        }
        catch
        {
            // 忽略
        }
    }

    public static void Write(string message)
    {
        try
        {
            var line = $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}";
            if (_path != null)
            {
                File.AppendAllText(_path, line);
            }
        }
        catch
        {
            // 日志失败不影响主流程
        }
    }
}
