using System;

/// <summary>
/// 確定した週の復旧作業と、次週の計画で扱う障害の不変スナップショット。
/// 復旧を記録した週は参照先を残し、翌週の確定で新しい状態に切り替える。
/// </summary>
public sealed class IncidentState
{
    public static IncidentState Empty { get; } = new IncidentState(0m);

    /// <summary>公開済みの場合の品質と前週までの未確認点による発生確率。対応中・復旧週は抽選しない。</summary>
    public decimal Risk { get; }
    public string Id { get; }
    public string FeatureId { get; }
    public string Source { get; }
    public Guid TaskId { get; }
    public bool Active => TaskId != Guid.Empty && !Recovered;
    public bool Started { get; }
    /// <summary>AIの未確認分による上乗せ範囲で発生した障害。復旧週まで保持。</summary>
    public bool AiRelated { get; }
    public bool Recovered { get; }
    /// <summary>発生した障害に対して初めて工数を割り当てられる週。</summary>
    public int StartedWeek { get; }
    /// <summary>今回確定した週に復旧へ割り当てた実勤務工数。初回提示時は0。</summary>
    public int WorkedHours { get; }

    /// <summary>同じ障害の診断情報。原因は発生週から決め、監視の有無では抽選や復旧量を変えない。</summary>
    public string Diagnosis(bool monitoring)
    {
        if (!Active && !Recovered) return string.Empty;
        if (AiRelated) return "AIコードの未確認分による障害。復旧後もレビューで再発リスクを下げられます。";
        if (!monitoring) return "原因未特定。API監視で詳しい原因を確認できます。";
        switch (StartedWeek % 3)
        {
            case 0: return "原因は保存処理のタイムアウト。書き込み待ちが集中しています。";
            case 1: return "原因は入力検証の例外。空の値を受け取った処理で失敗しています。";
            default: return "原因は参照処理の遅延。データ取得が制限時間を超えています。";
        }
    }

    internal IncidentState(decimal risk)
    {
        Risk = risk;
    }

    internal IncidentState(decimal risk, int startedWeek, Release release, DevelopmentTask task, bool aiRelated = false) : this(risk)
    {
        Id = task.SourceId;
        FeatureId = release.FeatureId;
        Source = release.Name + "のAPIエラー";
        TaskId = task.Id;
        Started = true;
        AiRelated = aiRelated;
        StartedWeek = startedWeek;
    }

    internal IncidentState(decimal risk, IncidentState previous, TaskWeekResult work) : this(risk)
    {
        Id = previous.Id;
        AiRelated = previous.AiRelated;
        FeatureId = previous.FeatureId;
        Source = previous.Source;
        TaskId = previous.TaskId;
        StartedWeek = previous.StartedWeek;
        WorkedHours = checked((int)(work?.WorkedHours ?? 0L));
        Recovered = work?.CompletedThisWeek == true;
    }
}
