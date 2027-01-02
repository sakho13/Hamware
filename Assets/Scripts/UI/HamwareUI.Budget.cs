using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private const long BudgetLimit = InfrastructureBudget.Limit;

    private static string Yen(long value) => $"{value:#,0}円";
    private static string CostDelta(long value) => value == 0 ? "変更なし" :
        (value > 0 ? "＋" : "−") + Yen(Math.Abs(value));

    private static string BudgetSignal(long amount) => amount > BudgetLimit
        ? $"{Yen(amount - BudgetLimit)} 超過" : InfrastructureBudget.Warning(amount) ? "予算の80%以上" : "予算内";

    private static void BudgetTone(VisualElement view, long amount)
    {
        view.EnableInClassList("cost-caution", InfrastructureBudget.Warning(amount) && amount <= BudgetLimit);
        view.EnableInClassList("cost-over", amount > BudgetLimit);
    }

    private void RefreshBudget(Button button)
    {
        var budget = Game.PreviewBudget();
        button.text = $"インフラ費用　月末見込み {Yen(budget.Forecast)}　／　{BudgetSignal(budget.Forecast)}　›";
        BudgetTone(button, budget.Forecast);
    }

    // 月ごとの確定額と、今の構成で4週間動かした場合の比較を別画面にする。
    private void OpenBudget()
    {
        var budget = Game.PreviewBudget();
        var panel = Modal($"インフラ予算　／　{budget.Month}か月目　第{budget.WeekInMonth}週");
        panel.AddToClassList("cost-panel");
        var summary = Box("cost-strip");
        panel.Add(summary);
        void Amount(string key, string heading, long value)
        {
            var card = Box("cost-tile");
            card.name = "cost-" + key;
            card.Add(Text(heading, "cost-key"));
            card.Add(Text(Yen(value), "cost-value"));
            summary.Add(card);
            if (key == "forecast") BudgetTone(card, value);
        }
        Amount("paid", "今月の確定額", budget.Confirmed);
        Amount("remaining", budget.Remaining >= 0 ? "残り予算" : "超過額", Math.Abs(budget.Remaining));
        Amount("running", "今週ここまでの概算", budget.Running.Total);
        Amount("forecast", "月末見込み", budget.Forecast);
        var track = Box("cost-track");
        var bar = Box("cost-bar");
        bar.style.width = Length.Percent(Mathf.Clamp(100f * budget.Forecast / BudgetLimit, 0, 100));
        BudgetTone(bar, budget.Forecast);
        track.Add(bar);
        panel.Add(track);
        panel.Add(Text($"月の予算 {Yen(BudgetLimit)}　／　{BudgetSignal(budget.Forecast)}　　4週で更新・AI予算とは別のゲーム内仮想価格", "cost-explain"));
        var list = new ScrollView { name = "budget-list", horizontalScrollerVisibility = ScrollerVisibility.Hidden };
        list.style.flexShrink = 1;
        panel.Add(list);
        var week = budget.ThisWeek;
        list.Add(Text($"今週の内訳　　{week.Deployment.Name}{week.Deployment.Upgrades}", "section-title"));
        void Row(string label, string actual, string estimate, string price, bool emphasis = false)
        {
            var row = Box("cost-row");
            if (emphasis) row.AddToClassList("cost-heading");
            row.Add(Text(label, "cost-resource"));
            row.Add(Text(price, "cost-price"));
            row.Add(Text(actual, "cost-number"));
            row.Add(Text(estimate, "cost-number"));
            list.Add(row);
        }
        Row("リソース", "ここまで", "週末見込み", "料金の基準", true);
        foreach (var item in CostItems)
        {
            if (item.Read(week) == 0 && !item.Usage) continue;
            string unit = Yen(week.YenPerMillion);
            Row(item.Name, Yen(item.Read(budget.Running)), Yen(item.Read(week)),
                item.Usage ? $"100万単位あたり{unit}" : "固定費");
        }
        Row("今週の合計", Yen(budget.Running.Total), Yen(week.Total), "週末に1回確定", true);
        list.Add(Text("固定費は週の全額、従量費は完了した5分枠まで。月末見込みは今の構成・利用規模で試算します。", "cost-explain"));
        if (Game.Migration != null)
            list.Add(Text("移行作業中です。新しい料金は完了した翌週から反映します。", "growth-note"));
        if (budget.WeekInMonth > 1)
        {
            list.Add(Text("今月の確定履歴", "section-title"));
            if (budget.FirstBilledWeek == Game.CurrentWeek)
                list.Add(Text("旧セーブの確定週は請求対象外です。", "muted"));
            for (int w = budget.FirstBilledWeek; w < Game.CurrentWeek; w++)
            {
                var cost = Game.History[w - 1].Infrastructure;
                list.Add(Text($"第{w}週　{cost.Deployment.Name}{cost.Deployment.Upgrades}　　固定 {Yen(cost.Fixed)}　従量 {Yen(cost.Usage)}　合計 {Yen(cost.Total)}", "tech-note"));
            }
        }
        var actions = Box("diagram-controls");
        actions.Add(ActionButton("戻る", "close-budget", CloseModal, "quiet"));
        actions.Add(Text($"現状を4週続けると {Yen(budget.TypicalWeek.FourWeeks)}", "cost-spacer"));
        actions.Add(ActionButton("構成図で比較", "budget-architecture", () => OpenArchitecture(), "primary"));
        panel.Add(actions);
    }

    private static readonly (string Name, bool Usage, Func<InfrastructureCost, long> Read)[] CostItems =
    {
        ("EC2 同居", false, c => c.Ec2),
        ("ALB", false, c => c.Balancer),
        ("ECS Fargate", false, c => c.Containers),
        ("RDS", false, c => c.Rds),
        ("DB増強", false, c => c.DatabaseBoost),
        ("Redis", false, c => c.Cache),
        ("API監視", false, c => c.Monitoring),
        ("API リクエスト", true, c => c.ApiUsage),
        ("DB 処理量", true, c => c.DatabaseUsage)
    };

    private VisualElement CostComparison(Deployment shown)
    {
        var current = Game.EstimateInfrastructure(Game.CurrentDeployment);
        var next = shown == Game.CurrentDeployment ? current : Game.EstimateInfrastructure(shown);
        var row = Box("cost-compare");
        row.name = "diagram-cost";
        BudgetTone(row, next.FourWeeks);
        string diff = next == current ? "" : $" → {Yen(next.FourWeeks)}（{CostDelta(next.FourWeeks - current.FourWeeks)}）";
        row.Add(Text($"月額試算（仮想）　{Yen(current.FourWeeks)}{diff}", "cost-spacer"));
        row.Add(Text($"予算 {Yen(BudgetLimit)}　／　{BudgetSignal(next.FourWeeks)}", "cost-key"));
        row.tooltip = $"現在の利用規模を4週維持した場合の仮想価格。週あたり固定 {Yen(next.Fixed)}、従量 {Yen(next.Usage)}。";
        return row;
    }

    private void CheckBudget(InfrastructureCost next, Action apply, Action cancel)
    {
        if (next.FourWeeks <= BudgetLimit)
        {
            apply();
            return;
        }
        var panel = Modal("インフラ予算を超えそうです");
        panel.name = "cost-confirm";
        panel.Add(Text($"月額試算 {Yen(next.FourWeeks)}　／　予算 {Yen(BudgetLimit)}", "section-title"));
        panel.Add(Text($"現在の利用規模で4週使うと、{Yen(next.FourWeeks - BudgetLimit)}の超過です。\n" +
            $"週の固定費 {Yen(next.Fixed)}　従量費 {Yen(next.Usage)}\n" +
            "作業を追加しても今週の料金は変わりません。完了の翌週から反映します。", "modal-copy"));
        panel.Add(ActionButton("見直す", "cost-cancel", cancel, "quiet"));
        panel.Add(ActionButton("予算を超えても追加する", "cost-accept", apply, "primary"));
    }

    private void AddCostReport(VisualElement scroll, WeekResult report)
    {
        var cost = report.Infrastructure;
        if (cost == null) return;
        var previous = report.Week > 1 ? Game.History[report.Week - 2].Infrastructure : null;
        var changes = new List<string>();
        if (previous != null)
        {
            foreach (var item in CostItems)
            {
                long delta = item.Read(cost) - item.Read(previous);
                if (delta != 0) changes.Add($"{item.Name} {CostDelta(delta)}");
            }
        }
        string reason = previous == null ? "集計開始" : changes.Count == 0 ? "前週と同額" : string.Join("　／　", changes);
        var label = Text($"インフラ費用　{Yen(cost.Total)}（固定 {Yen(cost.Fixed)}・従量 {Yen(cost.Usage)}）\n{reason}", "tech-note");
        label.name = "cost-result";
        scroll.Add(label);
    }
}
