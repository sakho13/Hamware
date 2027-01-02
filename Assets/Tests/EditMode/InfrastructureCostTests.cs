using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;

public sealed class InfrastructureCostTests
{
    private static GameSimulation Copy(GameSimulation game) =>
        CampaignJournal.Restore(CampaignJournal.ValidateForSave(game, false), out _);

    private static Deployment Plan(HostingPlatform platform, int count = 1, bool boost = false,
        bool optimized = false, bool redis = false)
    {
        Assert.IsTrue(Deployment.TryCreate(platform, platform.Stack, redis, count, boost, optimized,
            out var option, out var reason), reason);
        return option;
    }

    [Test]
    public void Estimate_FourWeekExamplesOnlyChangeAffectedResources()
    {
        var game = ServiceLoadTests.Launch();
        Assert.IsTrue(game.TryAddMonitoring(out _));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.MonitoringTask, 12));
        Assert.AreEqual(0, game.AdvanceWeek().Infrastructure.Monitoring);
        var random = game.RandomState;
        var before = CampaignJournal.ValidateForSave(game, false);
        var basis = game.EstimateInfrastructure(game.CurrentDeployment);
        var ec2 = HostingPlatform.Ec2;
        var boost = game.EstimateInfrastructure(Plan(ec2, boost: true));
        var query = game.EstimateInfrastructure(Plan(ec2, optimized: true));
        var redis = game.EstimateInfrastructure(Plan(ec2, redis: true));
        var ecs = game.EstimateInfrastructure(Plan(HostingPlatform.Fargate));
        var more = game.EstimateInfrastructure(Plan(HostingPlatform.Fargate, 2));
        Assert.AreEqual(14152, basis.FourWeeks);
        Assert.AreEqual(basis.FourWeeks, game.PreviewBudget().Forecast);
        Assert.AreEqual(18152, boost.FourWeeks);
        Assert.AreEqual(basis.Usage, boost.Usage);
        Assert.AreEqual(12780, query.FourWeeks);
        Assert.AreEqual(basis.Fixed, query.Fixed);
        Assert.AreEqual(basis.ApiUsage, query.ApiUsage);
        Assert.AreEqual(16056, redis.FourWeeks);
        Assert.AreEqual(basis.ApiUsage, redis.ApiUsage);
        Assert.Less(redis.DatabaseUsage, basis.DatabaseUsage);
        Assert.AreEqual(20152, ecs.FourWeeks);
        Assert.AreEqual(23152, more.FourWeeks);
        Assert.AreEqual(ecs.Usage, more.Usage);
        Assert.AreEqual(19304, game.EstimateInfrastructure(Plan(HostingPlatform.Firebase)).FourWeeks);
        Assert.AreEqual(random, game.RandomState);
        CollectionAssert.AreEqual(before, CampaignJournal.ValidateForSave(game, false));
    }

    [Test]
    public void Billing_WeeklyRoundingAndBudgetThresholds()
    {
        var ec2 = Plan(HostingPlatform.Ec2);
        Assert.AreEqual(0, new InfrastructureCost(ec2, false, (2500m, 2499m)).Usage);
        var half = new InfrastructureCost(ec2, false, (2500m, 2500m));
        Assert.AreEqual(1, half.Usage);
        Assert.AreEqual(1001, half.Total);
        Assert.IsFalse(InfrastructureBudget.Warning(15999));
        Assert.IsTrue(InfrastructureBudget.Warning(16000));
        Assert.IsTrue(InfrastructureBudget.Warning(20000));
    }

    [Test]
    public void Billing_MidBucketPublicationMatchesFiveMinuteSamplesAndResumes()
    {
        var game = ServiceLoadTests.Launch(54);
        var metrics = game.MetricsFor(game.CurrentDeployment);
        var rows = metrics.Samples(ServiceMetrics.Start, ServiceMetrics.End).ToList();
        var units = metrics.BillableUnits(ServiceMetrics.End);
        Assert.AreEqual(0, game.PreviewBudget().Running.Usage);
        Assert.Less(Math.Abs(rows.Sum(r => r.ApiDemand * r.Minutes * 5m) - units.Api), .000001m);
        Assert.Less(Math.Abs(rows.Sum(r => r.DbDemand * r.Minutes * 5m) - units.Db), .000001m);
        Assert.Less(units.Api, metrics.FullWeekUnits().Api);
        var expected = game.PreviewBudget().ThisWeek.Total;
        Assert.Greater(expected, 1000);
        game = Copy(game);
        game.SkipToNextStop();
        Assert.AreEqual(expected, game.PreviewBudget().Running.Total);
        Assert.AreEqual(expected, game.AdvanceWeek().Infrastructure.Total);
        Assert.AreEqual(0, Copy(game).PreviewBudget().Confirmed);
    }

    [Test]
    public void Billing_FixedCostsRollOverOnlyOnSuccessfulWeekCommit()
    {
        var game = ProductCatalog.Create("household", 1972);
        for (int week = 1; week <= 4; week++)
        {
            var budget = game.PreviewBudget();
            Assert.AreEqual(week, budget.WeekInMonth);
            Assert.AreEqual(4000, budget.Forecast);
            Assert.AreEqual((week - 1) * 1000, budget.Confirmed);
            Assert.AreEqual(0, budget.ThisWeek.Usage);
            Assert.AreEqual(1000, game.AdvanceWeek().Infrastructure.Total);
            game = Copy(game);
        }
        Assert.AreEqual(2, game.PreviewBudget().Month);
        Assert.AreEqual(20000, game.PreviewBudget().Remaining);
        Assert.AreEqual(4000, game.History.Sum(w => w.Infrastructure.Total));
    }

    [Test]
    public void Billing_FailedSettlementCanRetryWithoutChangingThePeriodOrRandom()
    {
        var game = ServiceLoadTests.Launch();
        var copy = Copy(game);
        var before = game.PreviewBudget();
        var random = game.RandomState;
        game.DrawOverride = () => throw new InvalidOperationException();
        Assert.Throws<InvalidOperationException>(() => game.AdvanceWeek());
        Assert.AreEqual(random, game.RandomState);
        Assert.AreEqual(before.Confirmed, game.PreviewBudget().Confirmed);
        Assert.AreEqual(before.Forecast, game.PreviewBudget().Forecast);
        game.DrawOverride = null;
        Assert.AreEqual(copy.AdvanceWeek().Infrastructure.Total, game.AdvanceWeek().Infrastructure.Total);
        Assert.AreEqual(0, game.PreviewBudget().Confirmed);
        Assert.AreEqual(copy.RandomState, game.RandomState);
    }

    [Test]
    public void Migration_ScalingDownIsChargedAfterCompletionAndKeepsOptimization()
    {
        var game = ProductCatalog.Create("household", 1972);
        var ecs = HostingPlatform.Fargate;
        Assert.IsTrue(game.TryChooseInitialStack(ecs.Stack.Id, ecs.Id, out _));
        game.AdvanceWeek();
        var big = Plan(ecs, 2, true);
        Assert.IsTrue(game.TryDeploy(big, out _));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Migration, 16));
        Assert.AreEqual(2500, game.AdvanceWeek().Infrastructure.Fixed);
        Assert.AreEqual(4250, game.PreviewBudget().ThisWeek.Fixed);
        var small = Plan(ecs);
        var estimate = big.EstimateTo(small);
        Assert.AreEqual(4, estimate.ApiHours);
        Assert.AreEqual(4, estimate.BoostHours);
        Assert.IsTrue(game.TryDeploy(small, out _));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Migration, 4));
        Assert.AreEqual(4250, game.AdvanceWeek().Infrastructure.Fixed);
        game = Copy(game);
        Assert.AreSame(big, game.CurrentDeployment);
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Migration, 4));
        Assert.AreEqual(4250, game.AdvanceWeek().Infrastructure.Fixed);
        Assert.AreEqual(2500, Copy(game).PreviewBudget().ThisWeek.Fixed);
        Assert.IsTrue(game.TryDeploy(Plan(ecs, optimized: true), out _));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Migration, 24));
        game.AdvanceWeek();
        Assert.IsFalse(game.CanDeploy(small, out _));
    }

    [Test]
    public void Billing_V23MidMigrationResumesWithoutChargingClosedWeeks()
    {
        // main #108 第2週の月曜12時、Firebaseへの移行中。
        const string encoded =
            "H4sIAAAAAAACCt1WzW8SQRSHWT5tTZpGo4ceejHpQS7+BRojsTY1RGL06HZ3BCLs4rKIHAGtVLEkBk0MNrEaoiaKteJX6L/gxX9h" +
            "swucevVkurMzu06nsEg86STDvjcz7/fe+83H4/yV5fgxj8cTTsr5HEzKabETNFVgdi/pQUkWYSSbCPKFXAQKp9AYNT264dlg6HpK" +
            "gSt8Ds7YQiTDS3wCirS9DQewUQepgd8glj5tL/6xeMP6cujHCthshxj3UUYHQzyEtUpdqzzvNbYWrNG5IWn4iZ2P2HJUt8cCdjD/" +
            "eAPD+dG/bGB+Tozgx0O48FJc+QgvCG/qP+GHvQseR3DYuAR5QUVS4KK59kLOOpoxOacmFBi/mUZqKEougmWwXCTDf2FqkXw4yyuq" +
            "BJVINpWW1aVe5qeXbIG9nePSm5mACgRWo/Ql0p0oEoqcz376Ls6BCaM4MkEU6FD98h6MgnqAqBbY927haGb1+rrReK+V2r2n3UFt" +
            "+0xs0bFbcLkmNMZRB0O/29LvN3uN7mDjhWccDMfAHO9vd3vNtl5tmUjGs6rxdnPQXO2/rgLb4vSIjWCT8rHIJhqCLW9plTda5THC" +
            "r9fNMB2U2Ig02RjZ1P2MfhIzcPmqVn5kNL7pT+7s7lT1Dy3jXUcrPdDKa/rqQ7xkd2fN8XTNhWQ372yFmLWvx7xW+tp71e1v1tAS" +
            "VCEOVJ95l13xQ0lVitN/GIVfSJpnPjSCMXYvQP62TRpL3iRPUcBtMuoyh+pkIM3nJSGJgcyLWlCxHEpJQko0k8eaAgX5FlSKWBMh" +
            "L6ZTEsSvvQhX8KpgAaYFOUOGVchniKSkZEyoxGf3nacQlBImDlRC54hA6ozxsu11KgWmxK4mtO6ndI6pPoCSR5e5bAbElu3i9vEz" +
            "YJwCxikY4jRoJ0P9BQCuToUcOBsnTgf31jnGKcc45YY4naJqK3IWHpfpHgJl+izgCQAA";
        using var source = new MemoryStream(Convert.FromBase64String(encoded));
        using var gzip = new GZipStream(source, CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        gzip.CopyTo(bytes);
        var game = CampaignJournal.Restore(bytes.ToArray(), out var open);
        Assert.IsFalse(open);
        Assert.IsTrue(game.Clock.IsLunch);
        Assert.AreEqual(2, game.BillingStartWeek);
        Assert.IsNull(game.LastWeekResult.Infrastructure);
        Assert.AreEqual(0, game.PreviewBudget().Confirmed);
        Assert.AreEqual(3000, game.PreviewBudget().Forecast);
        game = Copy(game);
        Assert.AreEqual(HostingPlatform.Firebase, game.PlannedDeployment.Platform);
        Assert.AreEqual(1000, game.AdvanceWeek().Infrastructure.Total);
        Assert.AreEqual(1000, Copy(game).PreviewBudget().Confirmed);
    }
}
