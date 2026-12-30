using System.Linq;
using NUnit.Framework;

public class WeeklyRecapTests
{
    private static WeeklyRecap Recap(GameSimulation game)
    {
        var w = game.LastWeekResult;
        return new WeeklyRecap(w, w.Week == 1 ? CustomerState.Empty : game.History[w.Week - 2].Customers);
    }

    [TestCase("business")]
    [TestCase("household")]
    public void FirstWeek_AllRest_UsesInitialMetricsAndSuggestsPlanning(string product)
    {
        var game = ProductCatalog.Create(product, 1972);
        foreach (var employee in game.Employees)
            Assert.IsTrue(game.TrySetSchedule(employee, 0, 40, out _));
        game.AdvanceWeek();
        var recap = Recap(game);
        StringAssert.Contains("おやすみ", recap.Headline);
        StringAssert.Contains("最初のおしごと", recap.Event);
        Assert.Zero(recap.CustomerDelta);
        Assert.Zero(recap.SatisfactionDelta);
        Assert.IsEmpty(recap.Notices);
    }

    [Test]
    public void Priorities_IncidentAndTwoDeadlines_OutrankFatigueAndStayFrozen()
    {
        var game = ProductCatalog.Create("household", 1972);
        for (int i = 0; i < 2; i++)
            Assert.IsTrue(game.TryAllocateHours(game.Employees[i], game.Tasks[i], 40));
        game.AdvanceWeek();
        Assert.IsTrue(game.TryRelease("entry", out _));
        var id = game.Deals[0].Id;
        foreach (var e in game.Employees) Assert.IsTrue(game.TrySetSalesHours(e, id, 28, out _));
        game.AdvanceWeek();
        Assert.IsTrue(game.TryAcceptDeal(id, out _));
        Assert.AreEqual(5, game.Contract.DueWeek);
        Assert.AreEqual(5, game.Change.DueWeek);
        for (int i = 0; i < 2; ++i)
        {
            Assert.IsTrue(game.TryAddImprovement(i == 0 ? TaskType.Testing : TaskType.Architecture, out _));
            foreach (var e in game.Employees)
            {
                Assert.IsTrue(game.TrySetSchedule(e, 8, 0, out _));
                Assert.IsTrue(game.TryAllocateHours(e, game.Tasks.Last(), 48));
            }
            game.AdvanceWeek();
            if (i == 0) Assert.AreEqual(1, Recap(game).Notices.Count);
        }
        Assert.IsTrue(game.Employees.All(e => e.Fatigue == 60m));
        var recap = Recap(game);
        CollectionAssert.AreEqual(new[] { WeeklyRecap.Destination.Recovery, WeeklyRecap.Destination.Change,
            WeeklyRecap.Destination.Contract }, recap.Notices.Select(n => n.Target));
        Assert.AreEqual(game.Incidents.TaskId, recap.Notices[0].Id);
        Assert.AreEqual(game.Customers.Count - game.History[2].Customers.Count, recap.CustomerDelta);
        Assert.AreEqual(game.Customers.Satisfaction - game.History[2].Customers.Satisfaction, recap.SatisfactionDelta);
        Assert.IsTrue(game.TryAmendContract(ChangeDecision.Postpone, out _));
        uint state = game.RandomState;
        CollectionAssert.AreEqual(recap.Notices.Select(n => n.Reason), Recap(game).Notices.Select(n => n.Reason));
        Assert.AreEqual(state, game.RandomState);
        game.AdvanceWeek();
        StringAssert.Contains("期限超過", Recap(game).Notices[1].Reason);
        Assert.AreEqual(2, Recap(game).Notices.Count);
    }
}
