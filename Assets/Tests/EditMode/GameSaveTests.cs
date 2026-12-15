using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using NUnit.Framework;

public class GameSaveTests
{
    private string _slot;

    [Test]
    public void LegacyReportResumesGrowthOnlyFromFirstUnfinishedWeek()
    {
        // M2 (PR #36) で家計簿、seed 1972、社員0が入力画面を2週連続40h担当して保存。
        const string legacy =
            "SFdNUwEAAAAJaG91c2Vob2xktAcAAAEDAAAAAAAAAAAAAAABAAAAAQAAAAIAAAAAAAe0AAAAAQIAAAABAAAAAAAHtAAAAAEo" +
            "AAAAAAAAAAAAAAABAAAAAQAAAAIAAAAAAAe0AAAAAQIAAAABAAAAAAAHtAAAAAEoAAAAAAAAAAAAAAAAAAAAtAcAAAoAAAAA" +
            "AAAAAAAAAAAAAABGAAAAAAAAAAAAAAAAAAAAAgAAAAEAAAACAAAAAAAHtAAAAAEJ44OP44Og55SwKAAAACgAAADQBwAAAAAA" +
            "AAAAAAAAAAIABQAAAAEAAAAEAAAAAgAAAAMAAAADAAAAAwAAAAQAAAACAAAABgAAAAMAAAACAAAAAgAAAAAAB7QAAAABCeOD" +
            "j+ODoOW3nSgAAAAoAAAAAAAAAAAAAAAAAAAAAAAAAAUAAAAAAAAABAAAAAEAAAABAAAABAAAAAQAAAAGAAAAAgAAAAsAAAAD" +
            "AAAABQAAAAEAAAABAAAAAAAHtAAAAAES5Y+O5pSv44Gu55m76YyyQVBJAQAAAAAAAAAAKAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAgAAAAEAAAAAAAe0AAAAARXlj47mlK/jga7lhaXlipvnlLvpnaIAAAAAAAAAAAAoAAAAoGEVFgAAAAAAAAAAAAAHAAAA" +
            "AAADAAAAAQAAAAAAB7QAAAABGOiyu+ebruWIpeOBruaciOasoembhuioiAIAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AQAAAAEAAAABAAAAAAAHtAAAAAEEAAAAAQAAAAAAB7QAAAABGOaciOWIpeOCsOODqeODleOBruaPj+eUuwAAAAAAAAAAAFAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAgAAAAMAAAABAAAAAAAHtAAAAAECAAAAAQAAAAAAB7QAAAABBQAAAAEAAAAAAAe0AAAAASzl" +
            "haXliptVWOOCkuaUueWWhO+8iOWxpeattOOBi+OCieWGjeWFpeWKm++8iQAAAAAAAAAAAGAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AgAAAAEAAAABAAAAAAAHtAAAAAECAAAAAQAAAAAAB7QAAAABAwAAAAVlbnRyeQwAAAACAAAAAQAAAAEAAAAAAAe0AAAAAQIA" +
            "AAABAAAAAAAHtAAAAAEFY2hhcnQIAAAAAgAAAAMAAAABAAAAAAAHtAAAAAEEAAAAAQAAAAAAB7QAAAABAnV4BQAAAAEAAAAF" +
            "AAAAAQAAAAAAB7QAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAARgAAAAAAAAAA" +
            "AAAAAAAAAAAAAADtOARLwMEhNYnQqYguXam7fERz1ayH/bTcY364O7MfSw==";
        Directory.CreateDirectory(Path.GetDirectoryName(_slot));
        File.WriteAllBytes(_slot, Convert.FromBase64String(legacy));
        Assert.IsTrue(GameSave.TryRead(_slot, out var game, out var report, out var message), message);
        Assert.IsTrue(report);
        Assert.AreEqual(3, game.CurrentWeek);
        Assert.AreEqual(37.05m, game.Tasks[1].CompletedProgressHours);
        Assert.IsTrue(game.History.SelectMany(w => w.Employees).All(e => e.Growth.Count == 0));
        Assert.IsFalse(game.Employees[0].TryGetSkill(SkillType.Frontend, out _));
        game = RoundTrip(game, true);
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks[1], 40));
        game.AdvanceWeek();
        var copy = RoundTrip(game, true);
        Assert.IsTrue(copy.Employees[0].TryGetSkill(SkillType.Frontend, out var skill));
        Assert.AreEqual(1, skill.Level);
        Assert.AreEqual(0m, copy.Employees[0].GetExperience(SkillType.Frontend));
        var growth = copy.History.SelectMany(w => w.Employees).SelectMany(e => e.Growth).Single();
        Assert.AreEqual(40m, growth.Earned);
        Assert.AreEqual(copy.Tasks[1].Id, growth.Sources.Single().TaskId);
    }

    [Test]
    public void RestoringUnlearnedFractionalExperienceDoesNotGrantItAgain()
    {
        var game = ProductCatalog.Create("household", 1972);
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], game.Tasks[0], 3));
        game.AdvanceWeek();
        for (int i = 0; i < 3; i++)
        {
            game = RoundTrip(game, true);
            Assert.AreEqual(0.6m, game.Employees[1].GetExperience(SkillType.Database));
            Assert.IsFalse(game.Employees[1].TryGetSkill(SkillType.Database, out _));
            Assert.AreEqual(0.6m, game.LastWeekResult.Employees.SelectMany(e => e.Growth)
                .Single(g => g.Type == SkillType.Database).Earned);
        }
    }

    [Test]
    public void R09SaveRetainsGrowthAndUnfinishedPlanBeforeFirstInterview()
    {
        // PR #37 のv2。業務サービスで第1週に15h勤務、第2週に13h割り当てて手動保存。
        const string compressed =
            "H4sIAEtoIGsC//MI9w1mYmBg4EgqLc7MSy0u3sIO5IFEGBkQgBGKmcA89i0gLiNcDYTPj6aeCU09E5p6XiABsgxZHwh4o/GZ" +
            "sNjN+bi5/3HzgudTNmgAuRoMmIAVqosFqpMZCcPE2KB8dJCJwmNkkEPjowN+AvK0BkzYQ+fp9rmgkJHGEToM0JBgRAopFqgc" +
            "CzR0mBiGPmBD8iMshHicg8Oe9k97sW+PY4AnPMIMgFiAdQo3Qi87SgqE6RaFaH3cPP1x85rHzZMfNy993LyHAdkYbIAZzRiJ" +
            "l80rnu/d9LRj6ePGdc9WrHw5c8KLFWtfrOiAxQ5DABZTGLF4hwWNLw0x7XFz4+Om5Y+bmx83rQda8XTd/BeLWxkJGY7uTFZ0" +
            "3z+fvfjZ/N2Pm9c+btoANPbFihkvezYxETIW3Y1s6G5GM/bZkjnPtyx6PmX3y7mL4AY54En9+NwMzvnJxWXIahnxlE2sRfk5" +
            "qcXMSGUHvuBmTSxNySyBlVGsBDxKavp1wyJ2cIJoUKzFzraLp/7/Ppm38lJ7kPKHJ+cqFk3g7598kXmhCQDSrA8m1gUAAA==";
        Directory.CreateDirectory(Path.GetDirectoryName(_slot));
        using (var gz = new System.IO.Compression.GZipStream(new MemoryStream(Convert.FromBase64String(compressed)),
            System.IO.Compression.CompressionMode.Decompress))
        using (var file = File.Create(_slot)) gz.CopyTo(file);
        Assert.IsTrue(GameSave.TryRead(_slot, out var game, out var report, out var error), error);
        Assert.IsFalse(report);
        Assert.AreEqual(2, game.CurrentWeek);
        Assert.AreEqual(13, game.AllocatedHours);
        Assert.AreEqual(15m, game.LastWeekResult.Employees.SelectMany(e => e.Growth).Sum(g => g.Earned));
        Assert.AreEqual(2, game.RemainingHireSlots);
        Assert.IsTrue(game.TrySetInterviewHours(game.Employees[0], "pm", 8, out _));
        var restored = RoundTrip(game, false);
        restored.AdvanceWeek();
        Assert.IsTrue(restored.Candidates.Single(c => c.Id == "pm").Interviewed);
        Assert.AreEqual(21, restored.LastWeekResult.WorkedHours);
    }

    [TestCase("household")]
    [TestCase("business")]
    public void InterviewReservationAndJoiningAreRestoredExactlyOnce(string product)
    {
        var g = ProductCatalog.Create(product, 12345);
        Assert.IsTrue(g.TrySetInterviewHours(g.Employees[0], "cs", 3, out _));
        g.AdvanceWeek();
        g = RoundTrip(g, true);
        Assert.AreEqual(3, g.Candidates.Last().InterviewedHours);
        Assert.IsTrue(g.TrySetInterviewHours(g.Employees[1], "cs", 5, out _));
        Assert.IsTrue(g.TrySetInterviewHours(g.Employees[0], "pm", 8, out _));
        g = RoundTrip(g, false);
        Assert.AreEqual(5, g.PlannedInterviewHours("cs", g.Employees[1]));
        g.AdvanceWeek();
        Assert.IsTrue(g.TryHire(g.Employees[1], "cs", out _));
        Assert.IsTrue(g.TryHire(g.Employees[0], "pm", out _));
        var control = g;
        g = RoundTrip(g, false);
        Assert.AreSame(g.Employees[1], g.HiringOwner("cs"));
        Assert.AreEqual(2, g.Employees.Count);
        Assert.AreEqual(72, g.AvailableHours);
        Assert.AreEqual(0, g.RemainingHireSlots);
        control.AdvanceWeek();
        g.AdvanceWeek();
        g = RoundTrip(RoundTrip(g, true), true);
        Assert.AreEqual(4, g.Employees.Count);
        Assert.AreEqual(160, g.AvailableHours);
        Assert.AreEqual(2, g.Candidates.Count(c => c.Joined));
        Assert.AreEqual(2, g.LastWeekResult.Tasks.Count(t => t.Purpose == TaskPurpose.Hiring));
        CollectionAssert.AreEqual(control.Employees.Select(e => e.Id), g.Employees.Select(e => e.Id));
        foreach (var game in new[] { g, control })
        {
            Assert.IsTrue(game.TryAllocateHours(game.Employees[3], game.Tasks[0], 17));
            game.AdvanceWeek();
        }
        g = RoundTrip(g, true);
        Assert.AreEqual(control.RandomState, g.RandomState);
        Assert.AreEqual(control.Tasks[0].CompletedProgressHours, g.Tasks[0].CompletedProgressHours);
        Assert.AreEqual(control.Employees[3].GetExperience(SkillType.Backend), g.Employees[3].GetExperience(SkillType.Backend));
        Assert.AreEqual(4, g.Employees.Count);
    }

    [Test]
    public void R10SavePreservesHiringAndStartsPracticeAtFirstUnfinishedWeek()
    {
        // PR #38 のv3。第1週のAPI作業40hと面談、第2週の採用予定と画面作業12h。
        const string compressed =
            "H4sIAMhwIGsC//MI9w1mZmBg4MzILy1OzcjPSdnCDuQyATEjAwLA+ExgHvsWEJcRrgbC14DKo6thQeJzEDCTCc1MHhxmsiLx" +
            "QeaDHF3ByoBi+gQpVD42+zgfN/c/bl7wfMoGkOtlgPgFM6ouVqguFqhOZiQME2OD8tGBBHIQAk0JYEDlowMNAvK0BkzYQ+fp" +
            "9rkgl6lg0QELchaoe2EhxQINFZBp3DhCh96Ag0L9rEh+hIWQ0NP+vmdT1j9uXPd85u6XPZscAzwZkWNTA0coI5shCjfjaevS" +
            "p12zn0/Z/XLuIhyJAgGY0YyReLFp9/PZ6552LAWa9GxOx7M1C1/ObnuxooMJpsMBiymMWDzFgm4y0DSQsU0bHjevfNw8FWR+" +
            "fz/QmXBTAnB4E92N6F5nRePrQEIgNOJx06RnU3Y+ndbyfk/H041Ln63d8rix+3FT59O2XoiS93s64TYl4AlkfLaDXMeamldS" +
            "VMlDpA7W5IzEohIOHL5DDzem0gqYB9E9Smrac8MRdSAncKTmpWfmpaYWcbhCGdB8+2zxOkZ43sNeHqOXpcxo+ZkJic2Bo5Rg" +
            "YCrIZQrwhRUWm7cxoVnKhGYpExZL2WGeQSpSmfCWVcnFTM7BUEtftvcxo1nKjGYpMxZLuZFKK5BlnISixlL7mvOKIPNaHfU/" +
            "WiULd9++v9Z5ltTsm0yL7upE3dLg3gsAZQhGEU4HAAA=";
        Directory.CreateDirectory(Path.GetDirectoryName(_slot));
        using (var gz = new System.IO.Compression.GZipStream(new MemoryStream(Convert.FromBase64String(compressed)),
            System.IO.Compression.CompressionMode.Decompress))
        using (var file = File.Create(_slot)) gz.CopyTo(file);
        Assert.IsTrue(GameSave.TryRead(_slot, out var game, out var report, out var error), error);
        Assert.IsFalse(report);
        Assert.AreEqual(2, game.CurrentWeek);
        Assert.AreEqual(16, game.AllocatedHours);
        Assert.AreEqual(0, game.Employees[0].TechnologyHours(TechnologyId.NodeJs));
        Assert.IsNull(game.LastWeekResult.Stack);
        Assert.AreSame(TechnologyStack.Sql, game.Stack);
        Assert.AreSame(game.Employees[1], game.HiringOwner("engineer"));
        game = RoundTrip(game, false);
        game.AdvanceWeek();
        game = RoundTrip(game, true);
        Assert.AreEqual(3, game.Employees.Count);
        Assert.AreEqual(12, game.Employees[0].TechnologyHours(TechnologyId.React));
        Assert.AreEqual(0, game.Employees[0].TechnologyHours(TechnologyId.NodeJs));
        Assert.IsNull(game.History[0].Stack);
    }

    [TestCase("household")]
    [TestCase("business")]
    public void StackOrderProgressMonitoringAndPracticeReplayAndContinue(string product)
    {
        var g = ProductCatalog.Create(product, 1972);
        RoundTrip(g, false);
        Assert.IsTrue(g.TryChooseInitialStack("firebase", out _));
        g = RoundTrip(g, false);
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Tasks[0], 40));
        Assert.IsTrue(g.TryAllocateHours(g.Employees[1], g.Tasks[1], 40));
        g.AdvanceWeek();
        Assert.IsTrue(g.TryAddImprovement(TaskType.Testing, out _));
        Assert.IsTrue(g.TryMigrate("node-pg", out _));
        Assert.IsTrue(g.TryAddMonitoring(out _));
        Assert.IsTrue(g.TryAddImprovement(TaskType.Architecture, out _));
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Migration, 22));
        Assert.IsTrue(g.TryAllocateHours(g.Employees[1], g.MonitoringTask, 10));
        Assert.IsFalse(GameSave.TryWrite(_slot, g, true, out _));
        g = RoundTrip(g, false);
        g.AdvanceWeek();
        var restored = RoundTrip(g, true);
        Assert.AreEqual(22m, restored.Migration.CompletedProgressHours);
        Assert.AreEqual(10m, restored.MonitoringTask.CompletedProgressHours);
        Assert.AreEqual(40, restored.Employees[0].TechnologyHours(TechnologyId.Firebase));
        foreach (var game in new[] { g, restored })
        {
            Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Migration, 26));
            Assert.IsTrue(game.TryAllocateHours(game.Employees[1], game.MonitoringTask, 10));
            game.AdvanceWeek();
            Assert.IsTrue(game.Monitoring);
            Assert.AreSame(TechnologyStack.Sql, game.Stack);
        }
        restored = RoundTrip(RoundTrip(restored, true), true);
        Assert.AreSame(TechnologyStack.Firebase, restored.LastWeekResult.Stack);
        Assert.AreSame(TechnologyStack.Sql, restored.LastWeekResult.NextStack);
        Assert.IsTrue(restored.LastWeekResult.NextMonitoring);
        Assert.IsNull(restored.Migration);
        foreach (var game in new[] { g, restored })
        {
            Assert.IsTrue(game.TryRelease(game.Features[0].Id, out _));
            for (int i = 0; i < 8; i++) game.AdvanceWeek();
        }
        restored = RoundTrip(restored, true);
        Assert.AreEqual(g.RandomState, restored.RandomState);
        Assert.AreEqual(g.Incidents.Id, restored.Incidents.Id);
        Assert.AreEqual(g.Customers.Count, restored.Customers.Count);
        Assert.AreEqual(40, restored.Employees[0].TechnologyHours(TechnologyId.Firebase));
    }

    [SetUp]
    public void Setup()
    {
        _slot = Path.Combine(Path.GetTempPath(), "Hamware-" + Guid.NewGuid().ToString("N"), "test.sav");
    }

    [TearDown]
    public void Cleanup()
    {
        string directory = Path.GetDirectoryName(_slot);
        if (!Directory.Exists(directory)) return;
        File.Delete(_slot);
        Directory.Delete(directory);
    }

    private GameSimulation RoundTrip(GameSimulation game, bool reportOpen)
    {
        Assert.IsTrue(GameSave.TryWrite(_slot, game, reportOpen, out var message), message);
        Assert.IsTrue(GameSave.TryRead(_slot, out var copy, out var report, out message), message);
        Assert.AreNotSame(game, copy);
        Assert.AreEqual(reportOpen, report);
        Assert.AreEqual(game.CurrentWeek, copy.CurrentWeek);
        Assert.AreEqual(game.RandomState, copy.RandomState);
        Assert.AreEqual(game.Product.TechnicalDebt, copy.Product.TechnicalDebt);
        Assert.AreEqual(game.Product.Quality, copy.Product.Quality);
        Assert.AreEqual(game.Customers.Count, copy.Customers.Count);
        Assert.AreEqual(game.Customers.Satisfaction, copy.Customers.Satisfaction);
        CollectionAssert.AreEqual(game.Employees.Select(e => e.AvailableHours), copy.Employees.Select(e => e.AvailableHours));
        CollectionAssert.AreEqual(game.Tasks.Select(t => t.Id), copy.Tasks.Select(t => t.Id));
        CollectionAssert.AreEqual(game.Tasks.Select(t => t.CompletedProgressHours), copy.Tasks.Select(t => t.CompletedProgressHours));
        return copy;
    }

    [TestCase("household", 0u)]
    [TestCase("business", 4294967295u)]
    public void MidPlanAndRepeatedAutosavesPreserveDecimalProgressAndReferences(string product, uint seed)
    {
        var game = ProductCatalog.Create(product, seed);
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks[0], 1));
        game.AdvanceWeek();
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks[0], 17));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], game.Tasks[1], 24));
        var restored = RoundTrip(game, false);
        Assert.AreEqual(17, restored.GetAllocatedHours(restored.Employees[0], restored.Tasks[0]));
        Assert.AreEqual(24, restored.GetAllocatedHours(restored.Employees[1], restored.Tasks[1]));
        Assert.AreEqual(seed, restored.Seed);
        CollectionAssert.AreEqual(game.GetPrerequisites(game.Tasks[2]), restored.GetPrerequisites(restored.Tasks[2]));
        CollectionAssert.AreEqual(decimal.GetBits(game.Tasks[0].CompletedProgressHours),
            decimal.GetBits(restored.Tasks[0].CompletedProgressHours));

        for (int i = 0; i < 3; ++i)
        {
            restored.AdvanceWeek();
            var copy = RoundTrip(restored, true);
            Assert.AreEqual(restored.CurrentWeek - 1, copy.LastWeekResult.Week);
            Assert.AreEqual(restored.History.Count, copy.History.Count);
        }
    }

    [Test]
    public void SameNameImprovementsRemainSeparateAfterLoad()
    {
        var game = ProductCatalog.Create("household");
        Assert.IsTrue(game.TryAddImprovement(TaskType.Testing, out _));
        var first = game.Tasks.Last();
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], first, 40));
        game.AdvanceWeek();
        Assert.IsTrue(first.IsCompleted);
        Assert.IsTrue(game.TryAddImprovement(TaskType.Testing, out _));
        var second = game.Tasks.Last();
        Assert.AreEqual(first.Name, second.Name);
        Assert.AreNotEqual(first.Id, second.Id);
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], second, 11));
        var copy = RoundTrip(game, false);
        Assert.IsTrue(copy.Tasks.Single(t => t.Id == first.Id).IsCompleted);
        var current = copy.Tasks.Single(t => t.Id == second.Id);
        Assert.AreEqual(11, copy.GetAllocatedHours(copy.Employees[1], current));
        Assert.IsFalse(current.IsCompleted);
    }

    [Test]
    public void CurrentWeekReleaseAndImprovementRemainPendingInWeeklyReport()
    {
        var game = ProductCatalog.Create("household");
        for (int i = 0; i < 2; i++)
            Assert.IsTrue(game.TryAllocateHours(game.Employees[i], game.Tasks[i], 40));
        game.AdvanceWeek();
        RoundTrip(game, true);
        Assert.IsTrue(game.TryAddImprovement(TaskType.Architecture, out _));
        Assert.IsTrue(game.TryRelease(game.Features[0].Id, out _));
        var copy = RoundTrip(game, false);
        Assert.AreEqual(1, copy.Releases.Count);
        Assert.AreEqual(0, copy.LastWeekResult.Releases.Count);
        Assert.AreEqual(1, copy.AdvanceWeek().Releases.Count);
        Assert.AreEqual(0, copy.AdvanceWeek().Releases.Count);
        game.AdvanceWeek();
        game.AdvanceWeek();
        Assert.AreEqual(game.RandomState, copy.RandomState);
        Assert.AreEqual(game.Customers.Count, copy.Customers.Count);
        Assert.AreEqual(game.Incidents.TaskId, copy.Incidents.TaskId);
    }

    [Test]
    public void FailedSavePreservesGoodSlotAndRejectsAmbiguousUiState()
    {
        var game = ProductCatalog.Create("business");
        RoundTrip(game, false);
        byte[] original = File.ReadAllBytes(_slot);
        Assert.IsFalse(GameSave.TryWrite(_slot, game, true, out _));
        game.AdvanceWeek();
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks[0], 2));
        Assert.IsFalse(GameSave.TryWrite(_slot, game, true, out _));
        Assert.IsTrue(game.TrySetPrerequisites(game.Tasks[2], Array.Empty<Guid>()));
        Assert.IsFalse(GameSave.TryWrite(_slot, game, false, out _));
        Assert.IsFalse(GameSave.TryWrite(_slot, new GameSimulation(), false, out _));
        CollectionAssert.AreEqual(original, File.ReadAllBytes(_slot));
        Assert.IsTrue(GameSave.TryRead(_slot, out var copy, out _, out _));
        Assert.AreEqual(1, copy.CurrentWeek);
    }

    [Test]
    public void InvalidPathAndTruncatedOrCorruptDataReturnNoGame()
    {
        AssertReadFailure();
        var game = ProductCatalog.Create("household");
        RoundTrip(game, false);
        Assert.IsFalse(GameSave.TryWrite(Path.Combine(_slot, "another.sav"), game, false, out _));
        byte[] bytes = File.ReadAllBytes(_slot);
        bytes[10] ^= 1;
        File.WriteAllBytes(_slot, bytes);
        AssertReadFailure();
        File.WriteAllBytes(_slot, bytes.Take(12).ToArray());
        AssertReadFailure();
    }

    [TestCase(DeliveryAction.Defer)]
    [TestCase(DeliveryAction.Reduce)]
    public void DeliveryResumePreservesPartialAssignmentsRevealsAndDecisions(DeliveryAction decision)
    {
        var game = ProductCatalog.Create("business", 1972);
        game.AdvanceWeek();
        Assert.IsTrue(game.TryPlanDelivery(DeliveryAction.Start, out _));
        Assert.IsFalse(GameSave.TryWrite(_slot, game, true, out _));
        Assert.IsTrue(game.TrySetResearch(game.Employees[0], 4, out _));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], game.Tasks[1], 15));
        var copy = RoundTrip(game, false);
        Assert.AreEqual(4, copy.ResearchAssigned(copy.Employees[0]));
        Assert.AreEqual(19, copy.AllocatedHours);
        game.AdvanceWeek();
        copy.AdvanceWeek();
        copy = RoundTrip(copy, true);
        Assert.AreEqual(game.Delivery.EstimateLow, copy.LastWeekResult.Delivery.EstimateLow);
        Assert.AreEqual(game.Delivery.EstimateHigh, copy.LastWeekResult.Delivery.EstimateHigh);
        game.AdvanceWeek();
        copy.AdvanceWeek();
        copy = RoundTrip(RoundTrip(copy, true), true);
        Assert.AreEqual(4, copy.Delivery.ChangeWeek);
        Assert.AreEqual(game.Delivery.ActualHours, copy.Delivery.ActualHours);
        Assert.AreEqual(1, copy.Tasks.Count(t => t.Purpose == TaskPurpose.SpecificationChange));
        Assert.IsTrue(game.TryPlanDelivery(decision, out _));
        Assert.IsTrue(copy.TryPlanDelivery(decision, out _));
        Assert.IsFalse(GameSave.TryWrite(_slot, copy, true, out _));
        copy = RoundTrip(copy, false);
        Assert.AreEqual(decision, copy.Delivery.Decision);
        Assert.AreEqual(DeliveryAction.None, copy.LastWeekResult.Delivery.Decision);
        for (int i = 0; i < 6; ++i)
        {
            foreach (var simulation in new[] { game, copy })
            {
                if (simulation.CanRelease("csv", out _)) Assert.IsTrue(simulation.TryRelease("csv", out _));
                var task = simulation.Tasks.FirstOrDefault(t => !t.IsCompleted && simulation.GetBlockers(t).Count == 0);
                if (task != null) Assert.IsTrue(simulation.TryAllocateHours(simulation.Employees[0], task, 40));
                simulation.AdvanceWeek();
            }
            copy = RoundTrip(copy, true);
            Assert.AreEqual(game.RandomState, copy.RandomState);
            Assert.AreEqual(game.Delivery.DueWeek, copy.Delivery.DueWeek);
            Assert.AreEqual(game.Delivery.Targets, copy.Delivery.Targets);
            Assert.AreEqual(game.Delivery.Status, copy.Delivery.Status);
            Assert.AreEqual(game.Delivery.Remaining, copy.Delivery.Remaining);
            CollectionAssert.AreEqual(game.Tasks.Select(t => t.Id), copy.Tasks.Select(t => t.Id));
        }
    }

    [Test]
    public void DeliveryCheckpointDetectsTamperingEvenWithRecomputedChecksum()
    {
        var game = ProductCatalog.Create("household");
        Assert.IsTrue(game.TryPlanDelivery(DeliveryAction.Start, out _));
        Assert.IsTrue(game.TrySetResearch(game.Employees[0], 8, out _));
        game.AdvanceWeek();
        game.AdvanceWeek();
        RoundTrip(game, true);
        var bytes = File.ReadAllBytes(_slot);
        var marker = System.Text.Encoding.UTF8.GetBytes("release-pair-v1");
        int index = Enumerable.Range(0, bytes.Length - marker.Length)
            .First(i => bytes[i] == marker[0] && bytes.Skip(i).Take(marker.Length).SequenceEqual(marker));
        int state = index + marker.Length;
        for (int i = 0; i < 2; ++i) state += 1 + bytes[state];
        bytes[state] ^= 1;
        using (var sha = SHA256.Create())
            sha.ComputeHash(bytes, 0, bytes.Length - 32).CopyTo(bytes, bytes.Length - 32);
        File.WriteAllBytes(_slot, bytes);
        AssertReadFailure();
    }

    [TestCase("delivery")]
    [TestCase("version")]
    [TestCase("checkpoint")]
    [TestCase("recruitment")]
    [TestCase("stack")]
    [TestCase("employee")]
    [TestCase("duplicate")]
    [TestCase("count")]
    public void MalformedJournalIsRejectedEvenWithValidChecksum(string problem)
    {
        var game = ProductCatalog.Create("household");
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks[0], 1));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], game.Tasks[0], 1));
        RoundTrip(game, false);

        var data = File.ReadAllBytes(_slot);
        const int checksumLength = 32;
        const int pairBytes = 16 + 16 + 4;
        // v5では技術開始週と長さ付きの初期構成IDの後、各週の先頭に公開計画操作が1バイト入る。
        int stack = 4 + 4 + 1 + data[8] + 4 + 1 + 4 + 4 + 4;
        int pair = stack + 1 + data[stack] + 1 + 4 + 4 + 4;
        switch (problem)
        {
            case "delivery": data[stack + 1 + data[stack]] = 255; break;
            case "version": data[4]++; break;
            case "stack": data[stack + 1] = 0; break;
            case "recruitment": data[data.Length - checksumLength - 1] ^= 1; break;
            case "checkpoint": data[pair + pairBytes * 2] ^= 1; break;
            case "employee": Array.Clear(data, pair, 16); break;
            case "duplicate": Array.Copy(data, pair, data, pair + pairBytes, 16); break;
            case "count": data[pair - 1] = 127; break;
        }
        using (var sha = SHA256.Create())
            sha.ComputeHash(data, 0, data.Length - checksumLength).CopyTo(data, data.Length - checksumLength);
        File.WriteAllBytes(_slot, data);
        AssertReadFailure();
    }

    private void AssertReadFailure()
    {
        Assert.IsFalse(GameSave.TryRead(_slot, out var game, out var report, out var error));
        Assert.IsNull(game);
        Assert.IsFalse(report);
        Assert.IsNotEmpty(error);
    }
}
