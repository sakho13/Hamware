using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using NUnit.Framework;

public class GameSaveTests
{
    private string _slot;

    [Test]
    public void ReleaseBooking_VersionFourteen_PreservesClockButDoesNotGuessReleaseTime()
    {
        // #96 の家計簿・1972。第2週火曜朝に収支入力を公開したデータ。
        const string compressed =
            "H4sIAAAAAAACCvMI9w3mY2Bg4MzILy1OzcjPSdnCDuQyATEjFLPn5aek6hakg9joAKaOCcxj3wLiwvTB+BpQeWQ1TFjUgAFIkNVQ" +
            "z0DPAMxKzSspqsS0NaUTohnkVpj1EF0QHTxP+/ueTVn/tHXp067ZPGj+gdkpBFH0uHHd85m7X/ZscgzwRHeWKFwJxKjnU3a/nLuI" +
            "gx01CE5IovKxBQrn4+b+x80Lnk/ZAPGqAhC/YEbVxwrVxwLVy4yEYWJsUD46kECJHUaGAAZUPjrQICBPa8CEPXyebp+LP3wYoGHB" +
            "iBRWLNBwAZnHDQ0fDYahDWCZjoE1KDUxuQQkxOYHFPIqBvmMKyC/uCS9KDW4MAckw+GWWZSalFicCuJANGggNDAQ0AAON96CxKKS" +
            "vNQi3YLMnPwS7+e5PxihoQqLIUIuFiDBdyDDepD43lAMd0V6UX5pwdazKTJMJLpChARXgNLJP0ZMV2DPEqzEFSGMyDlMA0+Rib+M" +
            "YSBkDDOaMRIvNu1+Pnvd046lQJOezel4tmbhy9ltL1Z0MMF0OOCICHRPsaCbDDQNZGzThsfNKx83TwWZ398PdCbclAAc3kR3I7rX" +
            "WdH4OpAQCI143DTp2ZSdT6e1vN/T8XTj0mdrtzxu7H7c1Pm0rRei5P2eTrhNCXgCGZ/tzPAKhodIHazJGcD0yYHDd+jhxlRaAfMg" +
            "ukdJKQnY8Em64ZHjAmnOSSzNS86AGATMVOUlEDZHZl5yZgrQ8xBeUWpyflkqtKblSElNTMnJzIMUDiwpqUkQVezlqTnJ+blQ4ZLU" +
            "xFwoqygzH5Ik8xILUOKeIzUvHWhOahGHK5QBLeafLV7HCK/IEK0GFjQ+K1psIRf+TEhs3LVMQS5TgC+sbtm8jQnNUiY0S5mwWMoO" +
            "8wxSDcyE19LkYibnYKilL9v7mNEsZUazlBmLpdxIVRvIMk5CPn1VfMxKTdem8lWA/bmGbK99t6d8PVf6ZufpL1r1k3KCQsUAQWSc" +
            "x+gJAAA=";
        WriteFixture(compressed);
        Assert.IsTrue(GameSave.TryRead(_slot, out var game, out _, out var error), error);
        Assert.AreEqual(1, game.Clock.Day);
        Assert.AreEqual(2, game.Releases.Single().Week);
        Assert.IsNull(game.Releases.Single().PublishedAt);
        Assert.IsNull(game.Booking);
        var copy = RoundTrip(game, false);
        Assert.IsNull(copy.Releases.Single().PublishedAt);
        Assert.AreEqual(new Version(1, 0, 0), copy.ProductionVersion);
    }

    [Test]
    public void WorkProgress_VersionThirteen_ConsumesMondayFromSavedPlan()
    {
        // #95 の家計簿・1972。登録APIに16h割り当て、火曜9時に保存。
        const string compressed =
            "H4sIAAAAAAACCvMI9w3mZWBg4MzILy1OzcjPSdnCDuQyImH2vPyUVN2CdBAbHcDUMIF57FtAXJgYjC8AU8yU0gkSB1sABFxoZrmh" +
            "8ZmwmM35uLn/cfOC51M2aIBFJbC4iRWqjwWqlxkJw8TYoPyhDpiwh8/T7XMh4aOBI3wYoGHBiBRWLNBwAZnHPUzCB5Z2GViDUhOT" +
            "S0BCbH5AIa9icAoMyC8uSS9KDS7MAXE53DKLUpMSi1PBoUSqBnC48RYkFpXkpRbpFmTm5Jd4P8/9wQgNVVgMEXKxAAm+AxnWg8T3" +
            "hmK4K9KL8ksLtp5NkWEi0RUiJLgClE7+MWK6Au5ErLkTuYQQetrf92zK+seN657P3P2yZ5NjgCdcnwaelI9shijcjKetS592zX4+" +
            "ZffLuYsYCBnDjGaMxItNu5/PXve0YynQpGdzOp6tWfhydtuLFR1MMB0OeIpBZJNY0E0GmgYytmnD4+aVj5ungszv7wc6E25KAA5v" +
            "orsR3eusaHwdSAiERjxumvRsys6n01re7+l4unHps7VbHjd2P27qfNrWC1Hyfk8n3KYEPIGMz3aQ61hT80qKKnmI1MGanAFMnxw4" +
            "fIcebkylFTAPonuUlJKADZ+kGx45UDXFlpNYmpecATEImKnKSyBsjsy85MwUoOchvKLU5Pyy1KJKCC8lNTElJzMPUjiwpKQmQVSx" +
            "l6fmJOfnQoVLUhNzoayizHxIksxLLECJe47UvHSgOalFHK5QBrSYf7Z4HSO8oEZUvixofFa02EIu/JmQ2LhrmYJcpgBfWN2yeRsT" +
            "mqVMaJYyYbGUHeYZpBqYCa+lycVMzsFQS1+29zGjWcqMZikzFku5kao2kGWchHy6dvPLOMcTDV2il1i2BKWK6H3uf7X37taUfFvv" +
            "2xNdPTclAwBIw3JXLwkAAA==";
        WriteFixture(compressed);
        Assert.IsTrue(GameSave.TryRead(_slot, out var game, out _, out var error), error);
        Assert.AreEqual(1, game.Clock.Day);
        Assert.AreEqual(8, game.Employees[0].SpentHours);
        Assert.AreEqual(8, game.Employees[0].PendingHours);
        Assert.AreEqual(32, game.Employees[1].AvailableHours);
        var copy = RoundTrip(game, false);
        Assert.AreEqual(8, copy.SpentOn(copy.Employees[0], copy.Tasks[0]));
        Assert.AreEqual(24, copy.Employees[0].AvailableHours);
    }

    [Test]
    public void WeekClock_VersionTwelve_StartsMondayAndPreservesProductionAndDraft()
    {
        // #94 の家計簿・1972で第2週に収支入力を公開し、入力補助を下書きに保存。
        const string compressed =
            "H4sIAAAAAAACCvMI9w3mYWBg4MzILy1OzcjPSdnCDuQyATEjFLPn5aek6hakg9joAKaOCcxj3wLiwvTB+BpQeWQ1TFjUQIVYDfUM" +
            "9AzArNS8kqJKZOvAVpVWgJwIsxWiHKKU52l/37Mp65+2Ln3aNZsHzRswq4Qgih43rns+c/fLnk2OAZ7orhGFK4EY9XzK7pdzF3Gw" +
            "o/r8hCQqH1tYcD5u7n/cvOD5lA0QH4LIF8yo+lih+ligepmRMEyMDcpHBxKMqMETwIAeXKhAg4A8rQET9vB5un0u/vBhgIYFI1JY" +
            "sUDDBWQeNzR8NBiGNoDlNQbWoNTE5BKQEJsfUMirGOQzroD84pL0otTgwhyQDIdbZlFqUmJxKogD0aCB0MBAQAM43HgLEotK8lKL" +
            "dAsyc/JLvJ/n/mCEhioshgi5WIAE34EM60Hie0Mx3BXpRfmlBVvPpsgwkegKERJcAUon/xgxXYE9S7ASV4QwIucwDTwlJf4yhoGQ" +
            "Mcxoxki82LT7+ex1TzuWAk16Nqfj2ZqFL2e3vVjRwQTT4YAjItA9xYJuMtA0kLFNGx43r3zcPBVkfn8/0JlwUwJweBPdjeheZ0Xj" +
            "60BCIDTicdOkZ1N2Pp3W8n5Px9ONS5+t3fK4sftxU+fTtl6Ikvd7OuE2JeAJZHy2M8NrFh4idbAmZwDTJwcO36GHG7B+gnkQ3aOk" +
            "lARs+CTd8MhxgTTnJJbmJWdADAJmqvISCJsjMy85MwXoeQivKDU5vywVWsVypKQmpuRk5kEKB5aU1CSIKvby1Jzk/FyocElqYi6U" +
            "VZSZD0mSeYkFKHHPkZqXDjQntYjDFcqAFvPPFq9jhFdkiMYCCxqfFS22kAt/JiQ27lqmIJcpwBdWt2zexoRmKROapUxYLGWHeQap" +
            "BmbCa2lyMZNzMNTSl+19zGiWMqNZyozFUm6kqg1kGSchn3oqfjJ2exHiePKhetb7j2IOv2cKvPl7I6ySPdXNw62MXwUAmW+rmt8J" +
            "AAA=";
        WriteFixture(compressed);
        Assert.IsTrue(GameSave.TryRead(_slot, out var game, out var report, out var error), error);
        Assert.IsFalse(report);
        Assert.AreEqual(2, game.CurrentWeek);
        Assert.AreEqual(0, game.Clock.Position);
        Assert.AreEqual(new Version(1, 0, 0), game.ProductionVersion);
        Assert.AreEqual("ux", game.ReleaseDraft.Single());
        game.AdvanceClock(TimeSpan.FromSeconds(11), 1);
        Assert.IsTrue(RoundTrip(game, false).Clock.IsLunch);
    }

    [Test]
    public void ReleaseHistory_VersionEleven_KeepsBothUnknownAndStartsNumberingOnNextPublication()
    {
        // #93で収支入力・入力補助を一括公開し、月別グラフを下書きに保存。旧形式では公開単位が分からない。
        const string compressed =
            "H4sIAAAAAAACCvMI9w3mZmBg4MzILy1OzcjPSdnCDuSyADEjFLPn5aek6hakg9jogAmqhgnMY98C4sL0wfgaUHlkNUxY1KABRiza" +
            "WKmqDaSENTWvpKiSqbQC3QzW5IzEohJQYJzgQvXxC3FUPrYw4Hzc3P+4ecHzKRsgdmFxKAPMVSxQvcxIGCbGBuWjAwlGVPcGYIQB" +
            "KtAgIE9rwIQ9fJ5un4sInx3cqDpYoSzktMgCxWxQ87ih4VPBMLQBLI8xsAalJiaXgITY/IBCXsWgkOEKyC8uSS9KDS7MAclwuGUW" +
            "pSYlFqeCUxFYQwVCAwMBDeBw4y0AJu681CLdgsyc/BLv57k/GKGhCoshQi4WIMF3IMN6kPjeUAx3RXpRfmnB1rMpMkwkukKEBFeA" +
            "0sk/RkxXYM8SrEipDuYaoaf9fc+mrH/cuO75zN0vezY5BngyIucwDTwlJMwMUbgZT1uXPu2a/XzK7pdzFzEQMoYZzRiJF5t2P5+9" +
            "7mnHUqBJz+Z0PFuz8OXsthcrOphgOhxwRAS6p1jQTQaaBjK2acPj5pWPm6eCzO/vBzoTbkoADm+iuxHd6+jFsA4kBEIjHjdNejZl" +
            "59NpLe/3dDzduPTZ2i2PG7sfN3U+beuFKHm/pxNuUwKIaChtuQ8X4YIHMj7bmeGlPQ9StOB1L7gK4MDhO/RwA9YhMA+ie5SUkoAN" +
            "n6QbHjlQLcWWk1ial5wBMQiYqcpLIGyOzLzkzBSg5yG8otTk/LLUokoILyU1MSUnMw9SOLCkpCZBVLGXp+Yk5+dChUtSE3OhrKLM" +
            "fEiSzEssQIl7jtS8dKA5qUUcrlAGtJh/tngdI7wiQzQSWND4rGixhVz4MyGxcdcyBblMAb6wumXzNiY0S5nQLGXCYik7zDNINTAT" +
            "XkuTi5mcg6GWvmzvY0azlBnNUmYslnIjVW0gyzgJ+XTXR7vQWvklmxuiZwkpPcm37tefcoklJcMsz6Oshe2pliEAVXGkVdcJAAA=";
        WriteFixture(compressed);
        Assert.IsTrue(GameSave.TryRead(_slot, out var game, out _, out var message), message);
        var copy = RoundTrip(game, false);
        Assert.IsNull(copy.ProductionVersion);
        CollectionAssert.AreEqual(new[] { "entry", "ux" }, copy.Releases.Select(r => r.FeatureId));
        Assert.IsTrue(copy.Releases.All(r => r.ProductVersion == null));
        Assert.AreEqual("chart", copy.ReleaseDraft.Single());
        Assert.AreEqual(new Version(1, 0, 0), copy.NextFeatureVersion);
        foreach (var id in copy.Features.Single(f => f.Id == "chart").TaskIds)
        {
            var task = copy.Tasks.Single(t => t.Id == id);
            for (int i = 0; i < 8 && !task.IsCompleted; i++)
            {
                Assert.IsTrue(copy.TryAllocateHours(copy.Employees[0], task, 40));
                TestDecisions.ChooseSmallScope(copy);
                copy.AdvanceWeek();
            }
        }
        Assert.IsTrue(copy.TryRelease("chart", out _));
        var latest = RoundTrip(copy, false);
        Assert.IsTrue(latest.Releases.Take(2).All(r => r.ProductVersion == null));
        Assert.AreEqual(new Version(1, 0, 0), latest.ProductionVersion);
        Assert.IsFalse(latest.ReplayUnversionedFeature(latest.Change.FeatureId));
    }

    [TestCase(false)]
    [TestCase(true)]
    public void ReleaseHistory_TwoReadyFeatures_PreservesOrderAndGroupingAcrossSave(bool together)
    {
        var game = ProductCatalog.Create("household", 1972);
        for (int i = 0; i < 2; i++) Assert.IsTrue(game.TryAllocateHours(game.Employees[i], game.Tasks[i], 40));
        game.AdvanceWeek();
        var ids = new[] { "entry", "ux" };
        Assert.IsTrue(game.TrySetReleaseDraft(ids));
        Assert.IsFalse(game.TryReleaseTogether(ids, out _));
        Assert.IsNull(game.ProductionVersion);
        var ux = game.Tasks.Single(t => t.Id == game.Features.Single(f => f.Id == "ux").TaskIds.Single());
        for (int i = 0; i < 6 && !ux.IsCompleted; i++)
        {
            Assert.IsTrue(game.TryAllocateHours(game.Employees[1], ux, 40));
            game.AdvanceWeek();
        }
        var seed = game.RandomState;
        TestDecisions.ExcludeDate(game);
        var first = new Version(1, 0, 0);
        Assert.IsNull(game.NextMajorVersion);
        Assert.IsFalse(game.TryReleaseTogether(ids, new Version(2, 0, 0), out _));
        Assert.IsTrue(game.TryReleaseTogether(together ? ids : new[] { "entry" }, first, out _));
        if (!together)
        {
            foreach (var invalid in new[] { null, first, new Version(0, 9, 0), new Version(1, 0, 1), new Version(1, 2, 0) })
            {
                Assert.IsFalse(game.TryReleaseTogether(game.ReleaseDraft, invalid, out _));
                Assert.AreEqual(first, game.ProductionVersion);
                Assert.AreEqual("ux", game.ReleaseDraft.Single());
            }
            Assert.IsTrue(game.TryReleaseTogether(game.ReleaseDraft, game.NextMajorVersion, out _));
        }
        Assert.AreEqual(seed, game.RandomState);
        var copy = RoundTrip(game, false);
        copy.AdvanceWeek();
        var saved = RoundTrip(copy, true);
        var rows = saved.LastWeekResult.Releases;
        CollectionAssert.AreEqual(ids, rows.Select(r => r.FeatureId));
        Assert.AreEqual(first, rows[0].ProductVersion);
        Assert.AreEqual(new Version(together ? 1 : 2, 0, 0), rows[1].ProductVersion);
        Assert.AreEqual(new Version(together ? 1 : 2, 1, 0), saved.NextFeatureVersion);
        CollectionAssert.AreEqual(game.Features.Single(f => f.Id == "entry").TaskIds, rows[0].TaskIds);
        Assert.AreEqual(ux.Name, rows[1].TaskNames.Single());
        Assert.IsEmpty(saved.AdvanceWeek().Releases);
    }

    [Test]
    public void ReleaseDraft_VersionTen_RestoresPublishedEntryWithoutDraft()
    {
        // #89 の v10 で家計簿・1972、W2 に収支入力を公開した直後の保存。
        const string compressed =
            "H4sIAAAAAAACCvMI9w3mYmBg4MzILy1OzcjPSdnCDuQyATEjFLPn5aek6hakg9joAKaOCcxj3wLiwvTB+BpQeWQ1TFjUQIVYU/NK" +
            "iiqRLQG5iIMd1doTkqh8bA7hfNzc/7h5wfMpGyDGg8gXzKj6WKH6WKB6mZEwTIwNykcHEighwsgQwIDKRwcaBORpDZiwh8/T7XPx" +
            "hw8DNCwYkcKKBRouIPO4oeGjwTC0ASyhM7AGpSYml4CE2PyAQl7FIJ9xBeQXl6QXpQYX5oBkONwyi1KTEotTQRyIBg2EBgYCGsDh" +
            "xluQWFSSl1qkW5CZk1/i/Tz3ByM0VGExRMjFAiT4DmRYDxLfG4rhrkgvyi8t2Ho2RYaJRFeIkOAKUDr5x4jpCuxZghUp1cFcI/S0" +
            "v+/ZlPWPG9c9n7n7Zc8mxwBPRuQcpoGnmIKZIQo342nr0qdds59P2f1y7iIGQsYwoxkj8WLT7uez1z3tWAo06dmcjmdrFr6c3fZi" +
            "RQcTTIcDjohA9xQLuslA00DGNm143LzycfNUkPn9/UBnwk0JwOFNdDeie50Vja8DCYHQiMdNk55N2fl0Wsv7PR1PNy59tnbL48bu" +
            "x02dT9t6IUre7+mE25SAJ5Dx2c4ML+B5iNTBmpwBTJ8cOHyHHm5MpRUwD6J7lJSSgA2fpBseOVBVypaTWJqXnAExCJipyksgbI7M" +
            "vOTMFKDnIbyi1OT8slRoTceRkpqYkpOZBykcWFJSkyCq2MtTc5Lzc6HCJamJuVBWUWY+JEnmJRagxD1Hal460JzUIg5XKANazD9b" +
            "vI4RXpEhamoWND4rWmwhF/5MSGzctUxBLlOAL6xu2byNCc1SJjRLmbBYyg7zDFINzITX0uRiJudgqKUv2/uY0SxlRrOUGYul3EhV" +
            "G8gyTkI+9TJ4krTsqXut41K++ZdObV3GtCs6QrCm3Iu7ViOKbVPIcwBacB7xXAkAAA==";
        WriteFixture(compressed);
        Assert.IsTrue(GameSave.TryRead(_slot, out var game, out var report, out var message), message);
        Assert.IsFalse(report);
        Assert.IsEmpty(game.ReleaseDraft);
        Assert.AreEqual("entry", game.Releases.Single().FeatureId);
        Assert.AreEqual(2, game.CurrentWeek);
        Assert.IsTrue(game.TrySetReleaseDraft(new[] { "chart" }));
        var copy = RoundTrip(game, false);
        Assert.AreEqual("chart", copy.ReleaseDraft.Single());
        Assert.AreEqual("entry", copy.AdvanceWeek().Releases.Single().FeatureId);
        Assert.IsEmpty(copy.AdvanceWeek().Releases);
    }

    [Test]
    public void ReleaseDraft_RepeatedSaves_KeepLatestOrderAcrossReportAndSingleRelease()
    {
        var game = ProductCatalog.Create("household", 1972);
        var ids = new[] { "chart", "entry" };
        Assert.IsTrue(game.TrySetReleaseDraft(ids));
        ids[0] = "ux";
        Assert.IsFalse(game.TrySetReleaseDraft(new[] { "entry", "entry" }));
        Assert.IsFalse(game.TrySetReleaseDraft(new[] { "invalid" }));
        CollectionAssert.AreEqual(new[] { "chart", "entry" }, RoundTrip(game, false).ReleaseDraft);
        for (int i = 0; i < 2; i++)
        {
            Assert.IsTrue(game.TryAllocateHours(game.Employees[i], game.Tasks[i], 40));
        }
        game.AdvanceWeek();
        CollectionAssert.AreEqual(game.ReleaseDraft, RoundTrip(game, true).ReleaseDraft);
        Assert.IsTrue(game.TrySetReleaseDraft(Array.Empty<string>()));
        Assert.IsEmpty(RoundTrip(game, false).ReleaseDraft);
        Assert.IsTrue(game.TrySetReleaseDraft(new[] { "entry", "chart" }));
        Assert.IsTrue(game.TryRelease("entry", out _));
        Assert.IsFalse(game.TrySetReleaseDraft(new[] { "entry" }));
        Assert.AreEqual("chart", RoundTrip(game, false).ReleaseDraft.Single());
    }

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
            TestDecisions.ChooseSmallScope(game);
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
        TestDecisions.ChooseSmallScope(g);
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

    private void WriteFixture(string compressed)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_slot));
        using (var gz = new System.IO.Compression.GZipStream(new MemoryStream(Convert.FromBase64String(compressed)),
            System.IO.Compression.CompressionMode.Decompress))
        using (var file = File.Create(_slot))
        {
            gz.CopyTo(file);
        }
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
        Assert.AreEqual(game.Clock.Position, copy.Clock.Position);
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
            TestDecisions.ChooseSmallScope(restored);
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

    [TestCase("version")]
    [TestCase("checkpoint")]
    [TestCase("draft-count")]
    [TestCase("draft-id")]
    [TestCase("clock")]
    [TestCase("recruitment")]
    [TestCase("stack")]
    [TestCase("platform")]
    [TestCase("process")]
    [TestCase("billing-start")]
    [TestCase("metrics-start")]
    [TestCase("load-start")]
    [TestCase("overtime")]
    [TestCase("leave")]
    [TestCase("both")]
    [TestCase("overbooked")]
    [TestCase("employee")]
    [TestCase("duplicate")]
    [TestCase("count")]
    public void MalformedJournalIsRejectedEvenWithValidChecksum(string problem)
    {
        var game = ProductCatalog.Create("household");
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks[0], 1));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], game.Tasks[0], 1));
        Assert.IsTrue(game.TrySetReleaseDraft(new[] { "entry" }));
        RoundTrip(game, false);

        var data = File.ReadAllBytes(_slot);
        const int checksumLength = 32;
        const int pairBytes = 16 + 16 + 4;
        // v4では成長開始週の後に技術開始週と長さ付きの初期構成IDが入る。
        int stack = 4 + 4 + 1 + data[8] + 4 + 1 + 4 + 4 + 4;
        // v20は初期構成IDの直後に長さ付きの実行基盤IDを追加。
        int platform = stack + 1 + data[stack];
        int changeStart = platform + 1 + data[platform];
        Assert.AreEqual("aws-ec2", System.Text.Encoding.UTF8.GetString(data, platform + 1, data[platform]));
        // v5は変更開始週と当週の決定ビットを追加。
        // v6は営業の決定ビットを追加。
        // v7はAIプランIDを1バイト追加。
        // v8は変更開始週の直後に開発方式を1バイト追加。
        // v10は割当件数の直前に在籍順の残業枠・休暇を各1バイト追加。
        int loadStart = changeStart + 4 + 1 + 1 + 1;
        Assert.AreEqual(1, BitConverter.ToInt32(data, loadStart)); // v22の負荷計算開始週
        int metricsStart = loadStart + sizeof(int);
        Assert.AreEqual(1, BitConverter.ToInt32(data, metricsStart));
        int billingStart = metricsStart + sizeof(int);
        Assert.AreEqual(1, BitConverter.ToInt32(data, billingStart));
        int schedule = billingStart + sizeof(int) + 1 + 4 + 4 + 2 + 2;
        int pair = schedule + 2 * game.Employees.Count + 4;
        int draft = pair + pairBytes * 2;
        Assert.AreEqual("entry", System.Text.Encoding.UTF8.GetString(data, draft + 5, data[draft + 4]));
        int clock = draft + 5 + data[draft + 4];
        switch (problem)
        {
            case "billing-start": data[billingStart] = 0; break;
            case "metrics-start": data[metricsStart] = 0; break;
            case "load-start": data[loadStart] = 0; break;
            case "overtime": data[schedule] = 9; break;
            case "leave": data[schedule + 1] = 41; break;
            case "both": data[schedule] = data[schedule + 1] = 1; break;
            case "overbooked": data[schedule + 1] = 40; break;
            case "version": data[4]++; break;
            case "process": data[changeStart + 4] = 255; break;
            case "platform": data[platform + 1] = 0; break;
            case "stack": data[stack + 1] = 0; break;
            case "recruitment": data[data.Length - checksumLength - 1] ^= 1; break;
            case "draft-count": data[draft] = 255; break;
            case "draft-id": data[draft + 5] = 0; break;
            case "clock": BitConverter.GetBytes(WeekClock.End + 1).CopyTo(data, clock); break;
            case "checkpoint": data[clock + sizeof(long) + 1 + 2 + game.Employees.Count + 1] ^= 1; break;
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
