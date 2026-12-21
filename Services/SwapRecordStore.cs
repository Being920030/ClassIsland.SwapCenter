using System;
using System.Collections.Generic;
using System.IO;
using ClassIsland.Shared.Helpers;
using ClassIsland.SwapCenter.Models;

namespace ClassIsland.SwapCenter.Services;

/// <summary>
/// 调课记录的持久化存储，文件放在插件配置目录下。
/// </summary>
public sealed class SwapRecordStore
{
    private readonly string _path;

    public SwapRecordStore(string configFolder)
    {
        Directory.CreateDirectory(configFolder);
        _path = Path.Combine(configFolder, "SwapRecords.json");
        Records = Load();
    }

    public List<SwapRecord> Records { get; private set; }

    /// <summary>记录发生变化时触发。</summary>
    public event EventHandler? Changed;

    private List<SwapRecord> Load()
    {
        try
        {
            if (File.Exists(_path))
            {
                return ConfigureFileHelper.LoadConfig<List<SwapRecord>>(_path) ?? new List<SwapRecord>();
            }
        }
        catch (Exception ex)
        {
            Log.Write($"读取调课记录失败：{ex.Message}");
        }

        return new List<SwapRecord>();
    }

    public void Save()
    {
        try
        {
            ConfigureFileHelper.SaveConfig(_path, Records);
        }
        catch (Exception ex)
        {
            Log.Write($"保存调课记录失败：{ex.Message}");
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>清理过于陈旧的记录（默认保留 90 天）。</summary>
    public void Prune(TimeSpan keep)
    {
        var threshold = DateTime.Now - keep;
        var removed = Records.RemoveAll(r => r.CreatedAt < threshold);
        if (removed > 0)
        {
            Save();
        }
    }
}
