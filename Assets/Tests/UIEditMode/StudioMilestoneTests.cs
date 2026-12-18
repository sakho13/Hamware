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
}
