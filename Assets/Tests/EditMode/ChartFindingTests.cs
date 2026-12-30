using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;

public sealed class ChartFindingTests
{
    private static GameSimulation Copy(GameSimulation game) =>
        CampaignJournal.Restore(CampaignJournal.ValidateForSave(game, false), out _);

    private static GameSimulation Build(string stack, bool inherited = false, bool trainReporter = true)
    {
        var game = ProductCatalog.Create(inherited ? ProductCatalog.InheritedId : "household", 1972);
        Assert.IsTrue(game.TryChooseInitialStack(stack, out _));
        for (int w = 0; w < 5 && (!game.Tasks[0].IsCompleted || !game.Tasks[1].IsCompleted); w++)
        {
            for (int i = 0; i < 2; i++)
                if (!game.Tasks[i].IsCompleted)
                    Assert.IsTrue(game.TryAllocateHours(game.Employees[i], game.Tasks[i], 40));
            game.AdvanceWeek();
        }
        for (int w = 0; w < 6 && !game.Tasks[2].IsCompleted; w++)
        {
            Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks[2], 40));
            if (trainReporter) Assert.IsTrue(game.TryAllocateHours(game.Employees[1], game.Tasks[2], 40));
            game.AdvanceWeek();
        }
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], game.Tasks[3], 24));
        return game;
    }

    [Test]
    public void Context_OnlyOneInputChangesAtEachBoundary()
    {
        var plain = new ChartFinding(TechnologyStack.Sql, 39, 49.99m);
        var practiced = new ChartFinding(TechnologyStack.Sql, 40, 49.99m);
        var inherited = new ChartFinding(TechnologyStack.Sql, 40, 50m);
        var firebase = new ChartFinding(TechnologyStack.Firebase, 40, 50m);
        Assert.IsFalse(plain.CanInvestigate);
        Assert.IsTrue(practiced.CanInvestigate);
        Assert.AreEqual(plain.FixHours, practiced.FixHours);
        Assert.AreEqual(8, practiced.FixHours);
        Assert.AreEqual(6, practiced.InvestigationHours);
        Assert.AreEqual(12, inherited.FixHours);
        Assert.AreEqual(10, inherited.InvestigationHours);
        Assert.IsFalse(inherited.StaleTotals);
        Assert.IsTrue(firebase.StaleTotals);
        Assert.AreEqual(inherited.FixHours, firebase.FixHours);
    }

    [TestCase("node-pg", false, FindingChoice.Investigate, 6)]
    [TestCase("firebase", false, FindingChoice.Investigate, 6)]
    [TestCase("firebase", true, FindingChoice.Fix, 12)]
    [TestCase("node-pg", true, FindingChoice.Investigate, 10)]
    public void Chart_UsesReportingWeekEvenAfterMigration(string stack, bool inherited, FindingChoice choice, int hours)
    {
        var g = Build(stack, inherited);
        Assert.AreEqual(ClockStop.Development, g.SkipToNextStop());
        g = Copy(g);
        var finding = g.PendingFinding;
        Assert.AreEqual(stack == "firebase", finding.Chart.StaleTotals);
        Assert.AreEqual(g.Employees[1].TechnologyHours(g.Stack.Database), finding.Chart.PracticeHours);
        Assert.AreEqual(g.Product.TechnicalDebt, finding.Chart.Debt);
        Assert.IsTrue(g.TryResolveFinding(finding, choice));
        Assert.IsFalse(g.TryResolveFinding(finding, choice));
        var task = g.Tasks.Last();
        Assert.AreEqual(hours, task.RequiredProgressHours);
        Assert.AreEqual(24, g.AllocatedHours);
        Assert.AreEqual(TaskType.Database, task.Type);
        Assert.IsFalse(AiPlan.Supports(task));
        Assert.Contains(task.Id, g.Features.Single(f => f.Id == "chart").TaskIds.ToArray());
        Assert.IsTrue(g.TryMigrate(stack == "firebase" ? "node-pg" : "firebase", out _));
        int week = g.CurrentWeek;
        for (int w = 0; w < 2 && g.Migration != null; w++)
        {
            Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Migration, Math.Min(24, g.RemainingFixedHours(g.Migration))));
            g.AdvanceWeek();
        }
        g = Copy(g);
        Assert.AreNotEqual(stack, g.Stack.Id);
        var snapshot = g.History[week - 1].Findings.Single();
        Assert.AreEqual(stack, snapshot.Chart.Stack.Id);
        Assert.AreEqual(choice, snapshot.Choice);
        Assert.AreEqual(task.Id, snapshot.RequiredTasks.Single());
    }

    [TestCase("node-pg")]
    [TestCase("firebase")]
    public void UntrainedReporter_CannotBorrowTeammatePractice_OrChangeState(string stack)
    {
        var g = Build(stack, trainReporter: false);
        g.SkipToNextStop();
        var report = g.PendingFinding;
        Assert.GreaterOrEqual(g.Employees[0].TechnologyHours(g.Stack.Database), 40);
        Assert.AreEqual(0, report.Chart.PracticeHours);
        var saved = CampaignJournal.ValidateForSave(g, false);
        Assert.IsFalse(g.TryResolveFinding(report, FindingChoice.Investigate));
        CollectionAssert.AreEqual(saved, CampaignJournal.ValidateForSave(g, false));
        Assert.IsTrue(g.TryResolveFinding(report, FindingChoice.Compromise));
        Assert.AreEqual(6, Copy(g).Features.Single(f => f.Id == "chart").Benefit);
    }

    [Test]
    public void Chart_SpeedsSkipAndResume_ReplaySameDecisionAndWeek()
    {
        var initial = Build("firebase");
        var saved = CampaignJournal.ValidateForSave(initial, false);
        byte[] expected = null;
        foreach (int speed in new[] { 0, 1, 3, 10 })
        {
            var g = CampaignJournal.Restore(saved, out _);
            Assert.AreEqual(ClockStop.Development, speed == 0 ? g.SkipToNextStop() :
                g.AdvanceClock(TimeSpan.FromSeconds(200), speed));
            Assert.AreEqual(initial.RandomState, g.RandomState);
            if (speed != 0) g = Copy(g);
            Assert.IsTrue(g.TryResolveFinding(g.PendingFinding, FindingChoice.Investigate));
            Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Tasks.Last(), 12));
            var week = g.AdvanceWeek();
            Assert.AreEqual(6, week.Tasks.Single(t => t.Purpose == TaskPurpose.Finding).AppliedProgress);
            var bytes = CampaignJournal.ValidateForSave(g, false);
            expected ??= bytes;
            CollectionAssert.AreEqual(expected, bytes);
        }
    }

    [Test]
    public void Version18_FirebasePending_KeepsOriginalOptionsAndTaskOnResave()
    {
        // #103 の家計簿・1972、Firebaseで「取引のない月」を報告した直後。
        const string data =
            "H4sIAAAAAAACCtVWT2sTQRTfnc0mm1ahFMUIHnLMQQ9+A4ta1FoJBtGj290xCSS7cbNJ7bGJ1lRrAxIFiQX/EFDQWGtUpP0AXgS/" +
            "gCAsmzSnXj0VZ7Kz2810s00uggMP5s2893t/Zua9uXB9NjHJMEw4pRbyMKVm5FYIsRwilpBwK63BOTEPMeM1ABEEPS7UwqytbPMx" +
            "su+WAR4yQ8JzQ8BzvvDIw+KvKdYDe0/EYzNAgU7YwgSMERD1Uojnof44vh/v570iCxvlqlF+0amtW/5GEP2kcHiiFyC6nIvstSDh" +
            "6RHpO0WW+U3x9KCyxvzrAbzzY35dszyLeuQnSGYB6hDtnAVIfvDaOMlTjPm/h/NKGf4qFCUdrwWvqDK8lMfTsbia15MaTNzO9KSn" +
            "iXQcMZZCbDiFmH0oh3OipitQO5VLZ1R9ppP9w5K07ntIA8bECOFhsBUXP0PI8SKpqYXc5x/yCTCiF0dG8AJflF12vxfeb4N3XT/b" +
            "m0mzutqufTAWm51nm92Vjan4Rdb91GI+BdDGOOpgmPca5oN6p7bZXXvFHARD18PI9sZmp940Kw2E1H5eab972a0vbb+pAFvjDCH6" +
            "IOig6KIYQWgYtrRulN8a5ScYv1pFbjoo8QFh0j7SofMUf9LKwLUbRulxu/bNfHp3Z6tifmy037eMxYdGadlcemSJ7GwtO5Zu+iTZ" +
            "zzr2joeKri0cGlKDl1LofgoDoqPzBgp37ADpQEcpBUG/zWmfOjuGlTNiQZFSFhB6VPN6Cm8dc8puNHpO1EVcCqKXi6eFtCKlZZQT" +
            "qwhpUFKLUFuwOBmKciatQKsYy3DOkgrNw4ykZsmyDsUsmWlp1bqpipjruxICVJIIB2rCeTIhbaD9usk6jW7v5xGgeJ46RHdzAK75" +
            "4C6Uy4L4rN17Pn0BlFFAGQUeRu1/leDq0MDXqJQHZxPEaPf+KkcZ5SijnIfRcVfLw8bCB0X6FxggicYRCgAA";
        using var source = new MemoryStream(Convert.FromBase64String(data));
        using var gzip = new GZipStream(source, CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        gzip.CopyTo(bytes);
        var g = Copy(CampaignJournal.Restore(bytes.ToArray(), out _));
        Assert.AreSame(TechnologyStack.Firebase, g.Stack);
        Assert.IsNull(g.PendingFinding.Chart);
        Assert.IsFalse(g.TryResolveFinding(g.PendingFinding, FindingChoice.Investigate));
        Assert.IsTrue(g.TryResolveFinding(g.PendingFinding, FindingChoice.Fix));
        var copy = Copy(g);
        Assert.AreEqual("取引のない月をゼロ補完", copy.Tasks.Last().Name);
        Assert.AreEqual(8, copy.Tasks.Last().RequiredProgressHours);
        Assert.AreEqual(TaskType.FrontendImplementation, copy.Tasks.Last().Type);
    }
}
