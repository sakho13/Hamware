using System;

public enum AllocationFailure
{
    None, MissingEmployee, MissingTask, InvalidHours, UnregisteredEmployee,
    UnregisteredTask, CompletedTask, InsufficientHours, UnmetPrerequisite, ExceedsTechnicalWork, ProcessBlocked, ExceedsProcessWork
}

/// <summary>参照取得時の割当。可変の社員・タスク・辞書を公開しない。</summary>
public sealed class AllocationSnapshot
{
    public Guid EmployeeId { get; }
    public string EmployeeName { get; }
    public Guid TaskId { get; }
    public string TaskName { get; }
    public TaskPurpose Purpose { get; }
    public TaskType Type { get; }
    public int Hours { get; }

    public int SpentHours { get; }
    public int PendingHours => Hours - SpentHours;

    internal AllocationSnapshot(Employee employee, DevelopmentTask task, int hours, int spent = 0)
    {
        EmployeeId = employee.Id;
        EmployeeName = employee.Name;
        TaskId = task.Id;
        TaskName = task.Name;
        Purpose = task.Purpose;
        Type = task.Type;
        Hours = hours;
        SpentHours = spent;
    }
}
