using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>確定済みの週だけから初達成週を復元する。既存セーブでも同じ条件で判定できる。</summary>
public sealed class StudioMilestone
{
    public string Name { get; }
    public string Goal { get; }
    public int Week { get; }

    private StudioMilestone(string name, string goal, int week)
    {
        Name = name;
        Goal = goal;
        Week = week;
    }

    public static IReadOnlyList<StudioMilestone> From(GameSimulation game)
    {
        var list = new List<StudioMilestone>();
        void Add(string title, string goal, Func<WeekResult, bool> check)
        {
            list.Add(new StudioMilestone(title, goal, game.History.FirstOrDefault(check)?.Week ?? 0));
        }
        Add("はじめの一歩", "初めて機能を公開する", w => w.Releases.Count > 0);
        Add("ひと皮むけた", "社員が新しいスキルを覚えるかレベルアップする",
            w => w.Employees.Any(e => e.Growth.Any(g => g.LeveledUp)));
        Add("鳴りやまないアラート", "初めて本番障害を経験する", w => w.Incidents.Started);
        Add("おかえり、日常", "本番障害から復旧する", w => w.Incidents.Recovered);
        Add("約束の日", "追加要望を期限内に公開する",
            w => w.Change != null && w.Change.ReleasedWeek == w.Week && w.Week <= w.Change.DueWeek);
        Add("未来の自分におまかせ", "技術的負債が100に達する", w => w.Product.TechnicalDebtAfter >= 100m);
        return list.AsReadOnly();
    }
}
