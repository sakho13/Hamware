using System;
using NUnit.Framework;

public class StudioDaylightTests
{
    private static void Pass(GameSimulation game, int minutes, int speed)
    {
        long ticks = (minutes * TimeSpan.TicksPerSecond + 18 * speed - 1) / (18 * speed);
        game.AdvanceClock(TimeSpan.FromTicks(ticks), speed);
    }

    [TestCase(1)]
    [TestCase(3)]
    [TestCase(10)]
    public void Daylight_MatchesDisplayedMinute_WithoutConsumingTime(int speed)
    {
        var game = ProductCatalog.Create("household", 1972);
        var random = game.RandomState;
        var morning = new StudioDaylight(game.Clock);
        Assert.AreEqual(270, morning.HourDegrees);
        Assert.AreEqual(0, morning.MinuteDegrees);
        Assert.AreEqual(0, morning.Sunset);
        Pass(game, 210, speed);
        var lunch = new StudioDaylight(game.Clock);
        Assert.AreEqual(15, lunch.HourDegrees);
        Assert.AreEqual(180, lunch.MinuteDegrees);
        Assert.Greater(lunch.Elevation, morning.Elevation);
        Pass(game, 270, speed);
        var west = new StudioDaylight(game.Clock);
        Assert.AreEqual(1, west.Sunset);
        Assert.AreEqual(0, west.Night);
        Assert.Less(west.Elevation, morning.Elevation);
        Pass(game, 30, speed);
        var dusk = new StudioDaylight(game.Clock);
        Assert.AreEqual(.5f, dusk.Night, .001f);
        Assert.AreEqual(.5f, dusk.Sunset, .001f);
        Assert.AreEqual(165, dusk.HourDegrees);
        Pass(game, 30, speed);
        Assert.AreEqual(0, new StudioDaylight(game.Clock).Day);
        Assert.AreEqual(random, game.RandomState);
        Assert.AreEqual(0, game.Employees[0].SpentHours);
    }

    [Test]
    public void Daylight_OvertimeAndWeekend_AreDarkUntilNextMorning()
    {
        var game = ProductCatalog.Create("household", 1972);
        var e = game.Employees[0];
        Assert.IsTrue(game.TrySetSchedule(e, 2, 0, out _));
        Assert.IsTrue(game.TryAllocateHours(e, game.Tasks[0], 42));
        Pass(game, 585, 1);
        var light = new StudioDaylight(game.Clock);
        Assert.AreEqual(1, light.Night);
        Assert.AreEqual(0, light.Sunset);
        Assert.AreEqual(202.5f, light.HourDegrees);
        Assert.AreEqual(270, light.MinuteDegrees);
        Assert.AreEqual(8, e.SpentHours);
        Assert.AreEqual(ClockStop.WeekEnd, game.SkipToNextStop());
        Assert.AreEqual(1, new StudioDaylight(game.Clock).Night);
        game.AdvanceWeek();
        Assert.AreEqual(0, new StudioDaylight(game.Clock).Night);
    }
}
