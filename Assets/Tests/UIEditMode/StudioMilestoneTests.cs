using System.Linq;
using NUnit.Framework;

public class StudioMilestoneTests
{
    [Test]
    public void UnlocksOnlyOnCommittedWeekAndKeepsFirstDate()
    {
        var g = ProductCatalog.Create("household", 1972);
        Assert.IsTrue(StudioMilestone.From(g).All(m => m.Week == 0));
        for (int i = 0; i < 2; i++) g.TryAllocateHours(g.Employees[i], g.Tasks[i], 40);
        g.AdvanceWeek();
        g.TryRelease("entry", out _);
        Assert.AreEqual(0, StudioMilestone.From(g).First().Week);
        g.AdvanceWeek();
        var before = StudioMilestone.From(g);
        Assert.AreEqual(2, before.First().Week);
        Assert.AreEqual(2, before.Single(m => m.Goal.Contains("経験する")).Week);
        var recovery = g.Tasks.Single(t => t.Id == g.Incidents.TaskId);
        g.TryAllocateHours(g.Employees[0], recovery, 12);
        g.AdvanceWeek();
        var after = StudioMilestone.From(g);
        Assert.AreEqual(2, after.First().Week);
        Assert.AreEqual(3, after.Single(m => m.Goal.Contains("復旧する")).Week);
        Assert.AreEqual(0, before.Single(m => m.Goal.Contains("復旧する")).Week);
        Assert.AreEqual(3, g.History.Count);
    }

    [TestCase(true)]
    [TestCase(false)]
    public void HiringAwardsUseConfirmedHiresAndSurviveReload(bool together)
    {
        var game = ProductCatalog.Create("business", 1972);
        var first = game.Employees[0];
        StudioMilestone Award(string id) => StudioMilestone.From(game).Single(a => a.Id == id);
        Assert.AreEqual(10, StudioMilestone.From(game).Select(a => a.Id).Distinct().Count());
        Assert.IsTrue(game.TrySetInterviewHours(first, "pm", 8, out _));
        Assert.IsTrue(game.TrySetInterviewHours(first, "cs", 8, out _));
        game.AdvanceWeek();
        Assert.IsTrue(game.TryHire(first, "cs", out _));
        Assert.IsFalse(Award("welcome").Earned);
        Assert.IsTrue(game.TryCancelHire("cs", out _));
        Assert.IsFalse(Award("welcome").Earned);
        Assert.IsTrue(game.TryHire(first, "cs", out _));
        if (!together)
        {
            game.AdvanceWeek();
            Assert.IsFalse(Award("team").Earned);
            Assert.AreEqual("", Award("team").Evidence);
        }
        Assert.IsTrue(game.TryHire(first, "pm", out _));
        Assert.IsFalse(Award("team").Earned);
        game.AdvanceWeek();
        Assert.AreEqual(2, Award("welcome").Week);
        StringAssert.Contains("ハム野", Award("welcome").Evidence);
        Assert.AreEqual(together ? 2 : 3, Award("team").Week);
        StringAssert.Contains("4人", Award("team").Evidence);
        var path = System.IO.Path.GetTempFileName();
        try
        {
            var saved = StudioMilestone.From(game);
            Assert.IsTrue(GameSave.TryWrite(path, game, true, out var message), message);
            Assert.IsTrue(GameSave.TryRead(path, out game, out var report, out message), message);
            Assert.IsTrue(report);
            game.AdvanceWeek();
            CollectionAssert.AreEqual(saved.Select(a => (a.Id, a.Week, a.Evidence)),
                StudioMilestone.From(game).Select(a => (a.Id, a.Week, a.Evidence)));
        }
        finally { System.IO.File.Delete(path); }
    }

    [TestCase(5, true)]
    [TestCase(6, false)]
    public void DeadlineMedalUsesReleaseWeekNotCompletionWeek(int week, bool earned)
    {
        var game = ProductCatalog.Create("household", 1972);
        for (int i = 0; i < 2; i++)
            Assert.IsTrue(game.TryAllocateHours(game.Employees[i], game.Tasks[i], 40));
        game.AdvanceWeek();
        Assert.IsTrue(game.TryRelease("entry", out _));
        game.AdvanceWeek();
        var work = game.Tasks.Single(t => t.Id == game.Change.TaskId);
        while (game.CurrentWeek < week)
        {
            if (!work.IsCompleted) Assert.IsTrue(game.TryAllocateHours(game.Employees[0], work, 40));
            game.AdvanceWeek();
        }
        Assert.IsTrue(game.TryRelease(game.Change.FeatureId, out _));
        Assert.IsFalse(StudioMilestone.From(game).Single(m => m.Id == "deadline").Earned);
        game.AdvanceWeek();
        var award = StudioMilestone.From(game).Single(m => m.Id == "deadline");
        Assert.AreEqual(earned ? week : 0, award.Week);
        if (earned) StringAssert.Contains(game.Change.Name, award.Evidence);
    }

    [Test]
    public void DebtAwardUsesFirstConfirmedMaximumOnly()
    {
        var game = new GameSimulation(99m);
        var task = new DevelopmentTask("機能", 10, TaskType.BackendImplementation);
        var employee = new Employee("社員", 40, new[] { new Skill(SkillType.Backend, 2) });
        game.AddEmployee(employee);
        game.AddTask(task);
        Assert.IsTrue(game.TryAllocateHours(employee, task, 40));
        Assert.IsFalse(StudioMilestone.From(game).Single(m => m.Id == "debt").Earned);
        game.AdvanceWeek();
        game.AdvanceWeek();
        var award = StudioMilestone.From(game).Single(m => m.Id == "debt");
        Assert.AreEqual(1, award.Week);
        StringAssert.Contains("99 → 100", award.Evidence);
    }
}
