using System;
using System.Linq;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private void ShowSales(string message = "", bool failed = false, string confirm = null)
    {
        if (Session.IsShowingReport) return;
        if (Root.Q("overlay") != null) Render();
        var deal = Game.Contract;
        var card = Modal(deal == null ? "営業室    ／    提携先を選ぼう" : "契約管理    ／    " + deal.Client);
        card.AddToClassList("recruitment");
        card.AddToClassList("sales-room");
        var scroll = new ScrollView();
        if (deal == null)
        {
            var staff = Box("actions");
            staff.Add(Text("営業担当", "section-title"));
            for (int i = 0; i < Game.Employees.Count; ++i)
            {
                int index = i;
                var e = Game.Employees[i];
                staff.Add(ActionButton($"{e.Name}   残り {e.AvailableHours}h", "seller-" + e.Id,
                    () => { _selected = index; ShowSales(); }, index == _selected ? "primary" : "quiet"));
            }
            card.Add(staff);
            card.Add(Text("営業も開発も、おしごと時間は共通だよ。受注は1件まで。契約機能を公開した翌週から、もう1人誘えるよ。", "muted"));
            var row = Box("candidate-row");
            foreach (var offer in Game.Deals) row.Add(OfferCard(offer, confirm));
            scroll.Add(row);
        }
        else DrawContract(scroll, deal);
        card.Add(scroll);
        var status = Text(message.Length > 0 ? message : deal == null ?
            "営業力は Sales 70%・CustomerSupport 20%・Planning 10% とつかれで決まるよ。" :
            "契約先とその利用者は、通常の顧客数・満足度とは別に集計します。", failed ? "warning" : "growth-note");
        status.name = "sales-status";
        card.Add(status);
        card.Add(ActionButton("予定に戻る", "close-sales", Render, "quiet"));
    }

    private VisualElement OfferCard(SalesDeal d, string confirm)
    {
        var panel = Box("candidate");
        if (d.Ready && d.DeclinedWeek == 0) panel.AddToClassList("offer-ready");
        var employee = Game.Employees[_selected];
        var heading = Box("task-heading");
        heading.Add(Text(d.Client, "task-title"));
        heading.Add(Text(d.DeclinedWeek > 0 ? "辞退済み" : d.Ready ? "受注可能" : "提案中", "badge"));
        panel.Add(heading);
        panel.Add(Text($"{d.Companies}社   ／   利用予定 {d.Seats}人   ／   受注の{d.LeadWeeks}週後までに公開", "growth-note"));
        panel.Add(Text($"法人　{d.Requirement}  {d.CoreHours}h相当\n利用者　{d.Usability}  {d.UxHours}h相当", "report-line"));
        panel.Add(Text($"通常顧客の獲得に効く公開便益   ＋{d.Benefit}", "small"));
        if (d.DeclinedWeek > 0) return panel;
        decimal progress = d.Progress + Game.SalesProgressThisWeek(d.Id);
        panel.Add(new ProgressBar { value = (float)(100m * progress / d.SalesHours),
            title = $"営業進捗   {N(progress)} / {d.SalesHours}h相当" });
        if (!d.Ready)
        {
            int spent = Game.SpentOn(employee, TaskPurpose.Sales, d.Id);
            int current = Game.PlannedSalesHours(d.Id, employee) - spent;
            decimal Rate(Employee e) => new ProductivityCalculator().CalculateProgress(e, TaskSkillProfiles.Get(TaskType.Sales), 1);
            decimal others = Game.Employees.Where(e => e != employee).Sum(e => Game.PlannedSalesHours(d.Id, e) * Rate(e));
            int finish = (int)Math.Ceiling(Math.Max(0, d.SalesHours - d.Progress - others) / Rate(employee));
            finish = Math.Max(0, finish - spent);
            var edit = Box("task-edit");
            var input = new IntegerField { name = "sales-hours-" + d.Id,
                value = current > 0 ? current : Math.Min(finish, employee.AvailableHours) };
            input.AddToClassList("hours-input");
            edit.Add(input);
            edit.Add(Text("h", "unit"));
            edit.Add(ActionButton(employee.Name + " の営業を決定", "pitch-" + d.Id, () =>
            {
                bool ok = Session.TrySetSalesHours(employee, d.Id, input.value, out var why);
                ShowSales(ok ? $"{employee.Name}の営業は {input.value}h。これから進めるよ。" : why, !ok);
            }));
            panel.Add(edit);
            panel.Add(Text($"チーム計 {Game.PlannedSalesHours(d.Id)}h・本人は済 {spent}h・予定 {current}h   ／   あと{finish}hで完了見込み。", "small"));
        }
        else
        {
            panel.Add(Text($"今週受注すると納期は W{Game.CurrentWeek + d.LeadWeeks}。もう一方の案件は受注できなくなります。", "offer-hint"));
        }
        var actions = Box("actions");
        if (confirm == d.Id)
        {
            actions.Add(ActionButton("辞退を確定", "decline-confirm-" + d.Id, () =>
            {
                bool ok = Session.TryDeclineDeal(d.Id, out var why);
                ShowSales(ok ? d.Client + " の案件を辞退しました。" : why, !ok);
            }));
            actions.Add(ActionButton("やめる", "keep-" + d.Id, () => ShowSales(), "quiet"));
        }
        else
        {
            var accept = ActionButton("受注する", "accept-" + d.Id, () =>
            {
                bool ok = Session.TryAcceptDeal(d.Id, out var why);
                ShowSales(ok ? "受注しました。開発計画に2件の作業を追加しました。" : why, !ok);
            }, "primary");
            bool ready = Game.CanAcceptDeal(d.Id, out var blocker);
            accept.SetEnabled(ready);
            actions.Add(accept);
            actions.Add(ActionButton("辞退", "decline-" + d.Id, () =>
                ShowSales("辞退した案件には再提案できません。", false, d.Id), "quiet"));
            if (!ready) panel.Add(Text(blocker, "small"));
        }
        panel.Add(actions);
        return panel;
    }

    private static string ContractLine(SalesDeal d, int week)
    {
        string phase = d.ReleasedWeek > 0 ? $"W{d.ReleasedWeek} 公開済み" :
            week > d.DueWeek ? "納期超過" : week == d.DueWeek ? "今週が納期" : $"あと{d.DueWeek - week}週";
        return $"納期 W{d.DueWeek}   ／   {phase}   ／   公開便益 ＋{d.ReleaseBenefit(week)}" +
            (d.PostponedWeek > 0 ? "   延期済み" : "") + (d.ReducedWeek > 0 ? "   縮小済み" : "");
    }

    private void DrawContract(VisualElement scroll, SalesDeal d)
    {
        scroll.Add(Text(ContractLine(d, Game.CurrentWeek), "section-title"));
        var row = Box("candidate-row");
        void Group(string title, string work, decimal progress, int total, string note)
        {
            var box = Box("candidate");
            if (work == d.Usability && d.LostUsers > 0) box.AddToClassList("offer-risk");
            box.Add(Text(title, "contract-heading"));
            box.Add(Text(work, "growth-note"));
            box.Add(new ProgressBar { value = (float)(progress * 100m / total), title = $"{N(progress)} / {total}h相当" });
            box.Add(Text(note, "report-line"));
            row.Add(box);
        }
        Group($"契約先  {d.Companies}社   ／   満足度 {d.ClientSatisfaction}", d.Requirement, d.CoreProgress, d.CoreHours,
            d.ReleasedWeek > 0 ? "契約履行済み。公開の翌週からなかまの枠 ＋1。" :
            "納期内の公開で満足度 ＋15。未公開で納期を過ぎると毎週 −10、公開便益は1減ります。");
        Group($"利用者  {d.ActiveUsers} / {d.Seats}人   ／   満足度 {d.UserSatisfaction}", d.Usability, d.UxProgress, d.UxHours,
            d.UxDone ? "改善済み。公開後は毎週、満足度 ＋5。" :
            (d.LostUsers > 0 ? $"前週に{d.LostUsers}人が離脱。" : "") + "未改善で公開すると毎週、満足度 −15、利用者の10%が離脱。改善完了の翌週に止まります。");
        scroll.Add(row);
        if (d.ReleasedWeek > 0) return;
        var actions = Box("actions");
        void Amend(string title, string id, ChangeDecision decision, bool enabled)
        {
            var button = ActionButton(title, id, () =>
            {
                bool ok = Session.TryAmendContract(decision, out var why);
                ShowSales(ok ? "契約を変更しました。" : why, !ok);
            });
            button.SetEnabled(enabled);
            actions.Add(button);
        }
        Amend($"{ChangeRequest.ExtensionWeeks}週延期する", "extend-contract", ChangeDecision.Postpone,
            d.PostponedWeek == 0 && Game.CurrentWeek <= d.DueWeek);
        Amend("縮小して利用者向け作業を後回し", "reduce-contract", ChangeDecision.Reduce, d.ReducedWeek == 0 && !d.UxDone);
        var publish = ActionButton("契約機能の公開を確認", "publish-contract", () =>
            ConfirmRelease(new[] { d.Id }, () => ShowSales(), () => ShowSales(_message)), "primary");
        bool ready = Game.CanRelease(d.Id, out var blocker);
        publish.SetEnabled(ready);
        actions.Add(publish);
        scroll.Add(actions);
        scroll.Add(Text("延期と縮小は各1回、公開便益はそれぞれ −1。延期は納期内のみで、契約先の満足度も5下がります。", "small"));
        if (!ready) scroll.Add(Text(blocker, "warning"));
    }

    private static void DrawSalesReport(VisualElement scroll, WeekResult report)
    {
        foreach (var d in report.Deals)
        {
            if (d.AcceptedWeek == 0 && d.DeclinedWeek != report.Week && !report.Tasks.Any(t => t.TaskId == d.SalesId)) continue;
            var label = Text("営業   ／   " + d.Client, "section-title");
            label.name = "deal-report-" + d.Id;
            scroll.Add(label);
            if (d.AcceptedWeek == 0)
            {
                scroll.Add(Text(d.DeclinedWeek > 0 ? "辞退しました。" : d.Ready ? "提案完了。営業室で受注できます。" :
                    $"営業進捗 {N(d.Progress)} / {d.SalesHours}h相当", "report-line"));
                continue;
            }
            scroll.Add(Text(ContractLine(d, report.Week + 1) +
                (d.ReleasedWeek == report.Week ? "   なかまの枠 ＋1" : ""), "report-line"));
            scroll.Add(Text($"契約先 {d.Companies}社・満足度 {d.ClientSatisfaction}　{d.Requirement} {N(d.CoreProgress)}/{d.CoreHours}h相当\n" +
                $"利用者 {d.ActiveUsers}/{d.Seats}人・満足度 {d.UserSatisfaction}・離脱 {d.LostUsers}人　{d.Usability} {N(d.UxProgress)}/{d.UxHours}h相当", "small"));
        }
    }
}
