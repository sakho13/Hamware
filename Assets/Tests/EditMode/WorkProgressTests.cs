using System;
using System.Linq;
using NUnit.Framework;

public class WorkProgressTests
{
    private static GameSimulation Create() => ProductCatalog.Create("household", 1972);
    private static GameSimulation Reload(GameSimulation game, bool report = false) =>
        CampaignJournal.Restore(CampaignJournal.ValidateForSave(game, report), out _);

    [Test]
    public void Clock_LunchAndRegistrationOrder_KeepSpentHoursAndDoNotUnlock()
    {
        var game = Create();
        var e = game.Employees[0];
        var a = game.Tasks[0];
        var b = game.Tasks[1];
        Assert.IsTrue(game.TryAllocateHours(e, b, 37));
        Assert.IsTrue(game.TryAllocateHours(e, a, 3));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], a, 40));
        var random = game.RandomState;
        game.AdvanceClock(TimeSpan.FromSeconds(10), 1);
        Assert.AreEqual(3, game.SpentOn(e, a));
        Assert.AreEqual(0, game.SpentOn(e, b));
        var progress = game.ProgressThisWeek(a);
        Assert.Greater(progress, 0);
        game.AdvanceClock(TimeSpan.FromSeconds(3), 1);
        Assert.AreEqual(progress, game.ProgressThisWeek(a));
        Assert.AreEqual(3, e.SpentHours);
        Assert.IsFalse(game.TrySetAiPlan(1, out _));
        game.AdvanceClock(TimeSpan.FromSeconds(17), 1);
        Assert.AreEqual(5, game.SpentOn(e, b));
        Assert.AreEqual(8, e.SpentHours);
        Assert.IsFalse(game.TrySetAllocatedHours(e, b, 4));
        Assert.IsFalse(game.TrySetPendingHours(e, b, int.MaxValue, out _));
        Assert.AreEqual(32, e.PendingHours);
        Assert.IsTrue(game.TrySetPendingHours(e, b, 0, out _));
        Assert.AreEqual(5, game.GetAllocatedHours(e, b));
        Assert.AreEqual(32, e.AvailableHours);
        Assert.IsFalse(game.TrySetPendingHours(e, a, 33, out _));
        Assert.AreEqual(32, game.Forecast(e, a, 0).MaxHours);
        Assert.IsTrue(game.TrySetPendingHours(e, a, 32, out _));
        Assert.AreEqual(3, game.SpentOn(e, a));
        game.SkipToNextStop();
        Assert.AreEqual(35, game.SpentOn(e, a));
        Assert.AreEqual(a.RequiredProgressHours, game.ProgressThisWeek(a));
        Assert.AreEqual(0, a.CompletedProgressHours);
        Assert.IsFalse(game.CanRelease("entry", out _));
        Assert.AreEqual(random, game.RandomState);
        Assert.AreEqual(0, e.Fatigue);
        var report = game.AdvanceWeek();
        Assert.AreEqual(80, report.WorkedHours);
        Assert.AreEqual(75, report.Tasks.Single(t => t.TaskId == a.Id).Contributions.Sum(c => c.WorkedHours));
        Assert.AreEqual(0, e.SpentHours);
        Assert.AreEqual(40, e.AvailableHours);
        Assert.AreEqual(1, game.History.Count);
    }

    [TestCase(1)]
    [TestCase(3)]
    [TestCase(10)]
    public void Clock_ChangingWorkAfterReload_MatchesOneWeeklyCalculation(int speed)
    {
        var game = Create();
        var direct = Create();
        Assert.IsTrue(direct.TryAllocateHours(direct.Employees[0], direct.Tasks[0], 32));
        Assert.IsTrue(direct.TryAllocateHours(direct.Employees[0], direct.Tasks[1], 8));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks[1], 40));
        game.AdvanceClock(TimeSpan.FromSeconds(30 / speed), speed);
        game = Reload(game);
        Assert.IsTrue(game.TrySetPendingHours(game.Employees[0], game.Tasks[1], 0, out _));
        Assert.IsTrue(game.TrySetPendingHours(game.Employees[0], game.Tasks[0], 32, out _));
        game.AdvanceClock(TimeSpan.FromTicks(17451239), 3);
        var copy = Reload(game);
        Assert.AreEqual(8, copy.SpentOn(copy.Employees[0], copy.Tasks[1]));
        Assert.AreEqual(1, copy.SpentOn(copy.Employees[0], copy.Tasks[0]));
        Assert.AreEqual(32 - 1, copy.Employees[1].AvailableHours);
        game.SkipToNextStop();
        copy.AdvanceClock(TimeSpan.MaxValue, speed);
        Assert.AreEqual(0, copy.AvailableHours);
        Assert.AreEqual(32, copy.SpentOn(copy.Employees[0], copy.Tasks[0]));
        foreach (var g in new[] { direct, game, copy }) g.AdvanceWeek();
        var expected = CampaignJournal.ValidateForSave(direct, true);
        CollectionAssert.AreEqual(expected, CampaignJournal.ValidateForSave(game, true));
        CollectionAssert.AreEqual(expected, CampaignJournal.ValidateForSave(copy, true));
    }

    [Test]
    public void Clock_OvertimeThenCancellation_PreservesRealOvertimeThroughReport()
    {
        var game = Create();
        var member = game.Employees[0];
        Assert.IsTrue(game.TrySetSchedule(member, 8, 0, out _));
        Assert.IsTrue(game.TryAllocateHours(member, game.Tasks[0], 48));
        game.AdvanceClock(TimeSpan.FromSeconds(34), 1);
        Assert.AreEqual(9, member.SpentHours);
        Assert.IsTrue(game.TrySetPendingHours(member, game.Tasks[0], 0, out _));
        Assert.IsFalse(game.TrySetSchedule(member, 0, 0, out _));
        game = Reload(game);
        member = game.Employees[0];
        Assert.AreEqual(1, member.OvertimeHours);
        game.SkipToNextStop();
        Assert.AreEqual(0, member.AvailableHours);
        Assert.AreEqual(9, member.SpentHours);
        game.AdvanceWeek();
        var result = Reload(game, true).LastWeekResult.Employees[0];
        Assert.AreEqual(8, result.RegularWorkedHours);
        Assert.AreEqual(1, result.OvertimeHours);
    }

    [Test]
    public void Clock_IdleMondayAndLeave_PreventRetroactiveScheduling()
    {
        var game = Create();
        var e = game.Employees[0];
        var other = game.Employees[1];
        Assert.IsTrue(game.TrySetSchedule(other, 0, 40, out _));
        game.AdvanceClock(TimeSpan.FromSeconds(30), 1);
        Assert.IsFalse(game.TrySetSchedule(other, 0, 0, out _));
        Assert.AreEqual(0, other.AvailableHours);
        Assert.AreEqual(32, e.AvailableHours);
        Assert.IsTrue(game.TrySetSchedule(e, 8, 0, out _));
        Assert.AreEqual(38, e.AvailableHours);
        Assert.IsTrue(game.TryAllocateHours(e, game.Tasks[0], 38));
        game.AdvanceClock(TimeSpan.FromSeconds(30), 1);
        Assert.IsTrue(game.Clock.IsOvertime);
        game.SkipToNextStop();
        Assert.AreEqual(38, e.SpentHours);
        Assert.AreEqual(6, e.OvertimeHours);
        Assert.AreEqual(0, other.SpentHours);
        Assert.AreEqual(38, Reload(game).AdvanceWeek().WorkedHours);
    }

    [TestCase(1)]
    [TestCase(5)]
    [TestCase(8)]
    public void Clock_OvertimeInSmallSteps_AgreesWithSkipAndDirectWeek(int overtime)
    {
        var timed = Create();
        var skipped = Create();
        var direct = Create();
        foreach (var game in new[] { timed, skipped, direct })
        {
            var e = game.Employees[0];
            Assert.IsTrue(game.TrySetSchedule(e, overtime, 0, out _));
            Assert.IsTrue(game.TryAllocateHours(e, game.Tasks[0], 40 + overtime));
            Assert.IsTrue(game.TryAllocateHours(game.Employees[1], game.Tasks[1], 24));
        }
        for (int i = 0; i < 200 && !timed.Clock.IsWeekEnd; i++)
        {
            timed.AdvanceClock(TimeSpan.FromSeconds(1), i % 2 == 0 ? 1 : 3);
            if (i == 16) timed = Reload(timed);
        }
        Assert.IsTrue(timed.Clock.IsWeekEnd);
        skipped.SkipToNextStop();
        Assert.AreEqual(64 + overtime, timed.Employees.Sum(e => e.SpentHours));
        CollectionAssert.AreEqual(CampaignJournal.ValidateForSave(skipped, false),
            CampaignJournal.ValidateForSave(timed, false));
        direct.AdvanceWeek();
        timed.AdvanceWeek();
        CollectionAssert.AreEqual(CampaignJournal.ValidateForSave(direct, true),
            CampaignJournal.ValidateForSave(timed, true));
    }

    [Test]
    public void Clock_HireAfterStartingPreparation_CannotRefundTimeOrDuplicateJoin()
    {
        var game = Create();
        var id = game.Candidates[0].Id;
        Assert.IsTrue(game.TrySetInterviewHours(game.Employees[0], id, 8, out _));
        game.AdvanceWeek();
        Assert.IsTrue(game.TryHire(game.Employees[0], id, out _));
        game.AdvanceClock(TimeSpan.FromSeconds(4), 1);
        Assert.IsFalse(game.TryCancelHire(id, out _));
        game = Reload(game);
        Assert.IsFalse(game.TryCancelHire(id, out _));
        Assert.AreEqual(3, game.Employees[0].PendingHours);
        game.SkipToNextStop();
        game.AdvanceWeek();
        Assert.AreEqual(3, Reload(game, true).Employees.Count);
    }

    [Test]
    public void Clock_InterviewSalesAndReview_ShareTheSameBudget()
    {
        var game = Create();
        var e = game.Employees[0];
        string id = game.Candidates[0].Id;
        string offer = game.Deals[0].Id;
        Assert.IsTrue(game.TrySetAiPlan(1, out _));
        Assert.IsTrue(game.TrySetReviewHours(e, 2, out _));
        Assert.IsTrue(game.TrySetSalesHours(e, offer, 4, out _));
        Assert.IsTrue(game.TrySetInterviewHours(e, id, 4, out _));
        game.AdvanceClock(TimeSpan.FromSeconds(10), 1);
        Assert.AreEqual(3, game.SpentOn(e, TaskPurpose.Interview, id));
        Assert.IsTrue(game.TrySetInterviewHours(e, id, 0, out _));
        game.AdvanceClock(TimeSpan.FromSeconds(20), 1);
        Assert.AreEqual(4, game.SpentOn(e, TaskPurpose.Sales, offer));
        Assert.IsTrue(game.TrySetSalesHours(e, offer, 0, out _));
        Assert.IsTrue(game.TrySetReviewHours(e, 0, out _));
        Assert.AreEqual(1, game.ReviewHours(e));
        Assert.AreEqual(32, e.AvailableHours);
        Assert.AreEqual(8, Reload(game).AdvanceWeek().WorkedHours);
    }
}
