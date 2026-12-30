using System;
using System.Collections.Generic;
using System.Linq;

// 数値は保存形式の固定ID。
public enum DevelopmentProcess : byte { Free = 0, Scrum = 1, Waterfall = 2 }
public enum ProcessPhase : byte { Free, Planning, Development, Review, Design, Implementation, Verification }

/// <summary>週初の進行条件。作業の進捗は通常のタスクと週報を参照し、二重に保持しない。</summary>
public sealed class ProcessState
{
    public DevelopmentProcess Method { get; }
    public ProcessPhase Phase { get; }
    public int Cycle { get; }
    public int SinceWeek { get; }
    public IReadOnlyList<Guid> StepIds { get; }
    public IReadOnlyList<string> Approved { get; }
    public bool IsFree => Method == DevelopmentProcess.Free;
    public int FeedbackDelay => Method == DevelopmentProcess.Waterfall ? 1 : 0;
    public bool CanBuild => IsFree || Phase == ProcessPhase.Development || Phase == ProcessPhase.Implementation;
    public bool CanReduce => IsFree || Phase == ProcessPhase.Planning || Phase == ProcessPhase.Development ||
        Phase == ProcessPhase.Design;

    internal ProcessState(DevelopmentProcess method, ProcessPhase phase, int cycle, int since,
        IEnumerable<Guid> steps, IEnumerable<string> approved)
    {
        Method = method;
        Phase = phase;
        Cycle = cycle;
        SinceWeek = since;
        StepIds = steps.ToList().AsReadOnly();
        Approved = approved.ToList().AsReadOnly();
    }

    internal static readonly ProcessState Free = new ProcessState(DevelopmentProcess.Free, ProcessPhase.Free,
        0, 1, Array.Empty<Guid>(), Array.Empty<string>());
}

public partial class GameSimulation
{
    public ProcessState Process { get; private set; } = ProcessState.Free;
    public IEnumerable<DevelopmentTask> ProcessSteps => _tasks.Where(t => Process.StepIds.Contains(t.Id));

    private bool _processSelected;
    public bool TrySelectProcess(DevelopmentProcess method, out string reason)
    {
        if (Definition == null || _processSelected || CurrentWeek != 1)
        {
            reason = "開発方式は新規ゲームの開始時にだけ選べます。";
            return false;
        }
        if (!Enum.IsDefined(typeof(DevelopmentProcess), method))
        {
            reason = "不明な開発方式です。";
            return false;
        }

        if (method != DevelopmentProcess.Free)
        {
            var steps = new List<DevelopmentTask>();
            var first = method == DevelopmentProcess.Scrum ? ProcessPhase.Planning : ProcessPhase.Design;
            Process = EnterPhase(method, first, 1, 1, steps, Array.Empty<string>());
            _tasks.AddRange(steps);
        }
        _processSelected = true;
        reason = null;
        return true;
    }

    private ProcessState EnterPhase(DevelopmentProcess method, ProcessPhase phase, int cycle, int week,
        List<DevelopmentTask> additions, IEnumerable<string> approved)
    {
        var ids = new List<Guid>();
        void Step(string id, string name, int hours, TaskType type)
        {
            var task = new DevelopmentTask(NextId(additions.Count), name, hours, type, TaskPurpose.Process, id);
            additions.Add(task);
            ids.Add(task.Id);
        }
        switch (phase)
        {
            case ProcessPhase.Planning:
                Step("planning", "スプリント計画", 4, TaskType.Planning);
                break;
            case ProcessPhase.Review:
                Step("review", "スプリントレビュー", 4, TaskType.Management);
                Step("retro", "振り返り", 2, TaskType.Management);
                break;
            case ProcessPhase.Design:
                Step("design", "要件定義と設計", 12, TaskType.Architecture);
                break;
            case ProcessPhase.Verification:
                Step("verification", "受入検証", 8, TaskType.Testing);
                break;
        }
        return new ProcessState(method, phase, cycle, week, ids, approved);
    }

    public string ProcessBlocker(DevelopmentTask task)
    {
        if (Process.IsFree || task == null || task.IsCompleted) return null;
        bool featureWork = task.Purpose == TaskPurpose.Standard && task.Type != TaskType.Planning ||
            task.Purpose == TaskPurpose.Finding && task.SourceId != "entry";
        bool contractWork = task.Purpose == TaskPurpose.Contract && Contract?.ReleasedWeek == 0;
        if (!featureWork && !contractWork) return null;
        if (!Process.CanBuild) return Process.Method == DevelopmentProcess.Scrum
            ? "工程待ち　計画を終えた次の開発週に始められるよ。"
            : "工程待ち　設計を終えた次の実装工程で始められるよ。";
        if (Change?.TaskId == task.Id && Change.NeedsSurvey)
            return "工程待ち　仕様変更の影響調査を完了し、週を確定してください。";
        return null;
    }

    private ProcessState PrepareProcess(PreparedWeek work, List<DevelopmentTask> additions)
    {
        var current = Process;
        if (current.IsFree) return current;
        var complete = new HashSet<Guid>(_tasks.Where(t => t.IsCompleted).Select(t => t.Id));
        complete.UnionWith(work.TaskResults.Where(t => t.CompletedThisWeek).Select(t => t.TaskId));
        if (!current.StepIds.All(complete.Contains)) return current;
        // 受入検証の手戻りは同じ工程で解消する。完了済みの検証8hは繰り返さない。
        if (current.Phase == ProcessPhase.Verification && _findings.Any(f =>
            f.Kind == FindingKind.DoubleEntry && !f.RequiredTasks.All(complete.Contains))) return current;

        var ready = _features.Where(f => !current.Approved.Contains(f.Id) && f.TaskIds.All(complete.Contains))
            .Select(f => f.Id).ToList();
        ProcessState Next(ProcessPhase phase) => EnterPhase(current.Method, phase, current.Cycle,
            CurrentWeek + 1, additions, current.Approved);
        switch (current.Phase)
        {
            case ProcessPhase.Planning: return Next(ProcessPhase.Development);
            case ProcessPhase.Development: return Next(ProcessPhase.Review);
            case ProcessPhase.Design: return Next(ProcessPhase.Implementation);
            case ProcessPhase.Implementation:
                return ready.Count == 0 ? current : Next(ProcessPhase.Verification);
            case ProcessPhase.Review:
            case ProcessPhase.Verification:
                var first = current.Method == DevelopmentProcess.Scrum ? ProcessPhase.Planning : ProcessPhase.Design;
                return EnterPhase(current.Method, first, current.Cycle + 1, CurrentWeek + 1, additions,
                    current.Approved.Concat(ready));
            default: throw new InvalidOperationException("不明な開発工程です。");
        }
    }
}
