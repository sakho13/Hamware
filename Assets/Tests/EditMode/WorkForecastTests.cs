using System.Linq;
using NUnit.Framework;

public class WorkForecastTests
{
    private static GameSimulation Incident()
    {
        var game = ProductCatalog.Create("household", 1972);
        for (int i = 0; i < 2; i++) game.TryAllocateHours(game.Employees[i], game.Tasks[i], 40);
        game.AdvanceWeek();
        game.TryRelease("entry", out _);
        game.AdvanceWeek();
        return game;
    }

    [TestCase(0, 12)]
    [TestCase(1, 23)]
    public void FastestRecoveryMatchesActualWork(int index, int required)
    {
        var g = Incident();
        var task = g.Tasks.Single(t => t.Id == g.Incidents.TaskId);
        var employee = g.Employees[index];
        var state = g.RandomState;
        var f = g.Forecast(employee, task, 16);
        Assert.AreEqual(required, f.FinishHours);
        Assert.Less(g.Forecast(employee, task, required - 1).Progress, f.High);
        Assert.GreaterOrEqual(g.Forecast(employee, task, required).Progress, f.High);
        Assert.AreEqual(0, g.AllocatedHours);
        Assert.AreEqual(0m, task.CompletedProgressHours);
        Assert.AreEqual(state, g.RandomState);
        Assert.IsNull(g.Forecast(employee, task, 41));
        Assert.IsTrue(g.TryAllocateHours(employee, task, 16));
        var report = g.AdvanceWeek();
        Assert.AreEqual(f.Progress, report.Tasks.Single().CalculatedProgress);
        Assert.AreEqual(f.Fatigue, employee.Fatigue);
        Assert.AreEqual(f.Progress >= f.High, report.Incidents.Recovered);
    }

    [Test]
    public void ReplacingHoursAccountsForColleaguesAndExistingAssignments()
    {
        var g = Incident();
        var task = g.Tasks.Single(t => t.Id == g.Incidents.TaskId);
        var a = g.Employees[0];
        var b = g.Employees[1];
        Assert.IsTrue(g.TryAllocateHours(a, task, 40));
        Assert.IsTrue(g.TryAllocateHours(b, task, 8));
        var f = g.Forecast(a, task, 7);
        Assert.AreEqual(48, g.AllocatedHours);
        Assert.IsTrue(g.TrySetAllocatedHours(a, task, 7));
        Assert.AreEqual(f.Progress, g.AdvanceWeek().Tasks.Single().CalculatedProgress);
        Assert.AreEqual(f.Fatigue, a.Fatigue);
    }

    [TestCase(0, 40, 0)]
    [TestCase(0, 8, 32)]
    [TestCase(8, 0, 48)]
    public void ForecastReportsEditableLimitAndFreeHoursWithoutChangingThePlan(int extra, int leave, int capacity)
    {
        var g = ProductCatalog.Create("household", 1972);
        var e = g.Employees[0];
        var t = g.Tasks[0];
        Assert.IsTrue(g.TrySetSchedule(e, extra, leave, out _));
        var before = CampaignJournal.ValidateForSave(g, false);
        for (int hours = 0; hours <= capacity; hours++)
        {
            var f = g.Forecast(e, t, hours);
            Assert.AreEqual(capacity, f.MaxHours);
            Assert.AreEqual(capacity - hours, f.AvailableHoursAfter);
        }
        Assert.IsNull(g.Forecast(e, t, capacity + 1));
        CollectionAssert.AreEqual(before, CampaignJournal.ValidateForSave(g, false));
    }

    [Test]
    public void OnlyTheEditedAssignmentIsReturnedToTheBudget()
    {
        var g = ProductCatalog.Create("household", 1972);
        var e = g.Employees[0];
        var t = g.Tasks[0];
        Assert.IsTrue(g.TrySetSalesHours(e, g.Deals[0].Id, 4, out _));
        Assert.IsTrue(g.TrySetInterviewHours(e, "engineer", 8, out _));
        Assert.IsTrue(g.TrySetAllocatedHours(e, g.Tasks[1], 6));
        Assert.IsTrue(g.TrySetAllocatedHours(e, t, 22));
        Assert.IsTrue(g.TrySetAllocatedHours(g.Employees[1], t, 5));
        Assert.AreEqual(0, e.AvailableHours);
        var f = g.Forecast(e, t, 12);
        Assert.AreEqual(22, f.MaxHours);
        Assert.AreEqual(10, f.AvailableHoursAfter);
        Assert.Greater(g.Forecast(e, t, 0).Progress, 0);
        Assert.IsNull(g.Forecast(e, t, 23));
        Assert.AreEqual(22, g.GetAllocatedHours(e, t));
        Assert.IsTrue(g.TrySetAllocatedHours(e, t, 12));
        Assert.AreEqual(f.AvailableHoursAfter, e.AvailableHours);
        g.AdvanceWeek();
        Assert.AreEqual(f.Fatigue, e.Fatigue);
    }

    [Test]
    public void UnrevealedScopeUsesTheEstimateAndNeverTheHiddenThreshold()
    {
        var g = Incident();
        var t = g.Tasks.Single(x => x.Id == g.Change.TaskId);
        var before = CampaignJournal.ValidateForSave(g, false);
        var f = g.Forecast(g.Employees[0], t, 40);
        Assert.AreEqual(48, f.Low);
        Assert.AreEqual(72, f.High);
        Assert.IsNull(f.FinishHours);
        CollectionAssert.AreEqual(before, CampaignJournal.ValidateForSave(g, false));
        Assert.IsTrue(g.TryDecideChange(ChangeDecision.Reduce, out _));
        var next = g.Forecast(g.Employees[0], t, 40);
        Assert.AreEqual(24, next.Low);
        Assert.AreEqual(48, next.High);
        Assert.IsTrue(next.Uncertain);
    }

    [Test]
    public void FixedDurationAndUnavailableWorkUseTheSameGuardsAsThePlanner()
    {
        var g = ProductCatalog.Create("business");
        var a = g.Employees[0];
        Assert.IsNull(g.Forecast(a, g.Tasks[2], 5));
        Assert.IsNull(g.Forecast(a, g.Tasks[0], -1));
        Assert.IsTrue(g.TryAddMonitoring(out _));
        var t = g.MonitoringTask;
        g.TryAllocateHours(g.Employees[1], t, 4);
        Assert.IsNull(g.Forecast(a, t, 9));
        Assert.AreEqual(8, g.Forecast(a, t, 0).FinishHours);
        Assert.AreEqual(12m, g.Forecast(a, t, 8).Progress);
        Assert.IsTrue(g.TrySetAllocatedHours(a, t, 6));
        var replacement = g.Forecast(a, t, 8);
        Assert.AreEqual(8, replacement.MaxHours);
        Assert.AreEqual(32, replacement.AvailableHoursAfter);
        Assert.IsNull(g.Forecast(a, t, 9));
    }
}
