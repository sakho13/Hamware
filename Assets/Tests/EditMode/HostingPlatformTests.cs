using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using NUnit.Framework;

public sealed class HostingPlatformTests
{
    private static GameSimulation Copy(GameSimulation game) =>
        CampaignJournal.Restore(CampaignJournal.ValidateForSave(game, false), out _);

    [TestCase("aws-ec2", "aws-fargate", 24)]
    [TestCase("aws-fargate", "aws-ec2", 16)]
    [TestCase("aws-ec2", "firebase-managed", 32)]
    [TestCase("aws-fargate", "firebase-managed", 32)]
    [TestCase("firebase-managed", "aws-ec2", 48)]
    [TestCase("firebase-managed", "aws-fargate", 72)]
    public void Migration_EachRoute_ChargesOnceAndAppliesAfterCompletion(string from, string to, int hours)
    {
        var g = ProductCatalog.Create("household", 1972);
        var current = HostingPlatform.Find(from);
        var target = HostingPlatform.Find(to);
        int count = g.Tasks.Count;
        Assert.IsTrue(g.TryChooseInitialStack(current.Stack.Id, from, out _));
        Assert.IsFalse(g.TryMigrate(target.Stack.Id, to, out _));
        Assert.AreEqual(count, g.Tasks.Count);
        g = Copy(g);
        Assert.AreSame(current, g.Platform);
        g.AdvanceWeek();
        Assert.IsTrue(g.TryMigrate(target.Stack.Id, to, out _));
        Assert.AreEqual(count + 1, g.Tasks.Count);
        Assert.AreEqual(hours, g.Migration.RequiredProgressHours);
        Assert.AreEqual(0, g.AllocatedHours);
        var random = g.RandomState;
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Migration, 8));
        var first = g.AdvanceWeek();
        g = Copy(g);
        Assert.AreSame(current, first.Platform);
        Assert.AreSame(current, first.NextPlatform);
        Assert.AreSame(current, g.Platform);
        Assert.AreSame(target, g.MigrationTarget);
        Assert.AreEqual(8, g.Migration.CompletedProgressHours);
        int share = (hours - 8) / 2;
        foreach (var employee in g.Employees)
            Assert.IsTrue(g.TryAllocateHours(employee, g.Migration, share));
        Assert.IsFalse(g.TryAllocateHours(g.Employees[0], g.Migration, 1));
        Assert.AreEqual(hours - 8, g.AllocatedHours);
        Assert.AreEqual(ClockStop.WeekEnd, g.SkipToNextStop());
        Assert.AreSame(current, g.Platform);
        Assert.AreEqual(hours - 8, g.ProgressThisWeek(g.Migration));
        var last = g.AdvanceWeek();
        Assert.AreSame(current.Stack, last.Stack);
        Assert.AreSame(target.Stack, last.NextStack);
        Assert.AreSame(target, last.NextPlatform);
        Assert.AreEqual(hours, first.WorkedHours + last.WorkedHours);
        g = Copy(g);
        Assert.AreSame(target, g.Platform);
        Assert.IsNull(g.Migration);
        Assert.IsNull(g.MigrationTarget);
        Assert.AreEqual(random, g.RandomState);
    }

    [Test]
    public void InvalidPairOrParallelRequest_LeavesSavedStateUnchanged()
    {
        var g = ProductCatalog.Create("household", 1972);
        var before = CampaignJournal.ValidateForSave(g, false);
        Assert.IsFalse(g.TryChooseInitialStack("firebase", "aws-ec2", out var message));
        StringAssert.Contains("Node.js", message);
        Assert.IsFalse(g.TryChooseInitialStack("node-pg", "firebase-managed", out _));
        Assert.IsFalse(g.TryChooseInitialStack("node-pg", "node-pg", out _));
        Assert.IsFalse(g.TryChooseInitialStack(null, null, out _));
        CollectionAssert.AreEqual(before, CampaignJournal.ValidateForSave(g, false));
        // 同じ技術IDで初期基盤を選び直しても、検証用キャッシュには古い基盤を残さない。
        Assert.IsTrue(g.TryChooseInitialStack("node-pg", "aws-fargate", out _));
        g = Copy(g);
        Assert.AreSame(HostingPlatform.Fargate, g.Platform);
        g.AdvanceWeek();
        before = CampaignJournal.ValidateForSave(g, false);
        Assert.IsFalse(g.TryMigrate("node-pg", "aws-fargate", out _));
        Assert.IsFalse(g.TryMigrate("firebase", "aws-ec2", out _));
        Assert.IsFalse(g.TryMigrate("node-pg", "firebase-managed", out _));
        Assert.IsFalse(g.TryMigrate("node-pg", "missing", out _));
        CollectionAssert.AreEqual(before, CampaignJournal.ValidateForSave(g, false));
        Assert.IsTrue(g.TryMigrate("node-pg", "aws-ec2", out _));
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Migration, 4));
        before = CampaignJournal.ValidateForSave(g, false);
        Assert.IsFalse(g.TryMigrate("firebase", "firebase-managed", out _));
        CollectionAssert.AreEqual(before, CampaignJournal.ValidateForSave(g, false));
    }

    [Test]
    public void UnchangedApplication_FailedWeek_KeepsOldPlatformUntilRetry()
    {
        var g = ProductCatalog.Create("household", 1972);
        for (int i = 0; i < 2; ++i) Assert.IsTrue(g.TryAllocateHours(g.Employees[i], g.Tasks[i], 40));
        g.AdvanceWeek();
        Assert.IsTrue(g.TryRelease("entry", out _));
        Assert.IsTrue(g.TryMigrate("node-pg", "aws-fargate", out _));
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Migration, 24));
        var random = g.RandomState;
        g.DrawOverride = () => throw new InvalidOperationException();
        Assert.Throws<InvalidOperationException>(() => g.AdvanceWeek());
        Assert.AreSame(HostingPlatform.Ec2, g.Platform);
        Assert.AreEqual(0, g.Migration.CompletedProgressHours);
        Assert.AreEqual(24, g.AllocatedHours);
        Assert.AreEqual(random, g.RandomState);
        g.DrawOverride = null;
        g.AdvanceWeek();
        Assert.AreSame(HostingPlatform.Fargate, g.Platform);
        Assert.AreEqual(1, g.Releases.Count);
        Assert.AreEqual(40, g.Employees[0].TechnologyHours(TechnologyId.NodeJs));
    }

    [Test]
    public void Version19_PublishedFirebaseWithMonitoring_ResumesMigrationToEc2AtLunch()
    {
        // #104、家計簿1972。W3月曜12時。移行済み22h、今週10hのうち3hを消化。
        const string data =
            "H4sIAAAAAAACCs1Xy28TRxhf7/qxSYxU0RBRgZClqqql4jSIY3soRSAepXIaVe2xxp7GLo7XXa9Le8N2ExwSkqoyaYNNA43yQmAC" +
            "pJTWAa659NJ/YbMPn7j2VHXGO7uZnezazqESI4283/qb3/f+5tszn10YeZ1hmJ6kkM+BpJBObAQgycHtwZv/MiWCi7EcQITTYjEj" +
            "26ICG4g0D5t0GP9P8rAOPBYgfBnICAkQyY4yvKVCi993bHBocKj1BDKS+F0nXfyUnAEHXQIUT7+zqR6HozR8r8n899lLrV/kTCZ8" +
            "2Hd3RzFjGYYYRgSV2Rm18kAZX1KuVYOEJST0foNJLtS1+UZz+tGJ6FnaiQcsFgNKqzSat37lA3Ynbb1hp53c1iOXZuXSba2ybgTm" +
            "Lbi3qMD78DkvPssR23znN11ArYMeu2ejuzxtX+EO/w8w/+9inf2j/H7L0OyIwxkf/vUSwfTi7cd4fdg/4T3q08+8WmunT/g+AbG4" +
            "hN75P4YlfC6HHnujQk4aFcHI1+kW92nMjcw2DoS7O9CKfrBVNJF8NhGTQO1UaYsjvG2u9+EOdqF5H1VDQYpGUdqXjYlSBoiRbCot" +
            "SOe1sX88OIYmVycpr+3BlwhsmqDP421pMSoK+exvfyUOs3vUYi9Zg3z6r2e3Fs4FGOyuYXnIeg63uU7adzSmEwxHwRzUHzW0al0p" +
            "L0EktVZW791pVif01bLVkT9wCQRtlJdGhmgItrgul9bk0g2EPzsL1bRQoi5mcg6JRtI+ij5qeODTz+Xij2rlD2Xu+5ebZeXhknp/" +
            "Qy5MycVJZeK6wfJyc9KS9EUbJ7eTTl9sR1BtDn6VC70TMktz+KOQXHiqrTT0O9OIHV0z5rU95NKT6at2P0wKrbqoL89Bq5T1GWgA" +
            "8gtPtpR+l8zl6VCQtyiMA4RWnq+pP62Yl1tvKhNPJWDziBx3q8ceCvM95coUDK9S/UW7XwkNR47LpYZSXtMqq/qV8dCbx0LNmzWl" +
            "/lidL6IUnbiury1Db6iTU83bEz3mfQiP+V3k9VLy3j59Ynj7WU0t/wAFdcBGqXioDU9/lx3vgFK/qdYWLL8p9QV9cdwsVVuzPeMC" +
            "STfNCAWpLxe2G0/0uy/UhQY0bLtxQ135Wa0+NUwNOIniXUR5rdEv2GUq++JJ2Dh5l7KjC5rNf2tWHl2BNv3Mc7Q3iSQz1KTTlLMa" +
            "6Oq79nHBLUmYfXB/6NCcUGbRGRsk07NdethmWpSH/nQsn4knETlAllIIleb4vebclB/ePJelpFF9pp2If3B36cnF1VZH3IRNYsVQ" +
            "Qy5Ma/N/apUFXgRx4RuAp3c+AWKJdCoDjPgmwEXJsOcySMeFMfxaArEx/CSmBKPLZ2JZWzvlQWYU4gCRP4Uf8JymLtY91iS685Hi" +
            "pWgfHSZiemOJZ/cxMTvGRi+Yw+HjJywllKWEsg5CzU8wnhih2bZC4zn25AgW2rw6w1FCOUoo5yC0j5hNWVsfdFn/AfMmiiA8DgAA";
        using var source = new MemoryStream(Convert.FromBase64String(data));
        using var gzip = new GZipStream(source, CompressionMode.Decompress);
        using var bytes = new MemoryStream();
        gzip.CopyTo(bytes);
        var g = Copy(CampaignJournal.Restore(bytes.ToArray(), out _));
        Assert.AreSame(HostingPlatform.Firebase, g.Platform);
        Assert.AreSame(HostingPlatform.Ec2, g.MigrationTarget);
        Assert.AreEqual(22, g.Migration.CompletedProgressHours);
        Assert.AreEqual(3, g.ProgressThisWeek(g.Migration));
        Assert.AreEqual(10, g.AllocatedHours);
        Assert.IsTrue(g.Clock.IsLunch);
        Assert.IsTrue(g.TryAllocateHours(g.Employees[0], g.Migration, 16));
        g.AdvanceWeek();
        g = Copy(g);
        Assert.AreSame(HostingPlatform.Ec2, g.Platform);
        Assert.IsTrue(g.Monitoring);
        Assert.AreEqual("entry", g.Releases.Single().FeatureId);
        Assert.AreEqual(40, g.Employees[0].TechnologyHours(TechnologyId.Firebase));
        Assert.IsNull(g.Migration);
    }
}
