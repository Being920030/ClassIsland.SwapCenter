using System;
using System.Collections.Generic;
using System.Linq;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Shared.Models.Profile;
using ClassIsland.SwapCenter.Models;

namespace ClassIsland.SwapCenter.Services;

/// <summary>
/// 调课引擎：负责按日期解析课表、执行跨天双向对调、撤销与到期还原。
///
/// 说明：ClassIsland 的一个 <see cref="ClassPlan"/> 只表示“某一天”的课表（星期由 TimeRule 决定），
/// 官方的临时换课只会为“今天”创建一份临时层课表，所以跨天换课时另一天的课表不会跟着变。
/// 本引擎直接对涉及的两天课表做原子交换，并把改前状态写进记录，到期（或撤销时）精确还原。
/// </summary>
public sealed class SwapEngine
{
    private readonly IProfileService _profileService;
    private readonly ILessonsService _lessonsService;
    private readonly SwapRecordStore _store;
    private readonly object _gate = new();

    public SwapEngine(IProfileService profileService, ILessonsService lessonsService, SwapRecordStore store)
    {
        _profileService = profileService;
        _lessonsService = lessonsService;
        _store = store;
    }

    public SwapRecordStore Store => _store;

    public Profile Profile => _profileService.Profile;

    /// <summary>取指定日期的课表快照，供界面渲染。没有课表时返回 null。</summary>
    public DaySchedule? GetDay(DateTime date)
    {
        try
        {
            var plan = _lessonsService.GetClassPlanByDate(date.Date, out var planId);
            if (plan == null)
            {
                return null;
            }

            var slots = new List<SlotSubject>(plan.Classes.Count);
            for (var i = 0; i < plan.Classes.Count; i++)
            {
                var info = plan.Classes[i];
                slots.Add(new SlotSubject(i, info.SubjectId, GetSubjectName(info.SubjectId), info.IsChangedClass));
            }

            var labels = plan.TimeLayout?.Layouts
                .Where(item => item.TimeType == 0)
                .Select(item => item.StartTime.ToString(@"hh\:mm"))
                .ToList() ?? new List<string>();

            return new DaySchedule(date.Date, planId, plan.Name, plan.TimeLayoutId, slots, labels);
        }
        catch (Exception ex)
        {
            Log.Write($"读取 {date:yyyy-MM-dd} 的课表失败：{ex.Message}");
            return null;
        }
    }

    /// <summary>连续取若干天的课表快照。</summary>
    public List<DaySchedule?> GetDays(DateTime startDate, int count)
    {
        var result = new List<DaySchedule?>(count);
        for (var i = 0; i < count; i++)
        {
            result.Add(GetDay(startDate.AddDays(i)));
        }

        return result;
    }

    public string GetSubjectName(Guid subjectId)
    {
        if (subjectId == Guid.Empty)
        {
            return "";
        }

        try
        {
            return Profile.Subjects.ContainsKey(subjectId) ? Profile.Subjects[subjectId].Name : "未知科目";
        }
        catch
        {
            return "未知科目";
        }
    }

    /// <summary>
    /// 对调两个格子。跨天时两天的课表同时变化。
    /// </summary>
    /// <param name="dateA">A 格所在日期</param>
    /// <param name="indexA">A 格节次（0 起）</param>
    /// <param name="dateB">B 格所在日期</param>
    /// <param name="indexB">B 格节次（0 起）</param>
    /// <param name="permanent">true = 永久写入课表；false = 仅本次，到期自动还原</param>
    public SwapOutcome Swap(DateTime dateA, int indexA, DateTime dateB, int indexB, bool permanent)
    {
        lock (_gate)
        {
            try
            {
                var planA = _lessonsService.GetClassPlanByDate(dateA.Date, out var idA);
                var planB = _lessonsService.GetClassPlanByDate(dateB.Date, out var idB);

                if (planA == null || planB == null || !idA.HasValue || !idB.HasValue)
                {
                    return new SwapOutcome(false, "所选日期没有可用的课表。");
                }

                if (indexA < 0 || indexA >= planA.Classes.Count || indexB < 0 || indexB >= planB.Classes.Count)
                {
                    return new SwapOutcome(false, "所选节次超出课表范围。");
                }

                // 同一星期几的不同周共用一张课表：同一个格子对调没有意义
                if (idA.Value == idB.Value && indexA == indexB)
                {
                    return new SwapOutcome(false, "这两个格子是同一张课表上的同一节（同星期几的其它周共用它），无需对调。");
                }

                var infoA = planA.Classes[indexA];
                var infoB = planB.Classes[indexB];

                var subjectA = infoA.SubjectId;
                var subjectB = infoB.SubjectId;

                var restoreA = new SlotRestore
                {
                    Date = dateA.Date,
                    PlanId = idA.Value,
                    Index = indexA,
                    SubjectId = subjectA,
                    IsChangedClass = infoA.IsChangedClass,
                    WrittenSubjectId = subjectB
                };
                var restoreB = new SlotRestore
                {
                    Date = dateB.Date,
                    PlanId = idB.Value,
                    Index = indexB,
                    SubjectId = subjectB,
                    IsChangedClass = infoB.IsChangedClass,
                    WrittenSubjectId = subjectA
                };

                // 原子交换：两侧互为对方的旧值
                infoA.SubjectId = subjectB;
                infoB.SubjectId = subjectA;

                if (!permanent)
                {
                    infoA.IsChangedClass = true;
                    infoB.IsChangedClass = true;
                }

                _profileService.SaveProfile();

                var nameA = GetSubjectName(subjectA);
                var nameB = GetSubjectName(subjectB);
                var summary =
                    $"{Describe(dateA, indexA)} {Show(nameA)} ⇄ {Describe(dateB, indexB)} {Show(nameB)}";

                var record = new SwapRecord
                {
                    IsPermanent = permanent,
                    ExpireAt = permanent
                        ? DateTime.MaxValue
                        : Max(dateA.Date, dateB.Date).AddDays(1),
                    Summary = summary,
                    Restores = new List<SlotRestore> { restoreA, restoreB }
                };

                _store.Records.Add(record);
                _store.Save();

                var crossWeek = StartOfWeek(dateA) != StartOfWeek(dateB);
                var note = crossWeek ? "（跨周，同星期几的其它周同步变化）" : "";
                Log.Write($"调课成功：{summary}（{(permanent ? "永久" : "仅本次")}）{note}");
                SwapNotificationProvider.Notify($"已调课：{summary}{note}");
                return new SwapOutcome(true, $"已对调：{summary}{note}", record);
            }
            catch (Exception ex)
            {
                Log.Write($"调课失败：{ex}");
                return new SwapOutcome(false, $"调课失败：{ex.Message}");
            }
        }
    }

    /// <summary>撤销最近一次调课。</summary>
    public SwapOutcome UndoLast()
    {
        lock (_gate)
        {
            var record = _store.Records.LastOrDefault(r => !r.IsUndone);
            if (record == null)
            {
                return new SwapOutcome(false, "没有可撤销的调课记录。");
            }

            return Undo(record);
        }
    }

    /// <summary>撤销指定记录。</summary>
    public SwapOutcome Undo(SwapRecord record)
    {
        lock (_gate)
        {
            try
            {
                if (record.IsUndone)
                {
                    return new SwapOutcome(false, "该记录已经撤销或还原过了。");
                }

                Restore(record);
                record.IsUndone = true;
                record.IsAutoRestored = false;
                _profileService.SaveProfile();
                _store.Save();

                Log.Write($"撤销调课：{record.Summary}");
                SwapNotificationProvider.Notify($"已撤销调课：{record.Summary}");
                return new SwapOutcome(true, $"已撤销：{record.Summary}", record);
            }
            catch (Exception ex)
            {
                Log.Write($"撤销调课失败：{ex}");
                return new SwapOutcome(false, $"撤销失败：{ex.Message}");
            }
        }
    }

    /// <summary>把所有已到期的“仅本次”调课还原掉，返回还原条数。</summary>
    public int RestoreExpired(DateTime now)
    {
        lock (_gate)
        {
            var expired = _store.Records
                .Where(r => !r.IsUndone && !r.IsPermanent && r.ExpireAt <= now)
                .ToList();

            if (expired.Count == 0)
            {
                return 0;
            }

            try
            {
                foreach (var record in expired)
                {
                    Restore(record);
                    record.IsUndone = true;
                    record.IsAutoRestored = true;
                }

                _profileService.SaveProfile();
                _store.Save();
                Log.Write($"已自动还原 {expired.Count} 条到期调课记录。");
                return expired.Count;
            }
            catch (Exception ex)
            {
                Log.Write($"自动还原失败：{ex}");
                return 0;
            }
        }
    }

    /// <summary>把记录里的快照写回课表。</summary>
    private void Restore(SwapRecord record)
    {
        foreach (var item in record.Restores)
        {
            if (!Profile.ClassPlans.ContainsKey(item.PlanId))
            {
                continue;
            }

            var plan = Profile.ClassPlans[item.PlanId];
            if (item.Index < 0 || item.Index >= plan.Classes.Count)
            {
                continue;
            }

            var info = plan.Classes[item.Index];

            // 期间被别人改成第三个科目时，说明用户又手动调整过，跳过以免覆盖
            if (info.SubjectId != item.WrittenSubjectId)
            {
                Log.Write($"跳过还原 {item.PlanId}/{item.Index}：当前科目已被修改。");
                continue;
            }

            info.SubjectId = item.SubjectId;
            info.IsChangedClass = item.IsChangedClass;
        }
    }

    public string Describe(DateTime date, int index)
    {
        var weekday = date.DayOfWeek switch
        {
            DayOfWeek.Monday => "周一",
            DayOfWeek.Tuesday => "周二",
            DayOfWeek.Wednesday => "周三",
            DayOfWeek.Thursday => "周四",
            DayOfWeek.Friday => "周五",
            DayOfWeek.Saturday => "周六",
            _ => "周日"
        };
        return $"{weekday}第{index + 1}节";
    }

    private static string Show(string name) => string.IsNullOrEmpty(name) ? "（空）" : name;

    private static DateTime Max(DateTime a, DateTime b) => a >= b ? a : b;

    /// <summary>取某天所在周的周一。</summary>
    public static DateTime StartOfWeek(DateTime date)
    {
        var diff = ((int)date.DayOfWeek + 6) % 7;
        return date.Date.AddDays(-diff);
    }
}
