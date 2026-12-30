using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;

public class ChangeRequestTests
{
    private static GameSimulation Launch(string id = "household", uint seed = 1972)
    {
        var g = ProductCatalog.Create(id, seed);
        for (int i = 0; i < 2; i++) Assert.IsTrue(g.TryAllocateHours(g.Employees[i], g.Tasks[i], 40));
        TestDecisions.ChooseSmallScope(g);
        g.AdvanceWeek();
        Assert.IsTrue(g.TryRelease(g.Features[0].Id, out _));
        Assert.IsNull(g.Change);
        return g;
    }

    private static DevelopmentTask Work(GameSimulation g) => g.Tasks.Single(t => t.Id == g.Change.TaskId);

    [TestCase("household")]
    [TestCase("business")]
    public void NextPlanOnly_IndependentDrawAndPlanningReveal(string id)
    {
        var g = Launch(id);
        var control = Launch(id);
        var report = g.AdvanceWeek();
        control.AdvanceWeek();
        var c = report.Change;
        Assert.AreEqual(3, c.OfferedWeek);
        Assert.AreEqual(5, c.DueWeek);
        Assert.AreEqual(0, report.WorkedHours);
        Assert.AreEqual(0m, c.Progress);
        Assert.AreEqual(control.Change.DrawState, c.DrawState);
        Assert.AreEqual(control.Change.ActualHours, c.ActualHours);
        Assert.AreEqual(48m, c.RemainingLow);
        Assert.AreEqual(72m, c.RemainingHigh);
        Assert.AreEqual(Work(g).RequiredProgressHours, c.ActualHours);
        Assert.IsFalse(g.TryRelease(c.FeatureId, out var reason));
        StringAssert.Contains(Work(g).Name, reason);
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Tasks.Single(t => t.Id == c.PlanningId), 20));
        Assert.IsFalse(g.Change.Known);
        g.AdvanceWeek();
        control.AdvanceWeek();
        Assert.AreEqual(control.RandomState, g.RandomState);
        Assert.IsFalse(control.Change.Known);
        Assert.IsTrue(g.Change.Known);
        Assert.AreEqual(c.ActualHours, g.Change.Estimate);
        Assert.AreEqual(0, g.Change.Uncertainty);
        Assert.AreEqual(12, report.Change.Uncertainty);
        Assert.AreEqual(0, g.Change.Progress);
        Assert.AreEqual(1, g.Tasks.Count(t => t.Id == c.TaskId));
    }

    [Test]
    public void SameEstimateCanHideDifferentAmountsOfWork()
    {
        var actual = new System.Collections.Generic.HashSet<int>();
        foreach (uint seed in new uint[] { 1, 1000, 2000, 3000, 4000, 5000, 6000 })
        {
            var c = Launch("household", seed).AdvanceWeek().Change;
            Assert.AreEqual(60, c.Estimate);
            actual.Add(c.ActualHours);
        }
        CollectionAssert.AreEquivalent(new[] { 48, 60, 72 }, actual);
    }

    [Test]
    public void FailureBeforeOfferAndRetryDoNotLeakWork()
    {
        var g = Launch();
        int count = g.Tasks.Count;
        Assert.IsFalse(g.TryDecideChange(ChangeDecision.Reduce, out _));
        g.DrawOverride = () => throw new InvalidOperationException();
        Assert.Throws<InvalidOperationException>(() => g.AdvanceWeek());
        Assert.IsNull(g.Change);
        Assert.AreEqual(count, g.Tasks.Count);
        g.DrawOverride = null;
        Assert.AreEqual(Launch().AdvanceWeek().Change.TaskId, g.AdvanceWeek().Change.TaskId);
    }

    [TestCase("household")]
    [TestCase("business")]
    public void ReduceAfterPartialProgress_SaveBothDecisionsAndReleaseOnce(string id)
    {
        var g = Launch(id);
        var original = g.AdvanceWeek().Change;
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], Work(g), 6));
        var prior = g.AdvanceWeek();
        Assert.Greater(prior.Change.Progress, 0m);
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], Work(g), 40));
        Assert.IsTrue(g.TryDecideChange(ChangeDecision.Reduce, out _));
        Assert.IsTrue(g.TryDecideChange(ChangeDecision.Postpone, out _));
        Assert.AreEqual(7, g.Change.DueWeek);
        Assert.AreEqual(5, prior.Change.DueWeek);
        Assert.AreEqual(original.ActualHours, prior.Tasks.Single().RequiredProgress);
        Assert.AreEqual(original.ActualHours - 24, Work(g).RequiredProgressHours);
        Assert.AreEqual(prior.Change.Progress, Work(g).CompletedProgressHours);
        Assert.AreEqual(40, g.AllocatedHours);
        Assert.AreEqual(g.Change.CoreName, g.Features.Last().Name);
        Assert.AreEqual(g.Change.TaskId, g.Features.Last().TaskIds.Single());
        Assert.IsFalse(g.CanRelease(g.Change.FeatureId, out _));
        var saved = CampaignJournal.ValidateForSave(g, false);
        Assert.IsFalse(g.TryDecideChange(ChangeDecision.Reduce, out _));
        Assert.IsFalse(g.TryDecideChange(ChangeDecision.Postpone, out _));
        Assert.IsFalse(g.TryDecideChange((ChangeDecision)9, out _));
        CollectionAssert.AreEqual(saved, CampaignJournal.ValidateForSave(g, false));
        var copy = CampaignJournal.Restore(saved, out _);
        Assert.AreEqual(4, copy.Change.ReducedWeek);
        Assert.AreEqual(4, copy.Change.PostponedWeek);
        Assert.AreEqual(original.DrawState, copy.Change.DrawState);
        foreach (var game in new[] { g, copy })
        {
            game.AdvanceWeek();
            if (!Work(game).IsCompleted)
            {
                Assert.IsTrue(game.TryAllocateHours(game.Employees[0], Work(game), 40));
                game.AdvanceWeek();
            }
            Assert.AreEqual(0, game.Change.RemainingHigh);
            Assert.AreEqual(0, game.Change.RemainingLow);
            Assert.IsTrue(game.TryRelease(original.FeatureId, out _));
            Assert.IsFalse(game.TryRelease(original.FeatureId, out _));
            Assert.AreEqual(1, game.Releases.Last().Benefit);
            Assert.IsFalse(game.TryDecideChange(ChangeDecision.Reduce, out _));
            var report = game.AdvanceWeek();
            Assert.AreEqual(0, report.Product.RequestedTechnicalDebtChange);
            Assert.AreEqual(1, game.History.SelectMany(w => w.Tasks).Count(t => t.TaskId == original.TaskId && t.CompletedThisWeek));
            Assert.AreEqual(2, game.Releases.Count);
        }
        CollectionAssert.AreEqual(CampaignJournal.ValidateForSave(g, true), CampaignJournal.ValidateForSave(copy, true));
    }

    [TestCase(5, 4)]
    [TestCase(6, 3)]
    public void DeadlineIsInclusiveAndLateReleaseStillWorks(int week, int benefit)
    {
        var g = Launch();
        g.AdvanceWeek();
        for (int i = 0; i < 2; ++i)
        {
            Assert.IsTrue(g.TryAllocateHours(g.Employees[0], Work(g), 40));
            g.AdvanceWeek();
            Assert.IsFalse(g.TryDecideChange(ChangeDecision.Reduce, out var reason));
            StringAssert.Contains("24h", reason);
            if (Work(g).IsCompleted) break;
        }
        while (g.CurrentWeek < week) g.AdvanceWeek();
        Assert.AreEqual(week == 5, g.CanDecideChange(ChangeDecision.Postpone, out _));
        Assert.IsTrue(g.TryRelease(g.Change.FeatureId, out _));
        Assert.AreEqual(benefit, g.Releases.Last().Benefit);
        Assert.AreEqual(week, g.AdvanceWeek().Change.ReleasedWeek);
    }

    [Test]
    public void V4AfterLaunchDoesNotRewritePriorWeeks()
    {
        // R11の実データ。W2で収支入力を公開し、W3の週報を表示中。
        const string compressed =
            "H4sIAGVIImsC//MI9w1mYWBg4MzILy1OzcjPSdnCzsDACBJihGL2vPyUVN2CdAYoYIKKM4F57FtAXJhaGF8DKo+shgmLGhCf" +
            "NTWvpKiSgQAwfOUeycGOLMLEcEISlY/NZZyPm/sfNy94PmUDyD4NLCazQnWxQHUyI2GYGBuUjw4kGJF5jAwBDKh8dKBBQJ7W" +
            "gAl76DzdPhdf6DBAQ4IRKaRYoKECMo0bGjoaDEMbwFM6a1BqYnIJSIjNDyjkVQzyGVdAfnFJelFqcGEOSIbDLbMoNSmxOBUc" +
            "SmANGggNDAQ0cCEFJywyhJ729z2bsv5x47rnM3e/7NnkGODJiJxwNHBEKLIZonAznrYufdo1+/mU3S/nLmIgZAwzmjESLzbt" +
            "fj573dOOpUCTns3peLZm4cvZbS9WdDDBdDhgMYURi6dY0E0GmgYytmnD4+aVj5ungszv7wc6E25KAA5vorsR3eusaHwdSAiE" +
            "RjxumvRsys6n01re7+l4unHps7VbHjd2P27qfNrWC1Hyfk8n3KYEPIGMz3Y2dH9CIgJiAdCTwMh8um/ls+nLYQUUV2ZecmYK" +
            "sOzTNRbAlR7RzLR+2tANDLuns+c9XztFIVDX+HHz7qcdK59PWfGioVVB2VDh5aw5T9dtfjazCRT/bb0vVi57sbDnWWf3ywVt" +
            "nLBSDaiNDYd9HGj2qbs5Bj7ZO+dZxwSgRQTMBsWzNB41Ijjs5ESz0xTNjyaofjRWgCfwJ/vXPVu7+Nm0nc82T0XynQku33Gh" +
            "2aSI7DucpoL8JYpVFpePmOF1Gg+RaYc1OSOxqIQDRzpHz0FMpRWwpI6e5JHSFMQF6KkSUYet0Ect5UFVqS22XAdML+jpkAc5" +
            "0eGLdLAmUJxw4jHBGHvwouR7jtS89My81NQiDlcoA1pzPVu8jhFeNyPaIixofFYsYcCC1FpgIVQbMxXkMgX4wqrLzduY0Cxl" +
            "QrOUCYul7DDPIDUqmPBamlzM5BwMtfRlex8zmqXMaJYyY7GUG6m+ZkLJbziAyAKGLTXXDq47u3XiVrHF0Xxll64+39f4XD7u" +
            "ye79XSn8EQAmVHhcMgoAAA==";
        using var gz = new GZipStream(new MemoryStream(Convert.FromBase64String(compressed)), CompressionMode.Decompress);
        using var data = new MemoryStream();
        gz.CopyTo(data);
        var g = CampaignJournal.Restore(data.ToArray().Take((int)data.Length - 32).ToArray(), out bool report);
        Assert.IsTrue(report);
        Assert.AreEqual(4, g.CurrentWeek);
        Assert.IsNull(g.Change);
        Assert.IsTrue(g.History.All(w => w.Change == null));
        var copy = CampaignJournal.Restore(CampaignJournal.ValidateForSave(g, true), out _);
        Assert.AreEqual(5, copy.AdvanceWeek().Change.OfferedWeek);
        Assert.AreEqual(g.AdvanceWeek().Change.TaskId, copy.Change.TaskId);
        CollectionAssert.AreEqual(CampaignJournal.ValidateForSave(g, true), CampaignJournal.ValidateForSave(copy, true));
    }
}
