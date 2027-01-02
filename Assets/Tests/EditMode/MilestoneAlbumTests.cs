using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;

public class MilestoneAlbumTests
{
    private static GameSimulation FirstRelease(bool legacy = false)
    {
        var g = ProductCatalog.Create("household", 1972);
        for (int i = 0; i < 2; i++) Assert.IsTrue(g.TryAllocateHours(g.Employees[i], g.Tasks[i], 40));
        g.AdvanceWeek();
        Assert.IsTrue(legacy ? g.ReplayUnversionedFeature("entry") : g.TryRelease("entry", out _));
        return g;
    }

    private static StudioMilestone Award(GameSimulation game, string id) =>
        game.Milestones.Entries.Single(m => m.Id == id);

    [Test]
    public void FailedWeekLeavesAlbumAndNotificationsUntouched()
    {
        var game = FirstRelease();
        var prior = game.Milestones;
        Assert.AreEqual(0, prior.ReleaseCount);
        Assert.AreEqual(0, prior.LastNotificationWeek);
        game.DrawOverride = () => 1m;
        Assert.Throws<ArgumentOutOfRangeException>(() => game.AdvanceWeek());
        Assert.AreSame(prior, game.Milestones);
        game.DrawOverride = null;
        game.AdvanceWeek();
        Assert.AreEqual(1, game.Milestones.ReleaseCount);
        Assert.AreEqual(2, game.Milestones.LastNotificationWeek);
        Assert.AreEqual(2, Award(game, "launch").Week);
        Assert.AreEqual(2, Award(game, "incident").Week);
        Assert.IsFalse(Award(game, "nap").Earned);
        Assert.IsTrue(prior.Entries.All(m => !m.Earned));
        game.AdvanceWeek();
        var rest = Award(game, "nap");
        Assert.AreEqual(3, rest.Week);
        StringAssert.Contains("合計0h", rest.Evidence);
        for (int i = 0; i < 12; i++) game.AdvanceWeek();
        Assert.AreSame(rest, Award(game, "nap"));
        Assert.AreEqual(3, game.Milestones.LastNotificationWeek);
        Assert.AreEqual(16, game.CurrentWeek);
    }

    [Test]
    public void ConfirmedReleasesAccumulateAcrossSaveAndMultiplePublicationsInOneWeek()
    {
        var game = FirstRelease();
        game.AdvanceWeek();
        var update = game.Tasks.Single(t => t.Id == game.Change.TaskId);
        var ux = game.Tasks.Single(t => game.Features.Single(f => f.Id == "ux").TaskIds.Contains(t.Id));
        for (int i = 0; i < 8 && (!update.IsCompleted || !ux.IsCompleted); i++)
        {
            if (!update.IsCompleted) Assert.IsTrue(game.TryAllocateHours(game.Employees[0], update, 40));
            if (!ux.IsCompleted) Assert.IsTrue(game.TryAllocateHours(game.Employees[1], ux, 40));
            game.AdvanceWeek();
        }
        var prior = game.Milestones;
        Assert.AreEqual(1, prior.ReleaseCount);
        int week = game.CurrentWeek;
        var ids = new[] { "ux", game.Change.FeatureId };
        Assert.IsTrue(game.TrySetReleaseDraft(ids));
        var quality = game.Product.Quality;
        var debt = game.Product.TechnicalDebt;
        var random = game.RandomState;
        TestDecisions.ExcludeDate(game);
        int benefit = game.Change.ReleaseBenefit(week);
        Assert.IsTrue(game.TryReleaseTogether(game.ReleaseDraft, out _));
        Assert.IsFalse(game.TryReleaseTogether(ids, out _));
        Assert.IsEmpty(game.ReleaseDraft);
        CollectionAssert.AreEqual(ids, game.Releases.Skip(1).Select(r => r.FeatureId));
        Assert.AreEqual(benefit, game.Releases.Last().Benefit);
        Assert.AreEqual(week, game.Change.ReleasedWeek);
        Assert.AreEqual(quality, game.Product.Quality);
        Assert.AreEqual(debt, game.Product.TechnicalDebt);
        Assert.AreEqual(random, game.RandomState);
        var restored = CampaignJournal.Restore(CampaignJournal.ValidateForSave(game, false), out _);
        foreach (var g in new[] { game, restored })
        {
            Assert.AreEqual(new Version(1, 1, 0), g.ProductionVersion);
            Assert.IsTrue(g.Releases.Skip(1).All(r => r.ProductVersion == g.ProductionVersion));
            Assert.AreEqual(1, g.Milestones.ReleaseCount);
            Assert.IsFalse(Award(g, "trio").Earned);
            var result = g.AdvanceWeek();
            Assert.AreEqual(3, g.Milestones.ReleaseCount);
            var trio = Award(g, "trio");
            Assert.AreEqual(week, trio.Week);
            StringAssert.Contains("入力補助", trio.Evidence);
            StringAssert.Contains("累計3件", trio.Evidence);
            // 直前の台帳と最新1週だけで、過去の週報を参照せず同じ結果を得る。
            var snapshot = prior.After(result);
            CollectionAssert.AreEqual(g.Milestones.Entries.Select(m => (m.Id, m.Week, m.Evidence)),
                snapshot.Entries.Select(m => (m.Id, m.Week, m.Evidence)));
            g.AdvanceWeek();
            Assert.AreSame(trio, Award(g, "trio"));
        }
        CollectionAssert.AreEqual(CampaignJournal.ValidateForSave(game, true), CampaignJournal.ValidateForSave(restored, true));
        Assert.AreEqual(game.RandomState, restored.RandomState);
    }

    [Test]
    public void VersionEightRebuildsAwardsAndContinuesFromTheSameWeek()
    {
        // PR #46 のv8で家計簿の初公開・初障害の週報を保存。
        const string fixture = "H4sIAAAAAAAACtVWzU8TQRSfbrvtlo/EGEkwciDxYA82xnDUg2ggKMEUidGjtd1AE2hrPxK9QSu1yEeNKSq0CEj4KJGKgKgp6pWLf8" +
            "Uy2+2JqyfjTnenuzvstvXgwZdMsm9m3u99ztvXc69vgAEA2IcC0TA7FBj27tkAMJnFLZO8bP6Al3UGB9G3mij5nCpztj3EYhnMO+Rz" +
            "9R1K5468RbP+SOgJ0CdHG73J2LQWHJ7V8no22bl4iosvFdPbSJNDB5mWpSyypFm18J5V5klq1YTFBFxAy5/wosb5vyYyG3J04OeFat" +
            "FBhCKB82uRl1VGawRSdPTk/yfCtQ7oO6zbE0Fb1tvi1q0w8qzBFQhHBkPswKNhdMJ0+0LsQ3eYRYwk4FAEQA0BU1O52J3RoNcdYbNd" +
            "8UMUQJow6Kq4muow3A60j6qB4FGSmoPuUMTPhpxB33Ag0lsc+YVuWFW3amk5VYclmBDYlIrvlVfFisFQIBr89NPbhp9XvVac+QsrUE" +
            "x/qxCxFRUTNYSjpo7caZia4dMfuLF8ca5QmtrpdN2syBk9GbLFtVQw4PgqfJ4ppgulhXegFoyZgGkVdgrFTB4mV0UkPpvk3y+XMglh" +
            "I0lhiWs6KCZw0ikLwbeKaAg2ts3Fc1x8FuGnUqKZFRQXCQuUXkkWmpqnCf6iFIG797nYSz79Fb56enyQhB9X+a09bmySi03AxLR05f" +
            "hgoqLpgYF20i9Su5X0U0qEpEB0Ukwm/J7jX6/jn0aDz+/xecWX6ewwKnYbgXkFjk6KsYOZt8WtdHu/s4OLF2AyV0xvCKPj7ecvt5fm" +
            "szC/y8/FUP4T00JuTVie4icmS0sJuxxBsyhmNdDHEPoudHf2H33L8skXoqIa2CjP56rcMXpKZDtpgfl5PrtYiRvMLwor4/gdaDpZjw" +
            "Ek2ZGcBKSwNnZU2Bc2f/CLBdGxo8Isv/6Gz3yRXLXpqWIMVCGvpVECtc566oT2DIldiQH6NU2+Fir6GJc1Wd4a+7DcieasFJlkJlmm" +
            "5UGjvLFxSe0YDYyKBDSL6zqxhxBQZZEV26Quz2rlUZbBEWFY/6DPz7Ihpkv+kGcHfiVvAng6UuZAC8HTpINAmSko1bchUcERytWHB5" +
            "bdfWyYOqkWgieV2rAzQBnrKFCFKE+YujEgKy09m8FzoRrUQvCk0kagTExImVIPBvQHgNZH8ZYLAAA=";
        using var compressed = new MemoryStream(Convert.FromBase64String(fixture));
        using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
        using var data = new MemoryStream();
        gzip.CopyTo(data);
        var restored = CampaignJournal.Restore(data.ToArray(), out bool report);
        Assert.IsTrue(report);
        Assert.AreEqual(2, restored.Milestones.LastNotificationWeek);
        Assert.AreEqual(1, restored.Milestones.ReleaseCount);
        Assert.AreEqual(2, Award(restored, "incident").Week);
        Assert.IsNull(restored.LastWeekResult.Releases.Single().ProductVersion);
        Assert.AreEqual(3, restored.LoadStartWeek);
        Assert.IsNull(restored.LastWeekResult.Load);
        var expected = FirstRelease(legacy: true);
        expected.BillingStartWeek = expected.MetricsStartWeek = expected.LoadStartWeek = 3; // v8の確定済み2週は負荷判定の対象外。
        expected.AdvanceWeek();
        expected.AdvanceWeek();
        restored.AdvanceWeek();
        Assert.IsNotNull(restored.LastWeekResult.Load);
        CollectionAssert.AreEqual(CampaignJournal.ValidateForSave(expected, true), CampaignJournal.ValidateForSave(restored, true));
    }

    [Test]
    public void InheritedProjectCanReachDebtCapAndRecoverWithoutLosingAward()
    {
        var g = ProductCatalog.Create(ProductCatalog.InheritedId, 1972);
        Assert.AreEqual(92m, g.Product.TechnicalDebt);
        for (int week = 0; week < 2; week++)
        {
            for (int i = 0; i < 2; i++)
                if (!g.Tasks[i].IsCompleted) Assert.IsTrue(g.TryAllocateHours(g.Employees[i], g.Tasks[i], 40));
            Assert.IsFalse(Award(g, "debt").Earned);
            g.AdvanceWeek();
        }
        Assert.AreEqual(100m, g.Product.TechnicalDebt);
        Assert.AreEqual(2, Award(g, "debt").Week);
        g = CampaignJournal.Restore(CampaignJournal.ValidateForSave(g, true), out _);
        Assert.IsTrue(g.TryAddImprovement(TaskType.Architecture, out _));
        for (int i = 0; i < 4 && !g.Tasks.Last().IsCompleted; i++)
        {
            Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Tasks.Last(), 40));
            g.AdvanceWeek();
        }
        Assert.Less(g.Product.TechnicalDebt, 100m);
        Assert.AreEqual(2, Award(g, "debt").Week);
        StringAssert.Contains("→ 100", Award(g, "debt").Evidence);
    }

    [TestCase(-13)] // 公開累計
    [TestCase(-9)]  // 通知週
    [TestCase(0)]   // 定義ID
    [TestCase(6)]   // 解除週
    [TestCase(11)]  // 根拠
    public void ReplayRejectsAlteredAwardCheckpoint(int offset)
    {
        var game = FirstRelease();
        game.AdvanceWeek();
        var data = CampaignJournal.ValidateForSave(game, true);
        int index = System.Text.Encoding.ASCII.GetString(data).LastIndexOf("launch", StringComparison.Ordinal);
        Assert.Greater(index, 13);
        data[index + offset] ^= 1;
        Assert.Throws<InvalidDataException>(() => CampaignJournal.Restore(data, out _));
    }
}
