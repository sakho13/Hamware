using System;
using System.Collections.Generic;
using System.Linq;

// 保存済みの値を変えない。
public enum FindingKind : byte { MissingMonth = 1, LongFunction, DoubleEntry, CopiedDate }
public enum FindingChoice : byte { Pending, Fix, Compromise, Investigate }

/// <summary>発見した時点の報告。回答後は新しい記録に差し替え、古いボタンを無効にする。</summary>
public sealed class DevelopmentFinding
{
    public FindingKind Kind { get; }
    public int Week { get; }
    public WeekClock Time { get; }
    public Guid ReporterId { get; }
    public Guid SourceTaskId { get; }
    /// <summary>v18以前に発生した報告と、月別グラフ以外の報告では未設定。</summary>
    public ChartFinding Chart { get; }
    public FindingChoice Choice { get; }
    public IReadOnlyList<Guid> RequiredTasks { get; }
    internal int OrderIndex { get; }
    public string FeatureId => FeatureFor(Kind);
    public int DebtChange => Kind == FindingKind.LongFunction && Choice == FindingChoice.Compromise ? 2 : 0;

    internal static string FeatureFor(FindingKind kind) => kind switch
    {
        FindingKind.MissingMonth => "chart",
        FindingKind.LongFunction => "roles",
        FindingKind.DoubleEntry => "entry",
        FindingKind.CopiedDate => "ux",
        _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    internal DevelopmentFinding(FindingKind kind, int week, WeekClock time, Guid reporter, Guid source,
        int orderIndex, FindingChoice choice = FindingChoice.Pending, IEnumerable<Guid> tasks = null,
        ChartFinding chart = null)
    {
        Kind = kind;
        Week = week;
        Time = time;
        ReporterId = reporter;
        SourceTaskId = source;
        OrderIndex = orderIndex;
        Choice = choice;
        Chart = chart;
        RequiredTasks = (tasks ?? Array.Empty<Guid>()).ToList().AsReadOnly();
    }
}

public partial class GameSimulation
{
    private readonly List<DevelopmentFinding> _findings = new List<DevelopmentFinding>();
    private int _chartHours;
    internal bool ReadingLegacy { get; set; }
    internal byte LegacyPassed { get; set; }
    public IReadOnlyList<DevelopmentFinding> Findings => _findings.AsReadOnly();
    public DevelopmentFinding PendingFinding => _findings.LastOrDefault(f => f.Choice == FindingChoice.Pending);
    public bool DecisionPending => CsvPending || PendingFinding != null;

    private DevelopmentTask FeatureTask(string featureId)
    {
        var id = _features.First(f => f.Id == featureId).TaskIds.Last();
        return _tasks.First(t => t.Id == id);
    }

    private bool IsNew(FindingKind kind) => (LegacyPassed & (1 << (int)kind)) == 0 && !_findings.Any(f => f.Kind == kind);

    // 各工程で発見できるのは対応する実作業があるときだけ。AIレビューは対象外。
    private DevelopmentTask Trigger(out FindingKind kind, out int remaining)
    {
        kind = default;
        remaining = 0;
        if (Definition == null) return null;
        if (Process.CanBuild && !Definition.IsBusiness && IsNew(FindingKind.MissingMonth))
        {
            var chart = FeatureTask("chart");
            if (chart.IsCompleted || _chartHours >= 8) return null;
            kind = FindingKind.MissingMonth;
            remaining = 8 - _chartHours;
            return chart;
        }
        bool review = Process.Phase == ProcessPhase.Review && Definition.IsBusiness;
        bool test = Process.Phase == ProcessPhase.Verification && !Definition.IsBusiness;
        if (!review && !test) return null;
        kind = review ? FindingKind.LongFunction : FindingKind.DoubleEntry;
        string feature = DevelopmentFinding.FeatureFor(kind);
        if (!IsNew(kind) || Process.Approved.Contains(feature) ||
            !_features.Single(f => f.Id == feature).TaskIds.All(id => _tasks.Any(t => t.Id == id && t.IsCompleted)))
            return null;
        var step = ProcessSteps.Single(t => t.SourceId == (review ? "review" : "verification"));
        remaining = (review ? 2 : 4) - (int)step.CompletedProgressHours;
        return remaining > 0 ? step : null;
    }

    private int TeamHours(DevelopmentTask task, bool planned)
    {
        int hours = 0;
        foreach (var e in _employees)
            hours += planned ? GetAllocatedHours(e, task) : SpentOn(e, task);
        return hours;
    }

    private bool FindingPlanned()
    {
        var task = Trigger(out _, out int remaining);
        return task != null && TeamHours(task, true) >= remaining;
    }

    private void CountChartHours()
    {
        if (Definition != null && !Definition.IsBusiness && _chartHours < 8 && IsNew(FindingKind.MissingMonth))
            _chartHours += TeamHours(FeatureTask("chart"), true);
    }

    internal void MigrateFindings(bool committed)
    {
        var task = Trigger(out var kind, out int remaining);
        if (task != null && TeamHours(task, committed) >= remaining) LegacyPassed |= (byte)(1 << (int)kind);
        if (_releases.Any(r => r.Week == CurrentWeek && r.FeatureId == "ux"))
            LegacyPassed |= 1 << (int)FindingKind.CopiedDate;
    }

    private void Report(FindingKind kind, WeekClock time, Guid reporter, Guid source, bool legacyChart = false)
    {
        ChartFinding chart = null;
        if (kind == FindingKind.MissingMonth && !legacyChart)
        {
            var employee = _employees.Single(e => e.Id == reporter);
            chart = new ChartFinding(Stack, employee.TechnologyHours(Stack.Database), Product.TechnicalDebt);
        }
        _findings.Add(new DevelopmentFinding(kind, CurrentWeek, time, reporter, source,
            _improvements.Count(order => order.Week == CurrentWeek), chart: chart));
    }

    private bool NeedsDateCheck(IEnumerable<string> ids) => !ReadingLegacy && Definition != null && !Definition.IsBusiness &&
        IsNew(FindingKind.CopiedDate) && ids.Contains("ux") && CanRelease("ux", out _);

    private Guid DateReporter(DevelopmentTask task) => History.Reverse().SelectMany(w => w.Tasks)
        .First(t => t.TaskId == task.Id && t.CompletedThisWeek).Contributions.First().EmployeeId;

    /// <summary>公開可能な一式を確認するときだけ報告を開始する。下書きの閲覧・採番では発生しない。</summary>
    public bool TryInspectRelease(IReadOnlyList<string> ids)
    {
        if (DecisionPending || ids == null || !NeedsDateCheck(ids) ||
            ids.Distinct().Count() != ids.Count || !ids.All(id => CanRelease(id, out _))) return false;
        var task = FeatureTask("ux");
        Report(FindingKind.CopiedDate, Clock, DateReporter(task), task.Id);
        return true;
    }

    /// <summary>手動で割り当てる必須作業と公開便益を一度だけ確定する。負債は週末に合算する。</summary>
    public bool TryResolveFinding(DevelopmentFinding report, FindingChoice choice)
    {
        if (report == null || report != PendingFinding) return false;
        bool investigate = choice == FindingChoice.Investigate;
        if (investigate ? report.Chart?.CanInvestigate != true :
            choice != FindingChoice.Fix && choice != FindingChoice.Compromise) return false;
        int index = _features.FindIndex(f => f.Id == report.FeatureId);
        var feature = _features[index];
        int benefit = feature.Benefit;
        bool fix = choice == FindingChoice.Fix || investigate;
        var tasks = new List<DevelopmentTask>();
        void Add(string name, int hours, TaskType type)
        {
            tasks.Add(new DevelopmentTask(NextId(tasks.Count), name, hours, type, TaskPurpose.Finding, feature.Id));
        }
        switch (report.Kind)
        {
            case FindingKind.MissingMonth:
                var chart = report.Chart;
                if (!fix) benefit = 6;
                else if (chart == null) Add("取引のない月をゼロ補完", 8, TaskType.FrontendImplementation);
                else Add(chart.TaskName(investigate), investigate ? chart.InvestigationHours : chart.FixHours,
                    investigate || chart.StaleTotals ? TaskType.Database : TaskType.FrontendImplementation);
                break;
            case FindingKind.LongFunction:
                if (fix) Add("権限チェックの関数を分割", 12, TaskType.BackendImplementation);
                break;
            case FindingKind.DoubleEntry:
                if (fix) Add("収支修正時の二重計上を修正", 8, TaskType.BackendImplementation);
                else benefit = 9;
                Add("収支入力の再検証", 4, TaskType.Testing);
                break;
            case FindingKind.CopiedDate:
                if (fix) Add("履歴からの再入力で日付を更新", 8, TaskType.FrontendImplementation);
                else benefit = 4;
                break;
        }
        ValidateNewTasks(tasks);
        _tasks.AddRange(tasks);
        if (tasks.Count == 2) _prerequisites.Add(tasks[1].Id, Array.AsReadOnly(new[] { tasks[0].Id }));
        if (fix && Process.Approved.Contains(feature.Id))
            Process = new ProcessState(Process.Method, Process.Phase, Process.Cycle, Process.SinceWeek,
                Process.StepIds, Process.Approved.Where(id => id != feature.Id));
        var ids = tasks.Select(t => t.Id).ToArray();
        _features[index] = new Feature(feature.Id, feature.Name, benefit, feature.TaskIds.Concat(ids));
        _findings[_findings.Count - 1] = new DevelopmentFinding(report.Kind, report.Week, report.Time,
            report.ReporterId, report.SourceTaskId, report.OrderIndex, choice, ids, report.Chart);
        return true;
    }

    internal bool RestoreFinding(FindingKind kind, long position, Guid reporter, FindingChoice choice, bool legacyChart)
    {
        if (!Enum.IsDefined(typeof(FindingKind), kind) || !IsNew(kind) || DecisionPending ||
            !_employees.Any(e => e.Id == reporter) || position < 0 || position > WeekClock.End) return false;
        var time = new WeekClock(position);
        DevelopmentTask source;
        if (kind == FindingKind.CopiedDate)
        {
            if (!NeedsDateCheck(new[] { "ux" })) return false;
            source = FeatureTask("ux");
            if (reporter != DateReporter(source)) return false;
        }
        else
        {
            source = Trigger(out var expected, out _);
            if (source == null || kind != expected || time.Hour < 10 || time.Hour == 13 ||
                WeekClock.At(time.Day, time.Hour).Position != position) return false;
        }
        Report(kind, time, reporter, source.Id, legacyChart);
        return choice == FindingChoice.Pending || TryResolveFinding(PendingFinding, choice);
    }

    internal bool ValidFindings(bool committed)
    {
        if (committed && PendingFinding != null) return false;
        var trigger = Trigger(out _, out int remaining);
        if (trigger != null && TeamHours(trigger, committed) >= remaining) return false;
        long last = 0;
        foreach (var item in _findings.Where(f => f.Week == CurrentWeek))
        {
            if (item.Time.Position < last || !committed && (item.Time.Position > Clock.Position ||
                item.Choice == FindingChoice.Pending && item.Time.Position != Clock.Position)) return false;
            last = item.Time.Position;
            if (item.Kind == FindingKind.CopiedDate)
            {
                if (Releases.Any(r => r.FeatureId == "ux" && r.Week == CurrentWeek &&
                    r.PublishedAt?.Position < last)) return false;
                continue;
            }
            var task = _tasks.Single(t => t.Id == item.SourceTaskId);
            var employee = _employees.Single(e => e.Id == item.ReporterId);
            int needed = item.Kind == FindingKind.MissingMonth ? 8 - _chartHours :
                (item.Kind == FindingKind.LongFunction ? 2 : 4) - (int)task.CompletedProgressHours;
            if (TeamHours(task, committed) < needed ||
                (committed ? GetAllocatedHours(employee, task) : SpentOn(employee, task)) == 0) return false;
        }
        return true;
    }
}
