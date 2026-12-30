using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;

public class DevelopmentProcessTests
{
    private static GameSimulation Create(DevelopmentProcess process, string product = "household") =>
        ProductCatalog.Create(product, 1972, process);

    private static GameSimulation Reload(GameSimulation game, bool report = false)
    {
        byte[] bytes = CampaignJournal.ValidateForSave(game, report);
        var restored = CampaignJournal.Restore(bytes, out bool showing);
        Assert.AreEqual(report, showing);
        CollectionAssert.AreEqual(bytes, CampaignJournal.ValidateForSave(restored, report));
        return restored;
    }

    private static WeekResult FinishSteps(GameSimulation game)
    {
        var pending = game.ProcessSteps.Where(t => !t.IsCompleted).ToList();
        Assert.IsNotEmpty(pending);
        foreach (var t in pending)
            Assert.IsTrue(game.TryAllocateHours(game.Employees[0], t, game.RemainingFixedHours(t)));
        TestDecisions.ChooseSmallScope(game);
        return game.AdvanceWeek();
    }

    private static GameSimulation Approved(DevelopmentProcess process, string product = "household")
    {
        var g = Create(process, product);
        FinishSteps(g);
        for (int i = 0; i < 2; ++i) Assert.IsTrue(g.TryAllocateHours(g.Employees[i], g.Tasks[i], 40));
        TestDecisions.ChooseSmallScope(g);
        g.AdvanceWeek();
        Assert.IsTrue(g.Tasks[0].IsCompleted && g.Tasks[1].IsCompleted);
        Assert.IsFalse(g.TryRelease(g.Features[0].Id, out var reason));
        StringAssert.Contains("工程待ち", reason);
        FinishSteps(g);
        Assert.IsTrue(g.CanRelease(g.Features[0].Id, out _));
        return g;
    }

    [TestCase(DevelopmentProcess.Free)]
    [TestCase(DevelopmentProcess.Scrum)]
    [TestCase(DevelopmentProcess.Waterfall)]
    public void GameStartChoosesOnceAndRejectsUnsupportedChanges(DevelopmentProcess process)
    {
        Assert.Throws<ArgumentException>(() => Create((DevelopmentProcess)77));
        var g = Create(process);
        byte[] before = CampaignJournal.ValidateForSave(g, false);
        Assert.IsFalse(g.TrySelectProcess(DevelopmentProcess.Scrum, out var why));
        StringAssert.Contains("開始時", why);
        CollectionAssert.AreEqual(before, CampaignJournal.ValidateForSave(g, false));
        g.AdvanceWeek();
        Assert.IsFalse(g.TrySelectProcess(DevelopmentProcess.Waterfall, out _));
        Assert.AreEqual(process, Reload(g, true).Process.Method);
    }

    [TestCase(DevelopmentProcess.Scrum, 4)]
    [TestCase(DevelopmentProcess.Waterfall, 12)]
    public void SharedHoursRemainAtomicAndDependenciesAreIndependent(DevelopmentProcess process, int required)
    {
        var g = Create(process);
        var step = g.ProcessSteps.Single();
        var e = g.Employees[0];
        Assert.AreEqual(required, step.RequiredProgressHours);
        Assert.IsFalse(g.TryAllocateHours(e, g.Tasks[0], 1, out var failure));
        Assert.AreEqual(AllocationFailure.ProcessBlocked, failure);
        Assert.IsNull(g.Forecast(e, g.Tasks[0], 1));
        Assert.IsFalse(g.TryAllocateHours(e, g.Tasks[2], 1, out failure));
        Assert.AreEqual(AllocationFailure.UnmetPrerequisite, failure);
        Assert.IsTrue(g.TryAddImprovement(TaskType.Testing, out _));
        Assert.IsTrue(g.TryAllocateHours(e, g.Tasks.Last(), 39));
        Assert.IsFalse(g.TrySetAllocatedHours(e, step, 2, out failure));
        Assert.AreEqual(AllocationFailure.InsufficientHours, failure);
        Assert.IsTrue(g.TrySetAllocatedHours(e, step, 1));
        Assert.IsFalse(g.TrySetAllocatedHours(g.Employees[1], step, required, out failure));
        Assert.AreEqual(AllocationFailure.ExceedsProcessWork, failure);
        Assert.IsTrue(g.TrySetAllocatedHours(e, step, 0));
        Assert.AreEqual(1, e.AvailableHours);
        Assert.IsTrue(g.TrySetAllocatedHours(g.Employees[1], step, 2));
        Assert.AreEqual(2m, g.Forecast(g.Employees[1], step, 2).Progress);
        var report = g.AdvanceWeek();
        Assert.AreEqual(41, report.WorkedHours);
        Assert.AreSame(report.Process, report.NextProcess);
        Assert.AreEqual(2m, step.CompletedProgressHours);
        g = Reload(g, true);
        step = g.ProcessSteps.Single();
        Assert.AreEqual(required - 2, g.RemainingFixedHours(step));
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], step, required - 2));
        Assert.IsFalse(g.TryAllocateHours(g.Employees[1], g.Tasks[0], 1));
        var end = g.AdvanceWeek();
        Assert.AreEqual(0m, end.Tasks.Single().QualityChange);
        Assert.AreEqual(0m, end.Tasks.Single().TechnicalDebtChange);
        Assert.IsTrue(g.Process.CanBuild);
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Tasks[0], 1));
    }

    [Test]
    public void ScrumCarriesPartialWorkAndOnlyGivesReviewFeedbackOnce()
    {
        var g = Create(DevelopmentProcess.Scrum);
        FinishSteps(g);
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Tasks[0], 8));
        g.AdvanceWeek();
        decimal progress = g.Tasks[0].CompletedProgressHours;
        Assert.AreEqual(ProcessPhase.Review, g.Process.Phase);
        var review = g.ProcessSteps.Single(t => t.SourceId == "review");
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], review, 4));
        var report = Reload(g).AdvanceWeek();
        StringAssert.Contains("試作レビュー", report.Feedback);
        Assert.AreEqual(ProcessPhase.Review, report.NextProcess.Phase);
        g.AdvanceWeek();
        var copy = Reload(g, true);
        Assert.IsNull(FinishSteps(copy).Feedback);
        Assert.AreEqual(2, copy.Process.Cycle);
        Assert.IsEmpty(copy.Process.Approved);
        Assert.AreEqual(progress, copy.Tasks[0].CompletedProgressHours);
        Assert.IsFalse(copy.Tasks[0].IsCompleted);
        FinishSteps(copy);
        Assert.IsTrue(copy.TryAllocateHours(copy.Employees[0], copy.Tasks[0], 2));
        Assert.AreEqual(1, copy.History.Count(w => w.Feedback != null));
    }

    [Test]
    public void WaterfallNeedsAWholeFeatureAndVerificationUsesRealHours()
    {
        var g = Create(DevelopmentProcess.Waterfall);
        FinishSteps(g);
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Tasks[0], 40));
        g.AdvanceWeek();
        Assert.AreEqual(ProcessPhase.Implementation, g.Process.Phase);
        Assert.IsTrue(g.TryAllocateHours(g.Employees[1], g.Tasks[1], 40));
        g.AdvanceWeek();
        Assert.AreEqual(ProcessPhase.Verification, g.Process.Phase);
        Assert.IsTrue(g.TryAllocateHours(g.Employees[1], g.ProcessSteps.Single(), 7));
        TestDecisions.ChooseSmallScope(g);
        g.AdvanceWeek();
        Assert.IsFalse(g.CanRelease("entry", out _));
        var copy = Reload(g);
        var report = FinishSteps(copy);
        Assert.AreEqual(1, report.WorkedHours);
        Assert.IsNull(report.Feedback);
        Assert.IsTrue(copy.TryRelease("entry", out _));
        Assert.IsFalse(copy.TryRelease("entry", out _));
        Assert.IsFalse(copy.Tasks[2].IsCompleted);
    }

    [TestCase("household")]
    [TestCase("business")]
    public void SameSeedDifferentFeedbackAndLateChangeCost(string product)
    {
        var scrum = Approved(DevelopmentProcess.Scrum, product);
        var waterfall = Approved(DevelopmentProcess.Waterfall, product);
        foreach (var game in new[] { scrum, waterfall })
        {
            Assert.IsTrue(game.TryRelease(game.Features[0].Id, out _));
            FinishSteps(game);
        }
        Assert.IsNotEmpty(scrum.Customers.Inquiries);
        Assert.IsEmpty(waterfall.Customers.Inquiries);
        Assert.IsNull(waterfall.Change);
        Assert.AreEqual(4, scrum.Change.ReworkHours);
        Assert.IsTrue(scrum.CanDecideChange(ChangeDecision.Reduce, out _));
        Assert.AreEqual(scrum.RandomState, waterfall.RandomState);
        var response = waterfall.AdvanceWeek();
        StringAssert.Contains("導入後", response.Feedback);
        Assert.IsNotEmpty(waterfall.Customers.Inquiries);
        var request = waterfall.Change;
        Assert.AreEqual(scrum.Change.OfferedWeek + 1, request.OfferedWeek);
        Assert.AreEqual(scrum.Change.DrawState, request.DrawState);
        Assert.AreEqual(scrum.Change.ActualHours + 12, request.ActualHours);
        Assert.AreEqual(16, request.ReworkHours);
        Assert.IsTrue(request.NeedsSurvey);
        Assert.IsFalse(waterfall.TryDecideChange(ChangeDecision.Reduce, out _));
        Assert.IsTrue(waterfall.TryDecideChange(ChangeDecision.Postpone, out _));
        var task = waterfall.Tasks.Single(t => t.Id == request.TaskId);
        Assert.IsFalse(waterfall.TryAllocateHours(waterfall.Employees[0], task, 1, out var failure));
        Assert.AreEqual(AllocationFailure.ProcessBlocked, failure);
        Assert.IsTrue(waterfall.TryAllocateHours(waterfall.Employees[0],
            waterfall.Tasks.Single(t => t.Id == request.PlanningId), 16));
        var restored = Reload(waterfall);
        foreach (var g in new[] { waterfall, restored })
        {
            g.AdvanceWeek();
            Assert.IsFalse(g.Change.NeedsSurvey);
            Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Tasks.Single(t => t.Id == request.TaskId), 24));
            g.AdvanceWeek();
        }
        CollectionAssert.AreEqual(CampaignJournal.ValidateForSave(waterfall, true), CampaignJournal.ValidateForSave(restored, true));
    }

    [Test]
    public void WaterfallChangeDuringVerificationKeepsReworkAndCanShrinkNextDesign()
    {
        var g = Approved(DevelopmentProcess.Waterfall);
        Assert.IsTrue(g.TryRelease("entry", out _));
        FinishSteps(g);
        Assert.IsTrue(g.TrySetAiPlan(AiPlan.Agent.Id, out _));
        var ux = g.Features.Single(f => f.Id == "ux");
        var task = g.Tasks.Single(t => ux.TaskIds.Contains(t.Id));
        foreach (var employee in g.Employees)
            Assert.IsTrue(g.TryAllocateHours(employee, task, 40));
        g.AdvanceWeek();
        Assert.AreEqual(ProcessPhase.Verification, g.Process.Phase);
        Assert.AreEqual(ProcessPhase.Verification, g.Change.ArrivalPhase);
        Assert.AreEqual(24, g.Change.ReworkHours);
        Assert.IsTrue(g.Change.NeedsSurvey);
        Assert.IsFalse(g.TryDecideChange(ChangeDecision.Reduce, out var reason));
        StringAssert.Contains("設計", reason);
        g = Reload(g);
        FinishSteps(g);
        Assert.AreEqual(ProcessPhase.Design, g.Process.Phase);
        Assert.IsTrue(g.TryDecideChange(ChangeDecision.Reduce, out _));
        Assert.AreEqual(24, Reload(g).Change.ReworkHours);
    }

    [Test]
    public void WaterfallDesignCanReduceAndNoReworkIsAdded()
    {
        var g = Approved(DevelopmentProcess.Waterfall);
        Assert.IsTrue(g.TryRelease("entry", out _));
        g.AdvanceWeek();
        g.AdvanceWeek();
        Assert.AreEqual(ProcessPhase.Design, g.Change.ArrivalPhase);
        Assert.IsTrue(g.Change.Known);
        Assert.AreEqual(0, g.Change.ReworkHours);
        Assert.IsTrue(g.TryDecideChange(ChangeDecision.Reduce, out _));
        int hours = g.Change.ActualHours;
        var restored = Reload(g);
        Assert.IsFalse(restored.TryDecideChange(ChangeDecision.Reduce, out _));
        Assert.AreEqual(hours, restored.Change.ActualHours);
    }

    [Test]
    public void FailedDrawDoesNotAdvanceOrDuplicateSteps()
    {
        var g = Approved(DevelopmentProcess.Scrum);
        Assert.IsTrue(g.TryRelease("entry", out _));
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.ProcessSteps.Single(), 4));
        var before = CampaignJournal.ValidateForSave(g, false);
        g.DrawOverride = () => 1m;
        Assert.Throws<ArgumentOutOfRangeException>(() => g.AdvanceWeek());
        CollectionAssert.AreEqual(before, CampaignJournal.ValidateForSave(g, false));
        g.DrawOverride = null;
        g.AdvanceWeek();
        Assert.AreEqual(1, g.Tasks.Count(t => t.Id == g.Change.TaskId));
        Assert.AreEqual(ProcessPhase.Development, g.Process.Phase);
    }

    [Test]
    public void VersionSevenResumesInFreeModeWithAiReviewIntact()
    {
        const string fixture = "H4sIAAAAAAAACtVVQWsTQRSeXXeTTbuCSIQePEsP7X9QxKItlWAQPRqTIQmku+vuBvTYRGuqtUGJgsSCWgIKGmuNiqR/wV+x7G5z6tWT" +
            "uJOdmUymuzY99sGQ+V7yvve9N5M3V28tZ5MAgFRJr1qwpFcKPQTFYAl4JTW9AOeNItqH3wxNwCB0JHvIRcIIVsGYCUwYG5LkMJIwNR4K" +
            "0s9Zj0QVslwpp9506m/91s5sAC+AwybjKAlHnmIW8SUwPunGHw7ujvtzC3VnNiJCxp+oE+SsJLwSmG0ahN1RI+JPkpFbDeQbMJe3kStx" +
            "PXAtWmg7ldEtu2jC7L0KgspC2YR3cxZEIAxQJw8Y9u20kTNtDZrzRrmi20v+yh/U3USoZXg+Ryk+c4zqENkGg5fwoiqKpl41vv8unCc3" +
            "flIV6WOoQPfkL8NIVJB/ITsqzrrNTa/1xVnt+q/7g43dS5lrNDLqriLjx805yuE+6rhP2n6rP9h6T38+pFHT2yMChcpkaWb2d/t+u+s2" +
            "OgGT96bhfXo3aK/tf2jQ2XcxQowADhclcXgmYEO0tR2n/tGpv0T8zWYgk7JkYsrkNfKlyxyeCztw87ZTe+G1frmvHh7sNdyvHe9zz1l9" +
            "6tTW3bVn4U8O9tZppjsx2fm6+OxInQw123ygThgh50vBTVRiquP7JlbvkwL5QiMUxxpKNSeMe+iZLsQEIG0K1IplDUJTuYI3eJh6210B" +
            "kOciFESGJotlrlcAjIasyOzjlRsrYmaZTPBvP4gwtr0Sh/mkSVIMGL1zIviPiXlLvJzFSQePN8lDyZJKHOaTToPRE4KSpY6q9B/Mj//8" +
            "kQgAAA==";
        using var compressed = new MemoryStream(Convert.FromBase64String(fixture));
        using var gzip = new GZipStream(compressed, CompressionMode.Decompress);
        using var data = new MemoryStream();
        gzip.CopyTo(data);
        var g = CampaignJournal.Restore(data.ToArray(), out _);
        Assert.IsTrue(g.Process.IsFree);
        Assert.AreEqual(2, g.ReviewHours());
        Assert.AreEqual(2, g.AiCredits);
        Assert.IsEmpty(g.ProcessSteps);
        Assert.AreEqual(2, Reload(g).AdvanceWeek().WorkedHours);
    }
}
