using System;
using System.Linq;
using NUnit.Framework;

public class TicketBoardTests
{
    private static TicketBoard.Ticket Find(GameSimulation g, DevelopmentTask t) =>
        new TicketBoard(g).Tickets.Single(x => x.Id == t.Id);

    [Test]
    public void AssignmentIsNotProgressAndAnUnplannedCarryOverStaysInProgress()
    {
        var g = ProductCatalog.Create("household", 1972);
        var task = g.Tasks[0];
        var a = g.Employees[0];
        var b = g.Employees[1];
        Assert.IsTrue(g.TrySetAllocatedHours(a, task, 6));
        Assert.IsTrue(g.TrySetAllocatedHours(b, task, 4));
        var ticket = Find(g, task);
        Assert.AreEqual(TicketBoard.Lane.Todo, ticket.Column);
        Assert.AreEqual("残り 40h相当", ticket.Remaining);
        Assert.AreEqual(2, ticket.Owners.Count);
        Assert.IsTrue(ticket.Matches(" api ", b.Id, "entry", ticket.Kind));
        Assert.IsFalse(ticket.Matches("", Guid.Empty, null, null));
        Assert.IsFalse(ticket.Matches("", a.Id, "chart", null));
        Assert.IsFalse(ticket.Matches("", a.Id, "entry", "本番障害"));
        g.AdvanceWeek();
        var carry = Find(g, task);
        Assert.AreEqual(TicketBoard.Lane.Doing, carry.Column);
        Assert.IsTrue(carry.Matches("", Guid.Empty, null, null));
        Assert.AreEqual("今週は未割当", carry.Assignment);
        Assert.IsTrue(g.TrySetAllocatedHours(a, task, 40));
        g.AdvanceWeek();
        var done = Find(g, task);
        Assert.AreEqual(TicketBoard.Lane.Done, done.Column);
        Assert.IsFalse(done.Editable);
        Assert.IsTrue(done.Matches("収支入力", b.Id, "entry", null));
        Assert.IsFalse(done.Matches("", Guid.Empty, null, null));
        Assert.AreEqual("未公開", done.ReleaseStatus);
    }

    [Test]
    public void SameNameCardsAndBlockersKeepTheirOwnIds()
    {
        var g = new GameSimulation();
        var a = new DevelopmentTask("同名", 20, TaskType.Testing);
        var b = new DevelopmentTask("同名", 20, TaskType.Testing);
        g.AddTask(a);
        g.AddTask(b);
        Assert.IsTrue(g.TrySetPrerequisites(b, new[] { a.Id }));
        Assert.IsTrue(Find(g, a).Editable);
        Assert.IsFalse(Find(g, b).Editable);
        Assert.AreEqual(a.Id, Find(g, b).Blockers.Single().Id);
    }

    [TestCase(DevelopmentProcess.Scrum, 4, "レビュー承認待ち")]
    [TestCase(DevelopmentProcess.Waterfall, 12, "検証承認待ち")]
    public void FinishedWorkStillNeedsApprovalAndExplicitRelease(DevelopmentProcess method, int hours, string status)
    {
        var g = ProductCatalog.Create("household", 1972, method);
        var t = g.Tasks[0];
        Assert.IsFalse(Find(g, t).Editable);
        Assert.IsNotNull(Find(g, t).ProcessWait);
        Assert.IsTrue(g.TrySetAllocatedHours(g.Employees[0], g.ProcessSteps.Single(), hours));
        g.AdvanceWeek();
        for (int i = 0; i < 2; i++) Assert.IsTrue(g.TrySetAllocatedHours(g.Employees[i], g.Tasks[i], 40));
        g.AdvanceWeek();
        Assert.AreEqual(status, Find(g, t).ReleaseStatus);
        Assert.IsTrue(Find(g, t).AwaitingApproval);
        foreach (var step in g.ProcessSteps)
            Assert.IsTrue(g.TrySetAllocatedHours(g.Employees[0], step, g.RemainingFixedHours(step)));
        if (method == DevelopmentProcess.Waterfall)
        {
            Assert.AreEqual(ClockStop.Development, g.SkipToNextStop());
            Assert.IsTrue(g.TryResolveFinding(g.PendingFinding, FindingChoice.Compromise));
            Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Tasks.Last(), 4));
        }
        g.AdvanceWeek();
        Assert.AreEqual("公開可能", Find(g, t).ReleaseStatus);
        Assert.AreEqual(0, g.Releases.Count);
        Assert.IsTrue(g.TryRelease("entry", out _));
        Assert.AreEqual("W4 公開済み　v1.0.0", Find(g, t).ReleaseStatus);
    }

    [Test]
    public void HiddenEstimatesAndRecoveryUseVisibleInformationOnly()
    {
        var g = ProductCatalog.Create("household", 1972);
        for (int i = 0; i < 2; i++) g.TrySetAllocatedHours(g.Employees[i], g.Tasks[i], 40);
        g.AdvanceWeek();
        Assert.IsTrue(g.TryRelease("entry", out _));
        g.AdvanceWeek();
        var seed = g.RandomState;
        var board = new TicketBoard(g);
        var change = board.Tickets.Single(t => t.Id == g.Change.TaskId);
        Assert.AreEqual("残り 48〜72h相当", change.Remaining);
        Assert.AreEqual(g.Change.DueWeek, change.DueWeek);
        Assert.AreEqual(g.Change.FeatureId, board.Tickets.Single(t => t.Id == g.Change.PlanningId).FeatureId);
        Assert.AreEqual("entry", board.Tickets.Single(t => t.Id == g.Incidents.TaskId).FeatureId);
        Assert.AreEqual(seed, g.RandomState);
        Assert.AreEqual(0, g.AllocatedHours);
    }
}
