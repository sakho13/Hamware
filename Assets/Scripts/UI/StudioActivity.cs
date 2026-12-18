using System.Collections.Generic;
using System.Linq;

/// <summary>3Dと社員カードが同じ勤務計画を参照する。姿勢と復旧担当の表示は独立。</summary>
internal sealed class StudioActivity
{
    public bool Tired { get; }
    public bool Repairing { get; }
    public bool Working => Jobs.Count > 0;
    public IReadOnlyList<AllocationSnapshot> Jobs { get; }
    public string Label => Repairing ? "復旧担当" : Working ? "作業中" : "待機中";
    public string Reaction => Tired ? "少し休みたいな…" : Repairing ? "復旧、急ぎます！" :
        Working ? $"今週は {Jobs.Sum(j => j.Hours)}h 分、任せてね！" : "次は何をしよう？";

    private StudioActivity(Employee employee, IEnumerable<AllocationSnapshot> jobs, IncidentState incident)
    {
        Tired = employee.Fatigue >= PrototypePresentation.SleepyFaceThreshold;
        Jobs = jobs.OrderByDescending(a => a.Hours).ToList();
        Repairing = incident.Active && Jobs.Any(a => a.TaskId == incident.TaskId);
    }

    public static StudioActivity[] From(GameSimulation game)
    {
        var byEmployee = game.GetAllocations().ToLookup(a => a.EmployeeId);
        return game.Employees.Select(e => new StudioActivity(e, byEmployee[e.Id], game.Incidents)).ToArray();
    }
}

internal enum StudioMotion { Full, Short, Off }
