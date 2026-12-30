using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>週末に確定した記録だけを使う。次の週に要望や契約を変更しても見出しや注意は変えない。</summary>
public sealed class WeeklyRecap
{
    public enum Destination { Recovery, Change, Contract, Schedule }

    public sealed class Notice
    {
        public Destination Target { get; }
        public Guid Id { get; }
        public string Reason { get; }

        internal Notice(Destination target, string reason, Guid id = default)
        {
            Target = target;
            Reason = reason;
            Id = id;
        }
    }

    public int CustomerDelta { get; }
    public decimal SatisfactionDelta { get; }
    public string Headline { get; }
    public string Event { get; }
    public IReadOnlyList<Notice> Notices { get; }

    public WeeklyRecap(WeekResult report, CustomerState previous)
    {
        CustomerDelta = report.Customers.Count - previous.Count;
        SatisfactionDelta = report.Customers.Satisfaction - previous.Satisfaction;
        Headline = Achievement(report);
        Event = MainEvent(report);
        Notices = Priorities(report).Take(3).ToList().AsReadOnly();
    }

    private static string Achievement(WeekResult report)
    {
        string First(string name, int count) => count == 1 ? name : $"{name} ほか{count - 1}件";
        if (report.Releases.Count > 0)
            return First(report.Releases[0].Name, report.Releases.Count) + " を公開！";
        if (report.Incidents.Recovered) return "本番障害から復旧！";
        var done = report.Tasks.Where(t => t.CompletedThisWeek).ToList();
        if (done.Count > 0)
            return First(PrototypePresentation.WorkName(done[0].Name), done.Count) + " が完了！";
        if (report.WorkedHours == 0) return "今週はみんなでおやすみ";
        var top = report.Tasks.OrderByDescending(t => t.AppliedProgress).FirstOrDefault();
        return top == null ? $"みんなで {report.WorkedHours}h のおしごと" :
            $"{PrototypePresentation.WorkName(top.Name)} が {top.AppliedProgress:0.###}h相当進んだよ";
    }

    internal static string CsvOutcome(WeekResult report)
    {
        var item = report.CsvEvent;
        if (item.Choice == CsvChoice.Utf8Only) return PrototypePresentation.CsvResult(item.Choice);
        var work = report.Tasks.FirstOrDefault(t => t.TaskId == item.ExtraTaskId);
        string action = item.Choice == CsvChoice.Library ? "CSVライブラリ導入" : "CSV自動判別の自作";
        if (work?.CompletedThisWeek != true)
            return $"{action}を選択。追加作業は来週に持ち越し・公開便益2";
        string effect = work.TechnicalDebtChange > 0 ? $"技術的負債＋{work.TechnicalDebtChange}" : $"品質＋{work.QualityChange}";
        return $"{action}が完了！　{effect}・公開便益2";
    }

    private static string MainEvent(WeekResult report)
    {
        var finding = report.Findings.FirstOrDefault(f => f.Week == report.Week);
        if (finding != null)
        {
            string summary = FindingText.Summary(finding);
            if (finding.DebtChange > 0) return summary + "　技術的負債＋2";
            if (finding.RequiredTasks.Count > 0) return summary + "　" + FindingText.Progress(finding, report);
            return summary + "　" + FindingText.For(finding.Kind).Cost;
        }
        if (report.CsvEvent != null) return CsvOutcome(report);
        if (report.Incidents.Started) return $"{report.Incidents.Source}が発生したよ。";
        if (report.Incidents.Recovered) return $"{report.Incidents.Source} の復旧が完了したよ。";
        if (report.Hires.Any()) return $"来週から新しいなかまが{report.Hires.Count()}人増えるよ！";
        if (report.Change?.OfferedWeek == report.Week + 1) return $"追加要望「{report.Change.Name}」が届いたよ。";
        if (!string.IsNullOrEmpty(report.Feedback)) return report.Feedback;
        int levels = report.Employees.Sum(e => e.Growth.Count(g => g.LeveledUp));
        if (levels > 0) return $"なかまのスキルが{levels}件レベルアップ！";
        if (report.Customers.Inquiries.Any(q => !q.Resolved))
            return "お返事を待っている問い合わせがあるよ。";
        if (report.Week == 1 && report.WorkedHours == 0)
            return "最初のおしごとをなかまに頼もう。";
        if (report.Tasks.Any(t => t.CompletedThisWeek)) return "カンバンで次のリリースを確認しよう。";
        return report.WorkedHours == 0 ? "来週はなかまに何を頼もう？" :
            "カンバンで進み具合を見て、続きを頼もう。";
    }

    private static IEnumerable<Notice> Priorities(WeekResult report)
    {
        if (report.Incidents.Active)
            yield return new Notice(Destination.Recovery, $"本番障害が未解決　{report.Incidents.Source}", report.Incidents.TaskId);

        int next = report.Week + 1;
        var deadlines = new List<(int week, Notice notice)>();
        void AddDeadline(int week, Destination target, string name)
        {
            if (week > next) return;
            string when = week < next ? "期限超過" : "来週が期限";
            deadlines.Add((week, new Notice(target, $"{when}（W{week}）　{name}")));
        }

        if (report.Change?.ReleasedWeek == 0)
            AddDeadline(report.Change.DueWeek, Destination.Change, report.Change.Name);
        foreach (var deal in report.Deals.Where(d => d.AcceptedWeek > 0 && d.ReleasedWeek == 0))
            AddDeadline(deal.DueWeek, Destination.Contract, deal.Client);
        foreach (var due in deadlines.OrderBy(d => d.week)) yield return due.notice;

        foreach (var e in report.Employees.Where(e => e.FatigueAfter >= PrototypePresentation.SleepyFaceThreshold)
                     .OrderByDescending(e => e.FatigueAfter))
            yield return new Notice(Destination.Schedule, $"{e.Name} のつかれが {e.FatigueAfter:0.###}。少し休ませよう。", e.EmployeeId);
    }
}
