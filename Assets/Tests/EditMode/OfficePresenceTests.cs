using System;
using System.Linq;
using NUnit.Framework;

public class OfficePresenceTests
{
    private static GameSimulation Create() => ProductCatalog.Create("household", 1972);
    private static GameSimulation Reload(GameSimulation game) =>
        CampaignJournal.Restore(CampaignJournal.ValidateForSave(game, false), out _);

    private static void Minutes(GameSimulation game, int minutes, int speed = 1) =>
        game.AdvanceClock(TimeSpan.FromTicks((minutes * TimeSpan.TicksPerSecond + 18 * speed - 1) / (18 * speed)), speed);

    [TestCase(1)]
    [TestCase(3)]
    [TestCase(10)]
    public void Sales_SharesDayWithCode_ReturnsAfterLunchWithoutSpendingBreak(int speed)
    {
        var g = Create();
        var e = g.Employees[0];
        var id = g.Deals[0].Id;
        Assert.IsTrue(g.TrySetSalesHours(e, id, 4, out _));
        Assert.IsTrue(g.TryAllocateHours(e, g.Tasks[0], 1));
        var random = g.RandomState;
        Assert.AreEqual(OfficeStatus.AtDesk, g.PresenceOf(e).Status);
        Minutes(g, 60, speed);
        Assert.AreEqual(OfficeStatus.Sales, g.PresenceOf(e).Status);
        Assert.AreEqual(15, g.PresenceOf(e).ReturnHour);
        Assert.IsFalse(g.PresenceOf(e).DirectHome);
        Assert.AreEqual(OfficeStatus.AtDesk, g.PresenceOf(g.Employees[1]).Status);
        Minutes(g, 120, speed);
        var progress = g.SalesProgressThisWeek(id);
        g = Reload(g);
        e = g.Employees[0];
        Assert.IsTrue(g.Clock.IsLunch);
        Assert.AreEqual(OfficeStatus.Sales, g.PresenceOf(e).Status);
        Assert.AreEqual(OfficeStatus.Lunch, g.PresenceOf(g.Employees[1]).Status);
        Assert.AreEqual(15, g.PresenceOf(e).ReturnHour);
        Minutes(g, 60, speed);
        Assert.AreEqual(3, e.SpentHours);
        Assert.AreEqual(progress, g.SalesProgressThisWeek(id));
        Assert.AreEqual(0, e.Schedule.LeaveHours);
        Assert.AreEqual(15, g.PresenceOf(e).ReturnHour);
        Minutes(g, 120, speed);
        Assert.AreEqual(OfficeStatus.AtDesk, g.PresenceOf(e).Status);
        Assert.AreEqual(5, e.SpentHours);
        Assert.AreEqual(0, e.Fatigue);
        Assert.AreEqual(random, g.RandomState);
        var control = Create();
        Assert.IsTrue(control.TryAllocateHours(control.Employees[0], control.Tasks[0], 1));
        Assert.IsTrue(control.TrySetSalesHours(control.Employees[0], id, 4, out _));
        g.SkipToNextStop();
        Assert.AreEqual(OfficeStatus.Finished, g.PresenceOf(e).Status);
        g.AdvanceWeek();
        control.AdvanceWeek();
        CollectionAssert.AreEqual(CampaignJournal.ValidateForSave(control, true), CampaignJournal.ValidateForSave(g, true));
    }

    [Test]
    public void Lunch_LastHourRatherThanSalesTotalDeterminesPresence()
    {
        var g = Create();
        var e = g.Employees[0];
        var id = g.Deals[0].Id;
        Assert.IsTrue(g.TrySetSalesHours(e, id, 4, out _));
        Minutes(g, 120);
        Assert.IsTrue(g.TrySetPendingHours(e, g.Tasks[0], 1, out _));
        Minutes(g, 60);
        var copy = Reload(g);
        Assert.AreEqual(OfficeStatus.Lunch, copy.PresenceOf(copy.Employees[0]).Status);
        Minutes(copy, 60);
        Assert.AreEqual(OfficeStatus.Sales, copy.PresenceOf(copy.Employees[0]).Status);
        Assert.AreEqual(15, copy.PresenceOf(copy.Employees[0]).ReturnHour);
        Assert.IsFalse(g.RestoreMorningSales(2));
    }

    [Test]
    public void Lunch_EndsAtNoonOrCancelledDuringBreak_ReturnsBeforeAfternoon()
    {
        var g = Create();
        var e = g.Employees[0];
        var id = g.Deals[0].Id;
        Assert.IsTrue(g.TrySetSalesHours(e, id, 3, out _));
        Assert.AreEqual(12, g.PresenceOf(e).ReturnHour);
        Minutes(g, 180);
        Assert.AreEqual(OfficeStatus.Lunch, g.PresenceOf(e).Status);
        Assert.IsTrue(g.TrySetSalesHours(e, id, 2, out _));
        Assert.AreEqual(OfficeStatus.Sales, g.PresenceOf(e).Status);
        Assert.IsTrue(g.TrySetSalesHours(e, id, 0, out _));
        Assert.AreEqual(OfficeStatus.Lunch, g.PresenceOf(e).Status);
        Assert.AreEqual(3, e.SpentHours);
    }

    [Test]
    public void Office_LeaveAndActualOvertime_AreIndividual()
    {
        var g = Create();
        var a = g.Employees[0];
        var b = g.Employees[1];
        Assert.IsTrue(g.TrySetSchedule(a, 8, 0, out _));
        Assert.IsTrue(g.TrySetSchedule(b, 0, 40, out _));
        Assert.AreEqual(OfficeStatus.Leave, g.PresenceOf(b).Status);
        Assert.IsTrue(g.TrySetSalesHours(a, g.Deals[0].Id, 41, out _));
        Assert.IsTrue(g.PresenceOf(a).DirectHome);
        Assert.AreEqual(19, g.PresenceOf(a).ReturnHour);
        Minutes(g, 540);
        Assert.AreEqual(18, g.Clock.Hour);
        Assert.AreEqual(OfficeStatus.Sales, g.PresenceOf(a).Status);
        Assert.AreEqual(OfficeStatus.Leave, g.PresenceOf(b).Status);
        Minutes(g, 60);
        Assert.AreEqual(1, g.Clock.Day);
        Assert.AreEqual(18, g.PresenceOf(a).ReturnHour);
        Assert.AreEqual(9, a.SpentHours);
        Assert.AreEqual(0, b.SpentHours);
    }

    [Test]
    public void Office_EndsAtOwnClose_AndConsecutiveSalesUseOneOuting()
    {
        var g = Create();
        var a = g.Employees[0];
        var b = g.Employees[1];
        Assert.IsTrue(g.TrySetSchedule(a, 2, 0, out _));
        Assert.IsTrue(g.TryAllocateHours(a, g.Tasks[0], 42));
        Assert.IsTrue(g.TrySetSalesHours(b, g.Deals[0].Id, 1, out _));
        Assert.IsTrue(g.TrySetSalesHours(b, g.Deals[1].Id, 3, out _));
        Assert.AreEqual(14, g.PresenceOf(b).ReturnHour);
        Minutes(g, 540);
        Assert.AreEqual(OfficeStatus.AtDesk, g.PresenceOf(a).Status);
        Assert.AreEqual(OfficeStatus.Finished, g.PresenceOf(b).Status);
        Minutes(g, 120);
        Assert.AreEqual(OfficeStatus.AtDesk, g.PresenceOf(b).Status);
    }

    [Test]
    public void Version17_LunchDuringSales_UsesExistingWorkAndPlannedSales()
    {
        // v17 実データ。月曜9時から5時間の営業を割り当てて正午に保存。
        var game = CampaignJournal.Restore(Convert.FromBase64String(
            "SFdNUxEAAAAJaG91c2Vob2xktAcAAAABAAAAAQAAAAEAAAAHbm9kZS1wZwEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAEAAAAB" +
            "AAAAAgAAAAAAB7QAAAABAQAAAAYAAAAAAAe0AAAAAQUAAAAAAAAAANJJawAAAAAAAwAAALQHAAAAAAAACgAAAAAAAAAAAAAA" +
            "AAAAAEYAAAAAAAAAAAAAAAAAAAACAAAAAQAAAAIAAAAAAAe0AAAAAQnjg4/jg6DnlLAoAAAAAAAjAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAUAAAABAAAABAAAAAIAAAADAAAAAwAAAAMAAAAEAAAAAgAAAAYAAAADAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAgAAAAIAAAAAAAe0AAAAAQnjg4/jg6Dlt50oAAAAAAAlAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAUAAAAAAAAABAAAAAEAAAABAAAABAAAAAQAAAAGAAAAAgAAAAsAAAADAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAB25vZGUtcGcABVJlYWN0AAAAAAZOb2RlSnMAAAAAClBvc3RncmVTcWwAAAAACEZp" +
            "cmViYXNlAAAAAAVSZWFjdAAAAAAGTm9kZUpzAAAAAApQb3N0Z3JlU3FsAAAAAAhGaXJlYmFzZQAAAAAAAgAAAA1wYXJ0bmVy" +
            "LXBpbG90S+dt+AEAAAAGAAAAAAAHtAAAAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAABAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAIwAAAAAAAAAAAAAAEsAAABLAAAADXBhcnRuZXItZ3JvdXC1zWQc" +
            "AgAAAAYAAAAAAAe0AAAAAQAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAFAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAADAAAA/gEAAAAAAAAAAAAASwAAAEsAAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAAABQAAAAEA" +
            "AAABAAAAAAAHtAAAAAES5Y+O5pSv44Gu55m76YyyQVBJAQAAAAAAAAAAKAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAgAAAAEA" +
            "AAAAAAe0AAAAARXlj47mlK/jga7lhaXlipvnlLvpnaIAAAAAAAAAAAAoAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAADAAAAAQAA" +
            "AAAAB7QAAAABGOiyu+ebruWIpeOBruaciOasoembhuioiAIAAAAAAAAAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAQAAAAEAAAAB" +
            "AAAAAAAHtAAAAAEEAAAAAQAAAAAAB7QAAAABGOaciOWIpeOCsOODqeODleOBruaPj+eUuwAAAAAAAAAAAFAAAAAAAAAAAAAA" +
            "AAAAAAAAAAAAAgAAAAMAAAABAAAAAAAHtAAAAAECAAAAAQAAAAAAB7QAAAABBQAAAAEAAAAAAAe0AAAAASzlhaXliptVWOOC" +
            "kuaUueWWhO+8iOWxpeattOOBi+OCieWGjeWFpeWKm++8iQAAAAAAAAAAAGAAAAAAAAAAAAAAAAAAAAAAAAAAAgAAAAEAAAAB" +
            "AAAAAAAHtAAAAAECAAAAAQAAAAAAB7QAAAABAwAAAAVlbnRyeQwAAAACAAAAAQAAAAEAAAAAAAe0AAAAAQIAAAABAAAAAAAH" +
            "tAAAAAEFY2hhcnQIAAAAAgAAAAMAAAABAAAAAAAHtAAAAAEEAAAAAQAAAAAAB7QAAAABAnV4BQAAAAEAAAAFAAAAAQAAAAAA" +
            "B7QAAAABAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAGAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAEYAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAKAAAABmxhdW5jaAAAAAAABmdyb3d0aAAAAAAACGluY2lkZW50" +
            "AAAAAAAIcmVjb3ZlcnkAAAAAAAhkZWFkbGluZQAAAAAABGRlYnQAAAAAAAd3ZWxjb21lAAAAAAAEdGVhbQAAAAAABHRyaW8A" +
            "AAAAAANuYXAAAAAAAAIAAAADAAAACGVuZ2luZWVyCEVuZ2luZWVyCeODj+ODoOajrgEAAAADAAAAAAAHtAAAAAEBAAAABAAA" +
            "AAAAB7QAAAABAQAAAAUAAAAAAAe0AAAAAQMAAAAAAAAABAAAAAEAAAACAAAABAAAAAEAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" +
            "AAAAAAAAAnBtAlBNCeODj+ODoOWztgIAAAADAAAAAAAHtAAAAAECAAAABAAAAAAAB7QAAAABAgAAAAUAAAAAAAe0AAAAAQMA" +
            "AAAHAAAAAwAAAAgAAAACAAAABgAAAAIAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAmNzAkNTCeODj+ODoOmHjgMAAAAD" +
            "AAAAAAAHtAAAAAEDAAAABAAAAAAAB7QAAAABAwAAAAUAAAAAAAe0AAAAAQMAAAALAAAABAAAAAQAAAACAAAACQAAAAEAAAAA" +
            "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"), out _);
        var copy = Reload(game);
        Assert.AreEqual(3, copy.Employees[0].SpentHours);
        Assert.AreEqual(OfficeStatus.Sales, copy.PresenceOf(copy.Employees[0]).Status);
        Assert.AreEqual(15, copy.PresenceOf(copy.Employees[0]).ReturnHour);
    }
}
