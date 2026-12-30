using System;
using System.Linq;
using NUnit.Framework;

public class ReleaseBookingTests
{
    private static GameSimulation Create() => ProductCatalog.Create("household", 1972);

    private static GameSimulation Copy(GameSimulation game, bool report = false)
    {
        var data = CampaignJournal.ValidateForSave(game, report);
        var copy = CampaignJournal.Restore(data, out bool open);
        Assert.AreEqual(report, open);
        CollectionAssert.AreEqual(data, CampaignJournal.ValidateForSave(copy, report));
        return copy;
    }

    private static void Develop(GameSimulation game)
    {
        for (int i = 0; i < 2; i++)
            Assert.IsTrue(game.TryAllocateHours(game.Employees[i], game.Tasks[i], 40));
        game.AdvanceWeek();
    }

    private static void Book(GameSimulation game, int week, int day, int hour, string id = "entry")
    {
        Assert.IsTrue(game.TrySetReleaseDraft(new[] { id }));
        Assert.IsTrue(game.TryBookRelease(week, day, hour, game.NextFeatureVersion, out string reason), reason);
    }

    [TestCase(1)]
    [TestCase(3)]
    [TestCase(10)]
    public void Clock_StopsInsideDayAndKeepsElapsedWorkAcrossReload(int speed)
    {
        var game = Create();
        Develop(game);
        Book(game, 2, 2, 14);
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks[2], 40));
        var seed = game.RandomState;
        Assert.AreEqual(ClockStop.None, game.AdvanceClock(TimeSpan.FromSeconds(60 / speed), speed));
        Assert.AreEqual(16, game.Employees[0].SpentHours);
        game = Copy(game);
        Assert.AreEqual(ClockStop.Release, game.AdvanceClock(TimeSpan.FromSeconds(23), speed));
        Assert.AreEqual(20, game.Employees[0].SpentHours);
        Assert.AreEqual(14, game.Clock.Hour);
        Assert.AreEqual(2, game.Clock.Day);
        Assert.AreEqual(0, game.Clock.Minute);
        Assert.AreEqual(seed, game.RandomState);
        Assert.AreEqual(ClockStop.Release, game.SkipToNextStop());
        Assert.IsEmpty(game.Releases);
        Assert.Throws<InvalidOperationException>(() => game.AdvanceWeek());
        game = Copy(game);
        var booking = game.Booking;
        Assert.IsTrue(game.TryPublishBooking(booking, out var reason), reason);
        Assert.IsFalse(game.TryPublishBooking(booking, out _));
        Assert.IsNull(game.Booking);
        Assert.AreEqual(booking.Time.Position, game.Releases.Single().PublishedAt.Value.Position);
        Assert.AreEqual(seed, game.RandomState);
        var manual = Copy(game);
        manual.SkipToNextStop();
        manual.AdvanceWeek();
        game.AdvanceClock(TimeSpan.MaxValue, 10);
        Assert.AreEqual(40, game.Employees[0].SpentHours);
        game.AdvanceWeek();
        Assert.AreEqual(14, Copy(game, true).LastWeekResult.Releases.Single().PublishedAt.Value.Hour);
        CollectionAssert.AreEqual(CampaignJournal.ValidateForSave(manual, true),
            CampaignJournal.ValidateForSave(game, true));
    }

    [Test]
    public void Calendar_RejectsInvalidChangesAndStaleConfirmation()
    {
        var game = Create();
        Assert.IsFalse(game.TryBookRelease(1, 0, 10, game.NextFeatureVersion, out _));
        Book(game, 1, 0, 18);
        var first = game.Booking;
        foreach (var invalid in new[] { (0, 0, 9), (1, 0, 9), (1, -1, 10), (1, 5, 11), (2, 0, 8), (2, 0, 19), (10001, 0, 9) })
            Assert.IsFalse(game.TryBookRelease(invalid.Item1, invalid.Item2, invalid.Item3, game.NextFeatureVersion, out _));
        Assert.IsFalse(game.TryBookRelease(2, 0, 9, null, out _));
        Assert.IsFalse(game.TryBookRelease(2, 0, 9, new Version(3, 0, 0), out _));
        Assert.AreSame(first, game.Booking);
        Assert.IsFalse(game.TryPublishBooking(first, out _));
        Assert.AreEqual(ClockStop.Release, game.SkipToNextStop());
        Assert.AreEqual(0, game.Clock.Day);
        Assert.AreEqual(18, game.Clock.Hour);
        Assert.IsFalse(game.TryPublishBooking(first, out var why));
        StringAssert.Contains("未完了", why);
        Assert.IsTrue(game.TryBookRelease(2, 0, 9, game.NextFeatureVersion, out _));
        Assert.IsFalse(game.TryCancelBooking(first));
        Assert.IsTrue(game.TryCancelBooking(game.Booking));
        Assert.IsFalse(game.TryCancelBooking(null));
        Assert.IsEmpty(game.Releases);
        Assert.IsNull(game.ProductionVersion);
        Assert.AreEqual("entry", game.ReleaseDraft.Single());
        Assert.AreEqual(ClockStop.WeekEnd, game.SkipToNextStop());
    }

    [Test]
    public void Booking_ChangedDraftAndInterveningPublication_HoldUntilRescheduled()
    {
        var game = Create();
        Develop(game);
        Book(game, 2, 1, 9);
        Assert.IsTrue(game.TrySetReleaseDraft(new[] { "ux" }));
        game.SkipToNextStop();
        Assert.IsFalse(game.TryPublishBooking(game.Booking, out string why));
        StringAssert.Contains("公開対象", why);
        Assert.IsTrue(game.TryBookRelease(2, 4, 18, game.NextFeatureVersion, out _));
        Assert.IsTrue(game.TryRelease("entry", out _));
        game = Copy(game);
        Assert.AreEqual(ClockStop.Release, game.SkipToNextStop());
        Assert.IsTrue(game.Clock.IsWeekEnd);
        Assert.IsFalse(game.TryPublishBooking(game.Booking, out why));
        StringAssert.Contains("版", why);
        Assert.IsTrue(game.TryBookRelease(3, 1, 9, game.NextMajorVersion, out _));
        Assert.AreEqual(new Version(2, 0, 0), game.Booking.TargetVersion);
        Assert.AreEqual(new Version(1, 0, 0), game.ProductionVersion);
        Assert.AreEqual(ClockStop.WeekEnd, game.SkipToNextStop());
        Assert.AreEqual(9, game.AdvanceWeek().Releases.Single().PublishedAt.Value.Hour);
        Assert.AreEqual(new Version(2, 0, 0), Copy(game, true).Booking.TargetVersion);
    }

    [Test]
    public void Booking_FridayEvening_PublishesBeforeWeekEndAndMatchesManual()
    {
        var game = Create();
        var manual = Create();
        foreach (var g in new[] { game, manual }) Develop(g);
        Book(game, 2, 4, 18);
        Assert.AreEqual(ClockStop.Release, game.AdvanceClock(TimeSpan.MaxValue, 10));
        Assert.IsTrue(game.Clock.IsWeekEnd);
        Assert.IsTrue(game.TryPublishBooking(game.Booking, out _));
        Assert.AreEqual(ClockStop.WeekEnd, game.SkipToNextStop());
        manual.SkipToNextStop();
        Assert.IsTrue(manual.TryRelease("entry", out _));
        foreach (var g in new[] { game, manual }) g.AdvanceWeek();
        CollectionAssert.AreEqual(CampaignJournal.ValidateForSave(manual, true),
            CampaignJournal.ValidateForSave(game, true));
        Assert.AreEqual(WeekClock.End, game.LastWeekResult.Releases.Single().PublishedAt.Value.Position);
    }

    [Test]
    public void Booking_DeadlineCollision_RequiresTwoDecisionsOnlyOnce()
    {
        var game = Create();
        Develop(game);
        game.TryRelease("entry", out _);
        game.AdvanceWeek();
        while (game.CurrentWeek < game.Change.DueWeek) game.AdvanceWeek();
        Book(game, game.CurrentWeek, 4, 9, game.Change.FeatureId);
        Assert.AreEqual(ClockStop.Release, game.SkipToNextStop());
        game = Copy(game);
        Assert.IsTrue(game.TryBookRelease(game.CurrentWeek + 1, 0, 9, game.NextFeatureVersion, out _));
        game = Copy(game);
        Assert.AreEqual(ClockStop.Deadline, game.SkipToNextStop());
        Assert.AreEqual(9, game.Clock.Hour);
        Assert.AreEqual(ClockStop.WeekEnd, Copy(game).SkipToNextStop());
        Assert.AreEqual(0, game.Change.ReleasedWeek);
    }

    [TestCase(DevelopmentProcess.Scrum)]
    [TestCase(DevelopmentProcess.Waterfall)]
    public void Booking_UnapprovedWork_RequiresReviewBeforePublishing(DevelopmentProcess process)
    {
        var game = ProductCatalog.Create("household", 1972, process);
        void AssignSteps()
        {
            foreach (var task in game.ProcessSteps.Where(t => !t.IsCompleted))
                Assert.IsTrue(game.TryAllocateHours(game.Employees[0], task, game.RemainingFixedHours(task)));
        }
        AssignSteps();
        game.AdvanceWeek();
        Develop(game);
        Book(game, game.CurrentWeek, 0, 10);
        Assert.AreEqual(ClockStop.Release, game.SkipToNextStop());
        Assert.IsFalse(game.TryPublishBooking(game.Booking, out var reason));
        StringAssert.Contains("工程待ち", reason);
        Assert.IsTrue(game.TryBookRelease(game.CurrentWeek + 1, 0, 9, game.NextFeatureVersion, out _));
        AssignSteps();
        TestDecisions.ChooseSmallScope(game);
        if (process == DevelopmentProcess.Waterfall)
            Assert.IsTrue(game.TryBookRelease(game.CurrentWeek + 1, 0, 9, game.NextFeatureVersion, out _));
        game.AdvanceWeek();
        game = Copy(game, true);
        Assert.IsTrue(game.TryPublishBooking(game.Booking, out reason), reason);
        Assert.AreEqual(1, Copy(game).Releases.Count);
    }

    [Test]
    public void Booking_ContractReservation_DoesNotFulfilOrBypassScopeChange()
    {
        var game = Create();
        var id = game.Deals[0].Id;
        foreach (var employee in game.Employees)
            Assert.IsTrue(game.TrySetSalesHours(employee, id, 28, out _));
        game.AdvanceWeek();
        Assert.IsTrue(game.TryAcceptDeal(id, out _));
        Book(game, game.Contract.DueWeek + 1, 0, 9, id);
        Assert.IsTrue(game.TryAmendContract(ChangeDecision.Reduce, out _));
        while (game.CurrentWeek < game.Contract.DueWeek) game.AdvanceWeek();
        Assert.AreEqual(ClockStop.Deadline, game.SkipToNextStop());
        int before = game.Contract.ClientSatisfaction;
        game.AdvanceWeek();
        Assert.AreEqual(before - 10, game.Contract.ClientSatisfaction);
        game = Copy(game, true);
        Assert.IsTrue(game.BookingDue);
        Assert.IsFalse(game.TryPublishBooking(game.Booking, out var reason));
        StringAssert.Contains("公開対象", reason);
        Assert.AreEqual(0, game.Contract.ReleasedWeek);
        Assert.IsEmpty(game.Releases);
    }
}
