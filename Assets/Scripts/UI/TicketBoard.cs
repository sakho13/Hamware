using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>カンバンを開いた時点の読取用データ。列や公開状態はセーブに持たない。</summary>
public sealed class TicketBoard
{
    public enum Lane { Todo, Doing, Done }

    public sealed class Ticket
    {
        public Guid Id { get; internal set; }
        public string Title { get; internal set; }
        public Lane Column { get; internal set; }
        public string Kind { get; internal set; }
        public TaskPurpose Purpose { get; internal set; }
        public string FeatureId { get; internal set; }
        public string FeatureName { get; internal set; }
        public Release Publication { get; internal set; }
        public string ReleaseStatus { get; internal set; }
        public bool AwaitingApproval { get; internal set; }
        public int? DueWeek { get; internal set; }
        public string Remaining { get; internal set; }
        public IReadOnlyList<Guid> Owners { get; internal set; }
        public string Assignment { get; internal set; }
        public IReadOnlyList<DevelopmentTask> Blockers { get; internal set; }
        public string ProcessWait { get; internal set; }
        public bool Editable => Column != Lane.Done && Blockers.Count == 0 && ProcessWait == null;

        // 完了列は参加した全員、未完了の列は今週の担当。未割当は完了済みを含めない。
        public bool Matches(string query, Guid? employee, string feature, string kind)
        {
            if (employee.HasValue && (employee == Guid.Empty
                ? Column == Lane.Done || Owners.Count > 0 : !Owners.Contains(employee.Value))) return false;
            if (feature != null && feature != (FeatureId ?? "") || kind != null && kind != Kind) return false;
            string term = query?.Trim();
            return string.IsNullOrEmpty(term) || Title.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0 ||
                FeatureName.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    public IReadOnlyList<Ticket> Tickets { get; }

    public TicketBoard(GameSimulation game)
    {
        var plans = game.GetAllocations().ToLookup(a => a.TaskId);
        var people = new Dictionary<Guid, HashSet<Guid>>();
        var features = new Dictionary<Guid, Feature>();
        var releases = game.Releases.ToDictionary(r => r.FeatureId);
        var ready = new HashSet<string>();
        var approval = new HashSet<string>();
        var completed = new HashSet<Guid>(game.Tasks.Where(t => t.IsCompleted).Select(t => t.Id));
        foreach (var f in game.Features)
        {
            foreach (var id in f.TaskIds) features[id] = f;
            if (releases.ContainsKey(f.Id)) continue;
            if (game.CanRelease(f.Id, out _)) ready.Add(f.Id);
            else if (!game.Process.IsFree && f.TaskIds.All(completed.Contains)) approval.Add(f.Id);
        }
        var change = game.Change;
        var deal = game.Contract;
        if (change != null && features.TryGetValue(change.TaskId, out var update))
            features[change.PlanningId] = update;
        if (deal != null && features.TryGetValue(deal.CoreId, out var contract))
            features[deal.UxId] = contract;
        foreach (var week in game.History)
        {
            var incident = week.Incidents;
            if (incident.Started)
                features[incident.TaskId] = game.Features.First(f => f.Id == incident.FeatureId);
            foreach (var result in week.Tasks)
            {
                if (!completed.Contains(result.TaskId)) continue;
                if (!people.TryGetValue(result.TaskId, out var ids))
                    people[result.TaskId] = ids = new HashSet<Guid>();
                foreach (var contribution in result.Contributions) ids.Add(contribution.EmployeeId);
            }
        }

        var tickets = new List<Ticket>();
        foreach (var task in game.Tasks)
        {
            var plan = plans[task.Id].ToList();
            decimal progress = game.ProgressThisWeek(task);
            var lane = task.IsCompleted ? Lane.Done : task.CompletedProgressHours + progress > 0 ? Lane.Doing : Lane.Todo;
            var owners = plan.Select(a => a.EmployeeId).ToList();
            string assignment = plan.Count > 0
                ? "今週　" + string.Join("  /  ", plan.Select(a => a.SpentHours == 0 ? $"{a.EmployeeName} {a.Hours}h" : $"{a.EmployeeName} 済{a.SpentHours}h・予定{a.PendingHours}h"))
                : lane == Lane.Doing ? "今週は未割当" : "未割当";
            if (task.IsCompleted)
            {
                people.TryGetValue(task.Id, out var ids);
                var staff = game.Employees.Where(e => ids?.Contains(e.Id) == true).ToList();
                owners = staff.Select(e => e.Id).ToList();
                assignment = staff.Count > 0 ? "担当　" + string.Join("・", staff.Select(e => e.Name)) : "担当記録なし";
            }
            string remaining = task.IsCompleted ? "完了" : change?.TaskId == task.Id && !change.Known
                ? $"残り {Math.Max(0, change.RemainingLow - progress):0.###}〜{change.RemainingHigh - progress:0.###}h相当"
                : task.CompletedProgressHours + progress >= task.RequiredProgressHours ? "週末に完了"
                : $"残り {task.RequiredProgressHours - task.CompletedProgressHours - progress:0.###}h" + (task.UsesFixedHours ? "" : "相当");
            features.TryGetValue(task.Id, out var feature);
            bool waiting = feature != null && approval.Contains(feature.Id);
            Release release = null;
            string status = feature == null ? "" : releases.TryGetValue(feature.Id, out release)
                ? $"W{release.Week} 公開済み　{PrototypePresentation.VersionLabel(release)}" : ready.Contains(feature.Id) ? "公開可能" : waiting
                ? game.Process.Method == DevelopmentProcess.Scrum ? "レビュー承認待ち" : "検証承認待ち"
                : "未公開";
            int? due = null;
            if (change != null && (task.Id == change.TaskId || task.Id == change.PlanningId)) due = change.DueWeek;
            if (deal != null && (task.Id == deal.CoreId || task.Id == deal.UxId && deal.ReducedWeek == 0)) due = deal.DueWeek;
            var blockers = game.GetBlockers(task).ToList();
            if (change?.TaskId == task.Id && change.NeedsSurvey && blockers.All(t => t.Id != change.PlanningId))
                blockers.Add(game.Tasks.Single(t => t.Id == change.PlanningId));
            tickets.Add(new Ticket
            {
                Id = task.Id, Title = task.Name, Column = lane, Purpose = task.Purpose, Kind = PrototypePresentation.Kind(task),
                FeatureId = feature?.Id, FeatureName = feature?.Name ?? "機能指定なし", DueWeek = due,
                Assignment = assignment, Owners = owners.AsReadOnly(), Remaining = remaining,
                Blockers = blockers.AsReadOnly(), ProcessWait = game.ProcessBlocker(task),
                Publication = release, ReleaseStatus = status, AwaitingApproval = waiting
            });
        }
        Tickets = tickets.AsReadOnly();
    }
}
