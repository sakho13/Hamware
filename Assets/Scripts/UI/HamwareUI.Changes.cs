using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private static string EstimateLine(ChangeRequest c) => c.Known
        ? $"必要 {c.ActualHours}h相当（確定）  ／  残り {N(c.RemainingHigh)}h相当"
        : $"見積 {c.Estimate} ± {c.Uncertainty}h相当  ／  残り {N(c.RemainingLow)}〜{N(c.RemainingHigh)}h相当";

    private static string DeadlineLine(ChangeRequest c, int week, bool report = false)
    {
        string status = c.ReleasedWeek != 0
            ? $"W{c.ReleasedWeek} 公開・" + (c.ReleasedWeek <= c.DueWeek ? "期限内" : "遅延")
            : week > c.DueWeek ? "期限超過" : week == c.DueWeek
                ? (report ? "次週が期限" : "今週が期限") : "未公開";
        return $"公開期限 W{c.DueWeek}   ／   {status}";
    }

    private static string DecisionLine(ChangeRequest c)
    {
        string text = c.PostponedWeek > 0 ? $"W{c.PostponedWeek} に2週延期。 " : "";
        if (c.ReducedWeek > 0) text += $"W{c.ReducedWeek} に{c.ExtraName}を除外（−24h相当）。";
        return text;
    }

    private void DrawChange(ScrollView view)
    {
        var c = Game.Change;
        if (c == null || c.ReleasedWeek != 0) return;
        view.Add(Text("仕様変更", "section-title"));
        var card = Box("feature");
        card.name = "change-card";
        var heading = Box("task-heading");
        heading.Add(Text(c.Name, "task-title"));
        if (c.Progress < c.ActualHours)
        {
            var task = c.NeedsSurvey && !c.Known ? c.PlanningId : c.TaskId;
            heading.Add(ActionButton("おしごとへ  ›", "change-work", () => FocusTask(task), "quiet"));
        }
        card.Add(heading);
        if (c.ArrivalPhase != ProcessPhase.Free) card.Add(Text(ChangeImpact(c), "growth-note"));
        card.Add(Text(DeadlineLine(c, Game.CurrentWeek), Game.CurrentWeek >= c.DueWeek ? "warning" : "growth-note"));
        card.Add(Text(EstimateLine(c), "small"));
        if (!c.Known) card.Add(Text($"要件調査 {N(c.Planned)} / 8h相当で見積が確定します。", "small"));
        if (DecisionLine(c).Length > 0) card.Add(Text(DecisionLine(c), "growth-note"));
        card.Add(Text($"公開便益の見込み  {c.ReleaseBenefit(Game.CurrentWeek)}。延期・遅延の減点は合わせて1。", "small"));
        if (Game.CurrentWeek >= c.DueWeek - 1 && c.Progress < c.ActualHours)
            card.Add(Text(Game.Process.IsFree ? "実装完了の翌週から公開できます。" :
                "実装後にレビューまたは検証を終えてから公開できます。", "warning"));
        void Choice(ChangeDecision decision, string title, string id)
        {
            bool allowed = Game.CanDecideChange(decision, out var reason);
            var button = ActionButton(title, id, () =>
            {
                RememberTaskScroll();
                if (Session.TryDecideChange(decision, out _message)) _message = DecisionLine(Game.Change);
                Render();
            });
            button.SetEnabled(allowed);
            card.Add(button);
            if (!allowed) card.Add(Text(reason, "small"));
        }
        if (c.PostponedWeek == 0) Choice(ChangeDecision.Postpone, $"2週延期する  →  W{c.DueWeek + 2}", "change-postpone");
        if (c.ReducedWeek == 0)
        {
            card.Add(Text($"{c.ExtraName}を外すと必要量 −24h相当、便益 −2。取り消せません。", "small"));
            Choice(ChangeDecision.Reduce, "スコープを削減する", "change-reduce");
        }
        view.Add(card);
    }

    private static void DrawChangeReport(ScrollView view, WeekResult report)
    {
        var c = report.Change;
        if (c == null || (c.ReleasedWeek > 0 && c.ReleasedWeek < report.Week)) return;
        view.Add(Text((c.OfferedWeek > report.Week ? "次週の仕様変更　" : "仕様変更　") + c.Name, "section-title"));
        if (c.ArrivalPhase != ProcessPhase.Free) view.Add(Text(ChangeImpact(c), "growth-note"));
        view.Add(Text(DeadlineLine(c, report.Week + 1, true) + $"   ／   公開便益 {c.ReleaseBenefit(report.Week + 1)}", "report-line"));
        view.Add(Text(EstimateLine(c) + $"   ／   要件調査 {N(c.Planned)} / 8h相当", "small"));
        if (DecisionLine(c).Length > 0) view.Add(Text(DecisionLine(c), "growth-note"));
    }
}
