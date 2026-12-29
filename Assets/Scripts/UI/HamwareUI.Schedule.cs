using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private enum TimeMode { Regular, Overtime, Leave }

    private static string ScheduleLabel(WeeklySchedule plan) => plan.LeaveHours > 0
        ? $"休暇 {plan.LeaveHours}h" : plan.OvertimeLimit > 0
        ? $"残業枠 {plan.OvertimeLimit}h" : $"通常 {plan.RegularHours}h";

    private static string Breakdown(int regular, int overtime, int leave) =>
        $"通常 {regular}h　／　残業 {overtime}h　／　休暇 {leave}h";

    private static int RestHours(Employee e) => e.WeeklyAvailableHours - e.RegularWorkedHours - e.Schedule.LeaveHours;

    private static string FatiguePreview(Employee e, WeeklySchedule plan, int hours) =>
        N(FatigueCalculator.CalculateNextFatigue(e.Fatigue, hours, plan));

    private void ShowSchedule()
    {
        RememberTaskScroll();
        var e = Game.Employees[_selected];
        var current = e.Schedule;
        var regular = current.RegularHours;
        var extra = current.MaximumHours - regular;
        var card = Modal($"{e.Name}の今週の時間");
        card.AddToClassList("time-plan");
        var options = Box("method-options");
        card.Add(options);
        var adjust = Box("time-adjust");
        var caption = Text("", "time-caption");
        var input = new IntegerField { name = "schedule-hours" };
        input.AddToClassList("hours-input");
        var hint = Text("", "time-hint");
        var summary = Box("time-summary");
        var total = Text("", "section-title");
        var line = Text("", "time-detail");
        var bar = Box("time-track");
        var fatigue = Text("", "time-fatigue");
        var alert = Text("", "warning");
        alert.name = "schedule-warning";
        total.name = "schedule-budget";
        fatigue.name = "schedule-fatigue";
        TimeMode mode = current.LeaveHours > 0 ? TimeMode.Leave :
            current.OvertimeLimit > 0 ? TimeMode.Overtime : TimeMode.Regular;
        int Extra() => mode == TimeMode.Overtime ? input.value : 0;
        int Leave() => mode == TimeMode.Leave ? input.value : 0;
        int Limit() => mode == TimeMode.Leave ? regular : extra;

        var apply = ActionButton("この予定にする", "apply-schedule", () =>
        {
            if (!Session.TrySetSchedule(e, Extra(), Leave(), out var reason))
            {
                alert.text = reason;
                alert.style.display = DisplayStyle.Flex;
                return;
            }
            _message = $"{e.Name}は今週「{ScheduleLabel(e.Schedule)}」。おしごとはあと{e.AvailableHours}h入れられるよ。";
            Render();
        }, "primary");

        void Segment(int hours, string style)
        {
            if (hours == 0) return;
            var part = Box(style);
            part.style.flexGrow = hours;
            bar.Add(part);
        }

        void Preview()
        {
            bool valid = e.TryPreviewSchedule(Extra(), Leave(), out var plan, out var reason);
            apply.SetEnabled(valid);
            alert.text = reason ?? "";
            alert.style.display = valid ? DisplayStyle.None : DisplayStyle.Flex;
            summary.style.display = valid ? DisplayStyle.Flex : DisplayStyle.None;
            if (!valid) return;

            int used = e.AssignedHours;
            int overtime = plan.OvertimeWorked(used);
            int normal = used - overtime;
            total.text = $"おしごと {used} / {plan.UsableCapacity}h　　あと{plan.UsableCapacity - used}h";
            bar.Clear();
            Segment(normal, "time-work");
            Segment(overtime, "time-extra");
            Segment(plan.UsableCapacity - used, "time-free");
            Segment(plan.LeaveHours, "time-leave");
            line.text = Breakdown(normal, overtime, plan.LeaveHours);
            fatigue.text = $"来週のつかれ　{N(e.Fatigue)} → {FatiguePreview(e, plan, used)}";
            if (used < plan.UsableCapacity)
                fatigue.text += $"　（{plan.UsableCapacity}h働くと {FatiguePreview(e, plan, plan.UsableCapacity)}）";
        }

        void Choose(TimeMode next)
        {
            mode = next;
            foreach (var button in options.Children())
                button.EnableInClassList("method-selected", button.name == "schedule-" + next);
            adjust.style.display = mode == TimeMode.Regular ? DisplayStyle.None : DisplayStyle.Flex;
            caption.text = mode == TimeMode.Overtime ? $"残業の上限（最大{extra}h）" : $"休暇（最大{regular}h）";
            input.SetValueWithoutNotify(mode == TimeMode.Overtime
                ? (current.OvertimeLimit > 0 ? current.OvertimeLimit : extra)
                : (current.LeaveHours > 0 ? current.LeaveHours : Math.Min(8, regular)));
            hint.text = mode switch
            {
                TimeMode.Overtime => $"通常の空き時間を超えた分が残業だよ。枠を増やしたら、おしごとを入れてね。",
                TimeMode.Leave => "休暇の分だけおしごとの時間が減るよ。あけておくより、つかれがよく取れるよ。",
                _ => $"いつもは週{regular}hまで。{regular * FatigueCalculator.NeutralUtilization:0.##}hならつかれはそのまま。短いと回復するよ。"
            };
            Preview();
        }

        options.Add(ActionButton("いつも通り", "schedule-Regular", () => Choose(TimeMode.Regular)));
        options.Add(ActionButton("残業", "schedule-Overtime", () => Choose(TimeMode.Overtime)));
        options.Add(ActionButton("休暇", "schedule-Leave", () => Choose(TimeMode.Leave)));
        adjust.Add(caption);
        adjust.Add(ActionButton("−", "schedule-minus", () => input.value = Mathf.Clamp(input.value, 1, Limit()) - 1));
        adjust.Add(input);
        adjust.Add(Text("h", "unit"));
        adjust.Add(ActionButton("＋", "schedule-plus", () => input.value = Mathf.Clamp(input.value, 0, Limit() - 1) + 1));
        adjust.Add(ActionButton("最大", "schedule-max", () => input.value = Limit()));
        input.RegisterValueChangedCallback(_ => Preview());
        card.Add(adjust);
        card.Add(hint);
        summary.Add(total);
        summary.Add(bar);
        summary.Add(line);
        summary.Add(fatigue);
        card.Add(summary);
        card.Add(alert);
        card.Add(Text("今週だけの予定だよ。来週はいつもの時間に戻るよ。", "small"));
        card.Add(apply);
        card.Add(ActionButton("変更せずに戻る", "cancel-schedule", CloseModal, "quiet"));
        Choose(mode);
    }

    private void AddScheduleSummary(VisualElement parent)
    {
        var team = Game.Employees;
        if (team.All(e => e.Schedule.IsStandard)) return;
        parent.Add(Text(Breakdown(team.Sum(e => e.RegularWorkedHours), team.Sum(e => e.OvertimeHours),
            team.Sum(e => e.Schedule.LeaveHours)), "time-detail"));
        foreach (var e in team.Where(e => !e.Schedule.IsStandard))
            parent.Add(Text($"{e.Name}　{ScheduleLabel(e.Schedule)}　／　残業 {e.OvertimeHours}h　／　" +
                $"つかれ {N(e.Fatigue)} → {FatiguePreview(e, e.Schedule, e.AssignedHours)}", "small"));
    }

    private static void AddScheduleReport(VisualElement parent, WeekResult report)
    {
        if (report.Employees.All(e => e.Schedule.IsStandard)) return;
        var summary = Box("time-summary");
        summary.name = "schedule-report";
        summary.Add(Text(Breakdown(report.Employees.Sum(e => e.RegularWorkedHours),
            report.Employees.Sum(e => e.OvertimeHours), report.Employees.Sum(e => e.Schedule.LeaveHours)), "time-detail"));
        foreach (var e in report.Employees.Where(e => !e.Schedule.IsStandard))
            summary.Add(Text($"{e.Name}　{Breakdown(e.RegularWorkedHours, e.OvertimeHours, e.Schedule.LeaveHours)}" +
                $"　つかれ {N(e.FatigueBefore)} → {N(e.FatigueAfter)}", "small"));
        parent.Add(summary);
    }
}
