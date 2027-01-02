using System.Collections.Generic;
using System.Linq;

/// <summary>登録・週内の計画・週次の確定を管理する入口。計算と状態更新は各ドメインへ委譲する。</summary>
public partial class GameSimulation
{
    private readonly List<DevelopmentTask> _tasks = new List<DevelopmentTask>();
    private readonly List<Employee> _employees = new List<Employee>();
    private readonly List<WeekResult> _history = new List<WeekResult>();
    private readonly Dictionary<DevelopmentTask, Dictionary<Employee, int>> _allocations =
        new Dictionary<DevelopmentTask, Dictionary<Employee, int>>();
    private readonly WeekProcessor _weekProcessor = new WeekProcessor();

    /// <summary>このシミュレーションが所有するプロダクト。任意の状態更新は公開しない。</summary>
    public ProductState Product { get; }
    /// <summary>これから計画・確定する週番号。1ターンは1週間。</summary>
    public int CurrentWeek { get; private set; } = 1;
    public MilestoneAlbum Milestones { get; private set; } = MilestoneAlbum.Empty;

    // v1の過去週には成長を遡及させない。再生開始前にだけ設定する。
    internal int GrowthStartWeek { get; private set; } = 1;

    internal void SetGrowthStartForReplay(int week)
    {
        if (CurrentWeek != 1 || week < 1) throw new System.InvalidOperationException("成長開始週が不正です。");
        GrowthStartWeek = week;
    }

    /// <summary>全社員の当週の残り実勤務時間。</summary>
    public int AvailableHours => _employees.Sum(e => e.AvailableHours);
    /// <summary>当週の割当済み実勤務時間。補正後の進捗とは異なる。</summary>
    public int AllocatedHours => _allocations.Values.SelectMany(d => d.Values).Sum();
    /// <summary>在籍社員の週あたり勤務時間の上限合計。</summary>
    public int TotalWeeklyHours => _employees.Sum(e => e.Schedule.Capacity);

    public bool TrySetSchedule(Employee employee, int overtimeLimit, int leaveHours, out string reason)
    {
        if (employee == null || !_employees.Contains(employee))
        {
            reason = "今週のチームからなかまを選んでね。";
            return false;
        }
        return employee.TrySetSchedule(overtimeLimit, leaveHours, out reason);
    }
    /// <summary>登録順のタスク一覧。コレクションへの追加・削除はできない。</summary>
    public IReadOnlyList<DevelopmentTask> Tasks { get; }
    /// <summary>登録順の社員一覧。コレクションへの追加・削除はできない。</summary>
    public IReadOnlyList<Employee> Employees { get; }
    /// <summary>確定順の不変レポート。失敗した週は追加しない。</summary>
    public IReadOnlyList<WeekResult> History { get; }
    /// <summary>最後に確定した週の結果。初回確定前はnull。</summary>
    public WeekResult LastWeekResult => _history.Count == 0 ? null : _history[_history.Count - 1];

    /// <exception cref="System.ArgumentOutOfRangeException">初期負債または品質が0〜100の範囲外の場合。</exception>
    public GameSimulation(decimal initialTechnicalDebt = ProductState.DefaultTechnicalDebt,
        decimal initialQuality = ProductState.DefaultQuality)
    {
        Product = new ProductState(initialTechnicalDebt, initialQuality);
        Tasks = _tasks.AsReadOnly();
        Employees = _employees.AsReadOnly();
        History = _history.AsReadOnly();
    }

    /// <summary>タスクを登録する。null・同一インスタンスの再登録は無視し、同名の別インスタンスは許可する。</summary>
    public void AddTask(DevelopmentTask task)
    {
        if (task == null || _tasks.Contains(task)) return;
        if (AllWork.Any(t => t.Id == task.Id))
            throw new System.ArgumentException("タスクIDが重複しています。", nameof(task));
        _tasks.Add(task);
        if (task.Purpose == TaskPurpose.Improvement || task.IsTechnicalWork)
            _improvements.Add(new ImprovementOrder(CurrentWeek, task));
    }

    /// <summary>社員を登録する。null・同一インスタンスの再登録は無視する。</summary>
    public void AddEmployee(Employee employee)
    {
        if (employee == null || _employees.Contains(employee)) return;
        if (_employees.Any(e => e.Id == employee.Id))
            throw new System.ArgumentException("社員IDが重複しています。", nameof(employee));
        _employees.Add(employee);
    }

    /// <summary>取得時点の割当のコピー。後の編集・週送りでも変わらない。</summary>
    public IReadOnlyList<AllocationSnapshot> GetAllocations()
    {
        var result = new List<AllocationSnapshot>();
        foreach (var task in AllWork)
        {
            if (!_allocations.TryGetValue(task, out var hours)) continue;
            foreach (var employee in _employees)
                if (hours.TryGetValue(employee, out var value))
                    result.Add(new AllocationSnapshot(employee, task, value, SpentOn(employee, task)));
        }
        return result.AsReadOnly();
    }

    /// <summary>指定ペアの当週の合計実勤務時間。割当がない場合は0。</summary>
    public int GetAllocatedHours(Employee employee, DevelopmentTask task)
    {
        return employee != null && task != null &&
            _allocations.TryGetValue(task, out var employees) && employees.TryGetValue(employee, out var hours)
            ? hours : 0;
    }

    /// <summary>既存API。実勤務を加算する。0以下の追加は拒否する。</summary>
    public bool TryAllocateHours(Employee employee, DevelopmentTask task, int hours)
        => TryAllocateHours(employee, task, hours, out _);

    /// <summary>正の実勤務時間を追加する。未登録・完了済み・残時間超過は理由付きで拒否し、状態を変えない。</summary>
    public bool TryAllocateHours(Employee employee, DevelopmentTask task, int hours, out AllocationFailure failure)
    {
        failure = ValidateTarget(employee, task, hours);
        if (failure == AllocationFailure.None && hours == 0) failure = AllocationFailure.InvalidHours;
        if (failure != AllocationFailure.None) return false;
        if (hours > employee.AvailableHours)
        {
            failure = AllocationFailure.InsufficientHours;
            return false;
        }
        return TrySetAllocatedHours(employee, task, GetAllocatedHours(employee, task) + hours, out failure);
    }

    /// <summary>指定ペアの当週の合計時間を設定する。0で取消。過去の週は変更しない。</summary>
    public bool TrySetAllocatedHours(Employee employee, DevelopmentTask task, int hours)
        => TrySetAllocatedHours(employee, task, hours, out _);

    /// <summary>当週の割当を指定量へ変更する。0は取消。検証失敗では何も変更しない。</summary>
    public bool TrySetAllocatedHours(Employee employee, DevelopmentTask task, int hours, out AllocationFailure failure)
    {
        failure = ValidateTarget(employee, task, hours);
        if (failure != AllocationFailure.None) return false;
        return SetHoursCore(employee, task, hours, out failure);
    }

    /// <summary>これからの予定だけを変更する。0でもすでに使った時間は残す。</summary>
    public bool TrySetPendingHours(Employee employee, DevelopmentTask task, int hours, out AllocationFailure failure)
    {
        failure = ValidateTarget(employee, task, hours);
        if (failure != AllocationFailure.None) return false;
        return SetPendingCore(employee, task, hours, out failure);
    }

    private bool SetPendingCore(Employee employee, DevelopmentTask task, int hours, out AllocationFailure failure)
    {
        int spent = SpentOn(employee, task);
        if (hours < 0 || hours > int.MaxValue - spent)
        {
            failure = AllocationFailure.InvalidHours;
            return false;
        }
        return SetHoursCore(employee, task, spent + hours, out failure);
    }

    private bool SetHoursCore(Employee employee, DevelopmentTask task, int hours, out AllocationFailure failure)
    {
        failure = AllocationFailure.None;
        int previous = GetAllocatedHours(employee, task);
        if (hours < SpentOn(employee, task))
        {
            failure = AllocationFailure.InvalidHours;
            return false;
        }
        int delta = hours - previous;
        if (task.UsesFixedHours && delta > RemainingFixedHours(task))
        {
            failure = task.Purpose == TaskPurpose.Process
                ? AllocationFailure.ExceedsProcessWork : AllocationFailure.ExceedsTechnicalWork;
            return false;
        }
        if (delta > employee.AvailableHours)
        {
            failure = AllocationFailure.InsufficientHours;
            return false;
        }
        if (delta == 0) return true;
        if (delta > 0)
        {
            if (!employee.TryConsumeHours(delta))
            {
                failure = AllocationFailure.InsufficientHours;
                return false;
            }
        }
        else employee.ReturnAllocatedHours(-delta);

        if (hours == 0)
        {
            _allocations[task].Remove(employee);
            if (_allocations[task].Count == 0) _allocations.Remove(task);
        }
        else
        {
            if (!_allocations.TryGetValue(task, out var perEmployee))
            {
                perEmployee = new Dictionary<Employee, int>();
                _allocations.Add(task, perEmployee);
            }
            perEmployee[employee] = hours;
        }
        return true;
    }

    private AllocationFailure ValidateTarget(Employee employee, DevelopmentTask task, int hours)
    {
        if (employee == null) return AllocationFailure.MissingEmployee;
        if (task == null) return AllocationFailure.MissingTask;
        if (hours < 0) return AllocationFailure.InvalidHours;
        if (!_employees.Contains(employee)) return AllocationFailure.UnregisteredEmployee;
        if (!_tasks.Contains(task)) return AllocationFailure.UnregisteredTask;
        if (task.IsCompleted) return AllocationFailure.CompletedTask;
        if (GetBlockers(task).Count != 0) return AllocationFailure.UnmetPrerequisite;
        if (ProcessBlocker(task) != null) return AllocationFailure.ProcessBlocked;
        return AllocationFailure.None;
    }

    /// <summary>
    /// 1. 次週番号・全割当を検証し、更新前のスキル・疲労・負債で計算する。
    /// 2. 各ドメインが計算した確定値で不変レポートを確保する。ここまでは状態を変えない。
    /// 3. 全変更を検証してから進捗、合算完了効果、社員の疲労・時間を確定する。
    /// 4. 割当をクリアし、週番号・履歴を更新する。新しい疲労・負債は翌週から効く。
    /// 単一スレッドで呼び出す。レポートには表示用の丸めを適用しない。
    /// </summary>
    /// <exception cref="System.OverflowException">週番号または計算結果が数値の範囲を超える場合。確定前に失敗する。</exception>
    /// <exception cref="System.InvalidOperationException">計算から確定の間に状態が変更された場合。確定前に失敗する。</exception>
    public WeekResult AdvanceWeek()
    {
        if (DecisionPending || CsvPlanned || FindingPlanned())
            throw new System.InvalidOperationException("先に開発中の報告を確認してください。");
        if (Booking?.Week == CurrentWeek || DeadlinePending)
            throw new System.InvalidOperationException("先に今週の公開予約と期限を確認してください。");
        int nextWeek = checked(CurrentWeek + 1);
        var joining = PrepareNewEmployees();
        var activeStack = Definition != null && CurrentWeek >= TechnologyStartWeek ? Stack : null;
        var prepared = PrepareWork(activeStack);
        var nextReview = NewReview(nextWeek);

        // 抽選はコピー上で行う。障害・問い合わせ・週報を全て準備できた時だけ先へ進める。
        var random = new WeekRandom(RandomState, DrawOverride);
        var additions = new List<DevelopmentTask>();
        var incidents = IncidentRules.Prepare(this, prepared, random, additions);
        var load = WeeklyServiceLoad();
        var customers = CustomerRules.Prepare(this, prepared, incidents, random, additions, load);
        var process = PrepareProcess(prepared, additions);
        var feedback = CustomerRules.ProcessFeedback(this, prepared, customers);
        var change = PrepareChange(prepared, additions, process.Phase);
        var deals = Deals.Select(d => d.After(prepared, CurrentWeek)).ToList().AsReadOnly();
        var target = Change == null ? change?.Target() : null;
        ValidateNewTasks(additions);
        var migration = prepared.TaskResults.SingleOrDefault(t => t.Purpose == TaskPurpose.Migration && t.CompletedThisWeek);
        var nextDeployment = migration == null ? CurrentDeployment : Deployment.Find(migration.SourceId)
            ?? throw new System.InvalidOperationException("移行先が不正です。");
        bool nextMonitoring = Monitoring || prepared.TaskResults.Any(t => t.Purpose == TaskPurpose.Monitoring && t.CompletedThisWeek);
        var infrastructure = CurrentWeek >= BillingStartWeek && load?.Metrics != null
            ? new InfrastructureCost(CurrentDeployment, Monitoring, load.Metrics.BillableUnits(ServiceMetrics.End))
            : null;
        var result = new WeekResult(CurrentWeek, prepared.EmployeeResults, prepared.TaskResults,
            prepared.ProductResult, Releases.Where(r => r.Week == CurrentWeek), incidents, customers,
            activeStack == null ? null : CurrentDeployment, activeStack == null ? null : nextDeployment,
            Monitoring, nextMonitoring, load, infrastructure,
            change, deals, prepared.Ai, Process, process, feedback,
            CsvEvent?.Week == CurrentWeek ? CsvEvent : null,
            _findings.Where(f => f.Week == CurrentWeek || prepared.TaskResults.Any(t => f.RequiredTasks.Contains(t.TaskId))));

        var milestones = Milestones.After(result);

        prepared.Commit();
        Milestones = milestones;
        AiCredits = prepared.Ai.CreditsAfter;
        PendingReview = prepared.Ai.PendingAfter;
        CurrentAi = AiPlan.Off;
        _review = nextReview;
        CurrentDeployment = nextDeployment;
        Monitoring = nextMonitoring;
        _tasks.AddRange(additions);
        if (target != null) _features.Add(target);
        Change = change;
        Process = process;
        Deals = deals;
        // 当週の社員別実績を確定した後で、次週の社員一覧にだけ加える。
        _employees.AddRange(joining);
        Incidents = incidents;
        Customers = customers;
        RandomState = random.State;
        if (_csvApi != null && _csvPastHours < CsvDiscovery.Threshold) _csvPastHours = CsvHours(true);
        CountChartHours();
        _allocations.Clear();
        _spent.Clear();
        CurrentWeek = nextWeek;
        MorningSales = 0;
        Clock = default;
        _deferredDeadline = false;
        _history.Add(result);
        return result;
    }
}
