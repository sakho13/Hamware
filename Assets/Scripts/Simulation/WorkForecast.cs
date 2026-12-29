using System;
using System.Linq;

/// <summary>未確定の計画。時間は対象社員の合計、進捗は全担当者の合計。</summary>
public sealed class WorkForecast
{
    /// <summary>他の予定を維持したまま本人がこの作業にこれから使える時間。</summary>
    public int MaxHours { get; }
    public int AvailableHoursAfter { get; }
    public decimal Progress { get; }
    public decimal Low { get; }
    public decimal High { get; }
    public int? FinishHours { get; }
    public bool Uncertain => Low != High;
    public decimal Fatigue { get; }

    internal WorkForecast(int maxHours, int availableHoursAfter, decimal progress, decimal low, decimal high,
        int? finishHours, decimal fatigue)
    {
        MaxHours = maxHours;
        AvailableHoursAfter = availableHoursAfter;
        Progress = progress;
        Low = low;
        High = high;
        FinishHours = finishHours;
        Fatigue = fatigue;
    }
}

public partial class GameSimulation
{
    /// <summary>これから使う時間の上書き案を評価する。進捗には消費済みの分も含む。週次処理と同じ補正を使い、抽選・確定は行わない。</summary>
    public WorkForecast Forecast(Employee employee, DevelopmentTask task, int hours)
    {
        if (ValidateTarget(employee, task, hours) != AllocationFailure.None) return null;
        int spent = SpentOn(employee, task);
        int old = GetAllocatedHours(employee, task) - spent;
        int max = employee.AvailableHours + old;
        if (task.UsesFixedHours) max = Math.Min(max, old + RemainingFixedHours(task));
        if (hours > max) return null;

        var stack = Definition != null && CurrentWeek >= TechnologyStartWeek ? Stack : null;
        decimal debt = ProductHealthCalculator.CalculateProductivityMultiplier(Product.TechnicalDebt);
        decimal colleagues = _employees.Where(e => e != employee && GetAllocatedHours(e, task) > 0)
            .Sum(e => WeekProcessor.Contribution(task, e, GetAllocatedHours(e, task), debt, stack, CurrentAi).CalculatedProgress);
        decimal Calculate(int proposal) => colleagues +
            WeekProcessor.Contribution(task, employee, spent + proposal, debt, stack, CurrentAi).CalculatedProgress;

        bool uncertain = Change?.TaskId == task.Id && !Change.Known;
        decimal high = uncertain ? Change.RemainingHigh : task.RequiredProgressHours - task.CompletedProgressHours;
        decimal low = uncertain ? Change.RemainingLow : high;
        int? finish = null;
        if (Calculate(max) >= high)
        {
            int left = 0, right = max;
            while (left < right)
            {
                int mid = left + (right - left) / 2;
                if (Calculate(mid) >= high) right = mid;
                else left = mid + 1;
            }
            finish = left;
        }
        int used = employee.AssignedHours - old + hours;
        return new WorkForecast(max, employee.AvailableHours + old - hours, Calculate(hours), low, high, finish,
            FatigueCalculator.CalculateNextFatigue(employee.Fatigue, used, employee.Schedule));
    }
}
