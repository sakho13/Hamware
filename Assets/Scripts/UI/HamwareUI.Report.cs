using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    // 週報で選んだ行き先だけを保持。月曜朝の公開確認を閉じるまで移動を待つ。
    private WeeklyRecap.Notice _afterBooking;

    private void ShowReport(bool continueRequired, bool details = false)
    {
        var report = Game.LastWeekResult;
        if (report == null) return;
        var card = Modal($"第{report.Week}週のふりかえり" + (details ? "　／　詳細" : ""));
        card.AddToClassList("report");
        var view = new ScrollView { name = "report-content" };
        if (!details) view.verticalScrollerVisibility = ScrollerVisibility.Hidden;
        bool firstView = continueRequired && _celebrate;
        _celebrate = false;
        if (details) DrawReportDetails(view, report);
        else DrawRecap(view, report, continueRequired, firstView);
        card.Add(view);
        var footer = Box("recap-footer");
        card.Add(footer);
        footer.Add(ActionButton(details ? "‹  まとめに戻る" : "詳細を見る  ›", details ? "report-back" : "report-details",
            () => ShowReport(continueRequired, !details), "quiet"));
        footer.Add(Text(continueRequired ? _message : "先週の記録を表示しています。", "recap-status"));
        string label = Game.BookingDue ? "公開予約を確認する  →" : $"第{Game.CurrentWeek}週の予定へ  →";
        footer.Add(ActionButton(continueRequired ? label : "予定に戻る", "continue", () =>
        {
            if (continueRequired) Session.ContinuePlanning();
            Render();
        }, "primary"));
    }

    private void DrawRecap(ScrollView view, WeekResult report, bool planning, bool firstView)
    {
        var previous = report.Week > 1 ? Game.History[report.Week - 2].Customers : CustomerState.Empty;
        var recap = new WeeklyRecap(report, previous);
        var root = Box("recap-page");
        root.name = "highlights";
        view.Add(root);
        var banner = Box("recap-banner");
        root.Add(banner);
        var copy = Box("recap-head");
        banner.Add(copy);
        copy.Add(Text("今週の成果", "recap-tag"));
        copy.Add(Text(recap.Headline, "recap-headline"));
        copy.Add(Text($"完了 {report.Tasks.Count(t => t.CompletedThisWeek)}件　　公開 {report.Releases.Count}件　　おしごと {report.WorkedHours}h", "recap-totals"));
        for (int i = 0; i < report.Employees.Count; i++)
            banner.Add(Hamster(report.Employees[i].FatigueAfter, i));

        root.Add(Text(report.Week == 1 ? "ゲーム開始時からの変化" : "先週からの変化", "small"));
        var metrics = Box("recap-metrics");
        root.Add(metrics);
        void Metric(string title, string key, decimal value, decimal change, bool lowerIsBetter = false)
        {
            var box = Box("recap-metric");
            box.name = "recap-" + key;
            box.Add(Text(title, "recap-key"));
            box.Add(Text(N(value), "recap-value"));
            string style = change == 0 ? "recap-same" : (change < 0) == lowerIsBetter ? "recap-up" : "recap-down";
            box.Add(Text(change == 0 ? "変化なし" : Signed(change), style));
            metrics.Add(box);
        }
        Metric(Game.Definition.IsBusiness ? "法人顧客" : "利用者", "customers", report.Customers.Count, recap.CustomerDelta);
        Metric("満足度", "satisfaction", report.Customers.Satisfaction, recap.SatisfactionDelta);
        Metric("技術的負債", "debt", report.Product.TechnicalDebtAfter, report.Product.AppliedTechnicalDebtChange, true);

        var body = Box("recap-body");
        root.Add(body);
        var events = Box("recap-events");
        body.Add(events);
        events.Add(Text("できごと", "recap-heading"));
        events.Add(Text(recap.Event, "recap-event"));
        var release = PrototypePresentation.NoteHeads(report.Releases).LastOrDefault();
        if (release != null) events.Add(ReportNote(release, false));
        var awards = Game.Milestones.Entries.Where(m => m.Week == report.Week).ToList();
        if (awards.Count > 0)
        {
            bool notify = firstView && Game.Milestones.LastNotificationWeek == report.Week;
            var row = Box("recap-awards");
            row.Add(new StudioMedal(awards[0]));
            var names = Box("recap-head");
            names.Add(Text(notify ? "実績達成！" : "この週の実績", "recap-earned"));
            foreach (var m in awards.Take(2))
            {
                var title = Text(m.Name, "recap-medal");
                title.name = (notify ? "unlock-" : "record-") + m.Id;
                title.tooltip = PrototypePresentation.AwardEvidence(m);
                names.Add(title);
            }
            if (awards.Count > 2) names.Add(Text($"ほか{awards.Count - 2}件は詳細へ", "muted"));
            row.Add(names);
            events.Add(row);
        }

        var next = Box("recap-next");
        body.Add(next);
        next.Add(Text("来週の注意", "recap-heading"));
        if (planning && Game.BookingDue)
            next.Add(Text("月曜9時の公開予約を確認してから移動するよ。", "recap-booking"));
        if (recap.Notices.Count == 0)
            next.Add(Text("急ぎの対応はないよ。", "recap-event"));
        foreach (var notice in recap.Notices)
        {
            string label = notice.Target switch
            {
                WeeklyRecap.Destination.Recovery => "復旧のおしごと",
                WeeklyRecap.Destination.Change => "追加要望",
                WeeklyRecap.Destination.Contract => "契約",
                _ => "残業・休暇"
            };
            if (!planning)
            {
                next.Add(Text(label + "　" + notice.Reason, "recap-record"));
                continue;
            }
            string key = notice.Target == WeeklyRecap.Destination.Schedule ? "rest-" + notice.Id :
                notice.Target.ToString().ToLowerInvariant();
            var button = ActionButton("", "recap-" + key, () =>
            {
                if (!Session.IsShowingReport || Game.LastWeekResult != report) return;
                Session.ContinuePlanning();
                if (Game.BookingDue)
                {
                    _afterBooking = notice;
                    Render();
                }
                else OpenReportTarget(notice);
            }, "recap-action");
            button.Add(Text(notice.Reason, "recap-reason"));
            button.Add(Text(label + "へ　›", "recap-go"));
            button.tooltip = notice.Reason + "　" + label + "へ";
            next.Add(button);
        }
        if (firstView) AnimateRecap(root);
    }

    private Button ReportNote(Release head, bool details)
    {
        string title = $"{PrototypePresentation.VersionLabel(head)}　{PublishedTime(head)}";
        if (details) title += "　" + string.Join("、", NoteEntries(head).Select(r => r.Name));
        return ActionButton(title + "　›", "report-note-" + head.FeatureId,
            () => ShowReleaseNote(head, () => ShowReport(Session.IsShowingReport, details), readOnly: true),
            details ? "draft-task" : "recap-release");
    }

    private void OpenReportTarget(WeeklyRecap.Notice notice)
    {
        switch (notice.Target)
        {
            case WeeklyRecap.Destination.Recovery:
                FocusTask(notice.Id);
                return;
            case WeeklyRecap.Destination.Change:
                if (Game.Change?.ReleasedWeek == 0)
                {
                    ShowChange();
                    return;
                }
                break;
            case WeeklyRecap.Destination.Contract:
                if (Game.Contract?.ReleasedWeek == 0)
                {
                    FocusContract();
                    return;
                }
                break;
            case WeeklyRecap.Destination.Schedule:
                for (int i = 0; i < Game.Employees.Count; i++)
                {
                    if (Game.Employees[i].Id != notice.Id) continue;
                    Choose(i);
                    ShowSchedule();
                    return;
                }
                break;
        }
        // 月曜の予約公開で要望・契約が解決した場合はオフィスに戻る。
        Render();
    }

    private void DrawDetailHighlights(ScrollView view, WeekResult report)
    {
        var tile = Box("recap");
        var complete = report.Tasks.Where(t => t.CompletedThisWeek).ToList();
        var previous = report.Week > 1 ? Game.History[report.Week - 2].Customers.Count : 0;
        int delta = report.Customers.Count - previous;
        tile.Add(Text($"完了  {complete.Count}件     公開  {report.Releases.Count}件     " +
            (Game.Definition.IsBusiness ? "法人顧客" : "利用者") + $"  {delta:+0;-0;0}", "recap-title"));
        foreach (var release in PrototypePresentation.NoteHeads(report.Releases))
            tile.Add(ReportNote(release, true));
        if (complete.Count > 0) tile.Add(Text(string.Join("、", complete.Select(t => PrototypePresentation.WorkName(t.Name))) + " が完了！", "recap-copy"));
        foreach (var e in report.Employees)
            foreach (var growth in e.Growth.Where(g => g.LeveledUp))
                tile.Add(Text($"{e.Name}   {growth.Type} が Lv{growth.LevelAfter} に成長！", "recap-copy"));
        if (report.Incidents.Started) tile.Add(Text("本番障害   " + report.Incidents.Source + "   来週から復旧に取りかかれるよ。", "warning"));
        if (report.Incidents.Recovered) tile.Add(Text("復旧完了！   " + report.Incidents.Source, "recap-copy"));
        var hires = report.Hires.ToList();
        if (hires.Count > 0)
        {
            var names = hires.Select(h => Game.Candidates.Single(c => c.Id == h.SourceId).Name);
            tile.Add(Text($"第{report.Week + 1}週から{string.Join("・", names)}がなかま入り！  開発室が{report.Employees.Count + hires.Count}席に広がったよ", "recap-copy"));
        }
        foreach (var m in Game.Milestones.Entries.Where(m => m.Week == report.Week))
        {
            var stamp = Box("award-stamp");
            stamp.name = "record-" + m.Id;
            stamp.Add(new StudioMedal(m));
            var detail = Box("award-body");
            detail.Add(Text("この週の実績   " + m.Name, "stamp"));
            detail.Add(Text(PrototypePresentation.AwardEvidence(m), "stamp-evidence"));
            stamp.Add(detail);
            tile.Add(stamp);
        }
        view.Add(tile);
    }

    private void AnimateRecap(VisualElement tile)
    {
        if (_studio.Motion == StudioMotion.Off) return;
        float duration = _studio.Motion == StudioMotion.Short ? .12f : .38f;
        float start = Time.unscaledTime;
        IVisualElementScheduledItem item = null;
        item = tile.schedule.Execute(() =>
        {
            float t = Mathf.Clamp01((Time.unscaledTime - start) / duration);
            tile.style.opacity = .91f + .09f * t;
            tile.style.translate = new Translate(0, 12 * (1 - t) * (1 - t));
            if (t >= 1) item.Pause();
        }).Every(16);
    }
}
