using System;
using System.IO;
using System.Linq;
using NUnit.Framework;

/// <summary>シナリオの選択から公開後の運用までを、プレイヤーと同じ公開 API で進める。</summary>
public class CampaignTests
{
    private enum Policy { Operations, Features, Quality, Rest }
    private const uint IncidentSeed = 1972u; // 初回公開直後に両シナリオで障害が発生する。

    [TestCase("household")]
    [TestCase("business")]
    public void ResumeDuringResponseAndReport_MatchesUninterruptedPlayBeyondWeek24(string product)
    {
        var baseline = ProductCatalog.Create(product, IncidentSeed);
        var resumed = ProductCatalog.Create(product, IncidentSeed);
        for (int week = 1; week <= 26; ++week)
        {
            Plan(baseline, Policy.Operations);
            Plan(resumed, Policy.Operations);
            if (week == 3)
            {
                Assert.IsTrue(resumed.Incidents.Active);
                Assert.IsTrue(resumed.Customers.Inquiries.Any(q => !q.Resolved));
                Assert.Greater(resumed.AllocatedHours, 0);
                resumed = RoundTrip(resumed, false);
                CollectionAssert.AreEqual(
                    baseline.GetAllocations().Select(a => (a.EmployeeId, a.TaskId, a.Hours)),
                    resumed.GetAllocations().Select(a => (a.EmployeeId, a.TaskId, a.Hours)));
            }

            TestDecisions.ChooseSmallScope(baseline);
            baseline.AdvanceWeek();
            TestDecisions.ChooseSmallScope(resumed);
            resumed.AdvanceWeek();
            if (week == 12) resumed = RoundTrip(resumed, true);
            AssertSameOutcome(baseline, resumed);
        }

        Assert.AreEqual(27, resumed.CurrentWeek);
        Assert.AreEqual(resumed.Features.Count, resumed.Releases.Count);
        int nextRelease = resumed.Releases[1].Week;
        var beforeNext = resumed.History.Where(w => w.Week < nextRelease).ToList();
        Assert.IsTrue(beforeNext.Any(w => w.Incidents.Recovered));
        Assert.IsTrue(beforeNext.Any(w => w.Customers.Inquiries.Any(q => q.Resolved)));
        Assert.IsTrue(beforeNext.SelectMany(w => w.Tasks).Any(t => t.Type == TaskType.Testing && t.CompletedThisWeek));
    }

    private static GameSimulation RoundTrip(GameSimulation game, bool reportOpen)
    {
        string path = Path.Combine(Path.GetTempPath(), "hamware-" + Guid.NewGuid().ToString("N") + ".sav");
        try
        {
            Assert.IsTrue(GameSave.TryWrite(path, game, reportOpen, out var error), error);
            Assert.IsTrue(GameSave.TryRead(path, out var loaded, out var open, out error), error);
            Assert.AreEqual(reportOpen, open);
            Assert.AreNotSame(game, loaded);
            AssertSameOutcome(game, loaded);
            return loaded;
        }
        finally { File.Delete(path); }
    }

    private static void AssertSameOutcome(GameSimulation expected, GameSimulation actual)
    {
        Assert.AreEqual(expected.CurrentWeek, actual.CurrentWeek);
        Assert.AreEqual(expected.Seed, actual.Seed);
        Assert.AreEqual(expected.RandomState, actual.RandomState);
        Assert.AreEqual(expected.Product.Quality, actual.Product.Quality);
        Assert.AreEqual(expected.Product.TechnicalDebt, actual.Product.TechnicalDebt);
        Assert.AreEqual(expected.Customers.Count, actual.Customers.Count);
        Assert.AreEqual(expected.Customers.Satisfaction, actual.Customers.Satisfaction);
        CollectionAssert.AreEqual(expected.Employees.Select(e => (e.Id, e.AvailableHours, e.Fatigue)),
            actual.Employees.Select(e => (e.Id, e.AvailableHours, e.Fatigue)));
        foreach (var employee in expected.Employees)
        {
            var restored = actual.Employees.Single(e => e.Id == employee.Id);
            foreach (SkillType type in System.Enum.GetValues(typeof(SkillType)))
            {
                employee.TryGetSkill(type, out var skill);
                restored.TryGetSkill(type, out var copy);
                Assert.AreEqual(skill?.Level, copy?.Level);
                Assert.AreEqual(employee.GetExperience(type), restored.GetExperience(type));
            }
            foreach (TechnologyId tech in System.Enum.GetValues(typeof(TechnologyId)))
                Assert.AreEqual(employee.TechnologyHours(tech), restored.TechnologyHours(tech));
        }
        CollectionAssert.AreEqual(expected.Tasks.Select(t => (t.Id, t.Purpose, t.SourceId, t.CompletedProgressHours)),
            actual.Tasks.Select(t => (t.Id, t.Purpose, t.SourceId, t.CompletedProgressHours)));
        CollectionAssert.AreEqual(expected.Releases.Select(r => (r.FeatureId, r.Week)),
            actual.Releases.Select(r => (r.FeatureId, r.Week)));
        CollectionAssert.AreEqual(expected.History.Select(w => (w.Week, w.Incidents.TaskId, w.Incidents.Recovered, w.Customers.Summary)),
            actual.History.Select(w => (w.Week, w.Incidents.TaskId, w.Incidents.Recovered, w.Customers.Summary)));
        CollectionAssert.AreEqual(expected.Customers.Inquiries.Select(q => (q.Id, q.Topic, q.Source, q.Age, q.Resolved)),
            actual.Customers.Inquiries.Select(q => (q.Id, q.Topic, q.Source, q.Age, q.Resolved)));
    }

    [TestCase("household")]
    [TestCase("business")]
    public void LiveProduct_StaysConsistentFor250WeeksIncludingUnattendedIntervals(string product)
    {
        var game = ProductCatalog.Create(product, IncidentSeed);
        for (int week = 1; week <= 250; ++week)
        {
            // 50週ごとに10週の無人運転を挟み、滞留した対応タスクの重複も検出する。
            if ((week - 1) % 50 < 40) Plan(game, Policy.Operations);
            Assert.AreEqual(game.TotalWeeklyHours, game.AvailableHours + game.AllocatedHours);
            int assigned = game.AllocatedHours;
            TestDecisions.ChooseSmallScope(game);
            var result = game.AdvanceWeek();
            Assert.AreEqual(assigned, result.WorkedHours);
            Assert.AreEqual(week, game.History.Count);
            Assert.AreEqual(game.TotalWeeklyHours, game.AvailableHours);
            Assert.AreEqual(0, game.AllocatedHours);
            Assert.That(game.Product.Quality, Is.InRange(0m, 100m));
            Assert.That(game.Product.TechnicalDebt, Is.InRange(0m, 100m));
            Assert.That(game.Customers.Satisfaction, Is.InRange(0m, 100m));
            Assert.That(game.Customers.Count, Is.InRange(0, 1000000));
            Assert.IsTrue(game.Employees.All(e => e.Fatigue >= 0m && e.Fatigue <= 100m));
            Assert.IsTrue(game.Tasks.All(t => t.CompletedProgressHours >= 0m && t.CompletedProgressHours <= t.RequiredProgressHours));

            var open = game.Tasks.Where(t => !t.IsCompleted).ToList();
            var incoming = game.Customers.Inquiries.Where(q => !q.Resolved).ToList();
            Assert.LessOrEqual(incoming.Count, 5);
            CollectionAssert.AreEquivalent(incoming.Select(q => (q.Id, q.TaskId)),
                open.Where(t => t.Purpose == TaskPurpose.Answer).Select(t => (t.SourceId, t.Id)));
            var recoveries = open.Where(t => t.Purpose == TaskPurpose.Recovery).ToList();
            Assert.AreEqual(game.Incidents.Active ? 1 : 0, recoveries.Count);
            if (game.Incidents.Active) Assert.AreEqual(game.Incidents.TaskId, recoveries.Single().Id);
            CollectionAssert.AllItemsAreUnique(open.Where(t => t.Purpose == TaskPurpose.Improvement).Select(t => t.Type));
        }
        CollectionAssert.AllItemsAreUnique(game.Tasks.Select(t => t.Id));
        foreach (var purpose in new[] { TaskPurpose.Recovery, TaskPurpose.Answer, TaskPurpose.Faq })
        {
            var tasks = game.Tasks.Where(t => t.Purpose == purpose).ToList();
            Assert.IsNotEmpty(tasks);
            CollectionAssert.AllItemsAreUnique(tasks.Select(t => t.SourceId));
        }
        Assert.AreEqual(game.History.Count(w => w.Incidents.Started), game.Tasks.Count(t => t.Purpose == TaskPurpose.Recovery));
        Assert.AreEqual(game.Features.Count, game.Releases.Count);
        RoundTrip(game, true);
    }

    [TestCase("household")]
    [TestCase("business")]
    public void ComparePolicies_FromIdenticalStarts_WithoutPrescribingAWinner(string product)
    {
        TestContext.WriteLine("product,seed,policy,firstReleaseWeek,features,progress,incidents,recoveryHours,supportHours,meanFatigue,finalSatisfaction,customers");
        foreach (uint seed in new[] { IncidentSeed, 0x5820B79Cu, 0xC6132E85u })
        foreach (var policy in new[] { Policy.Features, Policy.Quality, Policy.Rest })
        {
            var game = ProductCatalog.Create(product, seed);
            for (int week = 1; week <= 24; ++week)
            {
                Plan(game, policy);
                TestDecisions.ChooseSmallScope(game);
                game.AdvanceWeek();
            }

            Assert.IsNotEmpty(game.Releases);
            var support = game.Tasks.Where(t => t.Purpose == TaskPurpose.Answer || t.Purpose == TaskPurpose.Faq)
                .Select(t => t.Id).ToList();
            long supportHours = game.History.SelectMany(w => w.Tasks).Where(t => support.Contains(t.TaskId)).Sum(t => t.WorkedHours);
            var fatigue = game.History.SelectMany(w => w.Employees).Average(e => e.FatigueAfter);
            var progress = game.History.Sum(w => w.AppliedProgress);
            int incidents = game.History.Count(w => w.Incidents.Started);
            int recoveryHours = game.History.Sum(w => w.Incidents.WorkedHours);
            TestContext.WriteLine(FormattableString.Invariant(
                $"{product},{seed},{policy},{game.Releases[0].Week},{game.Releases.Count},{progress:F2},{incidents},{recoveryHours},{supportHours},{fatigue:F2},{game.Customers.Satisfaction:F2},{game.Customers.Count}"));
        }
    }

    // 検証用の単純な配分。1人1件、同順位では登録順。未配分時間は休養とする。
    private static void Plan(GameSimulation game, Policy policy)
    {
        int week = game.CurrentWeek;
        foreach (var feature in game.Features.ToList())
        {
            if (policy == Policy.Operations && game.Releases.Count > 0 &&
                !game.Tasks.Any(t => t.Type == TaskType.Testing && t.IsCompleted)) break;
            if (game.CanRelease(feature.Id, out _))
            {
                if (feature.Id == "ux") TestDecisions.ExcludeDate(game);
                Assert.IsTrue(game.TryRelease(feature.Id, out var error), error);
            }
        }
        if (policy == Policy.Quality && (week - 1) % 4 == 0)
            AddIfNeeded(game, TaskType.Testing);
        if (policy == Policy.Operations && (week - 3) % 6 == 0)
            AddIfNeeded(game, week % 12 == 3 ? TaskType.Testing : TaskType.Architecture);

        var queue = game.Tasks.Where(t => !t.IsCompleted && game.GetBlockers(t).Count == 0)
            .OrderBy(t => Priority(t.Purpose, policy));
        var team = game.Employees.ToList();
        var calculator = new ProductivityCalculator();
        foreach (var task in queue.Take(team.Count))
        {
            var profile = TaskSkillProfiles.Get(task.Type);
            decimal Rate(Employee e) => calculator.CalculateProgress(e, profile, 1);
            var employee = team.OrderByDescending(Rate).First();
            team.Remove(employee);
            decimal multiplier = TaskProductProfiles.Get(task.Type).IsDebtSensitive
                ? ProductHealthCalculator.CalculateProductivityMultiplier(game.Product.TechnicalDebt) : 1m;
            decimal remaining = task.RequiredProgressHours - task.CompletedProgressHours;
            int estimate = (int)Math.Ceiling(remaining / (Rate(employee) * multiplier));
            int budget = Math.Min(employee.AvailableHours, policy == Policy.Rest ? 30 : 40);
            Assert.IsTrue(game.TryAllocateHours(employee, task, Math.Min(budget, estimate)));
        }
    }

    private static void AddIfNeeded(GameSimulation game, TaskType type)
    {
        if (game.Tasks.Any(t => t.Purpose == TaskPurpose.Improvement && t.Type == type && !t.IsCompleted)) return;
        Assert.IsTrue(game.TryAddImprovement(type, out var reason), reason);
    }

    private static int Priority(TaskPurpose purpose, Policy policy)
    {
        if (policy == Policy.Operations)
        {
            if (purpose == TaskPurpose.Recovery) return 0;
            if (purpose == TaskPurpose.Answer) return 1;
            if (purpose == TaskPurpose.Improvement) return 2;
            return purpose == TaskPurpose.Standard ? 3 : 4;
        }
        if (purpose == TaskPurpose.Improvement) return 0;
        if (purpose == TaskPurpose.Standard) return 1;
        if (purpose == TaskPurpose.Recovery) return 2;
        return purpose == TaskPurpose.Answer ? 3 : 4;
    }
}
