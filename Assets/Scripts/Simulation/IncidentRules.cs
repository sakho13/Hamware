using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

/// <summary>公開済みプロダクトの障害を週末に判定する。ゲーム本体の変更は確定処理へ委ねる。</summary>
internal static class IncidentRules
{
    private const decimal MinimumRisk = 0.02m;
    private const decimal RiskPerMissingPoint = 0.003m;
    private const int RecoveryHours = 16;

    internal static decimal Probability(decimal quality)
    {
        if (quality < ProductState.MinValue || quality > ProductState.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(quality));

        return MinimumRisk + (ProductState.MaxValue - quality) * RiskPerMissingPoint;
    }

    /// <summary>
    /// 未公開なら抽選しない。発生中なら同じ復旧タスクを追跡し、復旧した週も再抽選しない。
    /// 抽選と追加候補はこの週専用の作業領域に限り、後続処理が失敗しても破棄できる。
    /// </summary>
    internal static IncidentState Prepare(GameSimulation game, PreparedWeek week,
        WeekRandom random, List<DevelopmentTask> additions)
    {
        if (game.Releases.Count == 0) return IncidentState.Empty;

        decimal baseRisk = Probability(week.ProductResult.QualityAfter);
        decimal risk = baseRisk + AiWeek.ExtraRisk(week.Ai.PendingBefore);
        var previous = game.Incidents;
        if (previous.Active)
        {
            var work = week.TaskResults.SingleOrDefault(t => t.TaskId == previous.TaskId);
            return new IncidentState(risk, previous, work);
        }

        decimal draw = random.Draw();
        if (draw >= risk) return new IncidentState(risk);

        int startedWeek = checked(game.CurrentWeek + 1);
        var release = game.Releases[game.Releases.Count - 1];
        string id = "incident-" + startedWeek.ToString(CultureInfo.InvariantCulture);
        var task = new DevelopmentTask(game.NextId(additions.Count), release.Name + "のAPI復旧",
            RecoveryHours, TaskType.BackendImplementation, TaskPurpose.Recovery, id);
        additions.Add(task);
        return new IncidentState(risk, startedWeek, release, task, draw >= baseRisk);
    }
}
