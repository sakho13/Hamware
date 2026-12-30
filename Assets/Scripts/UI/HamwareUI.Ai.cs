using System.Linq;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private void ShowAi(string message = "", bool failed = false)
    {
        if (Session.IsShowingReport) return;
        if (Root.Q("overlay") != null) Render();
        var modal = Modal($"今週のAI方針　 ／　 予算 {Game.AiCredits} / {AiWeek.MaxCredits}");
        modal.AddToClassList("tech-panel");
        modal.AddToClassList("ai-panel");
        var scroll = new ScrollView();
        scroll.Add(Text($"画面とAPIの実装が対象です。ゲーム内の予算は週末に支払い、翌週に{AiWeek.Refill}回復。方針は毎週選びます。", "muted"));
        var plans = Box("candidate-row");
        foreach (var plan in AiPlan.All)
        {
            bool selected = Game.CurrentAi == plan;
            var panel = Box("stack-card");
            if (selected) panel.AddToClassList("active-stack");
            var heading = Box("task-heading");
            heading.Add(Text(plan.Name, "task-title"));
            heading.Add(Text($"週 {plan.Cost}", "badge"));
            panel.Add(heading);
            StackMetric(panel, "実装の速さ", $"×{N(plan.Speed)}");
            StackMetric(panel, "標準の10hで", N(plan.Exposure * 10) + "点");
            var choose = ActionButton(selected ? "選択中" : "選ぶ", "ai-plan-" + plan.Id, () =>
            {
                bool ok = Session.TrySetAiPlan(plan.Id, out var reason);
                ShowAi(ok ? $"今週は「{plan.Name}」で実装します。" : reason, !ok);
            }, selected ? "primary" : "quiet");
            bool allowed = Game.CanSetAiPlan(plan.Id, out var blocker);
            choose.SetEnabled(!selected && allowed);
            panel.Add(choose);
            if (!allowed) panel.Add(Text(blocker, "warning"));
            plans.Add(panel);
        }
        scroll.Add(plans);
        scroll.Add(Text("スキル倍率1での要確認点を表示しています。得意な子ほど少なく、未確認分は品質を下げ、翌週から障害が増えやすくなります。", "small"));
        var work = Box("ai-review");
        var selectedEmployee = Game.Employees[_selected];
        work.Add(Text($"コードレビュー　 ／　 持ち越し {N(Game.PendingReview)}点　・　今週の予定 {Game.ReviewHours()}h", "section-title"));
        var staff = Box("actions");
        for (int i = 0; i < Game.Employees.Count; i++)
        {
            int index = i;
            var e = Game.Employees[i];
            staff.Add(ActionButton($"{e.Name}　{Game.ReviewHours(e)}h", "reviewer-" + e.Id,
                () => { _selected = index; ShowAi(); }, _selected == i ? "primary" : "quiet"));
        }
        work.Add(staff);
        var row = Box("task-edit");
        var rate = new ProductivityCalculator().CalculateProgress(selectedEmployee, TaskSkillProfiles.Get(TaskType.Testing), 1);
        row.Add(Text($"{selectedEmployee.Name}　残り {selectedEmployee.AvailableHours}h　／　Testingとつかれを含めて毎時 {N(rate)}点", "assignments"));
        int spent = Game.SpentOn(selectedEmployee, TaskPurpose.AiReview, "ai-review");
        var hours = new IntegerField { name = "review-hours", value = Game.ReviewHours(selectedEmployee) - spent };
        hours.AddToClassList("hours-input");
        row.Add(hours);
        row.Add(Text("h", "unit"));
        void Assign(int value)
        {
            bool ok = Session.TrySetReviewHours(selectedEmployee, value, out var reason);
            ShowAi(ok ? $"{selectedEmployee.Name}のコードレビューは {value}h だよ。" : reason, !ok);
        }
        row.Add(ActionButton("決定", "apply-review", () => Assign(hours.value), "primary"));
        row.Add(ActionButton("外す", "cancel-review", () => Assign(0), "quiet"));
        row.SetEnabled(Game.CanReview);
        work.Add(row);
        if (spent > 0) work.Add(Text($"レビュー済み {spent}h　入力はこれからの分だよ。", "small"));
        work.Add(Text(Game.CanReview ? $"新規分から確認します。週に最大{AiWeek.ReviewLimit}点。余ったレビュー時間もおしごと時間に含まれるよ。" :
            "持ち越しはありません。AIを使う週にレビューの予定を入れられるよ。", "small"));
        scroll.Add(work);
        var preview = Game.PreviewAi();
        var summary = Text(AiSummary(preview), "ai-summary");
        summary.name = "ai-preview";
        if (preview?.PendingAfter > 0) summary.AddToClassList("ai-caution");
        modal.Add(scroll);
        modal.Add(summary);
        if (message.Length > 0)
        {
            var status = Text(message, failed ? "warning" : "growth-note");
            status.name = "ai-status";
            modal.Add(status);
        }
        modal.Add(ActionButton("予定に戻る", "close-ai", Render, "quiet"));
    }

    private static string AiSummary(AiWeek ai)
    {
        if (ai == null) return "調査前の追加要望を含むため、レビュー結果は週のふりかえりで確認できるよ。";
        return $"新規 {N(ai.Added)}点　／　確認 {N(ai.Reviewed)}点　／　未確認 {N(ai.PendingAfter)}点　 ·　AIによる品質変化 {Signed(ai.QualityChange)}" +
            $"\n翌週の予算 {ai.CreditsAfter}　 ·　公開後の障害確率に ＋{N(ai.NextExtraRisk * 100m)}ポイント（翌週から）";
    }

    private static string ReviewRisk(decimal pending) =>
        $"AIレビュー未確認 {N(pending)}点（製品全体）　／　今週の障害抽選時に ＋{N(AiWeek.ExtraRisk(pending) * 100m)}ポイント";

    private void AddReleaseReview(VisualElement panel, bool booking)
    {
        if (Game.PendingReview == 0) return;
        string action = booking ? "先に確認するなら、予約日時を変更してね。" : "先に確認するなら「AIレビューへ」を選んでね。";
        var notice = Text(ReviewRisk(Game.PendingReview) + "\nレビューの効果は翌週から。" + action, "ai-summary");
        notice.name = "release-review";
        notice.AddToClassList("ai-caution");
        panel.Add(notice);
    }

    private static void DrawAiReport(VisualElement scroll, WeekResult report)
    {
        var ai = report.Ai;
        if (ai.Plan == AiPlan.Off && ai.PendingBefore == 0 && ai.CreditsBefore == AiWeek.MaxCredits &&
            !report.Incidents.AiRelated) return;
        var title = Text($"AI方針　{ai.Plan.Name}　／　実装 ×{N(ai.Plan.Speed)}　／　予算 {ai.CreditsBefore} から {ai.Plan.Cost} 使用", "section-title");
        title.name = "ai-result";
        scroll.Add(title);
        if (report.Releases.Count > 0 && ai.PendingBefore > 0)
            scroll.Add(Text("公開時　" + ReviewRisk(ai.PendingBefore), "warning"));
        var review = report.Tasks.FirstOrDefault(t => t.Purpose == TaskPurpose.AiReview);
        string people = review == null ? "予定なし" :
            string.Join(" ／ ", review.Contributions.Select(c => $"{c.EmployeeName} {c.WorkedHours}h"));
        scroll.Add(Text($"持ち越し {N(ai.PendingBefore)}点　／　レビュー　{people}", "report-line"));
        var summary = Text(AiSummary(ai), "ai-summary");
        if (ai.PendingAfter > 0) summary.AddToClassList("ai-caution");
        scroll.Add(summary);
        if (report.Incidents.AiRelated)
        {
            string status = report.Incidents.Recovered ? "復旧完了" : report.Incidents.Started ? "発生" : "対応中";
            scroll.Add(Text($"AIの未確認分による障害　{status}　／　復旧作業 {report.Incidents.WorkedHours}h", "warning"));
        }
    }
}
