using System;
using System.Collections.Generic;
using System.Linq;

public partial class GameSimulation
{
    // _allocations は週末に集計する合計。途中で担当を変えても、使った分は合計の下限として残す。
    private readonly Dictionary<(Employee Member, DevelopmentTask Task), int> _spent =
        new Dictionary<(Employee, DevelopmentTask), int>();

    /// <summary>本人が今週この作業に使った実時間。補正後の進捗とは別に扱う。</summary>
    public int SpentOn(Employee employee, DevelopmentTask task) =>
        _spent.TryGetValue((employee, task), out int hours) ? hours : 0;

    /// <summary>営業・面談・レビューの専用画面から、担当者の消費済み時間を取得する。</summary>
    public int SpentOn(Employee employee, TaskPurpose purpose, string sourceId) =>
        _spent.Where(p => p.Key.Member == employee && p.Key.Task.Purpose == purpose &&
            p.Key.Task.SourceId == sourceId).Sum(p => p.Value);

    /// <summary>週内に進んだ分だけを週次と同じ倍率で計算する。未調査の場合は見積上限まで表示する。</summary>
    public decimal ProgressThisWeek(DevelopmentTask task)
    {
        if (task == null || task.IsCompleted) return 0m;
        var stack = Definition != null && CurrentWeek >= TechnologyStartWeek ? Stack : null;
        decimal debt = ProductHealthCalculator.CalculateProductivityMultiplier(Product.TechnicalDebt);
        decimal progress = 0;
        foreach (var employee in _employees)
        {
            int hours = SpentOn(employee, task);
            if (hours > 0)
                progress += WeekProcessor.Contribution(task, employee, hours, debt, stack, CurrentAi).CalculatedProgress;
        }
        decimal limit = Change?.TaskId == task.Id && !Change.Known
            ? Change.RemainingHigh : task.RequiredProgressHours - task.CompletedProgressHours;
        return Math.Min(limit, progress);
    }

    private int AvailableSlots(Employee employee, WeekClock next)
    {
        var plan = employee.Schedule;
        int regular = plan.RegularHours - plan.LeaveHours;
        int extra = Math.Min(next.ExtraSlots - Clock.ExtraSlots, employee.OvertimeHours - plan.SpentExtra);
        return Math.Min(regular, next.RegularSlots) - Math.Min(regular, Clock.RegularSlots) + extra;
    }

    private void ConsumeUntil(WeekClock next)
    {
        int slots = next.ExtraSlots - Clock.ExtraSlots;
        if (!next.IsLunch || next.RegularSlots != Clock.RegularSlots) MorningSales = 0;
        if (next.RegularSlots == Clock.RegularSlots && slots == 0) return;
        foreach (var employee in _employees)
        {
            var plan = employee.Schedule;
            int extra = Math.Min(slots, employee.OvertimeHours - plan.SpentExtra);
            int available = AvailableSlots(employee, next);
            int spent = employee.SpentHours;
            // AllWork と同じ登録順で未消費分を処理。経過済みの空きには後から割り当てない。
            if (available > 0 && employee.PendingHours > 0)
            {
                int beforeLunch = next.IsLunch ? AvailableSlots(employee, WeekClock.At(next.Day, 11)) : -1;
                foreach (var task in AllWork)
                {
                    int used = SpentOn(employee, task);
                    int hours = Math.Min(available, GetAllocatedHours(employee, task) - used);
                    if (hours == 0) continue;
                    if (beforeLunch >= 0 && beforeLunch < hours && task.Purpose == TaskPurpose.Sales)
                        MorningSales |= (byte)(1 << _employees.IndexOf(employee));
                    beforeLunch -= hours;
                    _spent[(employee, task)] = used + hours;
                    spent += hours;
                    available -= hours;
                    if (available == 0) break;
                }
            }
            employee.RecordElapsed(next.RegularSlots, next.ExtraSlots, spent, plan.SpentExtra + extra);
        }
    }

    // v13には内訳がないので、保存時の予定を月曜から順に消化した状態に移行する。
    internal void ApplyLegacyClock(long position)
    {
        var next = new WeekClock(position);
        ConsumeUntil(next);
        Clock = next;
    }

    internal bool RestoreSpent(Employee employee, DevelopmentTask task, int hours)
    {
        if (hours < 0 || hours > GetAllocatedHours(employee, task)) return false;
        if (hours > 0) _spent.Add((employee, task), hours);
        return true;
    }

    internal bool RestoreElapsed(Employee employee, WeekClock clock, int spent, int extra)
    {
        var plan = employee.Schedule;
        int regular = Math.Min(clock.RegularSlots, plan.RegularHours - plan.LeaveHours);
        if (extra > Math.Min(clock.ExtraSlots, plan.OvertimeLimit) || extra > spent ||
            spent - extra > regular || employee.AssignedHours - spent >
                plan.RegularHours - plan.LeaveHours - regular +
                Math.Min(plan.OvertimeLimit - extra, WeeklySchedule.MaxOvertimeHours - clock.ExtraSlots))
            return false;
        employee.RecordElapsed(clock.RegularSlots, clock.ExtraSlots, spent, extra);
        return true;
    }
}
