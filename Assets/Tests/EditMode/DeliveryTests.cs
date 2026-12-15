using System;
using System.Linq;
using NUnit.Framework;

public class DeliveryTests
{
    private static GameSimulation Start(string product = "household", uint seed = 1972)
    {
        var game = ProductCatalog.Create(product, seed);
        Assert.IsTrue(game.TryPlanDelivery(DeliveryAction.Start, out var reason), reason);
        return game;
    }

    [TestCase("household", 1972u)]
    [TestCase("business", 0u)]
    [TestCase("business", 4294967295u)]
    public void ResearchNarrowsForecastWithoutChangingWorkOrOperations(string product, uint seed)
    {
        var plain = Start(product, seed);
        var surveyed = Start(product, seed);
        Assert.IsTrue(surveyed.TrySetResearch(surveyed.Employees[0], 5, out _));
        Assert.IsTrue(surveyed.TrySetResearch(surveyed.Employees[1], 3, out _));
        Assert.AreEqual(72, surveyed.AvailableHours);
        Assert.AreEqual(0, surveyed.Delivery.ResearchHours);
        plain.AdvanceWeek();
        var week = surveyed.AdvanceWeek();
        Assert.AreEqual(8, week.WorkedHours);
        Assert.AreEqual(TaskType.Planning, week.Tasks.Single().Type);
        Assert.AreEqual(8m, week.AppliedProgress);
        Assert.AreEqual(32, plain.Delivery.EstimateHigh - plain.Delivery.EstimateLow);
        Assert.AreEqual(16, week.Delivery.EstimateHigh - week.Delivery.EstimateLow);
        Assert.IsNull(week.Delivery.ActualHours);
        Assert.IsFalse(surveyed.TrySetResearch(surveyed.Employees[0], 1, out _));
        var other = plain.AdvanceWeek();
        var reveal = surveyed.AdvanceWeek();
        Assert.AreEqual(0, reveal.WorkedHours);
        Assert.AreEqual(3, surveyed.CurrentWeek);
        Assert.AreEqual(plain.RandomState, surveyed.RandomState);
        var change = surveyed.Tasks.Single(t => t.Purpose == TaskPurpose.SpecificationChange);
        Assert.AreEqual(other.Delivery.ActualHours, change.RequiredProgressHours);
        Assert.AreEqual(reveal.Delivery.ActualHours, change.RequiredProgressHours);
        Assert.That(change.RequiredProgressHours, Is.InRange(week.Delivery.EstimateLow, week.Delivery.EstimateHigh));
        Assert.AreEqual(0m, change.CompletedProgressHours);
        Assert.AreEqual(week.Delivery.Remaining + change.RequiredProgressHours, reveal.Delivery.Remaining);
        Assert.IsNull(week.Delivery.ActualHours);
        Assert.AreEqual(reveal.Delivery.Remaining, surveyed.Delivery.Remaining);
    }

    [Test]
    public void InvalidCommandsAndResearchEditsAreAtomic()
    {
        var game = Start();
        var person = game.Employees[0];
        Assert.IsFalse(game.TryPlanDelivery(DeliveryAction.Start, out _));
        Assert.IsFalse(game.TryPlanDelivery(DeliveryAction.Reduce, out _));
        Assert.IsFalse(game.TryPlanDelivery((DeliveryAction)255, out _));
        Assert.IsTrue(game.TrySetResearch(person, 8, out _));
        Assert.IsFalse(game.TrySetResearch(game.Employees[1], 1, out _));
        Assert.IsFalse(game.TrySetResearch(person, -1, out _));
        Assert.AreEqual(8, game.ResearchAssigned(person));
        Assert.IsTrue(game.TrySetResearch(person, 0, out _));
        Assert.AreEqual(80, game.AvailableHours);
        Assert.IsTrue(game.TryAllocateHours(person, game.Tasks[0], 37));
        Assert.IsFalse(game.TrySetResearch(person, 4, out _));
        Assert.AreEqual(37, game.AllocatedHours);
        Assert.IsTrue(game.TrySetResearch(game.Employees[1], 4, out _));
        var report = game.AdvanceWeek();
        Assert.AreEqual(24, report.Delivery.EstimateHigh - report.Delivery.EstimateLow);
    }

    [Test]
    public void ReductionRemovesOnlyTheSecondTargetAndKeepsItsDependencies()
    {
        var game = Start();
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks[0], 40));
        game.AdvanceWeek();
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks[2], 10));
        var before = game.AdvanceWeek().Delivery;
        var extra = game.Tasks.Single(t => t.Purpose == TaskPurpose.SpecificationChange);
        var partial = game.Tasks[2].CompletedProgressHours;
        Assert.Greater(partial, 0m);
        Assert.IsTrue(game.TryPlanDelivery(DeliveryAction.Reduce, out _));
        Assert.AreEqual("収支入力", game.Delivery.Targets);
        Assert.AreEqual(40m, game.Delivery.Remaining);
        Assert.AreEqual(partial, game.Tasks[2].CompletedProgressHours);
        Assert.Greater(before.Remaining, game.Delivery.Remaining);
        StringAssert.Contains("月別グラフ", before.Targets);
        Assert.AreEqual(DeliveryAction.None, before.Decision);
        Assert.IsFalse(game.TryAllocateHours(game.Employees[0], extra, 1));
        Assert.IsFalse(game.TrySetPrerequisites(extra, Array.Empty<Guid>()));
        Assert.IsFalse(game.TryRelease("chart", out _));
        Assert.IsFalse(game.TryPlanDelivery(DeliveryAction.Defer, out _));
        Assert.AreEqual(6, game.Delivery.DueWeek);
        Assert.AreEqual(3, game.AdvanceWeek().Delivery.DecisionWeek);
    }

    [Test]
    public void ChangeAfterDevelopmentDoesNotReplayCompletionOrPermitEarlyRelease()
    {
        var game = ProductCatalog.Create("household");
        void Complete(DevelopmentTask task)
        {
            for (int i = 0; i < 12 && !task.IsCompleted; ++i)
            {
                foreach (var e in game.Employees) Assert.IsTrue(game.TryAllocateHours(e, task, 40));
                game.AdvanceWeek();
            }
            Assert.IsTrue(task.IsCompleted);
        }
        foreach (var task in game.Tasks.Take(4).ToArray()) Complete(task);
        Assert.IsTrue(game.CanRelease("chart", out _));
        var debt = game.Product.TechnicalDebt;
        var quality = game.Product.Quality;
        Assert.IsTrue(game.TryPlanDelivery(DeliveryAction.Start, out _));
        Assert.IsTrue(game.CouldReleaseAfterLastWeek("chart", out _));
        Assert.IsFalse(game.TryRelease("chart", out var reason));
        StringAssert.Contains("仕様", reason);
        game.AdvanceWeek();
        game.AdvanceWeek();
        var extra = game.Tasks.Single(t => t.Purpose == TaskPurpose.SpecificationChange);
        Assert.IsTrue(game.Tasks.Take(4).All(t => t.IsCompleted));
        Assert.IsFalse(game.TryRelease("chart", out reason));
        StringAssert.Contains(extra.Name, reason);
        Complete(extra);
        Assert.AreEqual(debt, game.Product.TechnicalDebt);
        Assert.AreEqual(quality, game.Product.Quality);
        Assert.AreEqual(0m, game.Delivery.Remaining);
        Assert.IsTrue(game.TryRelease("chart", out _));
        Assert.IsFalse(game.TryRelease("chart", out _));
        Assert.AreEqual(1, game.Tasks.Count(t => t.Purpose == TaskPurpose.SpecificationChange));
    }

    [TestCase(6, DeliveryStatus.OnTime)]
    [TestCase(7, DeliveryStatus.Late)]
    public void OnlyPublicationCountsAndTheLastWeekIsInclusive(int releaseWeek, DeliveryStatus status)
    {
        var game = Start();
        for (int i = 0; i < 2; ++i) Assert.IsTrue(game.TryAllocateHours(game.Employees[i], game.Tasks[i], 40));
        game.AdvanceWeek();
        game.AdvanceWeek();
        Assert.IsTrue(game.TryPlanDelivery(DeliveryAction.Reduce, out _));
        while (game.CurrentWeek < releaseWeek) game.AdvanceWeek();
        Assert.AreEqual(0m, game.Delivery.Remaining);
        Assert.AreEqual(releaseWeek == 6 ? DeliveryStatus.Open : DeliveryStatus.Overdue, game.Delivery.Status);
        Assert.IsTrue(game.TryRelease("entry", out _));
        Assert.AreEqual(status, game.AdvanceWeek().Delivery.Status);
    }

    [Test]
    public void DeferralOnDueWeekDoesNotRewritePastReports()
    {
        var game = Start("business");
        while (game.CurrentWeek < 6) game.AdvanceWeek();
        var before = game.LastWeekResult.Delivery;
        Assert.IsTrue(game.TryPlanDelivery(DeliveryAction.Defer, out _));
        Assert.AreEqual(8, game.Delivery.DueWeek);
        Assert.AreEqual(before.Remaining, game.Delivery.Remaining);
        Assert.AreEqual(before.Targets, game.Delivery.Targets);
        Assert.AreEqual(6, before.DueWeek);
        Assert.IsFalse(game.TryPlanDelivery(DeliveryAction.Defer, out _));
        while (game.CurrentWeek < 9) game.AdvanceWeek();
        Assert.AreEqual(DeliveryStatus.Overdue, game.LastWeekResult.Delivery.Status);
        var expired = Start();
        while (expired.CurrentWeek < 7) expired.AdvanceWeek();
        Assert.IsFalse(expired.TryPlanDelivery(DeliveryAction.Reduce, out _));
        Assert.IsFalse(expired.TryPlanDelivery(DeliveryAction.Defer, out _));
    }
}
