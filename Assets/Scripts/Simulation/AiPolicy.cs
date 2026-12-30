using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>1週単位のゲーム内プラン。Id は保存用の固定値。</summary>
public sealed class AiPlan
{
    public static readonly AiPlan Off = new AiPlan(0, "AIなし", 0, 1m, 0m);
    public static readonly AiPlan Assist = new AiPlan(1, "補助", 2, 1.2m, 0.2m);
    public static readonly AiPlan Agent = new AiPlan(2, "エージェント", 5, 1.6m, 0.5m);
    public static IReadOnlyList<AiPlan> All { get; } = Array.AsReadOnly(new[] { Off, Assist, Agent });
    public byte Id { get; }
    public string Name { get; }
    public int Cost { get; }
    public decimal Speed { get; }
    public decimal Exposure { get; }

    private AiPlan(byte id, string name, int cost, decimal speed, decimal exposure)
    {
        Id = id;
        Name = name;
        Cost = cost;
        Speed = speed;
        Exposure = exposure;
    }

    public static bool Supports(DevelopmentTask task) =>
        (task.Purpose == TaskPurpose.Standard || task.Purpose == TaskPurpose.Contract) &&
        (task.Type == TaskType.FrontendImplementation || task.Type == TaskType.BackendImplementation);
}

/// <summary>計画中の見込みと確定結果に共通の計算。レビューの余りは翌週に回さない。</summary>
public sealed class AiWeek
{
    public const int MaxCredits = 6;
    public const int Refill = 1;
    public const int ReviewLimit = 24;
    public AiPlan Plan { get; }
    public int CreditsBefore { get; }
    public int CreditsAfter => Math.Min(MaxCredits, CreditsBefore - Plan.Cost + Refill);
    public decimal PendingBefore { get; }
    public decimal Added { get; }
    public decimal Reviewed { get; }
    public decimal PendingAfter => PendingBefore + Added - Reviewed;
    public decimal QualityChange => Added > Reviewed ? -0.25m * (Added - Reviewed) : 0m;
    public decimal NextExtraRisk => ExtraRisk(PendingAfter);
    public static decimal ExtraRisk(decimal points) => Math.Min(0.30m, points * 0.01m);

    internal AiWeek(AiPlan plan, int credits, decimal pending, IReadOnlyList<TaskWeekResult> tasks)
    {
        if (credits < plan.Cost) throw new InvalidOperationException("AI予算が不足しています。");
        Plan = plan;
        CreditsBefore = credits;
        PendingBefore = pending;
        decimal capacity = 0m;
        foreach (var task in tasks)
        {
            if (task.Purpose == TaskPurpose.AiReview) capacity += task.AppliedProgress;
            if (task.CalculatedProgress <= 0m || plan == AiPlan.Off) continue;
            // 完了時の余剰進捗を除き、複数人の実装時間にそれぞれの習熟差を反映する。
            decimal weighted = task.Contributions.Where(c => c.AiMultiplier > 1m)
                .Sum(c => c.WorkedHours * (2m - c.SkillMultiplier));
            Added += decimal.Round(weighted * plan.Exposure * (task.AppliedProgress / task.CalculatedProgress), 2);
        }
        Reviewed = Math.Min(Added + pending, capacity);
    }
}

public partial class GameSimulation
{
    private DevelopmentTask _review;
    public AiPlan CurrentAi { get; private set; } = AiPlan.Off;
    public int AiCredits { get; private set; } = AiWeek.MaxCredits;
    public decimal PendingReview { get; private set; }
    public bool CanReview => CurrentAi != AiPlan.Off || PendingReview > 0m;

    private DevelopmentTask NewReview(int week) => Definition == null ? null :
        new DevelopmentTask(CampaignId(7, week), "AIコードレビュー", AiWeek.ReviewLimit,
            TaskType.Testing, TaskPurpose.AiReview, "ai-review");

    public int ReviewHours(Employee employee = null) =>
        _review == null || !_allocations.TryGetValue(_review, out var assigned) ? 0 :
        employee == null ? assigned.Values.Sum() : GetAllocatedHours(employee, _review);

    public bool CanSetAiPlan(int id, out string reason)
    {
        var plan = AiPlan.All.FirstOrDefault(p => p.Id == id);
        reason = null;
        if (Definition == null || plan == null) reason = "AI方針を選択できません。";
        else if (plan != CurrentAi && _spent.Count != 0)
            reason = "今週のおしごとが始まったよ。AI方針は来週また選んでね。";
        else if (plan.Cost > AiCredits) reason = $"予算が{plan.Cost - AiCredits}不足しています。";
        else if (plan == AiPlan.Off && PendingReview == 0m && ReviewHours() > 0)
            reason = "先にレビューを取り消してください。";
        return reason == null;
    }

    public bool TrySetAiPlan(int id, out string reason)
    {
        if (!CanSetAiPlan(id, out reason)) return false;
        CurrentAi = AiPlan.All.Single(p => p.Id == id);
        return true;
    }

    public bool TrySetReviewHours(Employee employee, int hours, out string reason)
    {
        reason = null;
        if (!_employees.Contains(employee)) reason = "担当するなかまを選んでね。";
        else if (!CanReview || _review == null) reason = "AIの利用予定と持ち越した未確認分がありません。";
        else if (hours < 0) reason = "レビュー時間は0以上で指定してください。";
        else if (!SetPendingCore(employee, _review, hours, out _))
            reason = $"{employee.Name}の残り時間は{employee.AvailableHours}hだよ。";
        return reason == null;
    }

    private PreparedWeek PrepareWork(TechnologyStack stack) =>
        _weekProcessor.Prepare(_allocations, Product, AllWork.ToList(), _employees,
            awardExperience: CurrentWeek >= GrowthStartWeek, stack: stack,
            plan: CurrentAi, credits: AiCredits, pending: PendingReview,
            decisionDebt: _findings.Where(f => f.Week == CurrentWeek).Sum(f => f.DebtChange));

    // 未調査の追加要望の実工数を完了上限から逆算できないようにする。
    public AiWeek PreviewAi() => Change != null && !Change.Known && _allocations.Keys.Any(t => t.Id == Change.TaskId)
        ? null : PrepareWork(Stack).Ai;
}
