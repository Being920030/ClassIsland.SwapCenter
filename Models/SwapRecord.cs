using System;
using System.Collections.Generic;

namespace ClassIsland.SwapCenter.Models;

/// <summary>
/// 一个格子的原始状态，用于撤销与到期还原。
/// </summary>
public sealed class SlotRestore
{
    /// <summary>课表 ID。</summary>
    public Guid PlanId { get; set; }

    /// <summary>课表内第几节课（0 起）。</summary>
    public int Index { get; set; }

    /// <summary>改动前的科目 ID。</summary>
    public Guid SubjectId { get; set; }

    /// <summary>改动前的换课标记。</summary>
    public bool IsChangedClass { get; set; }

    /// <summary>本次写入的科目 ID。还原时若发现当前值已被改成别的科目，则跳过，避免覆盖后续手动修改。</summary>
    public Guid WrittenSubjectId { get; set; }

    /// <summary>该格子对应的日期（用于上课前提醒）。</summary>
    public DateTime Date { get; set; }

    /// <summary>是否已经发过上课提醒。</summary>
    public bool Notified { get; set; }
}

/// <summary>
/// 一次调课的完整记录。
/// </summary>
public sealed class SwapRecord
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public DateTime CreatedAt { get; set; } = DateTime.Now;

    /// <summary>到期时间。过了这个时间点会自动还原（永久调课为 <see cref="DateTime.MaxValue"/>）。</summary>
    public DateTime ExpireAt { get; set; } = DateTime.MaxValue;

    /// <summary>是否为永久调课。</summary>
    public bool IsPermanent { get; set; }

    /// <summary>是否已撤销 / 已还原。</summary>
    public bool IsUndone { get; set; }

    /// <summary>是否由到期自动还原（区别于手动撤销）。</summary>
    public bool IsAutoRestored { get; set; }

    /// <summary>人类可读的变更摘要，如“周三第2节 语文 ⇄ 周五第3节 数学”。</summary>
    public string Summary { get; set; } = "";

    /// <summary>备注。</summary>
    public string Note { get; set; } = "";

    public List<SlotRestore> Restores { get; set; } = new();
}

/// <summary>单个格子的展示信息。</summary>
public sealed record SlotSubject(int Index, Guid SubjectId, string SubjectName, bool IsChangedClass);

/// <summary>某一天的课表快照（用于构建界面网格）。</summary>
public sealed record DaySchedule(
    DateTime Date,
    Guid? PlanId,
    string PlanName,
    Guid TimeLayoutId,
    IReadOnlyList<SlotSubject> Slots,
    IReadOnlyList<string> TimeLabels);

/// <summary>调课结果。</summary>
public sealed record SwapOutcome(bool Success, string Message, SwapRecord? Record = null);
