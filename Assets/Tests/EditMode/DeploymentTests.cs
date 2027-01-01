using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;

public sealed class DeploymentTests
{
    private static GameSimulation Copy(GameSimulation game) =>
        CampaignJournal.Restore(CampaignJournal.ValidateForSave(game, false), out _);

    private static Deployment Plan(HostingPlatform platform, TechnologyStack stack, bool redis)
    {
        Assert.IsTrue(Deployment.TryCreate(platform, stack, redis, out var result, out var reason), reason);
        return result;
    }

    [Test]
    public void Deployment_InvalidCombinationsAndMissingDatabase_AreRejected()
    {
        Assert.IsFalse(Deployment.TryCreate(HostingPlatform.Firebase, TechnologyStack.Sql, false, out _, out _));
        Assert.IsFalse(Deployment.TryCreate(HostingPlatform.Firebase, TechnologyStack.Firebase, true, out _, out var invalid));
        StringAssert.Contains("Redis", invalid);
        Assert.IsFalse(Deployment.TryCreate(HostingPlatform.Ec2, null, true, out _, out var required));
        StringAssert.Contains("DB", required);
        Assert.IsFalse(Deployment.TryCreate(HostingPlatform.Fargate, TechnologyStack.Firebase, false, out _, out _));
        Assert.IsFalse(Deployment.TryCreate(null, TechnologyStack.Sql, false, out _, out _));
    }

    [Test]
    public void Deployment_EstimateSeparatesCacheFromDatabaseAndPlatform()
    {
        var basic = Plan(HostingPlatform.Ec2, TechnologyStack.Sql, false);
        var cached = Plan(HostingPlatform.Ec2, TechnologyStack.Sql, true);
        var mysql = Plan(HostingPlatform.Ec2, TechnologyStack.MySql, true);
        var firebase = mysql.OnPlatform(HostingPlatform.Firebase);
        Assert.AreEqual(12, basic.EstimateTo(cached).TotalHours);
        Assert.AreEqual(4, cached.EstimateTo(basic).TotalHours);
        Assert.AreEqual(24, cached.EstimateTo(mysql).TotalHours);
        Assert.AreEqual(24, mysql.EstimateTo(cached).TotalHours);
        Assert.AreEqual(36, mysql.EstimateTo(firebase).TotalHours);
        Assert.AreEqual(60, firebase.EstimateTo(mysql).TotalHours);
        Assert.AreEqual(24, mysql.EstimateTo(mysql.OnPlatform(HostingPlatform.Fargate)).TotalHours);
    }

    [Test]
    public void Deployment_CombinedOrderResumesAtLunchAndCommitsOnce()
    {
        var game = ProductCatalog.Create("household", 1972);
        var target = Plan(HostingPlatform.Fargate, TechnologyStack.MySql, true);
        Assert.IsFalse(game.TryDeploy(target, out _));
        game.AdvanceWeek();
        int count = game.Tasks.Count;
        var before = CampaignJournal.ValidateForSave(game, false);
        Assert.AreEqual(60, game.CurrentDeployment.EstimateTo(target).TotalHours);
        Assert.IsFalse(game.TryDeploy(game.CurrentDeployment, out _));
        Assert.IsFalse(game.TryDeploy(null, out _));
        CollectionAssert.AreEqual(before, CampaignJournal.ValidateForSave(game, false));
        Assert.IsTrue(game.TryDeploy(target, out _));
        Assert.AreEqual(count + 1, game.Tasks.Count);
        Assert.AreEqual(60, game.Migration.RequiredProgressHours);
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Migration, 40));
        game.AdvanceClock(TimeSpan.FromSeconds(10), 1);
        game = Copy(game);
        Assert.IsTrue(game.Clock.IsLunch);
        Assert.AreEqual(3, game.ProgressThisWeek(game.Migration));
        Assert.IsFalse(game.TryMigrate("firebase", out _));
        Assert.AreSame(target, game.PlannedDeployment);
        var week = game.AdvanceWeek();
        Assert.AreSame(week.CurrentDeployment, week.NextDeployment);
        game = Copy(game);
        Assert.AreEqual(40, game.Migration.CompletedProgressHours);
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], game.Migration, 20));
        game.SkipToNextStop();
        Assert.AreSame(TechnologyStack.Sql, game.Stack);
        Assert.IsFalse(game.CurrentDeployment.Redis);
        var done = game.AdvanceWeek();
        Assert.AreSame(HostingPlatform.Ec2, done.Platform);
        Assert.AreSame(target, done.NextDeployment);
        Assert.AreSame(TechnologyStack.MySql, done.NextStack);
        game = Copy(game);
        Assert.AreSame(target, game.CurrentDeployment);
        Assert.IsNull(game.Migration);
        Assert.AreEqual(12, game.Stack.MonitoringHours);
        Assert.IsTrue(game.TryMigrate("firebase", out _));
        Assert.AreEqual(36, game.Migration.RequiredProgressHours);
        Assert.IsFalse(game.PlannedDeployment.Redis);
    }

    [Test]
    public void Deployment_SamePlatformFailedWeekDoesNotExposeDatabaseOrRedis()
    {
        var game = ProductCatalog.Create("household", 1972);
        for (int i = 0; i < 2; i++) Assert.IsTrue(game.TryAllocateHours(game.Employees[i], game.Tasks[i], 40));
        game.AdvanceWeek();
        Assert.IsTrue(game.TryRelease("entry", out _));
        var target = Plan(game.Platform, TechnologyStack.MySql, true);
        Assert.IsTrue(game.TryDeploy(target, out _));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Migration, 36));
        var random = game.RandomState;
        game.DrawOverride = () => throw new InvalidOperationException();
        Assert.Throws<InvalidOperationException>(() => game.AdvanceWeek());
        Assert.AreEqual(random, game.RandomState);
        Assert.AreSame(TechnologyStack.Sql, game.Stack);
        Assert.IsFalse(game.CurrentDeployment.Redis);
        Assert.AreEqual(0, game.Migration.CompletedProgressHours);
        game.DrawOverride = null;
        var result = game.AdvanceWeek();
        Assert.AreSame(result.Platform, result.NextPlatform);
        Assert.AreSame(target, Copy(game).CurrentDeployment);
        Assert.IsTrue(game.TryDeploy(Plan(game.Platform, TechnologyStack.MySql, false), out _));
        Assert.AreEqual(4, game.Migration.RequiredProgressHours);
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], game.Migration, 4));
        game.AdvanceWeek();
        game = Copy(game);
        Assert.IsFalse(game.CurrentDeployment.Redis);
        Assert.AreSame(TechnologyStack.MySql, game.Stack);
        Assert.AreEqual(1, game.Releases.Count);
    }

    [Test]
    public void Deployment_MySqlUsesSeparatePracticeAndPreservesExistingExperience()
    {
        var game = ProductCatalog.Create("household", 1972);
        var database = game.Tasks.First(t => t.Type == TaskType.Database);
        Assert.AreEqual(TechnologyId.PostgreSql, game.Stack.TechnologyFor(database));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks[0], 40));
        game.AdvanceWeek();
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], database, 8));
        Assert.IsTrue(game.TryDeploy(Plan(game.Platform, TechnologyStack.MySql, false), out _));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Migration, 24));
        game.AdvanceWeek();
        Assert.AreEqual(TechnologyId.MySql, game.Stack.TechnologyFor(database));
        Assert.AreEqual(TechnologyId.NodeJs, game.Stack.Backend);
        Assert.AreEqual(TechnologyStack.Sql.DevelopmentRate, game.Stack.DevelopmentRate);
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], database, 12));
        game.AdvanceWeek();
        game = Copy(game);
        Assert.AreEqual(8, game.Employees[1].TechnologyHours(TechnologyId.PostgreSql));
        Assert.AreEqual(12, game.Employees[1].TechnologyHours(TechnologyId.MySql));
    }

    [Test]
    public void Deployment_TamperedCacheFlagOrStackIsRejected()
    {
        var game = ProductCatalog.Create("household", 1972);
        game.AdvanceWeek();
        Assert.IsTrue(game.TryDeploy(Plan(game.Platform, TechnologyStack.MySql, true), out _));
        var data = CampaignJournal.ValidateForSave(game, false);
        var bytes = System.Text.Encoding.UTF8.GetBytes("node-mysql");
        int stack = Enumerable.Range(0, data.Length - bytes.Length)
            .First(i => data.Skip(i).Take(bytes.Length).SequenceEqual(bytes));
        int platform = stack + bytes.Length;
        int flag = platform + 1 + data[platform];
        Assert.AreEqual(1, data[flag]);
        data[flag] = 2;
        Assert.Throws<InvalidDataException>(() => CampaignJournal.Restore(data, out _));
        data[flag] = 1;
        data[stack] = 0;
        Assert.Throws<InvalidDataException>(() => CampaignJournal.Restore(data, out _));
    }

    [Test]
    public void Deployment_Version20PendingEcsOrderKeepsItsProgressAndAssignment()
    {
        // #106のUnityで保存。家計簿1972、第3週にEC2からECSへ移行中。
        const string data =
            "H4sIAAAAAAACCr1WTW8SQRiGWT4Wq0ljasLBA95IlIu/wFpL1FpDSowe3e6OQAK7uCxij4BWqlgSgyYGm1hNoyaKteJX6F/wV2wW" +
            "yqlXT6Y7O7M4HWGRA04yyTwz8z7v+z47M+9evL4Yn3G5XIGkks/BpJKWWn4TcmZ3k+6XFQlGsgm/UMhFoHgWzTk2vMFv200hu1uC" +
            "mhA0eGgP6gDvbSHo+2NrYX44/SjT6UGGVmZmO8LMRxkMBjgI6OWaXn7ZrW+HrdngAH4vsfMQW47q9pyP4Ek3fsL8YLA+xrcNrE94" +
            "iD4uooWb0spDdEF8U/9Jn0k39tK4vEtQEDW05LtqLl3OWScxpuS0hArjt9PWR4umVLgs5KxrMraBpd+xrKBqMlQj2VRa0Ra6mV9u" +
            "oq79pUZFPj1GloisSuEF0vtRJFQln/3yUzoJxoxiZowo0Hn57f47CuoxopqPOn12NMeN2nqn/lEvNrvP273qzmzsUt8u7HADaI4T" +
            "fQ7j/pbxsNGtt3sbr1yjaDiGJri30+42mkZly2TqvKh03m/2Gqt7byvAtjjn8CbSTB6W2WRDtKVtvfxOLz9F/LWaGWafJTYkTTZG" +
            "NnUvg89gBa7d0EtPOvUfxrN7+7sV49NW50NLLz7SS2vG6mO8ZX93re/ppoPITt7Zt//U7JXzodOh+bl4KIqrjomWLsRDevF79017" +
            "b7OKLFAtoCtTcMijiXL3QllTV47+YzxeMWmefn6IduxXAfm7tnysjOO8Nz6nxajDGiqGvrSQl8UkJjKvbEHDYz4liynJTB4jFYrK" +
            "HaiuYCRBQUqnZPz0eCS4jHf5CzAtKhkyrUEhQ0ZqSsGCykL20MnioZwweaDKz5MBKSad1013vxxgSeySQWMvhTmmxABqPLyWZTMg" +
            "tmhXsM9fAeMUME7BAKf2TxNP1Xng6FTMgbk4cdp7sM4xTjnGKTfA6RRVQJGzwKhMDwBjaRUe7gkAAA==";
        using var source = new MemoryStream(Convert.FromBase64String(data));
        using var gzip = new GZipStream(source, CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        gzip.CopyTo(bytes);
        var game = Copy(CampaignJournal.Restore(bytes.ToArray(), out _));
        Assert.AreEqual(8, game.Migration.CompletedProgressHours);
        Assert.AreEqual(16, game.AllocatedHours);
        Assert.AreSame(HostingPlatform.Ec2, game.Platform);
        Assert.AreSame(HostingPlatform.Fargate, game.MigrationTarget);
        Assert.IsFalse(game.PlannedDeployment.Redis);
        game.AdvanceWeek();
        Assert.AreSame(HostingPlatform.Fargate, Copy(game).Platform);
    }
}
