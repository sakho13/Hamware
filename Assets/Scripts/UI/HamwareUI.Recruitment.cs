using System.Linq;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private void ShowRecruitment(string message = "", bool failed = false)
    {
        if (Session.IsShowingReport) return;
        // 再描画時は背後の週間割当・選択中の社員・残り枠も同じ計画に揃える。
        if (Root.Q("overlay") != null)
        {
            if (!failed && message.Length > 0) _message = message;
            Render();
        }
        var card = Modal($"採用候補   ／   残り {Game.RemainingHireSlots} 枠");
        card.AddToClassList("recruitment");
        var staff = Box("actions");
        staff.Add(Text("担当者", "section-title"));
        for (int i = 0; i < Game.Employees.Count; ++i)
        {
            int index = i;
            var e = Game.Employees[index];
            staff.Add(ActionButton($"{e.Name}   残り {e.AvailableHours}h", "interviewer-" + e.Id,
                () => { _selected = index; ShowRecruitment(); }, index == _selected ? "primary" : "quiet"));
        }
        card.Add(staff);
        card.Add(Text($"面談は合計{RecruitmentCandidate.InterviewHours}h。週や担当者を分けられます。面談を終えた翌週以降に採用を決めると、その次の週から働けます。", "muted"));
        var scroll = new ScrollView();
        var row = Box("candidate-row");
        int variant = 2;
        foreach (var c in Game.Candidates) row.Add(CandidateCard(c, variant++));
        scroll.Add(row);
        card.Add(scroll);
        var status = Text(message.Length == 0 ? "肩書きは得意分野の目安です。加入後はどの仕事も担当できます。" : message,
            failed ? "warning" : "growth-note");
        status.name = "recruit-status";
        card.Add(status);
        card.Add(ActionButton("計画に戻る", "close-recruit", () =>
        {
            _message = $"採用枠は残り{Game.RemainingHireSlots}人。週の確定までは面談と採用を変更できます。";
            Render();
        }, "quiet"));
    }

    private VisualElement CandidateCard(RecruitmentCandidate c, int variant)
    {
        var employee = Game.Employees[_selected];
        var panel = Box("candidate");
        panel.name = "candidate-" + c.Id;
        var heading = Box("task-heading");
        heading.Add(Hamster(0, variant));
        var info = Box("candidate-name");
        info.Add(Text(c.Name, "section-title"));
        info.Add(Text(c.Template, "badge"));
        heading.Add(info);
        panel.Add(heading);
        foreach (var skill in c.Skills)
        {
            var line = Box("skill-row");
            line.Add(Text(skill.Type.ToString(), "assignments"));
            line.Add(Text($"Lv{skill.Level}", "badge"));
            panel.Add(line);
        }
        var owner = Game.HiringOwner(c.Id);
        if (c.Joined)
            panel.Add(Text("加入済み", "growth-note"));
        else if (owner != null)
        {
            panel.Add(Text($"Week {Game.CurrentWeek + 1} に加入予定", "growth-note"));
            panel.Add(Text($"手続き   {owner.Name}  {RecruitmentCandidate.HiringHours}h", "small"));
            panel.Add(ActionButton("採用を取り消す", "cancel-hire-" + c.Id, () =>
            {
                bool ok = Session.TryCancelHire(c.Id, out var reason);
                ShowRecruitment(ok ? $"{c.Name} の採用予定を取り消しました。" : reason, !ok);
            }));
        }
        else if (Game.RemainingHireSlots == 0)
            panel.Add(Text("採用枠が残っていません。", "warning"));
        else if (c.Interviewed)
        {
            panel.Add(Text($"面談完了   ／   週{RecruitmentCandidate.WeeklyHours}h勤務", "growth-note"));
            var hire = ActionButton($"採用を決める  {RecruitmentCandidate.HiringHours}h", "hire-" + c.Id, () =>
            {
                bool ok = Session.TryHire(employee, c.Id, out var reason);
                ShowRecruitment(ok ? $"{c.Name} が翌週から加入します。" : reason, !ok);
            }, "primary");
            bool enabled = Game.CanHire(employee, c.Id, out var blocker);
            hire.SetEnabled(enabled);
            panel.Add(hire);
            if (!enabled) panel.Add(Text(blocker, "warning"));
        }
        else
        {
            int planned = Game.PlannedInterviewHours(c.Id);
            int current = Game.PlannedInterviewHours(c.Id, employee);
            int remaining = RecruitmentCandidate.InterviewHours - c.InterviewedHours - planned;
            panel.Add(Text($"面談済み {c.InterviewedHours}h   ＋   今週 {planned}h", "growth-note"));
            var assignments = Game.Employees.Where(e => Game.PlannedInterviewHours(c.Id, e) > 0)
                .Select(e => $"{e.Name} {Game.PlannedInterviewHours(c.Id, e)}h");
            panel.Add(Text(planned > 0 ? string.Join(" ／ ", assignments) : "今週の担当者は未設定です。", "small"));
            var edit = Box("task-edit");
            var input = new IntegerField { name = "interview-hours-" + c.Id,
                value = current > 0 ? current : System.Math.Min(remaining, employee.AvailableHours) };
            input.AddToClassList("hours-input");
            input.tooltip = $"{employee.Name} の今週の合計面談時間。0で取消";
            edit.Add(input);
            edit.Add(Text("h", "unit"));
            var interview = ActionButton("面談を設定", "interview-" + c.Id, () =>
            {
                bool ok = Session.TrySetInterviewHours(employee, c.Id, input.value, out var reason);
                ShowRecruitment(ok ? $"{employee.Name} の {c.Name} との面談を {input.value}h に設定しました。" : reason, !ok);
            });
            interview.SetEnabled(current > 0 || (remaining > 0 && employee.AvailableHours > 0));
            edit.Add(interview);
            panel.Add(edit);
            if (remaining > 0 && current == 0 && employee.AvailableHours == 0)
                panel.Add(Text("担当者の残り時間がありません。", "warning"));
            else panel.Add(Text(remaining == 0 ? "今週の確定で面談完了です。" : $"あと {remaining}h 必要です。0hで取消。", "small"));
        }
        return panel;
    }

    private static void DrawRecruitmentReport(VisualElement scroll, WeekResult report)
    {
        var work = report.Tasks.Where(t => t.Purpose == TaskPurpose.Interview || t.Purpose == TaskPurpose.Hiring).ToList();
        if (work.Count == 0) return;
        scroll.Add(Text("採用活動", "section-title"));
        foreach (var task in work)
        {
            string detail = task.Purpose == TaskPurpose.Hiring
                ? $"Week {report.Week + 1} から加入（週{RecruitmentCandidate.WeeklyHours}h）"
                : $"累計 {task.ProgressAfter:0}/{task.RequiredProgress}h" + (task.CompletedThisWeek ? "   面談完了" : "");
            var line = Text($"{task.Name}   ／   {detail}", "report-line");
            line.name = "recruit-result-" + task.SourceId;
            scroll.Add(line);
            scroll.Add(Text(string.Join(" ／ ", task.Contributions.Select(c => $"{c.EmployeeName} {c.WorkedHours}h")), "small"));
        }
    }
}
