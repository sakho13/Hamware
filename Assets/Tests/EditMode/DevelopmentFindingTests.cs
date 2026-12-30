using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;

internal static class TestDecisions
{
    public static void ChooseSmallScope(GameSimulation game)
    {
        if (game.NextStop != ClockStop.Development) return;
        Assert.AreEqual(ClockStop.Development, game.SkipToNextStop());
        if (game.CsvPending) Assert.IsTrue(game.TryResolveCsv(game.CsvEvent, CsvChoice.Utf8Only));
        else
        {
            var item = game.PendingFinding;
            Assert.IsTrue(game.TryResolveFinding(item, FindingChoice.Compromise));
            if (item.Kind == FindingKind.DoubleEntry)
                Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks.Last(), 4));
        }
    }

    public static void ExcludeDate(GameSimulation game)
    {
        Assert.IsTrue(game.TryInspectRelease(new[] { "ux" }));
        Assert.IsTrue(game.TryResolveFinding(game.PendingFinding, FindingChoice.Compromise));
    }
}

public sealed class DevelopmentFindingTests
{
    private static GameSimulation Copy(GameSimulation g) =>
        CampaignJournal.Restore(CampaignJournal.ValidateForSave(g, false), out _);

    private static void Allocate(GameSimulation g, DevelopmentTask task, int hours, int who = 0)
    {
        Assert.IsTrue(g.TryAllocateHours(g.Employees[who], task, hours, out var failure), task.Name + " " + failure);
    }

    private static void Steps(GameSimulation g)
    {
        foreach (var t in g.ProcessSteps.Where(t => !t.IsCompleted))
            Allocate(g, t, g.RemainingFixedHours(t));
    }

    private static GameSimulation Built(DevelopmentProcess method = DevelopmentProcess.Free)
    {
        var game = ProductCatalog.Create("household", 1972, method);
        if (!game.Process.IsFree)
        {
            Steps(game);
            game.AdvanceWeek();
        }
        Allocate(game, game.Tasks[0], 40);
        Allocate(game, game.Tasks[1], 40, 1);
        game.AdvanceWeek();
        return game;
    }

    private static GameSimulation ReadyForChart()
    {
        var game = Built();
        for (int week = 0; week < 4 && !game.Tasks[2].IsCompleted; week++)
        {
            Allocate(game, game.Tasks[2], 40);
            Allocate(game, game.Tasks[2], 40, 1);
            game.AdvanceWeek();
        }
        Assert.IsTrue(game.Tasks[2].IsCompleted);
        return game;
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(3)]
    [TestCase(10)]
    public void Chart_OnlyAfterEightActualHours_PreservesOrderAndTime(int speed)
    {
        var game = ReadyForChart();
        Allocate(game, game.Tasks[3], 3);
        game.AdvanceWeek();
        Assert.IsTrue(game.TryAddImprovement(TaskType.Testing, out _));
        Allocate(game, game.Tasks[3], 16);
        Assert.AreEqual(ClockStop.Development, speed == 0 ? game.SkipToNextStop() :
            game.AdvanceClock(TimeSpan.FromSeconds(200), speed));
        Assert.AreEqual(15, game.Clock.Hour);
        Assert.AreEqual(5, game.SpentOn(game.Employees[0], game.Tasks[3]));
        Assert.AreEqual(FindingKind.MissingMonth, game.PendingFinding.Kind);
        var stale = game.PendingFinding;
        game = Copy(game);
        var current = game.PendingFinding;
        Assert.AreEqual(ClockStop.Development, game.SkipToNextStop());
        Assert.Throws<InvalidOperationException>(() => game.AdvanceWeek());
        Assert.IsFalse(game.TryResolveFinding(stale, FindingChoice.Fix));
        Assert.IsFalse(game.TryResolveFinding(current, (FindingChoice)99));
        Assert.IsTrue(game.TryResolveFinding(current, FindingChoice.Fix));
        Assert.IsFalse(game.TryResolveFinding(current, FindingChoice.Compromise));
        var extra = game.Tasks.Last();
        Assert.AreEqual(8, extra.RequiredProgressHours);
        Assert.IsFalse(AiPlan.Supports(extra));
        Assert.AreEqual(16, game.AllocatedHours);
        Assert.IsTrue(game.TryAddImprovement(TaskType.Architecture, out _));
        Allocate(game, extra, 24, 1);
        var copy = Copy(game);
        CollectionAssert.AreEqual(game.Tasks.Select(t => t.Id), copy.Tasks.Select(t => t.Id));
        var report = copy.AdvanceWeek();
        var change = report.Tasks.Single(t => t.TaskId == extra.Id);
        Assert.IsTrue(change.CompletedThisWeek);
        Assert.AreEqual(0m, change.TechnicalDebtChange);
        Assert.AreEqual(0m, change.QualityChange);
        Assert.AreEqual(FindingChoice.Fix, Copy(copy).LastWeekResult.Findings.Single().Choice);
        Assert.AreEqual(8, copy.Features.Single(f => f.Id == "chart").Benefit);
    }

    [Test]
    public void Chart_TwoContributors_CanOmitMonthsForLowerBenefit()
    {
        var g = ReadyForChart();
        Allocate(g, g.Tasks[3], 40, 1);
        Allocate(g, g.Tasks[3], 40);
        Assert.AreEqual(ClockStop.Development, g.SkipToNextStop());
        Assert.AreEqual(14, g.Clock.Hour);
        Assert.AreEqual(g.Employees[1].Id, g.PendingFinding.ReporterId);
        Assert.IsTrue(g.TryResolveFinding(g.PendingFinding, FindingChoice.Compromise));
        g.AdvanceWeek();
        for (int i = 0; i < 4 && !g.Tasks[3].IsCompleted; i++)
        {
            Allocate(g, g.Tasks[3], 40, 1);
            g.AdvanceWeek();
        }
        Assert.IsTrue(g.TryRelease("chart", out _));
        Assert.AreEqual(6, Copy(g).Releases.Single().Benefit);
    }

    [TestCase(FindingChoice.Fix)]
    [TestCase(FindingChoice.Compromise)]
    public void Scrum_ReviewOnlyAfterImplementation_OneDebtOrBlockingTask(FindingChoice choice)
    {
        var g = ProductCatalog.Create("business", 1972, DevelopmentProcess.Scrum);
        foreach (int index in new[] { 0, 2, 3 })
        {
            Steps(g);
            g.AdvanceWeek();
            Allocate(g, g.Tasks[index], 40);
            Allocate(g, g.Tasks[index], 40, 1);
            if (index == 0) TestDecisions.ChooseSmallScope(g);
            g.AdvanceWeek();
            Assert.IsTrue(g.Tasks[index].IsCompleted);
            Steps(g);
            if (index == 3) break;
            Assert.AreEqual(ClockStop.WeekEnd, g.SkipToNextStop());
            g.AdvanceWeek();
        }
        Assert.AreEqual(ClockStop.Development, g.SkipToNextStop());
        Assert.AreEqual(11, g.Clock.Hour);
        Assert.AreEqual(FindingKind.LongFunction, g.PendingFinding.Kind);
        g = Copy(g);
        Assert.IsTrue(g.TryResolveFinding(g.PendingFinding, choice));
        Assert.AreEqual(6, g.AllocatedHours);
        var week = g.AdvanceWeek();
        Assert.AreEqual(choice == FindingChoice.Fix ? 0 : 2, week.Product.RequestedTechnicalDebtChange);
        Assert.AreEqual(0, g.PendingReview);
        g = Copy(g);
        if (choice == FindingChoice.Fix)
        {
            var task = g.Tasks.Single(t => t.Purpose == TaskPurpose.Finding);
            Assert.AreEqual(12, task.RequiredProgressHours);
            Assert.IsFalse(g.CanRelease("roles", out _));
            Assert.IsNotNull(g.ProcessBlocker(task));
            Steps(g);
            g.AdvanceWeek();
            Allocate(g, task, 32);
            g.AdvanceWeek();
            Assert.IsFalse(g.CanRelease("roles", out _));
            Steps(g);
            g.AdvanceWeek();
        }
        Assert.IsTrue(g.CanRelease("roles", out var reason), reason);
        Assert.AreEqual(1, Copy(g).Findings.Count);
        Assert.AreEqual(0, g.AdvanceWeek().Product.RequestedTechnicalDebtChange);
    }

    [TestCase(FindingChoice.Compromise, 9)]
    [TestCase(FindingChoice.Fix, 12)]
    public void Waterfall_RecheckWaitsForFix_ApprovalWaitsForRecheck(FindingChoice choice, int benefit)
    {
        var g = Built(DevelopmentProcess.Waterfall);
        Steps(g);
        Assert.AreEqual(ClockStop.Development, g.SkipToNextStop());
        Assert.AreEqual(14, g.Clock.Hour);
        Assert.AreEqual(FindingKind.DoubleEntry, g.PendingFinding.Kind);
        Assert.IsTrue(g.TryResolveFinding(g.PendingFinding, choice));
        var check = g.Tasks.Last();
        Assert.AreEqual(4, check.RequiredProgressHours);
        if (choice == FindingChoice.Fix)
        {
            Assert.IsFalse(g.TryAllocateHours(g.Employees[1], check, 4));
            Allocate(g, g.GetBlockers(check).Single(), 8);
            Assert.IsFalse(g.TryAllocateHours(g.Employees[1], check, 4));
        }
        g.AdvanceWeek();
        Assert.AreEqual(ProcessPhase.Verification, g.Process.Phase);
        Assert.IsFalse(g.CanRelease("entry", out var reason));
        StringAssert.Contains("再検証", reason);
        g = Copy(g);
        Assert.IsFalse(g.TryAllocateHours(g.Employees[0], g.Tasks.Last(), 5));
        Allocate(g, g.Tasks.Last(), 4);
        var report = g.AdvanceWeek();
        Assert.AreEqual(4, report.WorkedHours);
        Assert.AreEqual(0, report.Product.RequestedQualityChange);
        Assert.AreEqual(choice, report.Findings.Single().Choice);
        Assert.IsTrue(g.TryRelease("entry", out _));
        Assert.AreEqual(benefit, Copy(g).Releases.Single().Benefit);
    }

    [TestCase(FindingChoice.Compromise)]
    [TestCase(FindingChoice.Fix)]
    public void Release_AtBookingTime_NoPartialPublicationAndNoReroll(FindingChoice choice)
    {
        var g = Built();
        string[] ids = { "entry", "ux" };
        Assert.IsFalse(g.TryInspectRelease(ids));
        while (!g.Tasks[4].IsCompleted && g.CurrentWeek < 8)
        {
            Allocate(g, g.Tasks[4], 40, 1);
            g.AdvanceWeek();
        }
        Assert.IsTrue(g.TrySetReleaseDraft(ids));
        Assert.IsTrue(g.TryBookRelease(g.CurrentWeek, 4, 18, g.NextFeatureVersion, out _));
        Assert.IsFalse(g.TryReleaseTogether(ids, out _));
        Assert.AreEqual(ClockStop.Development, g.SkipToNextStop());
        Assert.IsTrue(g.BookingDue);
        Assert.IsTrue(g.Clock.IsWeekEnd);
        g = Copy(g);
        Assert.AreEqual(FindingKind.CopiedDate, g.PendingFinding.Kind);
        Assert.IsFalse(g.TryPublishBooking(g.Booking, out _));
        Assert.IsTrue(g.TryResolveFinding(g.PendingFinding, choice));
        Assert.IsEmpty(g.Releases);
        Assert.IsNull(g.ProductionVersion);
        if (choice == FindingChoice.Fix)
        {
            Assert.IsFalse(g.TryPublishBooking(g.Booking, out _));
            Assert.IsTrue(g.TryCancelBooking(g.Booking));
            g.AdvanceWeek();
            Assert.IsFalse(g.TryReleaseTogether(ids, out _));
            Assert.IsEmpty(g.Releases);
            Allocate(g, g.Tasks.Last(), 20, 1);
            g.AdvanceWeek();
            Assert.IsFalse(g.TryInspectRelease(ids));
            Assert.IsTrue(g.TryReleaseTogether(ids, out _));
        }
        else Assert.IsTrue(g.TryPublishBooking(g.Booking, out _));
        var copy = Copy(g);
        Assert.AreEqual(2, copy.Releases.Count);
        Assert.AreEqual(choice == FindingChoice.Fix ? 5 : 4, copy.Releases.Last().Benefit);
        Assert.AreEqual(1, copy.Findings.Count);
    }

    [Test]
    public void Version16_AlreadyPastVerificationStop_ContinuesWithoutNewRequirement()
    {
        // #99 の家計簿・1972・Waterfall、月曜14:06に受入検証4hを消費済み。
        const string data =
            "H4sIAAAAAAACCtVWzWsTQRTf72zbCEUsVPDgwUMO9n9QxKKWSrCIHt3ujslCshs3m9Yek2hNtTYgUdG24FclBRtrrRVJ8ezF" +
            "v2LdTXLq1ZM4m5lNN9PNpgUvPhh23sy83/uYN+/tpRuTU8MURQ0k9VwWJPWUsh2BLAsHjUdE0xUwlkm4c4YiyTuFdiLbLivg" +
            "NY+PUkHEBEjShGQM7/vPMAFnqEPZFSEkRe+wLe+0vxwcbf8hiZFuY3+c7OaDzB+wimWr+KpR2URGnYajyXbL8ViOw7Ksb3hr" +
            "AuZJGqW7XYwfcLmbYn32gy/m3xETHB/76yqy7EyP+Hh3QftixeG4uHhDOD4x6v8m72lR/DUgyaa7JFyFS1eyrmeDcT1rJgww" +
            "dSfVTshx1QDTUha4DBKI7QtQfQTacTuWkQxTA8ZYRk3p5kQj/ZvGUfVuqJ/Fw0fwzgVb9PETeHSsSBh6LvPlp3KKOaIVJ45g" +
            "hZsnf+iDVgi0r86RlWH/hnxZ6G0et8tLTuWjla81XtRbi1vn45dp/4uLhRQ7D2Okg2HfX7MfLjcq9dbqG6ofDEvAjDa36o3l" +
            "ml1ag0jOSsn58Lq1PN+sljqF+lxIbfQjcSQyRHNhC5tWcd0qPnXxy2VoZgcl3sNN0kbSdZ7gz6IIXL9pFZ44lW/2s3t7uyX7" +
            "05qzsW3lH1mFBXv+MTqyt7vQ0XQrJMhh2sneNNJ8n/9V37FrLxvf1618tVndgOETcHEUFJBVE1q0R60k0yZql59DU513K83q" +
            "LoeFojPAUG+rsmSquiaGZCkPNNOYix7SEV5Owmck9gg6eZ1M7q4Xd75Xrh+ChLDN8ZC9QVc4JeU0OYmA4NufNdFcVDVZVaDz" +
            "iDOArMOQzSFOAZKSUjVUwzgFTKNTkVmQkvU0XjaBlMYzQ9VRQDUp05WSItASEAcY4kU8wd3IeVujO/12/zeEI3jex7NEj2J8" +
            "897NMJNm4pNeC/y8wxBKGUIpE6DU+zcTfT8KTKhSOctcmMJKWw+WWEIpSyhlA5QO+Tqwq2ygn6d/AVuiRUFVCgAA";
        using var source = new MemoryStream(Convert.FromBase64String(data));
        using var gzip = new GZipStream(source, CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        gzip.CopyTo(bytes);
        var g = Copy(CampaignJournal.Restore(bytes.ToArray(), out _));
        Assert.AreEqual(ClockStop.WeekEnd, g.SkipToNextStop());
        Assert.IsEmpty(g.AdvanceWeek().Findings);
        Assert.IsTrue(Copy(g).CanRelease("entry", out _));
    }
}
