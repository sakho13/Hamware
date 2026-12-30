using System;
using System.Linq;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private static string ClockText(WeekClock time) =>
        $"{"月火水木金"[time.Day]}曜 {time.Hour:00}:{time.Minute:00}";
    private static string PublishedTime(Release release) =>
        $"第{release.Week}週 " + (release.PublishedAt.HasValue ? ClockText(release.PublishedAt.Value) : "時刻不明");
    private static string BookingTime(ReleaseBooking booking) => $"W{booking.Week} {ClockText(booking.Time)}";

    private void ShowReleaseCalendar(Action back)
    {
        if (Session.IsShowingReport) return;
        var previous = Game.Booking;
        var panel = Modal("リリースカレンダー");
        panel.name = "release-calendar";
        panel.AddToClassList("calendar-window");
        bool editing = previous != null;
        int week = previous?.Week ?? Game.CurrentWeek;
        int day = previous?.Time.Day ?? Game.Clock.Day;
        int hour = previous?.Time.Hour ?? 17;
        if (!Game.CanBookAt(week, day, hour))
        {
            if (Game.Clock.Hour < 18) hour = Game.Clock.Hour + 1;
            else
            {
                if (++day == 5) { day = 0; week++; }
                hour = 9;
            }
        }
        Version major = Game.NextMajorVersion;
        Version target = previous != null && previous.TargetVersion == major ? major : Game.NextFeatureVersion;
        var now = Text($"現在　W{Game.CurrentWeek} {ClockText(Game.Clock)}　　{ProductionLabel}" +
            (editing ? $"　　 予約中　{BookingTime(previous)}　v{previous.TargetVersion}" : ""), "calendar-now");
        panel.Add(now);
        var body = Box("calendar-body");
        panel.Add(body);
        var left = Box("calendar-picker");
        body.Add(left);
        var weekRow = Box("calendar-row");
        var days = Box("calendar-row");
        var times = new[] { Box("calendar-row"), Box("calendar-row") };
        var versions = Box("calendar-row");
        left.Add(weekRow);
        left.Add(Text("曜日", "section-title"));
        left.Add(days);
        left.Add(Text("公開する時刻", "section-title"));
        foreach (var row in times) left.Add(row);
        left.Add(Text("次の版", "section-title"));
        left.Add(versions);
        var right = Box("calendar-preview");
        body.Add(right);
        var selected = Text("", "calendar-selection");
        selected.name = "calendar-selection";
        right.Add(selected);
        var details = new ScrollView { name = "calendar-targets" };
        right.Add(details);
        var note = Text("予約時刻に時計が止まります。公開する前に、もう一度内容を確認できます。", "small");
        right.Add(note);
        var footer = Box("draft-footer");
        panel.Add(footer);
        footer.Add(ActionButton("戻る", "calendar-back", back, "quiet"));
        if (editing)
            footer.Add(ActionButton("予約を取り消す", "calendar-cancel", () => CancelBooking(previous), "quiet"));
        var save = ActionButton(editing ? "この内容で変更する" : "この日時に予約する", "calendar-save", () =>
        {
            if (Game.Booking != previous) return;
            if (!Session.TryBookRelease(week, day, hour, target, out var reason))
            {
                note.text = reason;
                return;
            }
            FinishBookingAction($"{BookingTime(Game.Booking)} に v{target} の公開を予約したよ。");
        }, "primary");
        footer.Add(save);

        void Option(VisualElement row, string title, string key, Action select, bool active, bool enabled = true)
        {
            var button = ActionButton(title, key, () => { select(); Refresh(); }, "calendar-option");
            button.EnableInClassList("calendar-chosen", active);
            button.SetEnabled(enabled);
            row.Add(button);
        }

        void Refresh()
        {
            weekRow.Clear();
            days.Clear();
            foreach (var row in times) row.Clear();
            versions.Clear();
            Option(weekRow, "‹  前の週", "calendar-prev", () => week--, false, week > Game.CurrentWeek);
            weekRow.Add(Text($"第 {week} 週", "calendar-week"));
            Option(weekRow, "次の週  ›", "calendar-next", () => week++, false, Game.CanBookAt(week + 1, 0, 9));
            for (int i = 0; i < 5; i++)
            {
                int d = i;
                Option(days, "月火水木金"[d] + "曜", "calendar-day-" + d, () => day = d, day == d,
                    Game.CanBookAt(week, d, 18));
            }
            for (int i = 9; i <= 18; i++)
            {
                int h = i;
                Option(times[(h - 9) / 5], $"{h:00}:00", "calendar-hour-" + h, () => hour = h, hour == h,
                    Game.CanBookAt(week, day, h));
            }
            Option(versions, $"機能追加　v{Game.NextFeatureVersion}", "calendar-feature",
                () => target = Game.NextFeatureVersion, target == Game.NextFeatureVersion);
            if (major != null)
                Option(versions, $"大きな変更　v{major}", "calendar-major", () => target = major, target == major);
            bool future = Game.CanBookAt(week, day, hour);
            selected.text = $"W{week}　{"月火水木金"[day]}曜 {hour:00}:00　　v{target}";
            save.SetEnabled(future && Game.ReleaseDraft.Count > 0);
            details.Clear();
            if (!future) details.Add(Text("これからの日時を選んでね。", "warning"));
            if (editing && !previous.FeatureIds.SequenceEqual(Game.ReleaseDraft))
                details.Add(Text("下書きが変わっています。変更すると今の下書きで予約を置き換えます。", "warning"));
            if (Game.ReleaseDraft.Count == 0)
                details.Add(Text("「次のリリース」で機能を選んでね。", "tip"));
            foreach (string id in Game.ReleaseDraft)
            {
                var feature = Game.Features.Single(f => f.Id == id);
                details.Add(Text(feature.Name, "section-title"));
                details.Add(Text(ReleaseTiming(feature, week), "calendar-impact"));
                bool ready = Game.CanRelease(id, out string why);
                details.Add(Text(ready ? "公開可能" : why, ready ? "draft-ready" : "warning"));
            }
        }
        Refresh();
    }

    private string ReleaseTiming(Feature feature, int week)
    {
        string Benefit(int scheduled)
        {
            int current = Game.ReleaseBenefit(feature);
            return scheduled == current ? $"公開便益 ＋{scheduled}" :
                $"公開便益　今週 ＋{current} → 予約週 ＋{scheduled}";
        }

        var deal = Game.Contract;
        var change = Game.Change;
        if (deal?.Id == feature.Id)
            return $"納期 W{deal.DueWeek}　{Benefit(deal.ReleaseBenefit(week))}" +
                (week > deal.DueWeek ? "\n納期超過。未公開のまま納期を迎えると、週末ごとに契約先の満足度が10下がります。" : "　期限内");
        if (change?.FeatureId == feature.Id)
            return $"公開期限 W{change.DueWeek}　{Benefit(change.ReleaseBenefit(week))}" +
                (week > change.DueWeek ? "　期限超過" : "　期限内");
        return $"納期なし　公開便益 ＋{feature.Benefit}";
    }

    private void ShowBookingDue()
    {
        var booking = Game.Booking;
        if (!Game.BookingDue || Session.IsShowingReport) return;
        if (Game.DecisionPending || Game.CanPublishBooking(booking, out _) && Session.TryInspectRelease(booking.FeatureIds))
        {
            ShowDecision();
            return;
        }
        var panel = Modal("公開予約の時刻だよ");
        panel.name = "booking-due";
        panel.AddToClassList("publish-window");
        panel.Add(Text($"{BookingTime(booking)}　　{ProductionLabel} → 予約 v{booking.TargetVersion}", "calendar-now"));
        var list = new ScrollView();
        panel.Add(list);
        foreach (string id in booking.FeatureIds)
            list.Add(ReleaseSummary(Game.Features.Single(f => f.Id == id)));
        bool ready = Game.CanPublishBooking(booking, out string reason);
        AddReleaseReview(panel, true);
        var status = Text(ready ? "この内容で公開しますか？" : "公開を保留中　" + reason, ready ? "small" : "warning");
        status.name = "booking-status";
        panel.Add(status);
        var buttons = Box("draft-footer");
        panel.Add(buttons);
        buttons.Add(ActionButton("予約を取り消す", "booking-cancel", () => CancelBooking(booking), "quiet"));
        buttons.Add(ActionButton("日時を変更", "booking-edit", () => ShowReleaseCalendar(ShowBookingDue)));
        buttons.Add(ActionButton("下書きへ", "booking-draft", () => ShowReleaseDraft(new BoardView())));
        var publish = ActionButton("公開する", "booking-publish", () =>
        {
            if (Session.TryPublishBooking(booking, out string why))
                FinishBookingAction($"v{booking.TargetVersion} で{booking.FeatureIds.Count}件を公開しました。");
            else status.text = why;
        }, "primary");
        publish.SetEnabled(ready);
        buttons.Add(publish);
    }

    private void CancelBooking(ReleaseBooking booking)
    {
        if (Session.TryCancelBooking(booking))
            FinishBookingAction("公開予約を取り消したよ。下書きは残してあるよ。");
    }

    private void FinishBookingAction(string message)
    {
        _message = message;
        Render();
        if (Game.DeadlinePending) HandleStop(Session.SkipClock());
        else if (Game.Clock.IsWeekEnd) ConfirmWeek();
    }
}
