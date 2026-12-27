using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;

public class SalesTests
{
    private static GameSimulation Pitch(string product = "household", int index = 0)
    {
        var g = ProductCatalog.Create(product, 1972);
        foreach (var e in g.Employees)
            Assert.IsTrue(g.TrySetSalesHours(e, g.Deals[index].Id, 28, out _));
        g.AdvanceWeek();
        Assert.IsTrue(g.Deals[index].Ready);
        return g;
    }

    private static GameSimulation Copy(GameSimulation g, bool report = false)
    {
        var data = CampaignJournal.ValidateForSave(g, report);
        var copy = CampaignJournal.Restore(data, out bool restored);
        Assert.AreEqual(report, restored);
        CollectionAssert.AreEqual(data, CampaignJournal.ValidateForSave(copy, report));
        return copy;
    }

    private static void Develop(GameSimulation g, bool ux)
    {
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Tasks.Single(t => t.Id == g.Contract.CoreId), 40));
        if (ux) Assert.IsTrue(g.TryAllocateHours(g.Employees[1], g.Tasks.Single(t => t.Id == g.Contract.UxId), 28));
        g.AdvanceWeek();
    }

    [Test]
    public void VersionFiveKeepsChangeAndInterviewWithoutRetroactiveSales()
    {
        // 35f0c7f の v5。家計簿 W3、入力公開、追加要望を延期、PM面談を4h予約。
        const string fixture =
            "H4sIAAAAAAAACtVWy08TQRifbrt9ACbGSILRA4km9mBjDEc9iAaCJpgiMXq0thtooi22JdEbtFKLPGpMUaFFQMKjRCoCQc2iXvk/ltlu" +
            "T/wLzuzu7GO6S7l48EumnW9mvt/3ntmeh739LADANxgfTnKD8aeRXQ9inWg41OGJxSNcYGgAzzVi1E1G5jy7mCUChPer+8YzjMUZeYHl" +
            "YqnESwLvME5oPXjuMvB47r/Abng9ZgsPzpl5K5t9QiYvZBarhS1sySVQT6wq5VIlnYZB1twqT1ObKWYOEARmniZ/g/1/TXS21OjA7/P+" +
            "OusUYtV/HAmSK5c63CpaM1CiYyX/PxFpBMDe50LhFF5y30NLd5PYs6ZgPJkaSHD9z5/iHW93NME9CSU5zCgCfl0ANBBwtMjtEBgeioRS" +
            "XKkrc4ADSDqT0A00Wk5guA+Ym67JhjeunYH5abHwVRitVGf52uR2Z/COVo92xUA3d6uGAcdW4JtitcDX5j+DRjBOCqZN2uarxQrMrSAk" +
            "sZQTvyzVillpPccQiZsWKA5Q75SL4tsQGoZNbwmZspCZwfj5PDJTQwnSsEC/BYxItOssxV9RIvDgkZB+JxZ+wvevjvZz8NuKuLkrjE4I" +
            "6XGYnVKOHO2Pa5oe22in/aK1u2k/lUQoCpCTKJnwd1n8sEauw6ZoLByNoJoLdJy20CkjUZjX4cgEih0sfqpuFtr7Ah1Choe5crWwLo2M" +
            "tV+81l6bK8HKjjibxvnPTknlVWlpUhyfqC1mfWoEnUjMbaPPS+m73N3Zd/irJObeIkUNsHGezx9z5qyNTrpRWmFlTiwtaHGDlQVpeYz0" +
            "galHe2wg6V4LUJDS6ughvydt/BEXeOTYIT8jrn0Uiz8UVz1Wqrw2qrDXyjOKL4WT1AkbHgwlUl5gXdN0tzDDL0hZ0+Vtso/I1V07epEp" +
            "ZtJlKt9t8sL6VaNjLDiFfm9R7uKDuIDowmwxVuFxVSDLEMe9XGwgGuO4hLdLnaiPn7hccQBy7+ofOi6KZ2k/gP4oMoa5LTFDz5hgL3lx" +
            "d/aIYXZfPYyFUvJAkIySFxhosrTScJK53a8qrb2eJh82RlAXxdNKm4H+5GNletpt6C+7v3eNdAoAAA==";
        using var compressed = new MemoryStream(Convert.FromBase64String(fixture));
        using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
        using var data = new MemoryStream();
        gzip.CopyTo(data);
        var g = CampaignJournal.Restore(data.ToArray(), out bool report);
        Assert.IsFalse(report);
        Assert.AreEqual(3, g.Change.PostponedWeek);
        Assert.AreEqual(4, g.PlannedInterviewHours("pm"));
        Assert.IsNull(g.Contract);
        Assert.IsTrue(g.Deals.All(d => d.Progress == 0));
        Assert.IsTrue(g.TrySetSalesHours(g.Employees[1], g.Deals[0].Id, 4, out _));
        var next = Copy(g).AdvanceWeek();
        Assert.AreEqual(2.6m, next.Deals[0].Progress);
    }

    [Test]
    public void SalesUsesSharedBudgetSkillFatigueAndGrowthWithoutChangingOtherWork()
    {
        var g = ProductCatalog.Create("household", 1972);
        var control = ProductCatalog.Create("household", 1972);
        var offer = g.Deals[0];
        Assert.AreEqual(offer.DrawState, control.Deals[0].DrawState);
        Assert.AreEqual(offer.Seats, control.Deals[0].Seats);
        Assert.AreNotEqual(offer.DrawState, ProductCatalog.Create("household", 1973).Deals[0].DrawState);
        var seller = g.Employees[0];
        Assert.IsFalse(g.TrySetSalesHours(null, offer.Id, 1, out _));
        Assert.IsFalse(g.TrySetSalesHours(seller, "unknown", 1, out _));
        Assert.IsFalse(g.TrySetSalesHours(seller, offer.Id, -1, out _));
        Assert.IsTrue(g.TrySetSalesHours(seller, offer.Id, 8, out _));
        Assert.IsFalse(g.TrySetSalesHours(seller, offer.Id, 41, out _));
        Assert.IsFalse(g.TryAllocateHours(seller, g.Tasks[0], 33));
        Assert.IsFalse(g.TryDeclineDeal(offer.Id, out _));
        Assert.IsFalse(g.TryAcceptDeal(offer.Id, out _));
        Assert.IsTrue(g.TrySetSalesHours(seller, offer.Id, 0, out _));
        Assert.AreEqual(40, seller.AvailableHours);
        foreach (var e in g.Employees) Assert.IsTrue(g.TrySetSalesHours(e, offer.Id, 4, out _));
        var copy = Copy(g);
        var report = copy.AdvanceWeek();
        var contributions = report.Tasks.Single().Contributions;
        Assert.AreEqual(2m, contributions[0].CalculatedProgress);
        Assert.AreEqual(2.6m, contributions[1].CalculatedProgress);
        Assert.AreEqual(4.6m, report.Deals[0].Progress);
        Assert.AreEqual(2.8m, copy.Employees[0].GetExperience(SkillType.Sales));
        Assert.AreEqual(0, offer.Progress);
        control.AdvanceWeek();
        Assert.AreEqual(control.RandomState, copy.RandomState);
        Assert.AreEqual(control.Product.TechnicalDebt, copy.Product.TechnicalDebt);
        Assert.AreEqual(control.Product.Quality, copy.Product.Quality);
        var profile = TaskSkillProfiles.Get(TaskType.Sales);
        var expert = new Employee("提案担当", 40, new[] { new Skill(SkillType.Sales, 4) });
        Assert.AreEqual(4.8m, new ProductivityCalculator().CalculateProgress(expert, profile, 4));
        foreach (TaskType type in Enum.GetValues(typeof(TaskType)))
            if (type != TaskType.Sales) Assert.IsFalse(TaskSkillProfiles.Get(type).Weights.ContainsKey(SkillType.Sales));
    }

    [TestCase("household", 0)]
    [TestCase("business", 1)]
    public void OrderBetweenImprovements_AndSameWeekAmendmentsReplayExactly(string product, int index)
    {
        var g = Pitch(product, index);
        string id = g.Deals[index].Id, other = g.Deals[1 - index].Id;
        Assert.IsTrue(g.TrySetSalesHours(g.Employees[0], other, 1, out _));
        Assert.IsFalse(g.TryAcceptDeal(id, out _));
        Assert.IsTrue(g.TrySetSalesHours(g.Employees[0], other, 0, out _));
        Assert.IsTrue(g.TryDeclineDeal(other, out _));
        Assert.IsFalse(g.TrySetSalesHours(g.Employees[0], other, 1, out _));
        Assert.IsTrue(g.TryAddImprovement(TaskType.Testing, out _));
        Assert.IsTrue(g.TryAcceptDeal(id, out _));
        Assert.IsTrue(g.TryAddImprovement(TaskType.Architecture, out _));
        int due = g.Contract.DueWeek;
        Assert.IsTrue(g.TryAmendContract(ChangeDecision.Reduce, out _));
        Assert.IsTrue(g.TryAmendContract(ChangeDecision.Postpone, out _));
        Assert.IsFalse(g.TryAmendContract(ChangeDecision.Postpone, out _));
        Assert.IsFalse(g.TryAmendContract(ChangeDecision.Reduce, out _));
        Assert.IsFalse(g.TryAmendContract((ChangeDecision)99, out _));
        Assert.IsFalse(g.TryRelease(id, out _));
        Assert.AreEqual(0, g.ContractHireSlots);
        Assert.Throws<InvalidDataException>(() => CampaignJournal.ValidateForSave(g, true));
        var copy = Copy(g);
        Assert.IsFalse(copy.TryAcceptDeal(id, out _));
        Assert.IsFalse(copy.TryAcceptDeal(other, out _));
        Assert.AreEqual(2, copy.Tasks.Count(t => t.SourceId == id));
        Assert.AreEqual(due + 2, copy.Contract.DueWeek);
        Assert.AreEqual(70, copy.Contract.ClientSatisfaction);
        Assert.AreEqual(1, copy.Features.Single(f => f.Id == id).TaskIds.Count);
        CollectionAssert.AreEqual(g.Tasks.Select(t => t.Id), copy.Tasks.Select(t => t.Id));
        foreach (var game in new[] { g, copy }) Develop(game, false);
        CollectionAssert.AreEqual(CampaignJournal.ValidateForSave(g, true), CampaignJournal.ValidateForSave(copy, true));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void ReleaseOnce_OptionalUxAffectsOnlyEndUsers_AndFollowUpStopsLossNextWeek(bool reduced)
    {
        var g = Pitch();
        string id = g.Deals[0].Id;
        Assert.IsTrue(g.TryAcceptDeal(id, out _));
        Develop(g, !reduced);
        Assert.AreEqual(2, g.RemainingHireSlots);
        if (reduced)
        {
            Assert.IsFalse(g.TryRelease(id, out _));
            Assert.IsTrue(g.TryAmendContract(ChangeDecision.Reduce, out _));
        }
        Assert.IsTrue(g.TrySetReleaseDraft(new[] { id, "entry" }));
        var before = g.Contract;
        Assert.IsFalse(g.TryReleaseTogether(g.ReleaseDraft, out var missing));
        StringAssert.Contains("収支入力", missing);
        Assert.AreSame(before, g.Contract);
        Assert.IsEmpty(g.Releases);
        Assert.AreEqual(2, g.ReleaseDraft.Count);
        Assert.IsTrue(g.TryRelease(id, out _));
        Assert.AreEqual("entry", g.ReleaseDraft.Single());
        Assert.AreEqual(2, g.RemainingHireSlots);
        Assert.AreEqual(reduced ? 3 : 4, g.Releases.Single().Benefit);
        var loaded = Copy(g);
        Assert.IsFalse(loaded.TryRelease(id, out _));
        Assert.IsFalse(loaded.TryAmendContract(ChangeDecision.Reduce, out _));
        var report = loaded.AdvanceWeek();
        var first = report.Deals[0];
        Assert.AreEqual(90, first.ClientSatisfaction);
        Assert.AreEqual(reduced ? 60 : 80, first.UserSatisfaction);
        Assert.AreEqual(reduced ? first.Seats / 10 : 0, first.LostUsers);
        Assert.AreEqual(first.Seats - first.LostUsers, first.ActiveUsers);
        Assert.AreEqual(3, loaded.RemainingHireSlots);
        var copy = Copy(loaded, true);
        if (reduced)
        {
            var ux = copy.Tasks.Single(t => t.Id == copy.Contract.UxId);
            Assert.IsTrue(copy.TryAllocateHours(copy.Employees[1], ux, 24));
            copy.AdvanceWeek();
            Assert.IsTrue(copy.Contract.UxDone);
            Assert.Greater(copy.Contract.LostUsers, 0);
        }
        copy.AdvanceWeek();
        Assert.AreEqual(0, copy.Contract.LostUsers);
        Assert.AreEqual(3, Copy(copy, true).RemainingHireSlots);
        Assert.AreEqual(1, copy.Releases.Count);
        Assert.AreEqual(reduced ? 60 : 80, first.UserSatisfaction);
    }

    [Test]
    public void ReleaseTogether_ContractAndEntry_GrantsOneSlotOnlyAfterWeekEnd()
    {
        var game = Pitch();
        string id = game.Deals[0].Id;
        Assert.IsTrue(game.TryAcceptDeal(id, out _));
        Assert.IsTrue(game.TrySetReleaseDraft(new[] { "entry", id }));
        Assert.IsTrue(game.TryAmendContract(ChangeDecision.Reduce, out _));
        Develop(game, false);
        for (int i = 0; i < 2; i++)
        {
            Assert.IsTrue(game.TryAllocateHours(game.Employees[i], game.Tasks[i], 40));
        }
        game.AdvanceWeek();
        int benefit = game.Contract.ReleaseBenefit(game.CurrentWeek);
        Assert.IsTrue(game.TryReleaseTogether(game.ReleaseDraft, out var reason), reason);
        Assert.AreEqual(benefit, game.Releases.Single(r => r.FeatureId == id).Benefit);
        Assert.AreEqual(0, game.ContractHireSlots);
        var restored = Copy(game);
        Assert.AreEqual(2, restored.AdvanceWeek().Releases.Count);
        Assert.AreEqual(1, restored.ContractHireSlots);
        Assert.IsFalse(restored.TryReleaseTogether(new[] { "entry", id }, out _));
        Assert.IsEmpty(restored.AdvanceWeek().Releases);
        Assert.AreEqual(1, restored.ContractHireSlots);
    }

    [Test]
    public void MissedDeadlineLowersClientSatisfactionAndBenefitUntilPublished()
    {
        var g = Pitch();
        Assert.IsTrue(g.TryAcceptDeal(g.Deals[0].Id, out _));
        while (g.CurrentWeek < g.Contract.DueWeek) g.AdvanceWeek();
        Assert.AreEqual(75, g.Contract.ClientSatisfaction);
        Develop(g, true);
        Assert.AreEqual(65, g.Contract.ClientSatisfaction);
        Assert.AreEqual(0, g.Contract.ActiveUsers);
        Assert.IsFalse(g.TryAmendContract(ChangeDecision.Postpone, out _));
        Assert.IsTrue(g.TryRelease(g.Contract.Id, out _));
        Assert.AreEqual(3, g.Releases.Single().Benefit);
        Assert.AreEqual(65, Copy(g).Contract.ClientSatisfaction);
    }
}
