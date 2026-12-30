using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;

internal static class CsvTestPlay
{
    public static void ChooseUtf8(GameSimulation game)
    {
        if (game.NextStop != ClockStop.Development) return;
        Assert.AreEqual(ClockStop.Development, game.SkipToNextStop());
        Assert.IsTrue(game.TryResolveCsv(game.CsvEvent, CsvChoice.Utf8Only));
    }
}

public sealed class CsvDiscoveryTests
{
    private static GameSimulation Reopen(GameSimulation game) =>
        CampaignJournal.Restore(CampaignJournal.ValidateForSave(game, false), out _);

    [Test]
    public void SmallTicksAndSkip_MatchJournalAndRandomAfterEarlyReservation()
    {
        byte[] baseline = null;
        foreach (int speed in new[] { 0, 1, 3, 10 })
        {
            var game = ProductCatalog.Create("business", 1972);
            Assert.IsTrue(game.TrySetReleaseDraft(new[] { "csv" }));
            Assert.IsTrue(game.TryBookRelease(1, 0, 11, game.NextFeatureVersion, out _));
            Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks[0], 20));
            ClockStop Next()
            {
                if (speed == 0) return game.SkipToNextStop();
                for (int i = 0; i < 1000; i++)
                {
                    var stop = game.AdvanceClock(TimeSpan.FromMilliseconds(217), speed);
                    if (stop != ClockStop.None) return stop;
                }
                Assert.Fail("次の判断まで進まなかった");
                return ClockStop.None;
            }
            Assert.AreEqual(ClockStop.Release, Next());
            Assert.IsTrue(game.TryCancelBooking(game.Booking));
            game = Reopen(game);
            Assert.AreEqual(ClockStop.Development, Next());
            Assert.AreEqual(18, game.Clock.Hour);
            Assert.IsTrue(game.TryResolveCsv(game.CsvEvent, CsvChoice.Library));
            Assert.AreEqual(ClockStop.WeekEnd, Next());
            game.AdvanceWeek();
            var journal = CampaignJournal.ValidateForSave(game, true);
            if (baseline == null) baseline = journal;
            else CollectionAssert.AreEqual(baseline, journal);
        }
    }

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(3)]
    [TestCase(10)]
    public void SameStop_EvenAcrossLunch_RestoresOnlyOneDecision(int speed)
    {
        var game = ProductCatalog.Create("business", 1972);
        Assert.IsTrue(game.TryAddImprovement(TaskType.Testing, out _));
        foreach (var e in game.Employees)
            Assert.IsTrue(game.TryAllocateHours(e, game.Tasks[0], 20));
        Assert.Throws<InvalidOperationException>(() => game.AdvanceWeek());
        var stop = speed == 0 ? game.SkipToNextStop() : game.AdvanceClock(TimeSpan.FromSeconds(240), speed);
        Assert.AreEqual(ClockStop.Development, stop);
        Assert.AreEqual(0, game.Clock.Day);
        Assert.AreEqual(14, game.Clock.Hour);
        Assert.AreEqual(0, game.Clock.Minute);
        foreach (var e in game.Employees) Assert.AreEqual(4, game.SpentOn(e, game.Tasks[0]));
        var old = game.CsvEvent;
        Assert.AreEqual(game.Employees[1].Id, old.ReporterId);
        game = Reopen(game);
        Assert.IsTrue(game.CsvPending);
        Assert.AreEqual(ClockStop.Development, game.SkipToNextStop());
        Assert.AreEqual(14, game.Clock.Hour);
        Assert.Throws<InvalidOperationException>(() => game.AdvanceWeek());
        Assert.IsFalse(game.TryResolveCsv(old, CsvChoice.Library));
        var current = game.CsvEvent;
        Assert.IsFalse(game.TryResolveCsv(current, (CsvChoice)99));
        Assert.IsFalse(game.TryResolveCsv(current, CsvChoice.Pending));
        Assert.IsTrue(game.TryResolveCsv(current, CsvChoice.Detect));
        Assert.IsFalse(game.TryResolveCsv(current, CsvChoice.Library));
        Assert.IsTrue(game.TryAddImprovement(TaskType.Architecture, out _));
        var restored = Reopen(game);
        CollectionAssert.AreEqual(game.Tasks.Select(t => t.Id), restored.Tasks.Select(t => t.Id));
        Assert.AreEqual(ClockStop.WeekEnd, restored.SkipToNextStop());
        Assert.AreEqual(CsvChoice.Detect, restored.AdvanceWeek().CsvEvent.Choice);
        Assert.AreEqual(CsvChoice.Detect, Reopen(restored).LastWeekResult.CsvEvent.Choice);
    }

    [TestCase(CsvChoice.Utf8Only, 0, 0, 0, 1)]
    [TestCase(CsvChoice.Library, 8, 2, 0, 2)]
    [TestCase(CsvChoice.Detect, 16, 0, 2, 2)]
    public void ExtraWork_RequiresManualPlan_AndAppliesEffectOnce(CsvChoice choice, int size,
        int debt, int quality, int benefit)
    {
        var game = ProductCatalog.Create("business", 1972);
        for (int i = 0; i < 2; ++i)
            Assert.IsTrue(game.TryAllocateHours(game.Employees[i], game.Tasks[i], 40));
        Assert.AreEqual(ClockStop.Development, game.SkipToNextStop());
        Assert.AreEqual(18, game.Clock.Hour);
        Assert.AreEqual(8, game.SpentOn(game.Employees[0], game.Tasks[0]));
        Assert.IsTrue(game.TryResolveCsv(game.CsvEvent, choice));
        Assert.AreEqual(80, game.AllocatedHours);
        var report = game.AdvanceWeek();
        Assert.AreEqual(choice, report.CsvEvent.Choice);
        game = Reopen(game);
        if (size > 0)
        {
            var task = game.Tasks.Single(t => t.Id == report.CsvEvent.ExtraTaskId);
            Assert.AreEqual(size, task.RequiredProgressHours);
            Assert.AreEqual(0, task.CompletedProgressHours);
            Assert.IsFalse(game.CanRelease("csv", out _));
            Assert.IsTrue(game.TryAllocateHours(game.Employees[0], task, 32));
            var result = game.AdvanceWeek();
            Assert.IsNull(result.CsvEvent);
            Assert.AreEqual(debt, result.Tasks.Single().TechnicalDebtChange);
            Assert.AreEqual(quality, result.Tasks.Single().QualityChange);
        }
        else Assert.IsFalse(game.Tasks.Any(t => t is CsvSupportTask));
        Assert.IsTrue(game.TryRelease("csv", out var why), why);
        Assert.AreEqual(benefit, Reopen(game).Releases.Single().Benefit);
        Assert.IsNull(game.AdvanceWeek().CsvEvent);
    }

    [Test]
    public void Friday_Close_DiscoveryBeforeReservationBeforeWeekEnd()
    {
        var game = ProductCatalog.Create("business", 1972);
        Assert.IsTrue(game.TrySetReleaseDraft(new[] { "csv" }));
        Assert.IsTrue(game.TryBookRelease(1, 4, 18, game.NextFeatureVersion, out _));
        Assert.AreEqual(ClockStop.None, game.AdvanceClock(TimeSpan.FromSeconds(120), 1));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks[0], 8));
        Assert.AreEqual(ClockStop.Development, game.SkipToNextStop());
        Assert.IsTrue(game.Clock.IsWeekEnd);
        game = Reopen(game);
        Assert.IsFalse(game.TryCancelBooking(game.Booking));
        Assert.IsTrue(game.TryResolveCsv(game.CsvEvent, CsvChoice.Library));
        game = Reopen(game);
        Assert.AreEqual(ClockStop.Release, game.NextStop);
        Assert.IsFalse(game.TryPublishBooking(game.Booking, out var reason));
        StringAssert.Contains("公開対象", reason);
        Assert.IsTrue(game.TryCancelBooking(game.Booking));
        Assert.AreEqual(ClockStop.WeekEnd, game.SkipToNextStop());
        Assert.AreEqual(8, game.AdvanceWeek().WorkedHours);
        Assert.AreEqual(0, game.Tasks.Last().CompletedProgressHours);
    }

    [Test]
    public void PlanChange_PreservesRealHoursAcrossWeeks()
    {
        var game = ProductCatalog.Create("business");
        var employee = game.Employees[0];
        Assert.IsTrue(game.TryAllocateHours(employee, game.Tasks[0], 12));
        Assert.AreEqual(ClockStop.None, game.AdvanceClock(TimeSpan.FromSeconds(11), 1));
        Assert.IsTrue(game.TrySetPendingHours(employee, game.Tasks[0], 0, out _));
        Assert.AreEqual(ClockStop.WeekEnd, game.SkipToNextStop());
        Assert.AreEqual(3, game.AdvanceWeek().WorkedHours);
        game = Reopen(game);
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks[0], 10));
        Assert.AreEqual(ClockStop.Development, game.SkipToNextStop());
        Assert.AreEqual(15, game.Clock.Hour);
        Assert.AreEqual(5, game.SpentOn(game.Employees[0], game.Tasks[0]));
    }

    // v15 (#98)、業務サービス・seed 1972、APIだけに3hまたは10h割り当てて週を確定した保存データ。
    [TestCase(3, Before)]
    [TestCase(10, After)]
    public void Version15_DoesNotReplayPastDiscoveries(int hours, string fixture)
    {
        using var source = new MemoryStream(Convert.FromBase64String(fixture));
        using var gzip = new GZipStream(source, CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        gzip.CopyTo(bytes);
        var game = Reopen(CampaignJournal.Restore(bytes.ToArray(), out _));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks[0], 12));
        Assert.AreEqual(hours < 8 ? ClockStop.Development : ClockStop.WeekEnd, game.SkipToNextStop());
        Assert.AreEqual(2, game.Features[0].Benefit);
        Assert.AreEqual(hours < 8, game.CsvPending);
    }

    private const string Before =
        "H4sIAAAAAAACCtVVzW7TQBC21z9JC6gcqIQED9BLJR6hqKICoqKISHB27FWw5NjGdlpxbFeIHipaiYofQVXUUBEkGqoS4NDC" +
        "G/AUq8TJG3BC+Gc3dTeuTQ4cGGmlnVnPNzPfemdu3l+sTHEcV6w2XN2ErtspBBoIFk9WwbQ0OGvXwj0r9BsQaYVOqFIb1QXu" +
        "LyWKHMgUYy8xOkgJOoHRBkZv/a2Dmcg6k4IvET+R+AqJRW0y0VmZZsqWR2g4LULO+b8WkM5P99t2Nj8c4YJPcCWSM5HwA7j/" +
        "X+hPzUl3oaJ6oUm+E5huu+HNTZYt16s5sPLQCE+KC7oDq4oLI5ZYBy7HIeLrgq04ngmdWVs3LK/k13/xhE16Q3kZXxyjuhBs" +
        "nXlBpWQWNcdq2F9+alfBmFlcGiOLkMnf/GgW6U9CTvx1NJvz85V73Y3n/R/H18u3hh7XgjUHN/0T34lTfYF6T8euGL3A6CNG" +
        "zzDaw+iYS8KclXYS5vIAtfzvh921PbzS7rU+DF5t9lv7/dYafS9cOaMzJpFERr8So2G0glffY4Tw6qcgRLe9028+5vPA2TQl" +
        "tnr/dbO3c4TRPl49CGD7rZeD9UOQB8vmKLM5M7C9d2/8zq6/dTTY3h0CzWV0pKyco26sukuAGUH0fMTfsQwYvViQwghbiqQ0" +
        "NN2jk0PKKXScbiJnHS5knE2GzobSMNUHMVDwMJe9eF/UTVXXoOnFmgNVawk6j2JNg4pmBPM6btgarMZfFZahoVp1YvagUic7" +
        "R7fin9tU7OF1hIQVoVkLcKBTvEE2ZFT0mm1+OMhOJrvI6FLKpBcTA1rM4xLYdVBepPPp81fABAVMUJAStECLSUzxzCkFVBfM" +
        "V0jQwZOnAhNUYIIKKUHPJcYjIE0os9I/HVccDGsJAAA=";

    private const string After =
        "H4sIAAAAAAACCtVVzW7TQBC2N7GTBlA5FAkJHqCXSjwCqCKCRkWBSHB27FWw5NjGdlpxo1kheqgoEhU/gqqooSJINFQlwKGF" +
        "N+Ah0Cpx8gacEP7ZTd2Na5MDB0ZaaWd255uf3Zm5dmexMs1xXL7asFUd2nY353HAWzxZOd1Q4JxZ8/cs0Tsg4HJdn6Uyyhe4" +
        "v6TAskfTjLzE8CDG6BRG6xi9cTf2ZgPpbAy+QPSyRDcTWVQmEp6lIhP2zFgajlMh5fxfE4jPT+/rZnJ+OJILPpKrLDnLkvwA" +
        "7v8n+qk54RaUZMcXiTc80YLtv1yhbNhOzYKVe5p/ki+qFqxKNgyyxCpwKQpBvs6YkuXo0JozVc1wSm79F0+ySV8ozeOzE0Tn" +
        "g60xFVSKelGzjIb5+YdyEUzoxcwEXvh19Jsf9yK+JMTIr6PenJ6v3O6tPxt8P7xSvj7SuOStBzd/Zo7qdOpYX6Da50JVjJ5j" +
        "9AGjpxjtYHTIRWFOcjsKc36I2u63/d7qDl7p9Nvvhy+fDNq7g/YqrReunNAZo0hZhr8QomG0gpvvMEK4+dEz0etsDVoP+TRw" +
        "1k2Bjd591epvHWC0i5t7Huyg/WK4tg/SYFkfRdZnBrb/9rXb3XY3Doab2yOgywkdKcnnoBvL9hJgRhA9H9O3DA3amUg/T0q3" +
        "IDUU1aGTQ0gJdJJuIiYdFhPO/GYjalJDl++GQF5hLjvhPq/qsqpA3Qk5C8rGErTuh5wCJUXz5nXYsBVYDW/llqEmG3UidqBU" +
        "JztLNcLPrUvm6Dn8hOWhXvNwoJW/SjZkVPRbHX40DI8me5bhBeb5ogMEHPtPJ00qsw7Ki3Q+ffoCGKOAMQpijOZoMJEpnjil" +
        "gGyD+QoxOnz0OMMYzTBGMzFGT0XGIyBNKDHSP47vUnRrCQAA";
}
