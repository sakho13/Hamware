using System;

/// <summary>
/// 確定した週の復旧作業と、次週の計画で扱う障害の不変スナップショット。
/// 復旧を記録した週は参照先を残し、翌週の確定で新しい状態に切り替える。
/// </summary>
public sealed class IncidentState
{
    public static IncidentState Empty { get; } = new IncidentState(0m);

    /// <summary>公開済みの場合の品質由来の発生確率。対応中・復旧週は抽選しない。</summary>
    public decimal Risk { get; }
    public string Id { get; }
    public string FeatureId { get; }
    public string Source { get; }
    public Guid TaskId { get; }
    public bool Active => TaskId != Guid.Empty && !Recovered;
    public bool Started { get; }
    public bool Recovered { get; }
    /// <summary>発生した障害に対して初めて工数を割り当てられる週。</summary>
    public int StartedWeek { get; }
    /// <summary>今回確定した週に復旧へ割り当てた実勤務工数。初回提示時は0。</summary>
    public int WorkedHours { get; }

    internal IncidentState(decimal risk)
    {
        Risk = risk;
    }

    internal IncidentState(decimal risk, int startedWeek, Release release, DevelopmentTask task) : this(risk)
    {
        Id = task.SourceId;
        FeatureId = release.FeatureId;
        Source = release.Name + "のAPIエラー";
        TaskId = task.Id;
        Started = true;
        StartedWeek = startedWeek;
    }

    internal IncidentState(decimal risk, IncidentState previous, TaskWeekResult work) : this(risk)
    {
        Id = previous.Id;
        FeatureId = previous.FeatureId;
        Source = previous.Source;
        TaskId = previous.TaskId;
        StartedWeek = previous.StartedWeek;
        WorkedHours = checked((int)(work?.WorkedHours ?? 0L));
        Recovered = work?.CompletedThisWeek == true;
    }
}
