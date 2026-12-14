using System;
using System.Linq;
using NUnit.Framework;

public class IncidentRulesTests
{
    [Test]
    public void Probability_StrictlyDecreases_ButNeverGuaranteesSafety()
    {
        Assert.AreEqual(0.32m, IncidentRules.Probability(0m));
        Assert.AreEqual(0.02m, IncidentRules.Probability(100m));
        for (int quality = 0; quality < 100; ++quality)
            Assert.Greater(IncidentRules.Probability(quality), IncidentRules.Probability(quality + 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => IncidentRules.Probability(-0.01m));
        Assert.Throws<ArgumentOutOfRangeException>(() => IncidentRules.Probability(100.01m));
    }

    [Test]
    public void BeforePublication_NoRiskAndNoRecoveryTask()
    {
        var game = ProductCatalog.Create("household");
        game.DrawOverride = () => 0m;
        var report = game.AdvanceWeek();
        Assert.IsFalse(report.Incidents.Active);
        Assert.AreEqual(0m, report.Incidents.Risk);
        Assert.IsFalse(game.Tasks.Any(t => t.Purpose == TaskPurpose.Recovery));
    }

    [Test]
    public void SameDraw_UsesQualityAfterCompletedTesting_AndExcludesExactThreshold()
    {
        var unchanged = Publish();
        var improved = Publish();
        var test = PlanTesting(improved);
        decimal before = improved.Product.Quality;
        decimal after = before + test.RequiredProgressHours *
            TaskProductProfiles.Get(TaskType.Testing).QualityChangePerProgressHour;
        decimal boundary = IncidentRules.Probability(after);
        unchanged.DrawOverride = improved.DrawOverride = () => boundary;

        Assert.IsTrue(unchanged.AdvanceWeek().Incidents.Started);
        var report = improved.AdvanceWeek();
        Assert.IsTrue(test.IsCompleted);
        Assert.AreEqual(after, report.Product.QualityAfter);
        Assert.AreEqual(boundary, report.Incidents.Risk);
        Assert.IsFalse(report.Incidents.Active);
    }

    [Test]
    public void FirstRelease_ReportsNextWeekThenCarriesWorkUntilOneRecovery()
    {
        var game = Publish();
        game.DrawOverride = () => 0m;
        var started = game.AdvanceWeek();
        var incident = started.Incidents;
        Assert.IsTrue(incident.Started);
        Assert.IsTrue(incident.Active);
        Assert.AreEqual(started.Week + 1, incident.StartedWeek);
        Assert.AreEqual(0, started.WorkedHours);
        Assert.AreEqual(0, incident.WorkedHours);
        Assert.AreEqual(game.TotalWeeklyHours, game.AvailableHours);
        Assert.AreEqual(started.Releases.Single().FeatureId, incident.FeatureId);
        var task = game.Tasks.Single(t => t.Id == incident.TaskId);
        Assert.AreEqual(incident.Id, task.SourceId);
        Assert.AreEqual(TaskPurpose.Recovery, task.Purpose);
        var employee = game.Employees[0];
        Assert.IsTrue(game.TryAllocateHours(employee, task, 1));
        var featureWork = game.Tasks.First(t => !t.IsCompleted && t.Purpose == TaskPurpose.Standard
            && game.GetBlockers(t).Count == 0);
        Assert.IsFalse(game.TryAllocateHours(employee, featureWork, employee.WeeklyAvailableHours, out var failure));
        Assert.AreEqual(AllocationFailure.InsufficientHours, failure);

        var partial = game.AdvanceWeek().Incidents;
        Assert.IsTrue(partial.Active);
        Assert.IsFalse(partial.Started);
        Assert.AreEqual(1, partial.WorkedHours);
        decimal progress = task.CompletedProgressHours;
        Assert.Greater(progress, 0m);
        var idle = game.AdvanceWeek().Incidents;
        Assert.AreEqual(incident.Id, idle.Id);
        Assert.AreEqual(incident.StartedWeek, idle.StartedWeek);
        Assert.AreEqual(0, idle.WorkedHours);
        Assert.AreEqual(progress, task.CompletedProgressHours);
        Assert.AreEqual(1, game.Tasks.Count(t => t.Purpose == TaskPurpose.Recovery));

        Assert.IsTrue(game.TryAllocateHours(employee, task, employee.AvailableHours));
        var report = game.AdvanceWeek();
        Assert.IsTrue(task.IsCompleted);
        Assert.IsTrue(report.Incidents.Recovered);
        Assert.IsFalse(report.Incidents.Active);
        Assert.AreEqual(employee.WeeklyAvailableHours, report.Incidents.WorkedHours);
        Assert.AreEqual(0m, report.Product.RequestedQualityChange);
        Assert.AreEqual(0m, report.Product.RequestedTechnicalDebtChange);
        Assert.IsFalse(game.TryAllocateHours(employee, task, 1));

        var nextIncident = game.AdvanceWeek().Incidents;
        Assert.IsTrue(nextIncident.Started);
        Assert.IsFalse(nextIncident.Recovered);
        Assert.AreNotEqual(incident.Id, nextIncident.Id);
        Assert.AreNotEqual(incident.TaskId, nextIncident.TaskId);
        Assert.IsTrue(started.Incidents.Started);
        Assert.AreEqual(0, started.Incidents.WorkedHours);
    }

    [TestCase(1)]
    [TestCase(2)]
    public void DrawFailure_KeepsEntirePlanAndState_AndRetryMatchesCleanRun(int failingDraw)
    {
        var game = Publish();
        var control = Publish();
        var test = PlanTesting(game);
        PlanTesting(control);
        int week = game.CurrentWeek;
        uint random = game.RandomState;
        decimal quality = game.Product.Quality;
        decimal debt = game.Product.TechnicalDebt;
        var customers = game.Customers;
        var incidents = game.Incidents;
        var tasks = game.Tasks.ToArray();
        var employee = game.Employees[0];
        decimal fatigue = employee.Fatigue;
        int remaining = employee.AvailableHours;
        int allocated = game.GetAllocatedHours(employee, test);
        decimal xp = employee.GetExperience(SkillType.Testing);
        // 2回目は障害タスクの準備後、顧客の抽選で失敗させる。
        int draws = 0;
        game.DrawOverride = () => ++draws == failingDraw ? throw new InvalidOperationException("抽選失敗") : 0m;
        Assert.Throws<InvalidOperationException>(() => game.AdvanceWeek());
        Assert.AreEqual(failingDraw, draws);
        Assert.AreEqual(xp, employee.GetExperience(SkillType.Testing));

        Assert.AreEqual(week, game.CurrentWeek);
        Assert.AreEqual(week - 1, game.History.Count);
        Assert.AreEqual(random, game.RandomState);
        Assert.AreEqual(quality, game.Product.Quality);
        Assert.AreEqual(debt, game.Product.TechnicalDebt);
        Assert.AreSame(customers, game.Customers);
        Assert.AreSame(incidents, game.Incidents);
        CollectionAssert.AreEqual(tasks, game.Tasks);
        Assert.AreEqual(fatigue, employee.Fatigue);
        Assert.AreEqual(remaining, employee.AvailableHours);
        Assert.AreEqual(allocated, game.GetAllocatedHours(employee, test));
        Assert.AreEqual(0m, test.CompletedProgressHours);

        game.DrawOverride = null;
        game.AdvanceWeek();
        control.AdvanceWeek();
        Assert.AreEqual(control.RandomState, game.RandomState);
        Assert.AreEqual(control.Incidents.Started, game.Incidents.Started);
        Assert.AreEqual(control.Product.Quality, game.Product.Quality);
        Assert.AreEqual(control.Customers.Count, game.Customers.Count);
        Assert.AreEqual(control.Customers.Satisfaction, game.Customers.Satisfaction);
        Assert.AreEqual(control.Tasks.Count, game.Tasks.Count);
    }

    private static GameSimulation Publish()
    {
        var game = ProductCatalog.Create("household", 17u);
        for (int index = 0; index < 2; ++index)
            Assert.IsTrue(game.TryAllocateHours(game.Employees[index], game.Tasks[index], 40));
        game.AdvanceWeek();
        Assert.IsTrue(game.TryRelease(game.Features[0].Id, out var reason), reason);
        return game;
    }

    private static DevelopmentTask PlanTesting(GameSimulation game)
    {
        Assert.IsTrue(game.TryAddImprovement(TaskType.Testing, out var reason), reason);
        var test = game.Tasks.Single(t => t.Purpose == TaskPurpose.Improvement);
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], test, 20));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], test, 20));
        return test;
    }
}
