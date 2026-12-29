using System.Linq;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private string RoomForFriends => Game.RemainingHireSlots == 0 ? "満員" : $"あと{Game.RemainingHireSlots}人";

    private void ShowRecruitment(string message = "", bool failed = false)
    {
        if (Session.IsShowingReport) return;
        // 再描画時は背後の週間割当・選択中の社員・残り枠も同じ計画に揃える。
        if (Root.Q("overlay") != null)
        {
            if (!failed && message.Length > 0) _message = message;
            Render();
        }
        var card = Modal($"なかま探し   ／   {RoomForFriends}");
        card.AddToClassList("recruitment");
        var staff = Box("actions");
        staff.Add(Text("だれに頼む？", "section-title"));
        for (int i = 0; i < Game.Employees.Count; ++i)
        {
            int index = i;
            var e = Game.Employees[index];
            staff.Add(ActionButton($"{e.Name}   残り {e.AvailableHours}h", "interviewer-" + e.Id,
                () => { _selected = index; ShowRecruitment(); }, index == _selected ? "primary" : "quiet"));
        }
        card.Add(staff);
        card.Add(Text($"おはなしは合計{RecruitmentCandidate.InterviewHours}h。何週かに分けても、みんなで分けてもOK！ 終わった翌週から誘えて、誘った次の週になかまになるよ。", "muted"));
        var scroll = new ScrollView();
        var row = Box("candidate-row");
        int variant = 2;
        foreach (var c in Game.Candidates) row.Add(CandidateCard(c, variant++));
        scroll.Add(row);
        card.Add(scroll);
        var status = Text(message.Length == 0 ? "肩書きは得意なことのヒント。なかまになったら、どのおしごとも頼めるよ。" : message,
            failed ? "warning" : "growth-note");
        status.name = "recruit-status";
        card.Add(status);
        card.Add(ActionButton("予定に戻る", "close-recruit", () =>
        {
            _message = "週を進めるまでは、おはなしもお誘いも変更できるよ。";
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
            panel.Add(Text("もうなかまだよ", "growth-note"));
        else if (owner != null)
        {
            panel.Add(Text($"第{Game.CurrentWeek + 1}週からなかま入り！", "growth-note"));
            panel.Add(Text($"お迎えの準備{owner.Name}  {RecruitmentCandidate.HiringHours}h", "small"));
            panel.Add(ActionButton("お誘いを取り消す", "cancel-hire-" + c.Id, () =>
            {
                bool ok = Session.TryCancelHire(c.Id, out var reason);
                ShowRecruitment(ok ? $"{c.Name}へのお誘いを取り消したよ。" : reason, !ok);
            }));
        }
        else if (Game.RemainingHireSlots == 0)
            panel.Add(Text("今はもう満員だよ。", "warning"));
        else if (c.Interviewed)
        {
            panel.Add(Text($"おはなし済み   ／   週{RecruitmentCandidate.WeeklyHours}h働けるよ", "growth-note"));
            var hire = ActionButton($"なかまに誘う   {RecruitmentCandidate.HiringHours}h", "hire-" + c.Id, () =>
            {
                bool ok = Session.TryHire(employee, c.Id, out var reason);
                ShowRecruitment(ok ? $"{c.Name}が来週からなかまになるよ！" : reason, !ok);
            }, "primary");
            bool enabled = Game.CanHire(employee, c.Id, out var blocker);
            hire.SetEnabled(enabled);
            panel.Add(hire);
            if (!enabled) panel.Add(Text(blocker, "warning"));
        }
        else
        {
            int planned = Game.PlannedInterviewHours(c.Id);
            int spent = Game.SpentOn(employee, TaskPurpose.Interview, c.Id);
            int current = Game.PlannedInterviewHours(c.Id, employee) - spent;
            int remaining = RecruitmentCandidate.InterviewHours - c.InterviewedHours - planned;
            panel.Add(Text($"おはなし {c.InterviewedHours}h   ＋   今週 {planned}h", "growth-note"));
            var assignments = Game.Employees.Where(e => Game.PlannedInterviewHours(c.Id, e) > 0)
                .Select(e => $"{e.Name} {Game.PlannedInterviewHours(c.Id, e)}h");
            panel.Add(Text(planned > 0 ? string.Join(" ／ ", assignments) : "今週はまだ予定がないよ。", "small"));
            var edit = Box("task-edit");
            if (spent > 0) panel.Add(Text($"{employee.Name}は {spent}h おはなし済み。入力はこれからの分だよ。", "small"));
            var input = new IntegerField { name = "interview-hours-" + c.Id,
                value = current > 0 ? current : System.Math.Min(remaining, employee.AvailableHours) };
            input.AddToClassList("hours-input");
            input.tooltip = $"{employee.Name}が今週おはなしする時間。0で取り消せるよ。";
            edit.Add(input);
            edit.Add(Text("h", "unit"));
            var interview = ActionButton("おはなしする", "interview-" + c.Id, () =>
            {
                bool ok = Session.TrySetInterviewHours(employee, c.Id, input.value, out var reason);
                string message = input.value == 0 ? $"{employee.Name}と{c.Name}のおはなしを取り消したよ。"
                    : $"{employee.Name}と{c.Name}のおはなしを {input.value}h にしたよ。";
                ShowRecruitment(ok ? message : reason, !ok);
            });
            interview.SetEnabled(current > 0 || (remaining > 0 && employee.AvailableHours > 0));
            edit.Add(interview);
            panel.Add(edit);
            if (remaining > 0 && current == 0 && employee.AvailableHours == 0)
                panel.Add(Text("今週の空き時間がないよ。", "warning"));
            else panel.Add(Text(remaining == 0 ? "来週から誘えるよ！" : $"あと {remaining}h。0hで取り消せるよ。", "small"));
        }
        return panel;
    }

    private static void DrawRecruitmentReport(VisualElement scroll, WeekResult report)
    {
        var work = report.Tasks.Where(t => t.Purpose == TaskPurpose.Interview || t.Purpose == TaskPurpose.Hiring).ToList();
        if (work.Count == 0) return;
        scroll.Add(Text("なかま探し", "section-title"));
        foreach (var task in work)
        {
            string detail = task.Purpose == TaskPurpose.Hiring
                ? $"第{report.Week + 1}週からなかま入り（週{RecruitmentCandidate.WeeklyHours}h）"
                : $"累計 {task.ProgressAfter:0}/{task.RequiredProgress}h" + (task.CompletedThisWeek ? "   おはなし完了" : "");
            var line = Text($"{PrototypePresentation.WorkName(task.Name)}   ／   {detail}", "report-line");
            line.name = "recruit-result-" + task.SourceId;
            scroll.Add(line);
            scroll.Add(Text(string.Join(" ／ ", task.Contributions.Select(c => $"{c.EmployeeName} {c.WorkedHours}h")), "small"));
        }
    }
}
