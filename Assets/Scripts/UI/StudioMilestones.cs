using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>固定IDごとに、確定済みの週から初達成とその根拠を復元する。</summary>
public sealed class StudioMilestone
{
    public string Id { get; }
    public string Name { get; }
    public string Goal { get; }
    public int Week { get; }
    public string Evidence { get; }
    public bool Earned => Week > 0;

    private StudioMilestone(string id, string name, string goal, WeekResult first, string evidence)
    {
        Id = id;
        Name = name;
        Goal = goal;
        Week = first?.Week ?? 0;
        Evidence = evidence;
    }

    public static IReadOnlyList<StudioMilestone> From(GameSimulation game)
    {
        var list = new List<StudioMilestone>();
        void Add(string id, string title, string goal, Func<WeekResult, bool> check, Func<WeekResult, string> detail)
        {
            var first = game.History.FirstOrDefault(check);
            list.Add(new StudioMilestone(id, title, goal, first, first == null ? "" : detail(first)));
        }
        Add("launch", "はじめの一歩", "初めて機能を公開する", w => w.Releases.Count > 0,
            w => string.Join("、", w.Releases.Select(r => r.Name)) + " を公開");
        Add("growth", "ひと皮むけた", "社員がスキルを習得・レベルアップする",
            w => w.Employees.Any(e => e.Growth.Any(g => g.LeveledUp)),
            w => string.Join("、", w.Employees.SelectMany(e => e.Growth.Where(g => g.LeveledUp)
                .Select(g => $"{e.Name}  {g.Type} Lv{g.LevelAfter}"))));
        Add("incident", "鳴りやまないアラート", "初めて本番障害を経験する", w => w.Incidents.Started,
            w => w.Incidents.Source + " で障害が発生");
        Add("recovery", "おかえり、日常", "本番障害から復旧する", w => w.Incidents.Recovered,
            w => w.Incidents.Source + " の復旧が完了");
        Add("deadline", "約束の日", "追加要望を期限内に公開する",
            w => w.Change != null && w.Change.ReleasedWeek == w.Week && w.Week <= w.Change.DueWeek,
            w => $"{w.Change.Name} を公開（期限は第{w.Change.DueWeek}週）");
        Add("debt", "未来の自分におまかせ", "技術的負債が100に達する", w => w.Product.TechnicalDebtAfter >= 100m,
            w => $"技術的負債  {w.Product.TechnicalDebtBefore:0.##} → {w.Product.TechnicalDebtAfter:0.##}");
        Add("welcome", "ようこそ、開発室へ", "初めて仲間を採用する", w => Hires(w).Any(),
            w => string.Join("、", Hires(w).Select(t => t.Name)) + " が完了");
        Add("team", "満員御礼", "開発室の4席すべてに仲間が揃う",
            w => w.Employees.Count + Hires(w).Count() >= 2 + GameSimulation.HiringCapacity,
            w => $"第{w.Week + 1}週から {w.Employees.Count + Hires(w).Count()}人で開発");
        return list.AsReadOnly();
    }

    internal static IEnumerable<TaskWeekResult> Hires(WeekResult week) =>
        week.Tasks.Where(t => t.Purpose == TaskPurpose.Hiring && t.CompletedThisWeek);
}
