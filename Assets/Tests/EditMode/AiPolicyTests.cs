using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;

public class AiPolicyTests
{
    private static GameSimulation Reload(GameSimulation g, bool report = false)
    {
        byte[] bytes = CampaignJournal.ValidateForSave(g, report);
        var copy = CampaignJournal.Restore(bytes, out var restored);
        Assert.AreEqual(report, restored);
        CollectionAssert.AreEqual(bytes, CampaignJournal.ValidateForSave(copy, report));
        return copy;
    }

    private static GameSimulation Build(int review)
    {
        var g = ProductCatalog.Create("household", 2400);
        Assert.IsTrue(g.TrySetAiPlan(AiPlan.Agent.Id, out _));
        for (int i = 0; i < 2; ++i)
            Assert.IsTrue(g.TryAllocateHours(g.Employees[i], g.Tasks[i], 24));
        Assert.IsTrue(g.TrySetReviewHours(g.Employees[1], review, out _));
        return g;
    }

    [TestCase(0, 1.0, 6)]
    [TestCase(1, 1.2, 5)]
    [TestCase(2, 1.6, 2)]
    public void ForecastUsesSamePlanAsExecutionAndGrowthUsesOnlyHours(int id, double speed, int balance)
    {
        var g = ProductCatalog.Create("household");
        var e = g.Employees[1];
        var task = g.Tasks[1];
        Assert.IsTrue(g.TrySetAiPlan(id, out _));
        var forecast = g.Forecast(e, task, 8);
        Assert.IsTrue(g.TryAllocateHours(e, task, 8));
        var preview = g.PreviewAi();
        Assert.AreEqual(6, g.AiCredits);
        Assert.AreEqual(0m, task.CompletedProgressHours);
        Assert.AreEqual(0, e.GetExperience(SkillType.Frontend));
        var report = g.AdvanceWeek();
        var c = report.Tasks.Single().Contributions.Single();
        Assert.AreEqual((decimal)speed, c.AiMultiplier);
        Assert.AreEqual(1.5m, c.SkillMultiplier);
        Assert.AreEqual(0.95m, c.DebtMultiplier);
        Assert.AreEqual(8 * 1.5m * 0.95m * (decimal)speed, c.CalculatedProgress);
        Assert.AreEqual(forecast.Progress, c.CalculatedProgress);
        Assert.AreEqual(preview.PendingAfter, g.PendingReview);
        Assert.AreEqual(8m, e.GetExperience(SkillType.Frontend));
        Assert.AreEqual(8, e.TechnologyHours(TechnologyId.React));
        Assert.AreEqual(balance, g.AiCredits);
        Assert.AreSame(AiPlan.Off, g.CurrentAi);
        Assert.AreEqual(0m, g.Product.Quality - 70m - report.Ai.QualityChange);
    }

    [Test]
    public void SkillReducesExposureAndReviewProtectsQuality()
    {
        WeekResult Run(int worker, int reviewer, int hours)
        {
            var g = ProductCatalog.Create("household");
            Assert.IsTrue(g.TrySetAiPlan(AiPlan.Agent.Id, out _));
            Assert.IsTrue(g.TryAllocateHours(g.Employees[worker], g.Tasks[1], 12));
            Assert.IsTrue(g.TrySetReviewHours(g.Employees[reviewer], hours, out _));
            return g.AdvanceWeek();
        }
        var junior = Run(0, 0, 0);
        var senior = Run(1, 0, 0);
        var reviewed = Run(0, 1, 6);
        Assert.AreEqual(9m, junior.Ai.Added);
        Assert.AreEqual(3m, senior.Ai.Added);
        Assert.AreEqual(6m, Run(0, 0, 6).Ai.Reviewed);
        Assert.AreEqual(0m, reviewed.Ai.PendingAfter);
        Assert.AreEqual(70m, reviewed.Product.QualityAfter);
        Assert.Less(junior.Product.QualityAfter, senior.Product.QualityAfter);
        Assert.Greater(senior.Tasks[0].AppliedProgress, junior.Tasks[0].AppliedProgress);
        Assert.AreEqual(18, reviewed.WorkedHours);
        Assert.AreEqual(6, reviewed.Employees[1].Growth.Single().Earned);
    }

    [Test]
    public void ReviewSharesTimeAndBudgetCannotBeBypassedByEditingReloadingOrFailingAWeek()
    {
        var g = Build(3);
        var e = g.Employees[1];
        Assert.IsFalse(g.TrySetAiPlan(-1, out _));
        Assert.IsFalse(g.TrySetAiPlan(0, out _));
        Assert.IsFalse(g.TrySetReviewHours(null, 1, out _));
        Assert.IsFalse(g.TrySetReviewHours(e, 17, out _));
        Assert.IsFalse(g.TrySetReviewHours(e, -1, out _));
        Assert.AreEqual(13, e.AvailableHours);
        Assert.AreEqual(3, g.ReviewHours(e));
        Assert.IsTrue(g.TrySetReviewHours(e, 9, out _));
        Assert.IsFalse(g.TryAllocateHours(e, g.Tasks[0], 8));
        Assert.IsTrue(g.TrySetReviewHours(e, 0, out _));
        Assert.AreEqual(16, e.AvailableHours);
        foreach (int id in new[] { 0, 1, 2, 2 }) Assert.IsTrue(g.TrySetAiPlan(id, out _));
        g.AdvanceWeek();
        Assert.AreEqual(2, g.AiCredits);
        Assert.IsTrue(g.TryRelease("entry", out _));
        Assert.IsTrue(g.TrySetAiPlan(1, out _));
        Assert.IsTrue(g.TrySetReviewHours(e, 4, out _));
        byte[] before = CampaignJournal.ValidateForSave(g, false);
        Assert.IsFalse(g.TrySetAiPlan(2, out var why));
        StringAssert.Contains("不足", why);
        g.DrawOverride = () => 1m;
        Assert.Throws<ArgumentOutOfRangeException>(() => g.AdvanceWeek());
        CollectionAssert.AreEqual(before, CampaignJournal.ValidateForSave(g, false));
        var copy = Reload(g);
        Assert.IsFalse(copy.TrySetAiPlan(2, out _));
        Assert.AreEqual(4, copy.ReviewHours());
        Assert.AreSame(AiPlan.Assist, copy.CurrentAi);
        copy.AdvanceWeek();
        Assert.AreEqual(1, copy.AiCredits);
        Assert.IsFalse(copy.TrySetAiPlan(1, out _));
        copy.AdvanceWeek();
        Assert.AreEqual(2, copy.AiCredits);
    }

    [Test]
    public void SameSeedMissedReviewTriggersIncidentAndCauseSurvivesRecoveryAndSave()
    {
        var missed = Build(0);
        var checkedGame = Build(10);
        foreach (var g in new[] { missed, checkedGame })
        {
            g.AdvanceWeek();
            Assert.AreEqual(2400u, g.RandomState);
            Assert.IsTrue(g.TryRelease("entry", out _));
        }
        Assert.AreEqual(0m, checkedGame.PendingReview);
        Assert.Greater(missed.PendingReview, 0m);
        var restored = Reload(missed);
        decimal opening = missed.PendingReview;
        foreach (var g in new[] { missed, restored, checkedGame }) g.AdvanceWeek();
        Assert.IsFalse(checkedGame.Incidents.Active);
        Assert.IsTrue(missed.Incidents.AiRelated);
        Assert.IsTrue(missed.Incidents.Started);
        Assert.AreEqual(IncidentRules.Probability(missed.Product.Quality) + opening * 0.01m, missed.Incidents.Risk);
        CollectionAssert.AreEqual(CampaignJournal.ValidateForSave(missed, true), CampaignJournal.ValidateForSave(restored, true));
        var game = Reload(restored, true);
        Assert.IsTrue(game.TrySetReviewHours(game.Employees[1], 12, out _));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks.Single(t => t.Id == game.Incidents.TaskId), 24));
        var recovery = game.AdvanceWeek();
        Assert.AreEqual(0, game.PendingReview);
        Assert.IsTrue(recovery.Incidents.Recovered);
        Assert.IsTrue(recovery.Incidents.AiRelated);
        Assert.AreEqual(1m, recovery.Tasks.Single(t => t.Purpose == TaskPurpose.Recovery).Contributions.Single().AiMultiplier);
        var next = Reload(game, true).AdvanceWeek();
        Assert.AreEqual(IncidentRules.Probability(next.Product.QualityAfter), next.Incidents.Risk);
        Assert.IsFalse(next.Incidents.AiRelated);
    }

    [Test]
    public void NoFreeReviewCarryOrBoostForOtherWork()
    {
        var g = ProductCatalog.Create("business");
        Assert.IsFalse(g.TrySetReviewHours(g.Employees[1], 4, out _));
        Assert.IsTrue(g.TrySetAiPlan(2, out _));
        Assert.IsTrue(g.TrySetReviewHours(g.Employees[1], 24, out _));
        Assert.IsTrue(g.TryAddImprovement(TaskType.Testing, out _));
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Tasks.Last(), 6));
        Assert.IsTrue(g.TrySetSalesHours(g.Employees[0], g.Deals[0].Id, 4, out _));
        var w = g.AdvanceWeek();
        Assert.AreEqual(0m, w.Ai.Reviewed);
        Assert.AreEqual(24m, w.Tasks.Single(t => t.Purpose == TaskPurpose.AiReview).AppliedProgress);
        Assert.IsTrue(w.Tasks.SelectMany(t => t.Contributions).All(c => c.AiMultiplier == 1m));
        Assert.AreEqual(0, g.ReviewHours());
        Assert.IsTrue(g.TrySetAiPlan(1, out _));
        Assert.Throws<InvalidDataException>(() => CampaignJournal.ValidateForSave(g, true));
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Tasks[0], 5));
        Assert.Greater(g.AdvanceWeek().Ai.PendingAfter, 0m);
        Assert.AreEqual(0.30m, AiWeek.ExtraRisk(100));
    }

    [Test]
    public void LaterReviewDoesNotUndoEarlierQualityLossOrAlterOpeningRisk()
    {
        var g = Build(0);
        g.AdvanceWeek();
        var outstanding = g.PendingReview;
        decimal quality = g.Product.Quality;
        Assert.IsTrue(g.TryRelease("entry", out _));
        Assert.IsTrue(g.TrySetReviewHours(g.Employees[1], 12, out _));
        var report = g.AdvanceWeek();
        Assert.AreEqual(quality, g.Product.Quality);
        Assert.IsTrue(report.Incidents.AiRelated);
        Assert.AreEqual(outstanding, report.Ai.Reviewed);
        Assert.AreEqual(0m, report.Ai.NextExtraRisk);
        Assert.AreEqual(0m, g.PendingReview);
        Assert.AreEqual(outstanding, g.History[0].Ai.PendingAfter);
    }

    [Test]
    public void ForecastDoesNotRevealUninvestigatedEstimate()
    {
        var g = Build(10);
        g.AdvanceWeek();
        Assert.IsTrue(g.TryRelease("entry", out _));
        g.AdvanceWeek();
        Assert.IsTrue(g.TrySetAiPlan(1, out _));
        var task = g.Tasks.Single(t => t.Id == g.Change.TaskId);
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], task, 8));
        Assert.IsNull(g.PreviewAi());
        Assert.IsTrue(g.Forecast(g.Employees[0], task, 8).Uncertain);
        Assert.IsTrue(g.TrySetAllocatedHours(g.Employees[0], task, 0));
        Assert.IsNotNull(g.PreviewAi());
    }

    [Test]
    public void V6SalesOrderLoadsWithoutRewritingPriorWeeks()
    {
        // main b1d8756 のv6。W2にこむぎ商店を受注し、APIに12h割当。
        const string previous = "H4sIAAAAAAAACtVVT2sTQRSfbHfzrxVKUWihB4892IufQBGLWirBIHo0JksSSLNxk4C9mazWrdZGNAqahqolUKFNa40WTb6Cn2LYTXLq" +
            "1ZO4k8xsJq+7rZ7EB7OZ3+PN7/2bybtyayHsRQgFEko+KyeUVKzhs6BgLQ9dvrQSk2czcbIfiIdaCT3kaxAV0Xk5PDVkHTyViai5tKzO" +
            "ZpIpJefhSNgBL9UxPGZ9SDxBNCxzALNwea4A1kpYe9cu781YcBodFYmeEunJEW4xnZfi/11gq2h1jIMqqc6MwwmJ/pJKsF6JdHkp2yj6" +
            "N9WZGkIeF6uB7AL78wCzK46kG3IkmiNK73VLdS1LtsGQks3FVTl8L0Wgfy6pyncjWZmAvz7Qq9vwS5hvL/6ETwe+BB/A49Zn3CFTgduL" +
            "XH1WOf08XXYUcVXJZ778iE2zG8+8uFe0L6dPMuCE3JNfHCOLgmXGZzdhlNbM8i4u1Ntvmt3V/Yuhq/ZJp7tKRAAcZ2wO41HNeFJpl5vd" +
            "6gfb3I1mBNBMdvab7Urd0GsWk7mum9vvu5XlzpZuV/qCA4sHHU1KBHjSYiO0xT2sfcTaK8JfKllh2iwhlzRhjDB1CeBz/QrcvI2LL8zy" +
            "N+P1w8OWbnyqmTsNXHiKiyvG8rO+yWFrxfZ0x8U7zAt6h1d3AmvbuHiAtRbW9O6DTfP59944QPAdnHVw2KOBhesF/RIXNqyvoVfN9Y3O" +
            "1o5Rf4scaZ2eCRHSD0lO59SlsT/MTIomLGK/Sxdgf4X8fdYI2JDhAPlZc9ybd8nDVeCURFzgfjkdT6ZlWfVfphs6EczNugexf/XBWBcB" +
            "ljjMJgArgMDtXUXILAqhBTaGPn9lgfG1FwGGTn0sGTQooICOESGaFS6FqdPu4zU27XlSEWDodBQN5iBxFjgp09/w8RNCYwkAAA==";
        using var compressed = new MemoryStream(Convert.FromBase64String(previous));
        using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
        using var data = new MemoryStream();
        gzip.CopyTo(data);
        var g = CampaignJournal.Restore(data.ToArray(), out _);
        Assert.AreEqual(6, g.AiCredits);
        Assert.AreEqual(0, g.PendingReview);
        Assert.AreEqual(12, g.AllocatedHours);
        Assert.AreEqual(AiPlan.Off, g.LastWeekResult.Ai.Plan);
        Assert.IsTrue(g.TrySetAiPlan(1, out _));
        var report = Reload(g).AdvanceWeek();
        Assert.AreEqual(TaskPurpose.Contract, report.Tasks.Single().Purpose);
        Assert.AreEqual(1.2m, report.Tasks.Single().Contributions.Single().AiMultiplier);
    }
}
