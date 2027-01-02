using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

/// <summary>公開済みの機能、週末の品質と次週の障害を使い、顧客の反応と次週向けの作業を準備する。</summary>
internal static class CustomerRules
{
    private const int MaxCustomers = 1000000;
    private const int MaxOpen = 5;
    private const int FaqHours = 20;

    internal static CustomerState Prepare(GameSimulation game, PreparedWeek week, IncidentState incidents,
        WeekRandom random, List<DevelopmentTask> additions, ServiceLoad load)
    {
        if (game.Definition == null || game.Releases.Count == 0) return CustomerState.Empty;

        var previous = game.Customers;
        var completed = new HashSet<Guid>(week.TaskResults.Where(t => t.CompletedThisWeek).Select(t => t.TaskId));
        var inquiries = previous.Inquiries.Where(q => !q.Resolved)
            .Select(q => q.EndWeek(completed.Contains(q.TaskId))).ToList();
        int answered = inquiries.Count(q => q.Resolved);
        int delay = inquiries.Where(q => !q.Resolved).Sum(q => Math.Min(3, q.Age));
        decimal quality = week.ProductResult.QualityAfter;
        int service = quality >= 70m ? 1 : quality < 50m ? -1 : 0;
        int outage = incidents.Active ? -4 : incidents.Recovered ? 1 : 0;
        int penalty = load?.SatisfactionPenalty(incidents.Active) ?? 0;
        decimal satisfaction = Math.Min(100m, Math.Max(0m,
            previous.Satisfaction + service + outage + answered * 3 - delay - penalty));

        // 公開条件を満たした機能だけが継続的な流入を生む。離脱対象は既存の顧客に限る。
        long benefit = game.Releases.Sum(r => (long)r.Benefit);
        int growth = (int)Math.Min(MaxCustomers, benefit * (0.5m + satisfaction / 100m));
        decimal churn = Math.Max(0m, 60m - satisfaction) / 3m
            + (incidents.Active ? 3m : 0m) + (quality < 50m ? 2m : 0m);
        int lost = (int)decimal.Ceiling(previous.Count * churn / 100m);
        int count = Math.Min(MaxCustomers, previous.Count - lost + growth);

        var faqs = game.Tasks.Where(t => t.Purpose == TaskPurpose.Faq).ToList();
        AddNextInquiry(game, quality, count, incidents.Active, random, inquiries, faqs, completed, additions);

        string unit = game.Definition.IsBusiness ? "社" : "人";
        string summary = $"公開機能による獲得 +{count - previous.Count + lost}{unit}、離脱 {lost}{unit}。" +
            $"満足度 {previous.Satisfaction} → {satisfaction}（品質 {service:+0;-0;0}、" +
            $"{(incidents.Recovered ? "復旧" : "障害")} {outage:+0;-0;0}、個別回答 {answered * 3:+0;-0;0}、滞留 {-delay:+0;-0;0}）";
        if (penalty > 0) summary += $" 応答遅延の継続 −{penalty}。";
        foreach (var faq in faqs.Where(t => completed.Contains(t.Id)))
            summary += $" 「{faq.SourceId}」のFAQ完成。今後の発生率は1/4。";
        return new CustomerState(count, satisfaction, summary, inquiries);
    }

    // 問い合わせの発生とは別に、レビューまたは導入後に得た反応を当時の週報へ残す。
    internal static string ProcessFeedback(GameSimulation game, PreparedWeek work, CustomerState customers)
    {
        if (game.Process.Method == DevelopmentProcess.Scrum &&
            work.TaskResults.Any(t => t.Purpose == TaskPurpose.Process && t.SourceId == "review" && t.CompletedThisWeek))
        {
            var waiting = game.Features.Where(f => !game.Process.Approved.Contains(f.Id)).ToList();
            var finished = waiting.FirstOrDefault(f => f.TaskIds.All(id => game.Tasks.Any(t => t.Id == id && t.IsCompleted)));
            if (finished != null)
            {
                string use = game.Definition.IsBusiness ? "実際の業務" : "毎日の家計管理";
                return $"試作レビュー　「{finished.Name}」を{use}で試したいです。";
            }
            if (waiting.Count == 0) return $"試作レビュー　現在の満足度は{customers.Satisfaction}です。";
            var target = waiting[0];
            var missing = game.Tasks.First(t => target.TaskIds.Contains(t.Id) && !t.IsCompleted);
            return $"試作レビュー　「{target.Name}」を試すために「{missing.Name}」が必要です。";
        }
        if (game.Process.Method != DevelopmentProcess.Waterfall) return null;
        var launched = game.Releases.Where(r => r.Week == game.CurrentWeek - 1).Select(r => r.Name).ToList();
        if (launched.Count == 0) return null;
        return $"導入後の反応　{string.Join("、", launched)}　／　満足度 {customers.Satisfaction}　" +
            $"新着の問い合わせ {customers.Inquiries.Count(q => q.Age == 0 && !q.Resolved)}件";
    }

    private static void AddNextInquiry(GameSimulation game, decimal quality, int count, bool outage,
        WeekRandom random, List<Inquiry> inquiries, List<DevelopmentTask> faqs, HashSet<Guid> completed,
        List<DevelopmentTask> additions)
    {
        // 対応やFAQの有無だけで後続の抽選列がずれないよう、上限時も同じ3回を消費する。
        decimal topicDraw = random.Draw();
        decimal sourceDraw = random.Draw();
        decimal chanceDraw = random.Draw();
        if (count == 0 || inquiries.Count(q => !q.Resolved) >= MaxOpen) return;

        bool business = game.Definition.IsBusiness;
        string topic = SelectTopic(game.Releases, outage, topicDraw);
        string source = (business ? "法人 #" : "利用者 #")
            + (1 + (int)(sourceDraw * count)).ToString(CultureInfo.InvariantCulture);
        if (business && inquiries.Any(q => !q.Resolved && q.Source == source && q.Topic == topic)) return;

        var faq = faqs.SingleOrDefault(t => t.SourceId == topic);
        bool covered = faq != null && (faq.IsCompleted || completed.Contains(faq.Id));
        int firstFeedback = game.Releases[0].Week + game.Process.FeedbackDelay;
        if (game.CurrentWeek < firstFeedback) return;
        bool launch = firstFeedback == game.CurrentWeek;
        if (!launch && chanceDraw >= Probability(business, count, quality, outage, covered)) return;

        string id = "Q-" + checked(game.CurrentWeek + 1).ToString(CultureInfo.InvariantCulture);
        var answer = new DevelopmentTask(game.NextId(additions.Count), $"個別回答 {id}・{source} {topic}",
            business ? 12 : 6, TaskType.CustomerSupport, TaskPurpose.Answer, id);
        additions.Add(answer);
        inquiries.Add(new Inquiry(id, topic, source, answer.Id));
        if (faq == null)
            additions.Add(new DevelopmentTask(game.NextId(additions.Count), "FAQ作成・" + topic, FaqHours,
                TaskType.CustomerSupport, TaskPurpose.Faq, topic));
    }

    internal static decimal Probability(bool business, int count, decimal quality, bool outage, bool covered)
    {
        if (count == 0) return 0m;
        decimal demand = business ? 0.30m : 0.20m + Math.Min(0.45m, count / 1000m);
        decimal chance = Math.Min(0.95m, demand + (100m - quality) / 300m + (outage ? 0.30m : 0m));
        return covered ? chance / 4m : chance;
    }

    private static string SelectTopic(IReadOnlyList<Release> releases, bool outage, decimal draw)
    {
        if (outage && draw < 0.5m) return "障害時の再試行手順";
        if (outage) draw = (draw - 0.5m) * 2m;
        var release = releases[(int)(draw * releases.Count)];
        switch (release.FeatureId)
        {
            case "entry": return "収支の修正方法";
            case "chart": return "グラフの月切替";
            case "ux": return "入力候補の解除";
            case "csv": return "CSVの文字コード指定";
            case "roles": return "部署別の閲覧制限";
            case "audit": return "監査ログの保存期間";
            default: return release.Name + "の使い方";
        }
    }
}
