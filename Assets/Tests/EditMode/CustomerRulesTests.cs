using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

public sealed class CustomerRulesTests
{
    private static GameSimulation Ready(string product = "household")
    {
        var game = ProductCatalog.Create(product);
        game.DrawOverride = () => 0.2m; // 障害なし・FAQ未整備なら問い合わせあり
        for (int i = 0; i < 2; i++)
            Assert.IsTrue(game.TryAllocateHours(game.Employees[i], game.Tasks[i], 40));
        if (product == "business")
        {
            Assert.IsTrue(game.TrySetSchedule(game.Employees[0], 8, 0, out _));
            Assert.AreEqual(ClockStop.Development, game.SkipToNextStop());
            Assert.IsTrue(game.TryResolveCsv(game.CsvEvent, CsvChoice.Library));
            Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks.Last(), 8));
        }
        game.AdvanceWeek();
        Assert.IsTrue(game.Tasks[0].IsCompleted && game.Tasks[1].IsCompleted);
        Assert.AreEqual(0, game.Customers.Count);
        Assert.IsEmpty(game.Customers.Inquiries);
        Assert.IsTrue(game.TryRelease(game.Features[0].Id, out var reason), reason);
        return game;
    }

    [TestCase("household", "利用者 #", "収支の修正方法", 6, 12)]
    [TestCase("business", "法人 #", "CSVの文字コード指定", 12, 2)]
    public void Launch_CreatesProductSpecificRequestForNextPlan(string product, string source,
        string topic, int hours, int benefit)
    {
        var game = Ready(product);
        var report = game.AdvanceWeek();
        Assert.AreEqual(0, report.WorkedHours);
        Assert.AreEqual(benefit, game.Releases.Single().Benefit);
        Assert.AreEqual((int)(benefit * (0.5m + game.Customers.Satisfaction / 100m)), game.Customers.Count);
        var inquiry = report.Customers.Inquiries.Single();
        StringAssert.StartsWith(source, inquiry.Source);
        Assert.AreEqual(topic, inquiry.Topic);
        Assert.AreEqual(0, inquiry.Age);
        Assert.IsFalse(inquiry.Resolved);
        var answer = game.Tasks.Single(t => t.Id == inquiry.TaskId);
        Assert.AreEqual(TaskType.CustomerSupport, answer.Type);
        Assert.AreEqual(TaskPurpose.Answer, answer.Purpose);
        Assert.AreEqual(inquiry.Id, answer.SourceId);
        Assert.AreEqual(hours, answer.RequiredProgressHours);
        Assert.AreEqual(0m, answer.CompletedProgressHours);
        Assert.AreEqual(topic, game.Tasks.Single(t => t.Purpose == TaskPurpose.Faq).SourceId);
    }

    [Test]
    public void Business_DoesNotDuplicateOpenRequestForSameCompanyAndTopic()
    {
        var game = Ready("business");
        var first = game.AdvanceWeek().Customers.Inquiries.Single();
        var repeated = game.AdvanceWeek().Customers.Inquiries.Single();
        Assert.AreEqual(first.Id, repeated.Id);
        Assert.AreEqual(1, repeated.Age);
        // 取引先が異なれば同じ機能への要望も別の依頼として受け付ける。
        var draws = new Queue<decimal>(new[] { 0.9m, 0.2m, 0.9m, 0.1m });
        game.DrawOverride = () => draws.Dequeue();
        var other = game.AdvanceWeek().Customers.Inquiries.Single(q => q.Age == 0);
        Assert.AreNotEqual(first.Source, other.Source);
        Assert.AreEqual(first.Topic, other.Topic);
        Assert.AreNotEqual(first.TaskId, other.TaskId);
    }

    [Test]
    public void Answer_OnlyResolvesOneRequest_WithoutRewritingEarlierReports()
    {
        var game = Ready();
        var first = game.AdvanceWeek().Customers.Inquiries.Single();
        var next = game.AdvanceWeek().Customers.Inquiries.Single(q => q.Id != first.Id);
        var answer = game.Tasks.Single(t => t.Id == first.TaskId);
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], answer, 10));
        var report = game.AdvanceWeek();
        Assert.AreEqual(first.Id, report.Customers.Inquiries.Single(q => q.Resolved).Id);
        Assert.IsFalse(report.Customers.Inquiries.Single(q => q.Id == next.Id).Resolved);
        Assert.AreEqual(1, report.Customers.Inquiries.Single(q => q.Id == next.Id).Age);
        Assert.AreEqual(0m, report.Tasks.Single().QualityChange);
        Assert.AreEqual(0m, report.Tasks.Single().TechnicalDebtChange);
        Assert.IsFalse(first.Resolved);
        Assert.AreEqual(0, first.Age);
        Assert.IsFalse(game.TryAllocateHours(game.Employees[1], answer, 1));
        var later = game.AdvanceWeek();
        Assert.IsFalse(later.Customers.Inquiries.Any(q => q.Id == first.Id || q.Resolved));
    }

    [Test]
    public void Faq_AppliesAtCompletionToMatchingTopicOnly_WithoutClosingExistingRequests()
    {
        var game = Ready();
        var first = game.AdvanceWeek().Customers.Inquiries.Single();
        var faq = game.Tasks.Single(t => t.Purpose == TaskPurpose.Faq);
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], faq, 20));
        var report = game.AdvanceWeek();
        StringAssert.Contains(first.Topic, report.Customers.Summary);
        Assert.IsTrue(faq.IsCompleted);
        Assert.AreEqual(first.Id, report.Customers.Inquiries.Single().Id);
        Assert.IsFalse(report.Customers.Inquiries.Single().Resolved);
        // 公開済み機能と別種の障害問い合わせは同じ抽選値でも抑制されない。
        var draws = new Queue<decimal>(new[] { 0m, 0.2m, 0.2m, 0.2m });
        game.DrawOverride = () => draws.Dequeue();
        var outage = game.AdvanceWeek();
        Assert.IsTrue(outage.Incidents.Started);
        var added = outage.Customers.Inquiries.Single(q => q.Age == 0);
        Assert.AreNotEqual(first.Topic, added.Topic);
        Assert.AreEqual(2, game.Tasks.Count(t => t.Purpose == TaskPurpose.Faq));
        Assert.AreEqual(1, game.Tasks.Count(t => t.Purpose == TaskPurpose.Faq && t.SourceId == first.Topic));
    }

    [Test]
    public void RepeatedRequests_KeepBacklogBounded_RespondingImprovesRetention()
    {
        var idle = Ready();
        var active = Ready();
        for (int week = 0; week < 30; week++)
        {
            foreach (var item in active.Customers.Inquiries.Where(q => !q.Resolved))
            {
                var task = active.Tasks.Single(t => t.Id == item.TaskId);
                Assert.IsTrue(active.TryAllocateHours(active.Employees[1], task, 10));
            }
            active.AdvanceWeek();
            idle.AdvanceWeek();
            Assert.That(idle.Customers.Satisfaction, Is.InRange(0m, 100m));
            Assert.That(active.Customers.Satisfaction, Is.InRange(0m, 100m));
            Assert.GreaterOrEqual(idle.Customers.Count, 0);
        }
        Assert.AreEqual(5, idle.Customers.Inquiries.Count);
        Assert.AreEqual(5, idle.Tasks.Count(t => t.Purpose == TaskPurpose.Answer));
        Assert.AreEqual(1, idle.Tasks.Count(t => t.Purpose == TaskPurpose.Faq));
        Assert.Greater(active.Customers.Satisfaction, idle.Customers.Satisfaction);
        Assert.Greater(active.Customers.Count, idle.Customers.Count);
    }

    [Test]
    public void Probability_ReflectsScaleQualityIncidentsAndFaq()
    {
        decimal baseline = CustomerRules.Probability(false, 100, 70m, false, false);
        Assert.AreEqual(0m, CustomerRules.Probability(false, 0, 70m, true, false));
        Assert.Greater(CustomerRules.Probability(false, 200, 70m, false, false), baseline);
        Assert.Greater(CustomerRules.Probability(false, 100, 50m, false, false), baseline);
        Assert.Greater(CustomerRules.Probability(false, 100, 70m, true, false), baseline);
        Assert.AreEqual(baseline / 4m, CustomerRules.Probability(false, 100, 70m, false, true));
        Assert.LessOrEqual(CustomerRules.Probability(false, 1000000, 0m, true, false), 1m);
    }
}
