using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;

public class WeeklyScheduleTests
{
    private static GameSimulation Create() => ProductCatalog.Create("household", 1972);
    private static GameSimulation Restore(GameSimulation g, bool report)
    {
        var data = CampaignJournal.ValidateForSave(g, report);
        var copy = CampaignJournal.Restore(data, out bool showing);
        Assert.AreEqual(report, showing);
        CollectionAssert.AreEqual(data, CampaignJournal.ValidateForSave(copy, report));
        return copy;
    }

    [TestCase(0, 0, 30, 30)]
    [TestCase(0, 0, 40, 40)]
    [TestCase(8, 0, 40, 40)]
    [TestCase(8, 0, 44, 48)]
    [TestCase(8, 0, 48, 56)]
    [TestCase(0, 0, 24, 24)]
    [TestCase(0, 8, 24, 20)]
    [TestCase(0, 40, 0, 0)]
    public void ForecastAndCommitUseActualHoursAndApplyFatigueNextWeek(int extra, int leave, int hours, int fatigue)
    {
        var g = new GameSimulation();
        var e = new Employee("ハム田", 40, new[] { new Skill(SkillType.Testing, 2) }, 30m);
        var t = new DevelopmentTask("テスト", 500, TaskType.Testing);
        g.AddEmployee(e);
        g.AddTask(t);
        Assert.IsTrue(g.TrySetSchedule(e, extra, leave, out _));
        Assert.AreEqual(48, e.Schedule.MaximumHours);
        Assert.AreEqual(40 + extra - leave, g.TotalWeeklyHours);
        Assert.IsNull(g.Forecast(e, t, e.Schedule.Capacity + 1));
        var preview = g.Forecast(e, t, hours);
        Assert.AreEqual(fatigue, preview.Fatigue);
        Assert.AreEqual(hours * 0.85m, preview.Progress);
        Assert.AreEqual(30m, e.Fatigue);
        Assert.IsTrue(g.TrySetAllocatedHours(e, t, hours));
        var report = g.AdvanceWeek();
        var record = report.Employees.Single();
        Assert.AreEqual(preview.Progress, report.AppliedProgress);
        Assert.AreEqual(hours, report.WorkedHours);
        Assert.AreEqual(Math.Min(hours, 40), record.RegularWorkedHours);
        Assert.AreEqual(Math.Max(0, hours - 40), record.OvertimeHours);
        Assert.AreEqual(extra, record.Schedule.OvertimeLimit);
        Assert.AreEqual(leave, record.Schedule.LeaveHours);
        Assert.AreEqual(fatigue, record.FatigueAfter);
        Assert.AreEqual(hours, record.Growth.SelectMany(gain => gain.Sources).Sum(s => s.Hours * s.Weight));
        Assert.IsTrue(e.Schedule.IsStandard);
        Assert.AreEqual(40, e.AvailableHours);
        Assert.AreEqual(10m * (1m - fatigue * 0.005m), g.Forecast(e, t, 10).Progress);
    }

    [Test]
    public void ScheduleAndAssignmentsShareOneBudgetAcrossKindsAndCancellations()
    {
        var g = Create();
        var e = g.Employees[0];
        var task = g.Tasks[0];
        Assert.IsTrue(g.TrySetSchedule(e, 8, 0, out _));
        Assert.IsTrue(g.TrySetInterviewHours(e, "engineer", 8, out _));
        Assert.IsTrue(g.TrySetSalesHours(e, g.Deals[0].Id, 4, out _));
        Assert.IsTrue(g.TrySetAiPlan(AiPlan.Agent.Id, out _));
        Assert.IsTrue(g.TrySetReviewHours(e, 4, out _));
        Assert.IsTrue(g.TryAllocateHours(e, task, 32));
        Assert.AreEqual(0, e.AvailableHours);
        Assert.IsFalse(g.TrySetReviewHours(e, 5, out _));
        Assert.IsFalse(g.TrySetSalesHours(e, g.Deals[0].Id, 5, out _));
        Assert.IsFalse(g.TryAllocateHours(e, task, 1));
        var before = CampaignJournal.ValidateForSave(g, false);
        Assert.IsFalse(g.TrySetSchedule(e, 0, 0, out var why));
        StringAssert.Contains("8h減らして", why);
        Assert.IsFalse(g.TrySetSchedule(e, 8, 8, out _));
        Assert.IsFalse(g.TrySetSchedule(e, 9, 0, out _));
        Assert.IsFalse(g.TrySetSchedule(e, int.MaxValue, 0, out _));
        Assert.IsFalse(g.TrySetSchedule(e, -1, 0, out _));
        Assert.IsFalse(g.TrySetSchedule(e, 0, -1, out _));
        Assert.IsFalse(g.TrySetSchedule(e, 0, 41, out _));
        Assert.IsFalse(g.TrySetSchedule(new Employee(e.Name, 40), 8, 0, out _));
        Assert.IsFalse(g.TrySetSchedule(null, 8, 0, out _));
        CollectionAssert.AreEqual(before, CampaignJournal.ValidateForSave(g, false));
        g = Restore(g, false);
        e = g.Employees[0];
        Assert.AreEqual(8, e.OvertimeHours);
        Assert.IsTrue(g.TrySetInterviewHours(e, "engineer", 0, out _));
        Assert.IsTrue(g.TrySetInterviewHours(e, "engineer", 0, out _));
        Assert.AreEqual(8, e.AvailableHours);
        Assert.AreEqual(0, e.OvertimeHours);
        Assert.IsTrue(g.TrySetSchedule(e, 0, 0, out _));
        Assert.AreEqual(0, e.AvailableHours);
        Assert.IsFalse(g.TrySetSchedule(e, 0, 1, out _));
        Assert.IsTrue(g.TrySetAllocatedHours(e, g.Tasks[0], 24));
        Assert.IsTrue(g.TrySetSchedule(e, 0, 8, out _));
        Assert.IsTrue(g.TrySetSchedule(e, 0, 8, out _));
        Assert.AreEqual(0, e.AvailableHours);
        Assert.AreEqual(32, e.AssignedHours);
        Assert.AreEqual(g.TotalWeeklyHours, g.AllocatedHours + g.AvailableHours);
        Assert.AreEqual(0, Restore(g, false).Employees[0].AvailableHours);
    }

    [Test]
    public void WeeklyPlansSurviveReplaysHiringAndFailedCommit()
    {
        var g = Create();
        var first = g.Employees[0];
        Assert.IsTrue(g.TrySetSchedule(first, 8, 0, out _));
        Assert.IsTrue(g.TrySetInterviewHours(first, "engineer", 8, out _));
        Assert.IsTrue(g.TryAllocateHours(first, g.Tasks[0], 40));
        Assert.IsTrue(g.TryAllocateHours(g.Employees[1], g.Tasks[1], 40));
        g.AdvanceWeek();
        var copy = Restore(g, true);
        foreach (var game in new[] { g, copy })
        {
            var e = game.Employees[0];
            var other = game.Employees[1];
            Assert.AreEqual(26m, e.Fatigue);
            Assert.IsTrue(game.TryRelease("entry", out _));
            Assert.IsTrue(game.TryHire(e, "engineer", out _));
            Assert.IsFalse(game.TrySetSchedule(e, 0, 40, out _));
            Assert.IsTrue(game.TrySetSchedule(other, 0, 40, out _));
            Assert.IsFalse(game.TryAllocateHours(other, game.Tasks[2], 1));
            Assert.AreEqual(2, game.Employees.Count);
            var data = CampaignJournal.ValidateForSave(game, false);
            game.DrawOverride = () => 1m;
            Assert.Throws<ArgumentOutOfRangeException>(() => game.AdvanceWeek());
            game.DrawOverride = null;
            CollectionAssert.AreEqual(data, CampaignJournal.ValidateForSave(game, false));
            var week = game.AdvanceWeek();
            Assert.AreEqual(2, week.Employees.Count);
            Assert.AreEqual(40, week.Employees[1].Schedule.LeaveHours);
            Assert.AreEqual(4, week.WorkedHours);
            Assert.AreEqual(3, game.Employees.Count);
            Assert.AreEqual(120, game.AvailableHours);
            Assert.IsTrue(game.TrySetSchedule(game.Employees[2], 3, 0, out _));
        }
        var resumed = Restore(copy, false);
        Assert.AreEqual(43, resumed.Employees[2].AvailableHours);
        Assert.AreEqual(8, resumed.History[0].Employees[0].OvertimeHours);
        Assert.AreEqual(40, resumed.History[1].Employees[1].Schedule.LeaveHours);
        for (int i = 0; i < 4; i++)
        {
            g.AdvanceWeek();
            resumed.AdvanceWeek();
            CollectionAssert.AreEqual(CampaignJournal.ValidateForSave(g, true), CampaignJournal.ValidateForSave(resumed, true));
        }
        Assert.AreEqual(g.RandomState, resumed.RandomState);
    }

    [Test]
    public void ReportCannotContainANewPlanEvenWithoutWork()
    {
        var g = Create();
        g.AdvanceWeek();
        Assert.IsTrue(g.TrySetSchedule(g.Employees[0], 1, 0, out _));
        Assert.Throws<InvalidDataException>(() => CampaignJournal.ValidateForSave(g, true));
        Assert.AreEqual(41, Restore(g, false).Employees[0].AvailableHours);
    }

    [Test]
    public void VersionNineKeepsFatigueAndPendingWork()
    {
        // PR #48 で家計簿・seed1972。登録APIに40h、翌週の入力画面に30hを予約。
        const string fixture = "H4sIAAAAAAAACtVVTWsTQRieTHbzYRVEFIKI5x7sf1DEYi2VYBA9ut0dkoVkd91sbHtsojXV2ohEQWLBDwIKGmuNiqR/wV+x7CY59e" +
            "pJ3MnObCaTr/bgwRdmmWdmn+f92Nl3rt5aSsUBAPGMXsijjJ5VmlEPQm+EyIhquoLmjDSes0b3YQ9FmxjSNYpnhymQo0COct574BhW" +
            "RZYJwdOzg5jyWK24XarYpdft6i52jEcnPMgSCUsgzDAz6FqEYN4SAxUIgeRQboM2O2X/XxtfaVId58cOjuzYCAYtOa4E/ZQCGRGiNg" +
            "NGV+d/M3qsgXgDSbKFlyLXvaVr+V51knreSpsodTeLd2LzqomWpTzCYIgAphB6dTthSKalIXPOULO6tdjO/cbVjfix9L7PtIhPHiE7" +
            "LLbF4EUygijSpl4wvv1SztETf9goTh8hCnxO/jCKNIogxAGj/ybbDU45lW23+tleb7Rftrpbe5eSCwGP/uO88R3lTKDhPKg7j2rtaq" +
            "u78xawMuOCZ2USnb1Wu9ZwynVPyX1Vdj++6dY2Ou/LkDIujlAJgeGkBA4nPDUsW9y1Sx/s0nOsX6l4YQYqSV4W9NsXq8SnLnL4gl+B" +
            "m7ft4jO3+tN5cf9gv+x8qbufmvb6Y7u46Ww88V852N8MPN0Z453Pi/eOoxORZplrxw/JEOWMdz5jY7Lj6wYLqzRBPtEREY+1yKTN+Q" +
            "l7uIVGslJBkzO+kPdTrVj+PKZqsqp4yfvIRLJ+D5lrPlKQpGRVzW8OgoKW/beiKygr6zmybCEpR2amqvdmYU0yehNanRjS0p4OMmNX" +
            "yIQ0efddIwRoo+7fzQKHRQbTpk6rDJn5WINGDiaX6M3y9TsNjP3AAod5p1GaDOjfvxBMMCjn4eUUcdp9uE0vcFZU4DDvdAb0rzbsLD" +
            "4t078PFjqYKgkAAA==";
        using var input = new MemoryStream(Convert.FromBase64String(fixture));
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var data = new MemoryStream();
        gzip.CopyTo(data);
        var game = CampaignJournal.Restore(data.ToArray(), out _);
        Assert.IsTrue(game.Employees.All(e => e.Schedule.IsStandard));
        Assert.AreEqual(10m, game.Employees[0].Fatigue);
        Assert.AreEqual(30, game.Employees[1].AssignedHours);
        Assert.AreEqual(2, game.LoadStartWeek);
        Assert.IsNull(game.LastWeekResult.Load);
        var expected = Create();
        expected.BillingStartWeek = expected.MetricsStartWeek = expected.LoadStartWeek = 2; // v9の確定済み第1週は負荷判定の対象外。
        expected.TryAllocateHours(expected.Employees[0], expected.Tasks[0], 40);
        expected.AdvanceWeek();
        expected.TryAllocateHours(expected.Employees[1], expected.Tasks[1], 30);
        expected.AdvanceWeek();
        game.AdvanceWeek();
        CollectionAssert.AreEqual(CampaignJournal.ValidateForSave(expected, true), CampaignJournal.ValidateForSave(game, true));
    }
}
