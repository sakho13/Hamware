using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>確定した一週間の値のコピー。ドメインオブジェクトへの可変参照を持たない。</summary>
public sealed class WeekResult
{
    public int Week { get; }
    public IReadOnlyList<EmployeeWeekResult> Employees { get; }
    public IReadOnlyList<TaskWeekResult> Tasks { get; }
    public ProductWeekResult Product { get; }
    public IEnumerable<TaskWeekResult> Hires =>
        Tasks.Where(t => t.Purpose == TaskPurpose.Hiring && t.CompletedThisWeek);
    public long WorkedHours { get; }
    public decimal AppliedProgress { get; }

    /// <summary>計画中に確定した当週の公開。障害・顧客は次週開始時点の状態。</summary>
    public IReadOnlyList<Release> Releases { get; }
    public IncidentState Incidents { get; }
    public CustomerState Customers { get; }
    public Deployment CurrentDeployment { get; }
    public Deployment NextDeployment { get; }
    public HostingPlatform Platform => CurrentDeployment?.Platform;
    public HostingPlatform NextPlatform => NextDeployment?.Platform;
    public TechnologyStack Stack => CurrentDeployment?.Stack;
    public TechnologyStack NextStack => NextDeployment?.Stack;
    public ServiceLoad Load { get; }
    public InfrastructureCost Infrastructure { get; }
    public bool Monitoring { get; }
    public bool NextMonitoring { get; }
    public IReadOnlyList<SalesDeal> Deals { get; }
    public ProcessState Process { get; }
    public ProcessState NextProcess { get; }
    public string Feedback { get; }
    public CsvDiscovery CsvEvent { get; }
    public IReadOnlyList<DevelopmentFinding> Findings { get; }
    public AiWeek Ai { get; }
    public ChangeRequest Change { get; }

    internal WeekResult(int week, IEnumerable<EmployeeWeekResult> employees,
        IEnumerable<TaskWeekResult> tasks, ProductWeekResult product,
        IEnumerable<Release> releases, IncidentState incidents, CustomerState customers,
        Deployment deployment, Deployment nextDeployment, bool monitoring, bool nextMonitoring, ServiceLoad load,
        InfrastructureCost infrastructure, ChangeRequest change,
        IReadOnlyList<SalesDeal> deals, AiWeek ai, ProcessState process, ProcessState nextProcess, string feedback, CsvDiscovery csvEvent = null,
        IEnumerable<DevelopmentFinding> findings = null)
    {
        Releases = releases.ToList().AsReadOnly();
        Incidents = incidents;
        Customers = customers;
        CurrentDeployment = deployment;
        NextDeployment = nextDeployment;
        Load = load;
        Infrastructure = infrastructure;
        Monitoring = monitoring;
        NextMonitoring = nextMonitoring;
        Change = change;
        Deals = deals;
        Ai = ai;
        Process = process;
        NextProcess = nextProcess;
        Feedback = feedback;
        CsvEvent = csvEvent;
        Findings = (findings ?? System.Array.Empty<DevelopmentFinding>()).ToList().AsReadOnly();
        Week = week;
        Employees = employees.ToList().AsReadOnly();
        Tasks = tasks.ToList().AsReadOnly();
        Product = product;
        WorkedHours = Employees.Sum(e => (long)e.WorkedHours);
        AppliedProgress = Tasks.Sum(t => t.AppliedProgress);
    }
}

public sealed class EmployeeWeekResult
{
    public Guid EmployeeId { get; }
    public string Name { get; }
    public int WorkedHours { get; }
    public WeeklySchedule Schedule { get; }
    public int OvertimeHours => Schedule.OvertimeWorked(WorkedHours);
    public int RegularWorkedHours => WorkedHours - OvertimeHours;
    public decimal FatigueBefore { get; }
    public decimal FatigueAfter { get; }
    public IReadOnlyList<SkillGrowth> Growth { get; }
    public IReadOnlyList<TechnologyPractice> Practice { get; }

    internal EmployeeWeekResult(Guid employeeId, string name, WeeklySchedule schedule, int workedHours, decimal fatigueBefore,
        decimal fatigueAfter, IReadOnlyList<SkillGrowth> growth, IReadOnlyList<TechnologyPractice> practice)
    {
        EmployeeId = employeeId;
        Name = name;
        Schedule = schedule;
        WorkedHours = workedHours;
        FatigueBefore = fatigueBefore;
        FatigueAfter = fatigueAfter;
        Growth = growth;
        Practice = practice;
    }
}

public sealed class WorkContribution
{
    public Guid EmployeeId { get; }
    public string EmployeeName { get; }
    public int WorkedHours { get; }
    public decimal SkillMultiplier { get; }
    public decimal FatigueMultiplier { get; }
    public decimal DebtMultiplier { get; }
    public TechnologyId? Technology { get; }
    public decimal AiMultiplier { get; } = 1m;
    public decimal StackMultiplier { get; } = 1m;
    public decimal PracticeMultiplier { get; } = 1m;
    public decimal CalculatedProgress { get; }
    internal WorkContribution(Employee employee, TaskSkillProfile profile, int hours, decimal debtMultiplier, bool fixedTime = false,
        TechnologyId? technology = null, decimal stackMultiplier = 1m, decimal aiMultiplier = 1m)
    {
        if (employee == null) throw new ArgumentNullException(nameof(employee));
        if (hours < 0) throw new ArgumentOutOfRangeException(nameof(hours));
        var calculator = new ProductivityCalculator();
        EmployeeId = employee.Id;
        EmployeeName = employee.Name;
        WorkedHours = hours;
        // 採用・移行・監視は実時間で終了する。担当者の疲労と経験値は通常どおり計算する。
        if (fixedTime)
        {
            SkillMultiplier = FatigueMultiplier = DebtMultiplier = 1m;
            CalculatedProgress = hours;
            return;
        }
        SkillMultiplier = calculator.CalculateSkillMultiplier(employee, profile);
        FatigueMultiplier = FatigueCalculator.CalculateProductivityMultiplier(employee.Fatigue);
        DebtMultiplier = debtMultiplier;
        Technology = technology;
        StackMultiplier = stackMultiplier;
        AiMultiplier = aiMultiplier;
        if (technology.HasValue) PracticeMultiplier = TechnologyPractice.Rate(employee.TechnologyHours(technology.Value));
        CalculatedProgress = calculator.CalculateProgress(employee, profile, hours) * debtMultiplier
            * StackMultiplier * PracticeMultiplier * AiMultiplier;
    }
}

public sealed class TaskWeekResult
{
    public Guid TaskId { get; }
    public string Name { get; }
    public TaskType Type { get; }
    public TaskPurpose Purpose { get; }
    public string SourceId { get; }
    public int RequiredProgress { get; }
    public decimal ProgressBefore { get; }
    public decimal ProgressAfter { get; }
    public decimal CalculatedProgress { get; }
    public decimal AppliedProgress { get; }
    public decimal DiscardedProgress => CalculatedProgress - AppliedProgress;
    public bool CompletedThisWeek { get; }
    public long WorkedHours { get; }
    public decimal TechnicalDebtChange { get; }
    public decimal QualityChange { get; }
    public IReadOnlyList<WorkContribution> Contributions { get; }

    internal TaskWeekResult(DevelopmentTask task, IReadOnlyList<WorkContribution> contributions,
        decimal calculatedProgress, DevelopmentTask.ProgressChange change, decimal debtChange, decimal qualityChange)
    {
        TaskId = task.Id;
        Name = task.Name;
        Type = task.Type;
        Purpose = task.Purpose;
        SourceId = task.SourceId;
        RequiredProgress = task.RequiredProgressHours;
        ProgressBefore = change.Before;
        ProgressAfter = change.After;
        Contributions = contributions.ToList().AsReadOnly();
        WorkedHours = Contributions.Sum(c => (long)c.WorkedHours);
        CalculatedProgress = calculatedProgress;
        AppliedProgress = change.Applied;
        CompletedThisWeek = change.CompletedThisWeek;
        TechnicalDebtChange = debtChange;
        QualityChange = qualityChange;
    }
}

public sealed class ProductWeekResult
{
    public decimal TechnicalDebtBefore { get; }
    public decimal TechnicalDebtAfter { get; }
    public decimal QualityBefore { get; }
    public decimal QualityAfter { get; }
    public decimal RequestedTechnicalDebtChange { get; }
    public decimal RequestedQualityChange { get; }
    public decimal AppliedTechnicalDebtChange => TechnicalDebtAfter - TechnicalDebtBefore;
    public decimal AppliedQualityChange => QualityAfter - QualityBefore;

    internal ProductWeekResult(decimal debtBefore, decimal qualityBefore, decimal debtAfter, decimal qualityAfter,
        decimal debtChange, decimal qualityChange)
    {
        TechnicalDebtBefore = debtBefore;
        QualityBefore = qualityBefore;
        RequestedTechnicalDebtChange = debtChange;
        RequestedQualityChange = qualityChange;
        TechnicalDebtAfter = debtAfter;
        QualityAfter = qualityAfter;
    }
}
