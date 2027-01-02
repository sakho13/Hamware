using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;

public sealed class ServiceLoadTests
{
    private static Deployment Plan(HostingPlatform platform, int api = 1, bool boost = false,
        bool optimized = false, bool redis = false)
    {
        Assert.IsTrue(Deployment.TryCreate(platform, platform.Stack, redis, api, boost, optimized,
            out var result, out var reason), reason);
        return result;
    }

    private static GameSimulation Copy(GameSimulation game) =>
        CampaignJournal.Restore(CampaignJournal.ValidateForSave(game, false), out _);

    [TestCase(0, false, false)]
    [TestCase(383, false, false)]
    [TestCase(384, true, false)]
    [TestCase(479, true, false)]
    [TestCase(480, false, true)]
    [TestCase(481, false, true)]
    public void Load_BoundariesUseUnroundedDemand(int users, bool warning, bool overloaded)
    {
        var load = new ServiceLoad(Plan(HostingPlatform.Ec2), users, 0, 1, 0, null);
        Assert.AreEqual(warning, load.Database.Warning);
        Assert.AreEqual(overloaded, load.Database.Overloaded);
        Assert.AreEqual(users, load.Database.Demand);
        Assert.IsFalse(load.Api.Overloaded);
    }

    [Test]
    public void Load_ChangesOnlyAffectIntendedResources()
    {
        var ecs = HostingPlatform.Fargate;
        ServiceLoad Forecast(Deployment plan) => new ServiceLoad(plan, 300, 500, 1, 0, null);
        var basic = Forecast(Plan(ecs));
        var second = Forecast(Plan(ecs, 2));
        Assert.AreEqual(100m, basic.Api.Percent);
        Assert.AreEqual(50m, second.Api.Percent);
        Assert.AreEqual(100m, second.Database.Percent);
        Assert.IsTrue(second.Overloaded);
        var boost = Forecast(Plan(ecs, boost: true));
        Assert.AreEqual(1200, boost.Database.Capacity);
        Assert.AreEqual(basic.Api.Percent, boost.Api.Percent);
        Assert.AreEqual(70m, Forecast(Plan(ecs, optimized: true)).Database.Percent);
        Assert.AreEqual(76m, Forecast(Plan(ecs, redis: true)).Database.Percent);
        Assert.AreEqual(53.2m, Forecast(Plan(ecs, optimized: true, redis: true)).Database.Percent);
        Assert.AreEqual(0m, new ServiceLoad(Plan(ecs), 300, 0, 0, 0, null).Api.Percent);
        var chart = new ServiceLoad(Plan(ecs), 800, 0, 2, 1, null);
        Assert.AreEqual(110m, chart.Api.Percent);
        Assert.AreEqual(145m, chart.Database.Percent);
    }

    [Test]
    public void Load_TwoWeeksPenalizeOnceAndRecoveryResetsStreak()
    {
        var ec2 = Plan(HostingPlatform.Ec2);
        var first = new ServiceLoad(ec2, 0, 600, 1, 0, null);
        var second = new ServiceLoad(ec2, 0, 600, 1, 0, first);
        Assert.AreEqual(0, first.SatisfactionPenalty(false));
        Assert.AreEqual(2, second.SatisfactionPenalty(false));
        Assert.AreEqual(0, second.SatisfactionPenalty(true));
        var recovered = new ServiceLoad(Plan(HostingPlatform.Fargate), 0, 600, 1, 0, second);
        Assert.IsTrue(recovered.Recovered);
        Assert.AreEqual(0, recovered.Database.OverloadWeeks);
        Assert.AreEqual(0, new ServiceLoad(ec2, 0, 600, 1, 0, recovered).SatisfactionPenalty(false));
    }

    [Test]
    public void Capacity_InvalidOrRedundantChangeLeavesCampaignUntouched()
    {
        var game = ProductCatalog.Create("household", 1972);
        game.AdvanceWeek();
        var original = CampaignJournal.ValidateForSave(game, false);
        var ec2 = HostingPlatform.Ec2;
        Assert.IsFalse(Deployment.TryCreate(ec2, ec2.Stack, false, 2, false, false, out _, out _));
        Assert.IsFalse(Deployment.TryCreate(HostingPlatform.Fargate, ec2.Stack, false, 4, false, false, out _, out _));
        Assert.IsFalse(Deployment.TryCreate(HostingPlatform.Firebase, TechnologyStack.Firebase, false, 1, true, false, out _, out _));
        game.ForecastLoad(Plan(HostingPlatform.Fargate, 3, true, true));
        CollectionAssert.AreEqual(original, CampaignJournal.ValidateForSave(game, false));
        Assert.IsTrue(game.TryDeploy(Plan(ec2, boost: true), out _));
        Assert.AreEqual(8, game.Migration.RequiredProgressHours);
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Migration, 8));
        game.AdvanceWeek();
        Assert.IsTrue(game.CanDeploy(Plan(ec2), out _));
        Assert.IsFalse(game.TryDeploy(game.CurrentDeployment, out _));
        Assert.IsTrue(game.CurrentDeployment.OnPlatform(HostingPlatform.Fargate).DatabaseBoost);
    }

    internal static GameSimulation Launch(int minutesBeforeClose = 0, string product = "household")
    {
        var game = ProductCatalog.Create(product, 1972);
        var offer = game.Deals[1];
        foreach (var employee in game.Employees)
            Assert.IsTrue(game.TrySetSalesHours(employee, offer.Id, 28, out _));
        game.AdvanceWeek();
        Assert.IsTrue(game.TryAcceptDeal(offer.Id, out _));
        for (int i = 0; i < 5 && (!game.Contract.UxDone || game.Contract.CoreProgress < offer.CoreHours); i++)
        {
            foreach (var task in game.Tasks.Where(t => t.Purpose == TaskPurpose.Contract && !t.IsCompleted))
                Assert.IsTrue(game.TryAllocateHours(game.Employees[task.Id == game.Contract.CoreId ? 0 : 1], task, 40));
            game.AdvanceWeek();
        }
        if (minutesBeforeClose > 0)
        {
            long ticks = TimeSpan.FromSeconds(150).Ticks - (minutesBeforeClose * TimeSpan.TicksPerSecond + 17) / 18;
            game.AdvanceClock(TimeSpan.FromTicks(ticks), 1);
        }
        Assert.IsTrue(game.TryRelease(offer.Id, out var error), error);
        return game;
    }

    [Test]
    public void Load_ContractReplayAndFailedWeekPreserveStreakAndRandom()
    {
        var game = Launch();
        var first = game.AdvanceWeek();
        Assert.AreEqual(game.Contract.Seats, first.Load.ContractUsers);
        Assert.AreEqual(1, first.Load.Database.OverloadWeeks);
        Assert.IsTrue(first.Incidents.Active);
        var saved = Copy(game);
        var target = Plan(HostingPlatform.Fargate, 2, true, true);
        var expected = saved.ForecastLoad(target);
        Assert.AreEqual(2, saved.WeeklyServiceLoad().Database.OverloadWeeks);
        Assert.IsTrue(saved.TryDeploy(target, out _));
        Assert.AreEqual(64, saved.Migration.RequiredProgressHours);
        foreach (var employee in saved.Employees)
            Assert.IsTrue(saved.TryAllocateHours(employee, saved.Migration, 32));
        saved = Copy(saved);
        var result = saved.AdvanceWeek();
        Assert.IsTrue(result.Load.Sustained);
        Assert.AreEqual(0, result.Load.SatisfactionPenalty(result.Incidents.Active));
        Assert.AreSame(target, result.NextDeployment);
        Assert.AreEqual(2, Copy(saved).CurrentDeployment.ApiCount);
        Assert.IsFalse(expected.Overloaded);
        Assert.IsTrue(saved.AdvanceWeek().Load.Recovered);
        Assert.AreEqual(0, Copy(saved).LastWeekResult.Load.Database.OverloadWeeks);

        var recovery = game.Tasks.Single(t => t.Purpose == TaskPurpose.Recovery);
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], recovery, 40));
        var random = game.RandomState;
        game.DrawOverride = () => throw new InvalidOperationException();
        Assert.Throws<InvalidOperationException>(() => game.AdvanceWeek());
        Assert.AreEqual(random, game.RandomState);
        Assert.AreSame(first, game.LastWeekResult);
        game.DrawOverride = null;
        var retry = game.AdvanceWeek();
        Assert.AreEqual(2, retry.Load.Database.OverloadWeeks);
        Assert.IsTrue(retry.Incidents.Recovered);
        StringAssert.Contains("応答遅延", retry.Customers.Summary);
        Assert.AreEqual(retry.Customers.Satisfaction, Copy(game).Customers.Satisfaction);
    }

    [Test]
    public void Load_V21ReportPreservesCustomersAndStartsNewRulesFromResume()
    {
        // #107 家計簿・1972。初回公開直後に障害が発生した週報。
        const string data =
            "H4sIAAAAAAACCtVWy2/TSBj3Iw+3BGmFKALRQyQO5LDpUjjCgYdAPNRVoFrtHtckoyZSGgfHoXAjCe2mtKVoFdgtCRQWlbYIwqvA" +
            "Lilw7YW/wrWdnLhyQszEY3cytdMUicN+0kj+5vH73p+/k78ODPYwDNMVl7IZEJeSsSU/w7A83GLx8qekGAinh/ziSCYMovvRnhNx" +
            "+D7X5PxLiLUwLD6Ez8k7nMMdgtCRt79vX9++5hdIKfJl5tso1Ot9tKahSSa0CRvQpq/rpafa6Jx2rRwgTCLV22ZeUnNVY6bWmHxx" +
            "JHKKtqDHvmJCGaVa484/gr/VWyu7Wnkn/3WphWm1cM8oPTO9EnKwyovfefBbnljWng/zNO1kW10dWed6yoMbnH9v4pz9o725094/" +
            "DPYFS/jKg/2C8LZg/4SY/zfRtQqtPwfEqILOfD/Ds9MZZGJ3RMooQzIYvJBEJ8KJhAzOixnQdNfAZbxtPg2tPWU6fsoGmgUVzqZj" +
            "ogIqxwsrPBEJiw7BFejAqi6qvropHkVwa1qUlRSQw+lEUlLOGMOfWRxf69ZGUn7YhJ8R2CTBn8HL1mJIlrLpVx9jvdwmtdi+CS2Q" +
            "T7+w67VwLs7uzpoZS9Z6qE2fb9/tmI1geApmZ/1FzShXteIcRNIrRf3x/UZ5rL5QtLv1YZdA0EZ5aGSIhmDzz9TColq4ifCnp6Ga" +
            "NkrExUzeIdFI3kvxP5oe+OU3Nf+nXvpPu3X103JRez6nP1lScxNqflwbmzKvfFoetyX93sbJ7aT7aDvJ3xc0EgZTe7+o/zVv/VW6" +
            "E6loIgYrM3zALdn9FOZB7coE9J1Wvms8KQXPhg+ohZpWXDRKC/Uro8E9/cHG7YpWfanP5FH8x6bqiw/r9yf18YnGvbEu60cEn/lc" +
            "5AmUvL0njpxdfVfRizegoA2wUZx3t7mzvcN20qNVb+uVWdtvWnW2/mDUqoOWTnbSBZLuSGEKsv4wt1p7XX/0QZ+tQcNWazf1+b/1" +
            "8r+mqX4nUYKLKI89BQU6zBNvNA67kuCS03S1cNlLVlrT6d2in/VuXXNeSzJTTTpNebs7LfzU+p92SxJmK1xHHSofZRadsQEyPdul" +
            "h43C4QD6kmI2FY0jdgdZSkFYzdro48atCR9s6yNK3Mxcy050v2996an5hWa7WQ6quXlTDTU3acy8NUqzggyi0kWAB1khBsRYMpEC" +
            "Znxj4Lxi2jMCklFpGG8rQBzGX3JCMltoSky39CoBpIYgDpCF4/gDD0j6gyprj4Bro7mH4r10mIixiSO+3eez9DAXGbCmspevOUoo" +
            "RwnlHIT6LWOI2ZVrKzSa4Y4NYqGNP67zlFCeEso7CN1CDIVcS1a70FebGw1gOQ0AAA==";
        using var source = new MemoryStream(Convert.FromBase64String(data));
        using var gzip = new GZipStream(source, CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        gzip.CopyTo(bytes);
        var g = CampaignJournal.Restore(bytes.ToArray(), out var open);
        Assert.IsTrue(open);
        Assert.IsNull(g.LastWeekResult.Load);
        Assert.AreEqual(13, g.Customers.Count);
        Assert.AreEqual(66m, g.Customers.Satisfaction);
        g = Copy(g);
        Assert.AreEqual(3, g.LoadStartWeek);
        Assert.AreEqual(13, g.AdvanceWeek().Load.Users);
        Assert.IsNull(Copy(g).History[1].Load);
    }

    [TestCase(1)]
    [TestCase(3)]
    [TestCase(10)]
    public void Metrics_ClockSkipAndReloadMatchFiveMinuteHistory(int speed)
    {
        var game = Launch();
        var copy = Copy(game);
        var before = game.RandomState;
        game.AdvanceClock(TimeSpan.FromSeconds(13), speed);
        game = Copy(game);
        var history = game.MetricsFor(game.CurrentDeployment);
        var samples = history.Samples(ServiceMetrics.Start, game.ServiceMinute).ToArray();
        Assert.AreEqual(game.ServiceMinute - ServiceMetrics.Start, samples.Sum(p => p.Minutes));
        Assert.IsTrue(samples.All(p => p.Minutes <= 5 && p.Minutes > 0));
        Assert.AreEqual(before, game.RandomState);
        game.AdvanceClock(TimeSpan.FromSeconds(150), speed);
        copy.SkipToNextStop();
        var a = game.AdvanceWeek().Load;
        var b = copy.AdvanceWeek().Load;
        var week = a.Metrics.Samples(ServiceMetrics.Start, ServiceMetrics.End).ToArray();
        Assert.AreEqual(1260, week.Length);
        Assert.AreEqual(week.Sum(s => s.DbPercent >= 100 || s.PoolFull ? s.Minutes : 0), a.Database.OverloadMinutes);
        Assert.Greater(week[36].Requests, week[24].Requests); // 昼も稼働
        Assert.Greater(week[180].Requests, 0); // 火曜0時
        Assert.AreEqual(a.Database.PeakMinute, b.Database.PeakMinute);
        Assert.AreEqual(a.Database.OverloadMinutes, b.Database.OverloadMinutes);
        CollectionAssert.AreEqual(week, b.Metrics.Samples(ServiceMetrics.Start, ServiceMetrics.End));
        Assert.AreEqual(game.RandomState, copy.RandomState);
        CollectionAssert.AreEqual(CampaignJournal.ValidateForSave(copy, false), CampaignJournal.ValidateForSave(game, false));
    }

    [Test]
    public void Metrics_ProductProfileHasDifferentBusyHours()
    {
        MetricSample[] Morning(string product)
        {
            var game = Launch(product: product);
            return game.MetricsFor(game.CurrentDeployment).Buckets(540, 1080);
        }
        var household = Morning("household");
        var business = Morning("business");
        Assert.Greater(household[36].Requests, household[12].Requests);
        Assert.Less(business[36].Requests, business[12].Requests);
        Assert.Less(business[36].Requests, business[96].Requests);
    }

    [Test]
    public void Metrics_ReleaseSplitsBucketWithoutRetroactiveRequests()
    {
        var game = Launch(54); // 金曜 17:06
        var metrics = game.MetricsFor(game.CurrentDeployment);
        var rows = metrics.Buckets(ServiceMetrics.End - 60, ServiceMetrics.End);
        Assert.AreEqual(0, rows[0].Requests);
        Assert.AreEqual(0, rows[0].P95Ms);
        Assert.AreEqual(5, rows[1].Minutes);
        Assert.AreEqual(decimal.Round(rows[1].ApiDemand / 12 * 240), rows[1].Requests);
        Assert.AreEqual(0, game.ForecastLoad(game.CurrentDeployment).Database.OverloadWeeks);
        CollectionAssert.AreEqual(rows, Copy(game).MetricsFor(game.CurrentDeployment)
            .Buckets(ServiceMetrics.End - 60, ServiceMetrics.End));
    }

    [TestCase(60, 60, 1)]
    [TestCase(54, 54, 0)]
    public void Metrics_FridayPublicationOnlyCountsAfterRelease(int remaining, int maxMinutes, int streak)
    {
        var game = Launch(remaining);
        var summary = Copy(game).AdvanceWeek().Load;
        var samples = summary.Metrics.Samples(ServiceMetrics.Start, ServiceMetrics.End).ToArray();
        var first = samples.First(s => s.ApiDemand > 0);
        Assert.AreEqual(game.ServiceMinute, first.Minute);
        Assert.AreEqual(maxMinutes, decimal.Round(samples.Where(s => s.Minutes > 0 && s.ApiDemand > 0).Sum(s => s.Minutes), 4));
        Assert.AreEqual(maxMinutes, decimal.Round(summary.Database.OverloadMinutes, 4));
        Assert.AreEqual(streak, summary.Database.OverloadWeeks);
        Assert.AreEqual(0, summary.SatisfactionPenalty(false));
    }

    [Test]
    public void Metrics_PoolCanFillBeforeCpuAndOptimizingFreesConnections()
    {
        var ec2 = HostingPlatform.Ec2;
        MetricSample Sample(Deployment target, bool incident = false) =>
            new MetricSample(new ServiceLoad(target, 270, 0, 2, 1, null), 720, 5, 1, incident);
        var busy = Sample(Plan(ec2));
        var fixedDb = Sample(Plan(ec2, optimized: true));
        Assert.IsTrue(busy.PoolFull);
        Assert.Less(busy.DbCpu, 80);
        Assert.IsFalse(fixedDb.PoolFull);
        Assert.Greater(fixedDb.DbFreeMb, busy.DbFreeMb);
        Assert.AreEqual(busy.ApiFreeMb, fixedDb.ApiFreeMb);
        Assert.AreEqual(busy.Requests, fixedDb.Requests);
        Assert.AreEqual(busy.RequestsPerSecond * 300, busy.Requests);
        Assert.Greater(busy.P95Ms, fixedDb.P95Ms);
        Assert.Greater(busy.ErrorPercent, fixedDb.ErrorPercent);
        Assert.Greater(Sample(Plan(ec2), true).ErrorPercent, busy.ErrorPercent);
        var ecs = Sample(Plan(HostingPlatform.Fargate));
        var scaled = Sample(Plan(HostingPlatform.Fargate, 2));
        Assert.AreEqual(ecs.ApiCpu / 2, scaled.ApiCpu);
        Assert.Greater(scaled.ApiFreeMb, ecs.ApiFreeMb);
        Assert.AreEqual(ecs.Connections, scaled.Connections);
        Assert.AreEqual(ecs.DbCpu, scaled.DbCpu);
    }

    [Test]
    public void Metrics_StreakUsesCumulativeMinutesPerResource()
    {
        var basis = new ServiceLoad(Plan(HostingPlatform.Ec2), 500, 0, 1, 0, null);
        var metrics = Launch().MetricsFor(Plan(HostingPlatform.Ec2));
        var db = new MetricPeak();
        var normal = new MetricPeak();
        db.Add(600, 35, 500, 104, false);
        db.Add(780, 24.99m, 500, 104, false);
        ServiceLoad Week(MetricPeak apiPeak, MetricPeak dbPeak, ServiceLoad previous) =>
            new ServiceLoad(basis, metrics, apiPeak, dbPeak, previous);
        Assert.AreEqual(0, Week(normal, db, null).Database.OverloadWeeks);
        db.Add(805, .01m, 390, 81, true);
        var first = Week(normal, db, null);
        Assert.AreEqual(1, first.Database.OverloadWeeks);
        Assert.AreEqual(0, Week(db, normal, first).SatisfactionPenalty(false));
        Assert.AreEqual(2, Week(normal, db, first).SatisfactionPenalty(false));
        Assert.AreEqual(0, Week(normal, db, first).SatisfactionPenalty(true));
    }

    [Test]
    public void Metrics_V22FridayClosePreservesOldReportAndStartsFreshStreak()
    {
        // PR #108 ff2084c。金曜18時の公開を旧ルールで過負荷と判定した週。
        const string encoded =
            "H4sIAAAAAAACCr1Wz28TRxRer3+sY6hUoYCCGlWWeqhV1SggISFxCSAQLUoVGlVFPdXYI9uS7TVrh5ADKPaS4DQhgcqFBic0tE1J" +
            "WgiBBBAkcOLKXzHsrn3iygkx453dzE52145UMdKs5s3O+9689755Myd/7BvYw3FcR0ocLICUmEmsCRzn8aMpD+lCTkyAaD4pxIYK" +
            "URA/gOfIry2NJz/4piSsYRGPA5TcTf63WkNZCX2Sj0nFHJCiSUkczLuaC5hauhyxMSfYrLFpnjbhGRX//n09+3rwiNn2pWxS4Lbd" +
            "It3+fzGYDwsEQjdhhf8clleg/B+UN6B8Uxl92Bi5BeU5WP4byqtQrgjEEdaBNtTo5bth+RmUb0O5ply7DkvX1d+ntLWVM4KVBfN7" +
            "rbJdojqgPA3lea26osfQLgkGD31E10t1H+WQ10a3h7cmZn5Loqytv8V/tnVvc/0rZv0hRubt46M8nXOPD0di4aFi5SNxwXg7SHwi" +
            "3Mdt/3d82DrEmQMD3v89iMWLeBT4Dq39toBTGuoXC8WkBAbOZfCf4Im0BM7GCqCp0DdMpnXVyKYq17ZqM8jmUcynM2LxlJZ952FK" +
            "Wiv3P91GaDHYJCWfIt1aEB6/TnSzhZU9/ezx7kSfTofCTpPOR0j13qN33H6iD9EWf0MURQ1ru5TpKbX6AJaWtZn1xuSjI/3fmHpO" +
            "dOXZgmRiKKMLyi81rbremPuTawXjZWC66o/WtdqyUllASOpsRb13p1Ebqy9WTM97XW4IGsnHIiM0DIvL7BKUf8P409Nomw6VZ9NN" +
            "do+s635G/lqPwA9nYPlXtfpMuXH57UZFebig3l+DpQlYHlfGrupL3m6Mm5Z+dgmym/VtXiQewgErR5tB7b1wcZMuQR2yrWuHs8Xs" +
            "QjNdNk4FGcyv3DeM8oT4qLxcUm/eNe6uUDoXTydArhg96HReOxgrh5WRCZR+pXZbu18Nn44ehPK6UlnSqov1kdHwF/vDjVuzyvKq" +
            "OlPGFB67Wl/6p35nUh2faMyPdRjXHVILONgLMfa+PHHk9JsXs2rlGjLUAhtT9TOXNZ0ONrGeH0VBGt7ZJln88RRKUdCB2OyR4Qcv" +
            "GNxmOW5NtdOjhqUPlTcrQNDmSOkT4R7rResU/yatjtrUBZw0lgw76cy7Rd5E8ZEUBzKxwVw8hcWIO2/D6PQro/caNyYCyMWhYkrf" +
            "pREBjNDbDvNhebFZsDbCsHRX3yosTWozz7XqH0EJxMXzQBrWsRMglsikc0AnRwKcLeo+D4FMXMyS6SKIZclISot6Ec7F8mY1xj0I" +
            "ckmEA6TgcTIgryD1r2WP+c7TY2m+iSnZT8le5m3EU2PHxuezfH+f8fRafcIzRnnGKG9jVDCcocjJuxqNF/hjA8Ro48qUlzHqZYx6" +
            "bYzuoF5+vKUMObQPyo/euvoNAAA=";
        using var source = new MemoryStream(Convert.FromBase64String(encoded));
        using var gzip = new GZipStream(source, CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        gzip.CopyTo(bytes);
        var game = CampaignJournal.Restore(bytes.ToArray(), out var open);
        Assert.IsTrue(open);
        Assert.AreEqual(5, game.MetricsStartWeek);
        Assert.IsNull(game.LastWeekResult.Load.Metrics);
        Assert.AreEqual(1, game.LastWeekResult.Load.Database.OverloadWeeks);
        Assert.IsTrue(game.Releases.Single().PublishedAt.Value.IsWeekEnd);
        var next = Copy(game).AdvanceWeek().Load;
        Assert.IsNotNull(next.Metrics);
        Assert.AreEqual(1, next.Database.OverloadWeeks);
    }

}
