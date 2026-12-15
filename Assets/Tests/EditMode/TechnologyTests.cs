using System;
using System.Linq;
using NUnit.Framework;

public class TechnologyTests
{
    private static GameSimulation Publish(TechnologyStack stack)
    {
        var game = ProductCatalog.Create("household", 1972);
        Assert.IsTrue(game.TryChooseInitialStack(stack.Id, out _));
        for (int i = 0; i < 2; i++)
            Assert.IsTrue(game.TryAllocateHours(game.Employees[i], game.Tasks[i], 40));
        game.AdvanceWeek();
        Assert.IsTrue(game.TryRelease(game.Features[0].Id, out var reason), reason);
        return game;
    }

    [Test]
    public void EachStackHasAnAdvantageAndPracticeIsSeparateFromBasicSkills()
    {
        var sql = Publish(TechnologyStack.Sql);
        var firebase = Publish(TechnologyStack.Firebase);
        WorkContribution Api(GameSimulation game) => game.History[0].Tasks.First().Contributions.Single();
        Assert.AreEqual(1m, Api(sql).StackMultiplier);
        Assert.AreEqual(1.2m, Api(firebase).StackMultiplier);
        Assert.AreEqual(Api(sql).SkillMultiplier, Api(firebase).SkillMultiplier);
        Assert.AreEqual(Api(sql).CalculatedProgress * 1.2m, Api(firebase).CalculatedProgress);
        foreach (var game in new[] { sql, firebase })
        {
            Assert.AreEqual(40, game.Employees[1].TechnologyHours(TechnologyId.React));
            Assert.AreEqual(28m, game.Employees[0].GetExperience(SkillType.Backend));
            Assert.AreEqual(40, game.Employees[0].TechnologyHours(game.Stack.Backend));
            Assert.AreEqual(0, game.Employees[1].TechnologyHours(game.Stack.Backend));
            game.DrawOverride = () => 0m;
            game.AdvanceWeek();
            var recovery = game.Tasks.Single(t => t.Purpose == TaskPurpose.Recovery);
            Assert.IsTrue(game.TryAllocateHours(game.Employees[0], recovery, 5));
            game.AdvanceWeek();
        }
        WorkContribution Repair(GameSimulation g) => g.LastWeekResult.Tasks.Single().Contributions.Single();
        Assert.AreEqual(1.05m, Repair(sql).PracticeMultiplier);
        Assert.AreEqual(1.05m, Repair(firebase).PracticeMultiplier);
        Assert.AreEqual(Repair(sql).CalculatedProgress * 0.8m, Repair(firebase).CalculatedProgress);
        Assert.Less(sql.Stack.MonitoringHours, firebase.Stack.MonitoringHours);
        Assert.Less(firebase.Stack.MigrationHours, sql.Stack.MigrationHours);
    }

    [TestCase("node-pg")]
    [TestCase("firebase")]
    public void SkillThresholdIsSharedOnlyByMatchingTechnologiesAndAppliesNextWeek(string id)
    {
        var game = ProductCatalog.Create("business", 0);
        Assert.IsTrue(game.TryChooseInitialStack(id, out _));
        var e = game.Employees[0];
        var api = new DevelopmentTask("API", 1000, TaskType.BackendImplementation);
        var db = new DevelopmentTask("DB", 1000, TaskType.Database);
        game.AddTask(api);
        game.AddTask(db);
        Assert.IsTrue(game.TryAllocateHours(e, api, 39));
        game.AdvanceWeek();
        Assert.IsTrue(game.TryAllocateHours(e, api, 1));
        Assert.IsTrue(game.TryAllocateHours(e, db, 7));
        var report = game.AdvanceWeek();
        Assert.IsTrue(report.Tasks.All(t => t.Contributions.Single().PracticeMultiplier == 1m));
        bool shared = id == "firebase";
        Assert.AreEqual(shared ? 47 : 7, e.TechnologyHours(game.Stack.Database));
        Assert.AreEqual(shared ? 1 : 2, report.Employees[0].Practice.Count);
        Assert.IsTrue(game.TryAllocateHours(e, db, 1));
        Assert.AreEqual(shared ? 1.05m : 1m, game.AdvanceWeek().Tasks.Single().Contributions.Single().PracticeMultiplier);
        for (int i = 0; i < 5; ++i)
        {
            Assert.IsTrue(game.TryAllocateHours(e, api, 40));
            game.AdvanceWeek();
        }
        Assert.AreEqual(160, e.TechnologyHours(game.Stack.Backend));
        Assert.AreEqual(1.2m, game.LastWeekResult.Tasks.Single().Contributions.Single().PracticeMultiplier);
        Assert.AreEqual(0, e.TechnologyHours(TechnologyId.React));
        Assert.AreEqual(1m, report.Tasks.Last().Contributions.Single().PracticeMultiplier);
    }

    [Test]
    public void MigratingCostsActualHoursAndCannotSwitchMidweekOrRemoveReleases()
    {
        var game = Publish(TechnologyStack.Sql);
        var a = game.Employees[0];
        var b = game.Employees[1];
        Assert.IsFalse(game.TryChooseInitialStack("firebase", out _));
        Assert.IsFalse(game.TryMigrate("node-pg", out _));
        Assert.IsFalse(game.TryMigrate("missing", out _));
        Assert.IsTrue(game.TryMigrate("firebase", out _));
        Assert.IsFalse(game.TryMigrate("firebase", out _));
        var migration = game.Migration;
        Assert.IsTrue(game.TryAllocateHours(a, migration, 20));
        Assert.IsFalse(game.TryAllocateHours(b, migration, 13, out var failure));
        Assert.AreEqual(AllocationFailure.ExceedsTechnicalWork, failure);
        Assert.AreEqual(40, b.AvailableHours);
        Assert.AreEqual(12, game.RemainingTechnicalHours(migration));
        var first = game.AdvanceWeek();
        Assert.AreEqual(20m, migration.CompletedProgressHours);
        Assert.AreSame(TechnologyStack.Sql, first.NextStack);
        Assert.IsEmpty(first.Employees[0].Practice);
        Assert.IsTrue(game.TryAllocateHours(b, migration, 12));
        var db = new DevelopmentTask("DB", 400, TaskType.Database);
        game.AddTask(db);
        Assert.IsTrue(game.TryAllocateHours(a, db, 6));
        var second = game.AdvanceWeek();
        Assert.AreEqual(TechnologyId.PostgreSql, second.Tasks.Last().Contributions.Single().Technology);
        Assert.AreSame(TechnologyStack.Sql, second.Stack);
        Assert.AreSame(TechnologyStack.Firebase, second.NextStack);
        Assert.IsNull(game.Migration);
        Assert.AreEqual(1, game.Releases.Count);
        Assert.IsTrue(game.TryAllocateHours(a, db, 6));
        Assert.AreEqual(TechnologyId.Firebase, game.AdvanceWeek().Tasks.Single().Contributions.Single().Technology);
        Assert.AreEqual(6, a.TechnologyHours(TechnologyId.PostgreSql));
        Assert.AreEqual(6, a.TechnologyHours(TechnologyId.Firebase));
        Assert.IsTrue(game.TryMigrate("node-pg", out _));
        Assert.IsTrue(game.TryAllocateHours(a, game.Migration, 24));
        Assert.IsTrue(game.TryAllocateHours(b, game.Migration, 24));
        game.AdvanceWeek();
        Assert.AreSame(TechnologyStack.Sql, game.Stack);
        Assert.AreEqual(40, a.TechnologyHours(TechnologyId.NodeJs));
        Assert.AreEqual(1, game.Releases.Count);
    }

    [Test]
    public void SameIncidentHasMoreDetailAfterMonitoringWithoutAdditionalDraws()
    {
        var plain = Publish(TechnologyStack.Sql);
        var observed = Publish(TechnologyStack.Sql);
        // 両方に同じ作業を登録して採番も揃え、監視を完了させた場合だけを比較する。
        Assert.IsTrue(plain.TryAddMonitoring(out _));
        Assert.IsTrue(observed.TryAddMonitoring(out _));
        Assert.IsFalse(observed.TryAddMonitoring(out _));
        Assert.IsTrue(observed.TryAllocateHours(observed.Employees[0], observed.MonitoringTask, 12));
        foreach (var g in new[] { plain, observed })
        {
            g.DrawOverride = () => 0m;
            g.AdvanceWeek();
        }
        var first = observed.LastWeekResult;
        Assert.IsFalse(first.Monitoring);
        Assert.IsTrue(first.NextMonitoring);
        Assert.AreEqual(plain.Incidents.Id, observed.Incidents.Id);
        Assert.AreEqual(plain.Incidents.Source, observed.Incidents.Source);
        Assert.AreEqual(plain.Incidents.TaskId, observed.Incidents.TaskId);
        Assert.AreEqual(plain.Incidents.Risk, observed.Incidents.Risk);
        Assert.AreEqual(plain.RandomState, observed.RandomState);
        Assert.IsTrue(observed.Incidents.Active);
        StringAssert.Contains("原因未特定", plain.Incidents.Diagnosis(plain.Monitoring));
        StringAssert.Contains("タイムアウト", observed.Incidents.Diagnosis(observed.Monitoring));
        Assert.IsFalse(observed.TryAddMonitoring(out _));
        var next = observed.AdvanceWeek();
        Assert.IsTrue(next.Monitoring);
        Assert.AreEqual(first.Incidents.Id, next.Incidents.Id);
        StringAssert.Contains("原因未特定", first.Incidents.Diagnosis(first.Monitoring));
        StringAssert.Contains("タイムアウト", next.Incidents.Diagnosis(next.Monitoring));
    }

    [Test]
    public void FailedWeekDoesNotGrantPracticeOrActivatePendingChanges()
    {
        var g = Publish(TechnologyStack.Sql);
        Assert.IsTrue(g.TryAddMonitoring(out _));
        Assert.IsTrue(g.TryMigrate("firebase", out _));
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Migration, 32));
        Assert.IsTrue(g.TryAllocateHours(g.Employees[1], g.MonitoringTask, 12));
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Tasks[2], 8));
        g.DrawOverride = () => throw new InvalidOperationException();
        Assert.Throws<InvalidOperationException>(() => g.AdvanceWeek());
        Assert.AreSame(TechnologyStack.Sql, g.Stack);
        Assert.IsFalse(g.Monitoring);
        Assert.AreEqual(0m, g.Migration.CompletedProgressHours);
        Assert.AreEqual(0, g.Employees[0].TechnologyHours(TechnologyId.PostgreSql));
        Assert.AreEqual(52, g.AllocatedHours);
        g.DrawOverride = null;
        g.AdvanceWeek();
        Assert.AreSame(TechnologyStack.Firebase, g.Stack);
        Assert.IsTrue(g.Monitoring);
        Assert.AreEqual(8, g.Employees[0].TechnologyHours(TechnologyId.PostgreSql));
    }

    [Test]
    public void InitialSelectionLocksWithWorkAndTechnicalOrders()
    {
        var g = ProductCatalog.Create("business");
        Assert.IsFalse(g.TryChooseInitialStack("unknown", out _));
        Assert.IsFalse(g.TryMigrate("firebase", out _));
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Tasks[0], 2));
        Assert.IsFalse(g.TryChooseInitialStack("firebase", out _));
        Assert.IsTrue(g.TrySetAllocatedHours(g.Employees[0], g.Tasks[0], 0));
        Assert.IsTrue(g.TryChooseInitialStack("firebase", out _));
        Assert.IsTrue(g.TryAddMonitoring(out _));
        Assert.IsFalse(g.TryChooseInitialStack("node-pg", out _));
        Assert.AreEqual(20, g.MonitoringTask.RequiredProgressHours);
        Assert.AreEqual(80, g.AvailableHours);
    }
}
