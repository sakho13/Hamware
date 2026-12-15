using System;
using System.Collections.Generic;
using System.Linq;

public enum DeliveryAction : byte { None, Start, Defer, Reduce }
public enum DeliveryStatus { Open, OnTime, Overdue, Late }

/// <summary>計画画面と週報に渡す値。調査前の週報から確定工数は参照できない。</summary>
public sealed class DeliverySnapshot
{
    public int StartWeek { get; }
    public int ChangeWeek => StartWeek + 2;
    public int DueWeek { get; }
    public string Targets { get; }
    public int ResearchHours { get; }
    public int EstimateLow { get; }
    public int EstimateHigh { get; }
    public string ChangeName { get; }
    public int? ActualHours { get; }
    public decimal Remaining { get; }
    public DeliveryAction Decision { get; }
    public int DecisionWeek { get; }
    public DeliveryStatus Status { get; }

    internal DeliverySnapshot(DeliveryPlan plan, int week, IEnumerable<Feature> targets,
        IReadOnlyList<Release> releases, int research, DevelopmentTask change, decimal remaining)
    {
        StartWeek = plan.StartWeek;
        DueWeek = plan.DueWeek;
        Decision = plan.Decision;
        DecisionWeek = plan.DecisionWeek;
        ResearchHours = research;
        var (low, high) = plan.Estimate(research);
        EstimateLow = low;
        EstimateHigh = high;
        ChangeName = change?.Name;
        ActualHours = change?.RequiredProgressHours;
        Remaining = remaining;
        Targets = string.Join("、", targets.Select(f => f.Name));
        var published = targets.Select(f => releases.FirstOrDefault(r => r.FeatureId == f.Id)).ToList();
        Status = published.All(r => r != null)
            ? (published.Max(r => r.Week) <= DueWeek ? DeliveryStatus.OnTime : DeliveryStatus.Late)
            : (week > DueWeek ? DeliveryStatus.Overdue : DeliveryStatus.Open);
    }
}

/// <summary>2機能を対象とする一度の公開計画。独立した乱数列を開始時に1回だけ進める。</summary>
internal sealed class DeliveryPlan
{
    internal const string RuleId = "release-pair-v1";
    internal int StartWeek { get; }
    internal int ChangeWeek => StartWeek + 2;
    internal int DueWeek => StartWeek + GameSimulation.DeliveryWeeks - 1 +
        (Decision == DeliveryAction.Defer ? GameSimulation.ExtensionWeeks : 0);
    internal DeliveryAction Decision { get; private set; }
    internal int DecisionWeek { get; private set; }
    internal DevelopmentTask Research { get; }
    internal uint DrawState { get; }
    private readonly int _extra;

    internal DeliveryPlan(int start, uint seed, Guid researchId)
    {
        StartWeek = start;
        var random = new WeekRandom(seed ^ 0x524C5331u);
        _extra = 16 + 8 * (int)(5 * random.Draw());
        DrawState = random.State;
        Research = new DevelopmentTask(researchId, "追加仕様の調査", GameSimulation.ResearchLimit,
            TaskType.Planning, TaskPurpose.Research, RuleId);
    }

    internal (int, int) Estimate(int hours)
    {
        // 調査前は全候補。4hごとに隣接候補を絞る。端の候補でも必ず実値を含む。
        if (hours < 4) return (16, 48);
        int width = hours < GameSimulation.ResearchLimit ? 24 : 16;
        int low = Math.Max(16, Math.Min(48 - width, _extra - width / 2));
        return (low, low + width);
    }

    internal DevelopmentTask CreateChange(Guid id, Feature feature, bool business) =>
        new DevelopmentTask(id, business ? "仕様変更・権限の例外ルールを追加" : "仕様変更・グラフに前年同期比を追加",
            _extra, business ? TaskType.BackendImplementation : TaskType.FrontendImplementation,
            TaskPurpose.SpecificationChange, feature.Id);

    internal void Decide(DeliveryAction choice, int week)
    {
        Decision = choice;
        DecisionWeek = week;
    }
}

public partial class GameSimulation
{
    public const int DeliveryWeeks = 6;
    public const int ExtensionWeeks = 2;
    public const int ResearchLimit = 8;
    private DeliveryPlan _delivery;
    private DevelopmentTask _change;
    internal uint DeliveryDrawState => _delivery?.DrawState ?? 0;
    internal DevelopmentTask ResearchWork => _delivery?.Research;
    public DeliverySnapshot Delivery => DescribeDelivery(CurrentWeek, null, _change);
    public int ResearchAllocated => ResearchWork != null && _allocations.TryGetValue(ResearchWork, out var hours)
        ? hours.Values.Sum() : 0;
    public int ResearchAssigned(Employee employee) => GetAllocatedHours(employee, ResearchWork);

    internal DeliveryAction DeliveryActionAt(int week)
    {
        if (_delivery == null) return DeliveryAction.None;
        if (week == _delivery.StartWeek) return DeliveryAction.Start;
        return week == _delivery.DecisionWeek ? _delivery.Decision : DeliveryAction.None;
    }

    public bool CanPlanDelivery(DeliveryAction action, out string reason)
    {
        reason = null;
        if (Definition == null || _features.Count < 2) reason = "公開計画を設定できるプロダクトを選んでください。";
        else if (action == DeliveryAction.Start)
        {
            if (_delivery != null) reason = "公開計画はすでに設定済みです。";
            else if (CurrentWeek > int.MaxValue - DeliveryWeeks - ExtensionWeeks) reason = "期限を設定できません。";
        }
        else if (action != DeliveryAction.Defer && action != DeliveryAction.Reduce) reason = "不明な計画操作です。";
        else if (_delivery == null) reason = "先に公開計画を設定してください。";
        else if (_change == null) reason = $"W{_delivery.ChangeWeek} の仕様確定から変更できます。";
        else if (_delivery.Decision != DeliveryAction.None) reason = "公開計画を変更できるのは一度だけです。";
        else if (CurrentWeek > _delivery.DueWeek) reason = "期限を過ぎた計画は変更できません。";
        if (reason == null && _releases.Any(r => r.FeatureId == _features[1].Id))
            reason = $"{_features[1].Name} はすでに公開済みです。";
        return reason == null;
    }

    public bool TryPlanDelivery(DeliveryAction action, out string reason)
    {
        if (!CanPlanDelivery(action, out reason)) return false;
        if (action == DeliveryAction.Start)
        {
            var id = CampaignId(6, 1);
            if (AllWork.Any(t => t.Id == id)) { reason = "調査の作業IDが重複しています。"; return false; }
            _delivery = new DeliveryPlan(CurrentWeek, Seed, id);
        }
        else _delivery.Decide(action, CurrentWeek);
        return true;
    }

    public bool TrySetResearch(Employee employee, int hours, out string reason)
    {
        reason = null;
        if (_delivery == null || CurrentWeek != _delivery.StartWeek) reason = "調査は公開計画を設定した週に限ります。";
        else if (!_employees.Contains(employee)) reason = "在籍中の担当者を選んでください。";
        else
        {
            int previous = ResearchAssigned(employee);
            int max = ResearchLimit - ResearchAllocated + previous;
            if (hours < 0 || hours > max) reason = $"この担当者の調査時間は0〜{max}hで設定してください。";
            else if (hours - previous > employee.AvailableHours) reason = $"担当者の残り時間は{employee.AvailableHours}hです。";
            else return SetHoursCore(employee, ResearchWork, hours, out _);
        }
        return false;
    }

    // 前提を含む残作業を一度ずつ集計。確定前の週報には今回反映される進捗も含める。
    private DeliverySnapshot DescribeDelivery(int week, PreparedWeek prepared, DevelopmentTask change)
    {
        if (_delivery == null) return null;
        var targets = _features.Take(_delivery.Decision == DeliveryAction.Reduce ? 1 : 2).ToList();
        var required = new HashSet<Guid>(targets.SelectMany(f => f.TaskIds));
        var pending = new Stack<Guid>(required);
        while (pending.Count > 0)
            if (_prerequisites.TryGetValue(pending.Pop(), out var parents))
                foreach (var id in parents)
                    if (required.Add(id)) pending.Push(id);

        decimal Progress(DevelopmentTask task) =>
            prepared?.TaskResults.FirstOrDefault(r => r.TaskId == task.Id)?.ProgressAfter ?? task.CompletedProgressHours;
        decimal remaining = _tasks.Where(t => required.Contains(t.Id)).Sum(t => t.RequiredProgressHours - Progress(t));
        if (change != null && _change == null) remaining += change.RequiredProgressHours;
        return new DeliverySnapshot(_delivery, week, targets, Releases, (int)Progress(ResearchWork), change, remaining);
    }
}
