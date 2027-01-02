using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>基本スキルや職種とは独立した、実際に使った技術の識別子。</summary>
public enum TechnologyId { React, NodeJs, PostgreSql, Firebase, MySql }

/// <summary>数値はこのゲームのシナリオ用。実際の製品の性能・コストではない。</summary>
public sealed class TechnologyStack
{
    public static readonly TechnologyStack Sql = new TechnologyStack("node-pg", "Node.js + PostgreSQL",
        TechnologyId.NodeJs, TechnologyId.PostgreSql, 1m, 1m, 48, 12);
    public static readonly TechnologyStack MySql = new TechnologyStack("node-mysql", "Node.js + MySQL",
        TechnologyId.NodeJs, TechnologyId.MySql, 1m, 1m, 48, 12);
    public static readonly TechnologyStack Firebase = new TechnologyStack("firebase", "Firebase",
        TechnologyId.Firebase, TechnologyId.Firebase, 1.2m, 0.8m, 32, 20);
    public static IReadOnlyList<TechnologyStack> All { get; } = Array.AsReadOnly(new[] { Sql, Firebase, MySql });
    public static TechnologyStack Find(string id) => All.FirstOrDefault(s => s.Id == id);

    public string Id { get; }
    public string Name { get; }
    public TechnologyId Backend { get; }
    public TechnologyId Database { get; }
    public decimal DevelopmentRate { get; }
    public decimal RecoveryRate { get; }
    public int MigrationHours { get; }
    public int MonitoringHours { get; }

    private TechnologyStack(string id, string name, TechnologyId backend, TechnologyId database,
        decimal development, decimal recovery, int migrationHours, int monitoringHours)
    {
        Id = id;
        Name = name;
        Backend = backend;
        Database = database;
        DevelopmentRate = development;
        RecoveryRate = recovery;
        MigrationHours = migrationHours;
        MonitoringHours = monitoringHours;
    }

    public TechnologyId? TechnologyFor(DevelopmentTask task)
    {
        if (task.Purpose == TaskPurpose.Recovery) return Backend;
        if (task.Purpose != TaskPurpose.Standard && task.Purpose != TaskPurpose.Contract) return null;
        switch (task.Type)
        {
            case TaskType.FrontendImplementation: return TechnologyId.React;
            case TaskType.BackendImplementation: return Backend;
            case TaskType.Database: return Database;
            default: return null;
        }
    }

    public decimal RateFor(DevelopmentTask task)
    {
        if (task.Purpose == TaskPurpose.Recovery) return RecoveryRate;
        var technology = TechnologyFor(task);
        return technology.HasValue && technology != TechnologyId.React ? DevelopmentRate : 1m;
    }
}

/// <summary>週初の習熟を使って全業務を評価し、技術別に実勤務を合計してから更新する。</summary>
public sealed class TechnologyPractice
{
    public const int StepHours = 40;
    public const int MaxHours = 160;
    public TechnologyId Technology { get; }
    public int Before { get; }
    public int After { get; }
    public int WorkedHours { get; }
    public static decimal Rate(int hours) => 1m + Math.Min(hours, MaxHours) / StepHours * 0.05m;

    private TechnologyPractice(TechnologyId technology, int before, int worked)
    {
        Technology = technology;
        Before = before;
        WorkedHours = worked;
        After = before + Math.Min(worked, MaxHours - before);
    }

    internal static IReadOnlyList<TechnologyPractice> Calculate(Employee employee, IReadOnlyList<TaskWeekResult> tasks)
        => tasks.SelectMany(t => t.Contributions)
            .Where(c => c.EmployeeId == employee.Id && c.Technology.HasValue && c.WorkedHours > 0)
            .GroupBy(c => c.Technology.Value)
            .OrderBy(g => g.Key)
            .Select(g => new TechnologyPractice(g.Key, employee.TechnologyHours(g.Key), g.Sum(c => c.WorkedHours)))
            .ToList().AsReadOnly();
}

public partial class GameSimulation
{
    internal int TechnologyStartWeek { get; private set; } = 1;
    internal HostingPlatform InitialPlatform { get; private set; } = HostingPlatform.Ec2;
    public Deployment CurrentDeployment { get; private set; } = Deployment.Find(HostingPlatform.Ec2.Id);
    public Deployment PlannedDeployment => Deployment.Find(Migration?.SourceId);
    public HostingPlatform Platform => CurrentDeployment.Platform;
    public TechnologyStack Stack => CurrentDeployment.Stack;
    public HostingPlatform MigrationTarget => PlannedDeployment?.Platform;
    public bool Monitoring { get; private set; }
    public DevelopmentTask Migration => _tasks.FirstOrDefault(t => t.Purpose == TaskPurpose.Migration && !t.IsCompleted);
    public DevelopmentTask MonitoringTask => _tasks.FirstOrDefault(t => t.Purpose == TaskPurpose.Monitoring && !t.IsCompleted);
    public bool CanChooseInitialStack => Definition != null && CurrentWeek == 1 && AllocatedHours == 0
        && Migration == null && MonitoringTask == null;

    internal void SetTechnologyForReplay(int week, HostingPlatform initial)
    {
        if (CurrentWeek != 1 || week < 1 || initial == null) throw new InvalidOperationException("構成の初期条件が不正です。");
        TechnologyStartWeek = week;
        InitialPlatform = initial;
        CurrentDeployment = Deployment.Find(initial.Id);
    }

    public bool TryChooseInitialStack(string id, out string reason) =>
        TryChooseInitialStack(id, HostingPlatform.DefaultFor(id)?.Id, out reason);

    private static bool MatchesStack(string id, HostingPlatform target, out string reason)
    {
        if (TechnologyStack.Find(id) == null) reason = "未定義の技術構成です。";
        else if (target == null) reason = "未定義の実行基盤です。";
        else if (target.Stack.Id != id) reason = $"{target.Name} には {target.Stack.Name} が必要です。";
        else reason = null;
        return reason == null;
    }

    /// <summary>第1週の割当前だけ、準備済みのアプリと基盤を一緒に選び直す。</summary>
    public bool TryChooseInitialStack(string id, string platformId, out string reason)
    {
        var target = HostingPlatform.Find(platformId);
        if (!CanChooseInitialStack) reason = "初期構成は第1週に、おしごとや監視の予定を入れる前に選んでね。";
        else if (MatchesStack(id, target, out reason))
        {
            InitialPlatform = target;
            CurrentDeployment = Deployment.Find(target.Id);
            reason = null;
            return true;
        }
        return false;
    }

    private string DefaultMigrationId(string id)
    {
        if (id == TechnologyStack.Firebase.Id) return HostingPlatform.Firebase.Id;
        if (id == TechnologyStack.Sql.Id || id == TechnologyStack.MySql.Id)
            return Platform == HostingPlatform.Firebase ? HostingPlatform.Ec2.Id : Platform.Id;
        return null;
    }

    private bool ResolveMigration(string id, string platformId, out Deployment target, out string reason)
    {
        var platform = HostingPlatform.Find(platformId);
        var stack = TechnologyStack.Find(id);
        bool redis = CurrentDeployment.Redis && platform != HostingPlatform.Firebase;
        if (!Deployment.TryCreate(platform, stack, redis, out target, out reason)) return false;
        target = CurrentDeployment.Configure(platform, stack, redis);
        return true;
    }

    public bool CanMigrate(string id, out string reason) => CanMigrate(id, DefaultMigrationId(id), out reason);

    public bool CanMigrate(string id, string platformId, out string reason) =>
        ResolveMigration(id, platformId, out var target, out reason) && CanDeploy(target, out reason);

    public bool CanDeploy(Deployment target, out string reason)
    {
        if (Definition == null || CurrentWeek < TechnologyStartWeek) reason = "技術構成を利用できません。";
        else if (target == null) reason = "移行先が不正です。";
        else if (CurrentWeek == 1) reason = "移行は第2週から追加できます。";
        else if (Migration != null) reason = "移行作業が進行中です。";
        else if (target == CurrentDeployment) reason = "現在の構成です。";
        else if (CurrentDeployment.Optimized && !target.Optimized)
            reason = "適用済みのクエリ最適化は維持してください。";
        else if (CurrentWeek < BillingStartWeek &&
            (CurrentDeployment.DatabaseBoost && !target.DatabaseBoost && target.Platform != HostingPlatform.Firebase ||
             CurrentDeployment.ApiCount > target.ApiCount && target.Platform == HostingPlatform.Fargate))
            reason = "旧版の計画では縮小できません。";
        else reason = null;
        return reason == null;
    }

    public bool TryMigrate(string id, out string reason) => TryMigrate(id, DefaultMigrationId(id), out reason);

    public bool TryMigrate(string id, string platformId, out string reason) =>
        ResolveMigration(id, platformId, out var target, out reason) && TryDeploy(target, out reason);

    /// <summary>変更全体を再検証して1件の移行にする。週末の確定までは現構成を維持する。</summary>
    public bool TryDeploy(Deployment target, out string reason)
    {
        if (!CanDeploy(target, out reason)) return false;
        var estimate = CurrentDeployment.EstimateTo(target);
        string title = target.Name + " へ移行";
        if (target.Platform == Platform)
        {
            string database = target.Stack == TechnologyStack.MySql ? "MySQL" : "PostgreSQL";
            string cache = target.Redis ? "Redisを追加" : "Redisを撤去";
            title = estimate.DatabaseHours == 0 ? cache : database + "へ移行" +
                (estimate.RedisHours > 0 ? "・" + cache : "");
        }
        if (estimate.ApiHours + estimate.BoostHours + estimate.QueryHours > 0)
        {
            var changes = new List<string>();
            if (estimate.PlatformHours + estimate.DatabaseHours + estimate.RedisHours > 0) changes.Add(title);
            if (estimate.ApiHours > 0) changes.Add($"APIを{target.ApiCount}台に" +
                (target.ApiCount > CurrentDeployment.ApiCount ? "増設" : "減設"));
            if (estimate.BoostHours > 0) changes.Add(target.DatabaseBoost ? "DBを増強" : "DB増強を解除");
            if (estimate.QueryHours > 0) changes.Add("クエリを最適化");
            title = string.Join("・", changes);
        }
        AddTask(new DevelopmentTask(NextId(), title, estimate.TotalHours,
            TaskType.Architecture, TaskPurpose.Migration, target.Id));
        return true;
    }

    public bool TryAddMonitoring(out string reason)
    {
        if (Definition == null || CurrentWeek < TechnologyStartWeek) reason = "監視を利用できません。";
        else if (Monitoring) reason = "監視は導入済みです。";
        else if (MonitoringTask != null) reason = "監視の導入が進行中です。";
        else
        {
            AddTask(new DevelopmentTask(NextId(), "API監視を導入", Stack.MonitoringHours,
                TaskType.Infrastructure, TaskPurpose.Monitoring, Stack.Id));
            reason = null;
            return true;
        }
        return false;
    }

    public int RemainingTechnicalHours(DevelopmentTask task) => RemainingFixedHours(task);

    public int RemainingFixedHours(DevelopmentTask task) => task.RequiredProgressHours
        - (int)task.CompletedProgressHours - (_allocations.TryGetValue(task, out var hours) ? hours.Values.Sum() : 0);
}
