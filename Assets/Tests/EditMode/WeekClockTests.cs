using System;
using System.IO;
using NUnit.Framework;

public class WeekClockTests
{
    private static GameSimulation Create() => ProductCatalog.Create("household", 1972);

    [Test]
    public void Clock_LunchNightAndLeave_CountsOnlyRegularMinutes()
    {
        var game = Create();
        var member = game.Employees[0];
        Assert.IsTrue(game.TrySetSchedule(member, 0, 8, out _));
        Assert.IsTrue(game.TrySetSchedule(game.Employees[1], 8, 0, out _));
        Assert.IsTrue(game.TryAllocateHours(member, game.Tasks[0], 32));
        Assert.AreEqual(9, game.Clock.Hour);
        game.AdvanceClock(TimeSpan.FromSeconds(10), 1);
        Assert.IsTrue(game.Clock.IsLunch);
        Assert.AreEqual(180, game.Clock.RegularMinutes);
        game.AdvanceClock(TimeSpan.FromSeconds(3), 1);
        Assert.AreEqual(54, game.Clock.Minute);
        Assert.AreEqual(180, game.Clock.ElapsedCapacityMinutes(member));
        game.AdvanceClock(TimeSpan.FromSeconds(17), 1);
        Assert.AreEqual(1, game.Clock.Day);
        Assert.AreEqual(9, game.Clock.Hour);
        Assert.AreEqual(480, game.Clock.RegularMinutes);
        game.AdvanceClock(TimeSpan.FromSeconds(90), 1);
        Assert.AreEqual(4, game.Clock.Day);
        Assert.AreEqual(32 * 60, game.Clock.ElapsedCapacityMinutes(member));
        Assert.AreEqual(ClockStop.WeekEnd, game.AdvanceClock(TimeSpan.FromSeconds(30), 1));
        Assert.AreEqual(40 * 60, game.Clock.RegularMinutes);
        Assert.AreEqual(32 * 60, game.Clock.ElapsedCapacityMinutes(member));
        Assert.AreEqual(40 * 60, game.Clock.ElapsedCapacityMinutes(game.Employees[1]));
        Assert.AreEqual(32, game.AllocatedHours);
        Assert.AreEqual(0m, game.Tasks[0].CompletedProgressHours);
    }

    [Test]
    public void Clock_AssignedOvertime_OnlyExtendsTheWorkingMembersDay()
    {
        var game = Create();
        var employee = game.Employees[0];
        Assert.IsTrue(game.TrySetSchedule(employee, 8, 0, out _));
        Assert.IsTrue(game.TryAllocateHours(employee, game.Tasks[0], 48));
        game.AdvanceClock(TimeSpan.FromSeconds(31), 1);
        Assert.IsTrue(game.Clock.IsOvertime);
        Assert.AreEqual(18, game.Clock.Hour);
        Assert.AreEqual(18, game.Clock.Minute);
        Assert.AreEqual(498, game.Clock.ElapsedCapacityMinutes(employee));
        Assert.AreEqual(480, game.Clock.ElapsedCapacityMinutes(game.Employees[1]));
        Assert.AreEqual(ClockStop.None, game.AdvanceClock(TimeSpan.FromSeconds(119), 1));
        Assert.AreEqual(ClockStop.WeekEnd, game.SkipToNextStop());
        Assert.AreEqual(48 * 60, game.Clock.ElapsedCapacityMinutes(employee));
        Assert.AreEqual(40 * 60, game.Clock.RegularMinutes);
    }

    [TestCase(1)]
    [TestCase(3)]
    [TestCase(10)]
    public void Clock_FrameChunksAndSkip_ProduceSameWeekAndRandomState(int speed)
    {
        var timed = Create();
        var direct = Create();
        var skipped = Create();
        foreach (var game in new[] { timed, direct, skipped })
        {
            for (int i = 0; i < 2; i++) Assert.IsTrue(game.TryAllocateHours(game.Employees[i], game.Tasks[i], 40));
            game.AdvanceWeek();
            Assert.IsTrue(game.TryRelease("entry", out _));
        }
        var random = timed.RandomState;
        long remaining = TimeSpan.FromSeconds(150 / speed).Ticks;
        const long step = 172349;
        while (remaining > step)
        {
            Assert.AreEqual(ClockStop.None, timed.AdvanceClock(TimeSpan.FromTicks(step), speed));
            remaining -= step;
        }
        Assert.AreEqual(ClockStop.WeekEnd, timed.AdvanceClock(TimeSpan.FromTicks(remaining), speed));
        Assert.AreEqual(ClockStop.WeekEnd, skipped.SkipToNextStop());
        Assert.AreEqual(random, timed.RandomState);
        Assert.AreEqual(2, timed.CurrentWeek);
        Assert.AreEqual(18, timed.Clock.Hour);
        foreach (var game in new[] { timed, direct, skipped }) game.AdvanceWeek();
        Assert.AreEqual(0, timed.Clock.Position);
        var expected = CampaignJournal.ValidateForSave(direct, true);
        CollectionAssert.AreEqual(expected, CampaignJournal.ValidateForSave(timed, true));
        CollectionAssert.AreEqual(expected, CampaignJournal.ValidateForSave(skipped, true));
    }

    [TestCase(true)]
    [TestCase(false)]
    public void Clock_FridayDeadline_StopsOnceAndResumesAfterSave(bool skip)
    {
        var game = Create();
        for (int i = 0; i < 2; i++) Assert.IsTrue(game.TryAllocateHours(game.Employees[i], game.Tasks[i], 40));
        game.AdvanceWeek();
        Assert.IsTrue(game.TryRelease("entry", out _));
        game.AdvanceWeek();
        while (game.CurrentWeek < game.Change.DueWeek) game.AdvanceWeek();
        Assert.AreEqual(ClockStop.Deadline, skip ? game.SkipToNextStop() : game.AdvanceClock(TimeSpan.MaxValue, 10));
        Assert.AreEqual(4, game.Clock.Day);
        Assert.AreEqual(9, game.Clock.Hour);
        Assert.AreEqual(0, game.Clock.Minute);
        var restored = CampaignJournal.Restore(CampaignJournal.ValidateForSave(game, false), out _);
        Assert.AreEqual(ClockStop.WeekEnd, restored.SkipToNextStop());
        Assert.IsTrue(restored.Clock.IsWeekEnd);
        Assert.AreEqual(game.RandomState, restored.RandomState);
        Assert.AreEqual(game.CurrentWeek, restored.CurrentWeek);
        Assert.AreEqual(0, restored.Change.ReleasedWeek);
    }

    [Test]
    public void Clock_SaveWhilePlanning_RestoresFractionAndRejectsAnOpenReport()
    {
        var game = Create();
        game.AdvanceWeek();
        CampaignJournal.ValidateForSave(game, true);
        Assert.IsTrue(game.TrySetReleaseDraft(new[] { "ux" }));
        game.AdvanceClock(TimeSpan.FromTicks(12345678), 10);
        var copy = CampaignJournal.Restore(CampaignJournal.ValidateForSave(game, false), out var open);
        Assert.IsFalse(open);
        Assert.AreEqual(game.Clock.Position, copy.Clock.Position);
        CollectionAssert.AreEqual(game.ReleaseDraft, copy.ReleaseDraft);
        Assert.Throws<InvalidDataException>(() => CampaignJournal.ValidateForSave(copy, true));
        Assert.Throws<ArgumentOutOfRangeException>(() => copy.AdvanceClock(TimeSpan.FromSeconds(-1), 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => copy.AdvanceClock(TimeSpan.Zero, 7));
        Assert.AreEqual(game.Clock.Position, copy.Clock.Position);
        copy.AdvanceClock(TimeSpan.FromTicks(333333), 3);
        game.AdvanceClock(TimeSpan.FromTicks(999999), 1);
        Assert.AreEqual(game.Clock.Position, copy.Clock.Position);
        game.AdvanceWeek();
        Assert.AreEqual(0, game.Clock.Position);
        CampaignJournal.ValidateForSave(game, true);
    }
}
