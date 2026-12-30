using System.Linq;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private StudioActivity[] _roster;

    // カメラと時計の操作を維持し、時間枠の境界だけで名簿と予定を更新する。
    private void RefreshWork()
    {
        var activities = StudioActivity.From(Game);
        var returns = Game.Employees.Where((e, i) => _roster[i].Away && !activities[i].Absent && activities[i].SalesHours > 0)
            .Select(e => $"{e.Name}「ただいま！」 {SalesSummary(e)}").ToList();
        if (returns.Count > 0)
        {
            var status = Root.Q<Label>("status");
            status.text = string.Join("　", returns);
            status.tooltip = status.text;
        }
        _studio.Bind(Game, _selected, activities);
        var team = Root.Q(className: "team-dock");
        var page = team.parent;
        int index = page.IndexOf(team);
        team.RemoveFromHierarchy();
        page.Insert(index, DrawTeam(activities));
        if (_view != OfficeView.Work) return;
        RememberTaskScroll();
        _discardHourDrafts = null;
        var planner = Root.Q("planner");
        var workspace = planner.parent;
        planner.RemoveFromHierarchy();
        workspace.Add(DrawPlanner());
    }

    private void ShowWorkOrder()
    {
        var employee = Game.Employees[_selected];
        var card = Modal(employee.Name + "のおしごと順");
        var jobs = Game.GetAllocations().Where(a => a.EmployeeId == employee.Id).ToList();
        var summary = Text($"使った時間 {employee.SpentHours}h　　これから {employee.PendingHours}h　　空き {employee.AvailableHours}h", "work-summary");
        summary.name = "work-summary";
        card.Add(summary);
        card.Add(Text("残りの予定を上から順に進めるよ。昼休みと休暇はおやすみ。", "modal-copy"));
        var list = new ScrollView();
        list.style.flexShrink = 1;
        card.Add(list);
        int number = 0;
        foreach (var job in jobs.OrderBy(j => j.PendingHours == 0))
        {
            var row = Box("work-step");
            var heading = Box("task-heading");
            string label = job.PendingHours == 0 ? "済" : (++number).ToString("00");
            heading.Add(Text(label, "badge"));
            heading.Add(Text(PrototypePresentation.WorkName(job.TaskName), "task-title"));
            row.Add(heading);
            var progress = new ProgressBar
            {
                name = "work-step-" + job.TaskId,
                value = 100f * job.SpentHours / job.Hours,
                title = $"使った時間 {job.SpentHours} / {job.Hours}h　　残り {job.PendingHours}h"
            };
            row.Add(progress);
            list.Add(row);
        }
        if (jobs.Count == 0) list.Add(Text("予定はまだないよ。あいた時間はおやすみになるよ。", "tip"));
        card.Add(Text("予定を0hにすると、これからの分だけ外せるよ。成果の確定は週末だよ。", "small"));
        card.Add(ActionButton("予定に戻る", "close-modal", CloseModal, "primary"));
    }
}
