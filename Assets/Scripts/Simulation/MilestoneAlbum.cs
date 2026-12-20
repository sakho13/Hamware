using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>未達成の定義または初回の達成記録。過去に表示した結果は書き換えない。</summary>
public sealed class StudioMilestone
{
    public string Id { get; }
    public string Name { get; }
    public string Goal { get; }
    public int Week { get; }
    public string Evidence { get; }
    public bool Earned => Week > 0;

    private readonly Func<WeekResult, int, string> _evaluate;

    internal StudioMilestone(string id, string name, string goal, Func<WeekResult, int, string> evaluate)
    {
        Id = id;
        Name = name;
        Goal = goal;
        Evidence = "";
        _evaluate = evaluate;
    }

    private StudioMilestone(StudioMilestone definition, int week, string evidence)
    {
        Id = definition.Id;
        Name = definition.Name;
        Goal = definition.Goal;
        Week = week;
        Evidence = evidence;
    }

    internal StudioMilestone After(WeekResult result, int previousReleases)
    {
        if (Earned) return this;
        string evidence = _evaluate(result, previousReleases);
        return string.IsNullOrEmpty(evidence) ? this : new StudioMilestone(this, result.Week, evidence);
    }

    public static IReadOnlyList<StudioMilestone> From(GameSimulation game) => game.Milestones.Entries;
}

/// <summary>週報の表示期間に依存しない、ゲーム単位の実績。通知は達成週の週報にまとめて発行する。</summary>
public sealed class MilestoneAlbum
{
    public const int ReleaseGoal = 3;
    public int ReleaseCount { get; }
    public int LastNotificationWeek { get; }
    public IReadOnlyList<StudioMilestone> Entries { get; }

    private MilestoneAlbum(StudioMilestone[] entries, int releases, int notified)
    {
        Entries = Array.AsReadOnly(entries);
        ReleaseCount = releases;
        LastNotificationWeek = notified;
    }

    internal MilestoneAlbum After(WeekResult result)
    {
        StudioMilestone[] changed = null;
        for (int i = 0; i < Entries.Count; i++)
        {
            var entry = Entries[i].After(result, ReleaseCount);
            if (entry == Entries[i]) continue;
            changed ??= Entries.ToArray();
            changed[i] = entry;
        }
        if (changed == null && result.Releases.Count == 0) return this;
        return new MilestoneAlbum(changed ?? Entries.ToArray(), ReleaseCount + result.Releases.Count,
            changed == null ? LastNotificationWeek : result.Week);
    }

    private static string Publications(WeekResult w) => string.Join("、", w.Releases.Select(r => r.Name));

    // IDと並び順は保存形式の一部。未成立の条件は根拠を返さない。
    internal static MilestoneAlbum Empty { get; } = new MilestoneAlbum(new StudioMilestone[]
    {
        new("launch", "はじめの一歩", "初めて機能を公開する", (w, _) =>
            w.Releases.Count > 0 ? Publications(w) + " を公開" : null),
        new("growth", "ひと皮むけた", "なかまがスキルを覚えるか、レベルアップする", (w, _) =>
            string.Join("、", w.Employees.SelectMany(e => e.Growth.Where(g => g.LeveledUp)
                .Select(g => $"{e.Name}  {g.Type} Lv{g.LevelAfter}")))),
        new("incident", "鳴りやまないアラート", "初めて本番障害を経験する", (w, _) =>
            w.Incidents.Started ? w.Incidents.Source + " で障害が発生" : null),
        new("recovery", "おかえり、日常", "本番障害から復旧する", (w, _) =>
            w.Incidents.Recovered ? w.Incidents.Source + " の復旧が完了" : null),
        new("deadline", "約束の日", "追加要望を期限内に公開する", (w, _) =>
            w.Change?.ReleasedWeek == w.Week && w.Week <= w.Change.DueWeek
                ? $"{w.Change.Name} を公開（期限は第{w.Change.DueWeek}週）" : null),
        new("debt", "未来の自分におまかせ", "技術的負債が100に達する（引き継ぎ案件）", (w, _) =>
            w.Product.TechnicalDebtAfter >= 100m
                ? FormattableString.Invariant($"技術的負債  {w.Product.TechnicalDebtBefore:0.##} → {w.Product.TechnicalDebtAfter:0.##}") : null),
        new("welcome", "ようこそ、開発室へ", "初めて新しいなかまを迎える", (w, _) =>
            w.Hires.Any() ? string.Join("、", w.Hires.Select(t => t.Name)) + " が完了" : null),
        new("team", "満員御礼", "開発室になかまが4人以上そろう", (w, _) =>
        {
            int count = w.Employees.Count + w.Hires.Count();
            return count >= 2 + GameSimulation.HiringCapacity ? $"第{w.Week + 1}週から {count}人で開発" : null;
        }),
        new("trio", "三つ星リリース", $"機能を累計{ReleaseGoal}件公開する", (w, previous) =>
            previous + w.Releases.Count >= ReleaseGoal
                ? $"累計{previous + w.Releases.Count}件　{Publications(w)}" : null),
        new("nap", "お昼寝日和", "初公開の翌週以降に全員で1週間休む", (w, previous) =>
            previous > 0 && w.Employees.Count > 0 && w.WorkedHours == 0
                ? $"社員{w.Employees.Count}人の実勤務 合計0h" : null)
    }, 0, 0);
}
