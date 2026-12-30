using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

public class ProductCatalogTests
{
    [TestCase("household", false, "入力", "グラフ", "UX")]
    [TestCase("business", true, "CSV", "権限", "監査ログ")]
    public void Catalog_CreatesIndependentPlayableGames(string id, bool business, string a, string b, string c)
    {
        var first = ProductCatalog.Create(id, 42);
        var second = ProductCatalog.Create(id, 42);
        Assert.AreEqual(id, first.Definition.Id);
        Assert.AreEqual(business, first.Definition.IsBusiness);
        Assert.AreEqual(first.Definition.InitialDebt, first.Product.TechnicalDebt);
        Assert.AreEqual(first.Definition.InitialQuality, first.Product.Quality);
        Assert.AreNotSame(first.Product, second.Product);
        Assert.AreNotSame(first.Employees[0], second.Employees[0]);
        Assert.AreNotSame(first.Tasks[0], second.Tasks[0]);
        var ids = first.Tasks.Select(t => t.Id).Concat(first.Employees.Select(e => e.Id)).ToList();
        Assert.IsFalse(ids.Contains(Guid.Empty));
        Assert.AreEqual(ids.Count, ids.Distinct().Count());
        foreach (var keyword in new[] { a, b, c })
            Assert.IsTrue(first.Tasks.Any(t => t.Name.Contains(keyword)));
        Assert.Greater(first.Features.Select(f => f.Benefit).Distinct().Count(), 1);
        Assert.IsFalse(first.TryAllocateHours(second.Employees[0], first.Tasks[0], 1));

        Assert.IsTrue(first.TryAllocateHours(first.Employees[0], first.Tasks[0], 40));
        TestDecisions.ChooseSmallScope(first);
        first.AdvanceWeek();
        Assert.IsTrue(first.Tasks[0].IsCompleted);
        Assert.Greater(first.Employees[0].Fatigue, 0m);
        Assert.Greater(first.Product.TechnicalDebt, second.Product.TechnicalDebt);
        Assert.AreEqual(0m, second.Employees[0].Fatigue);
        Assert.AreEqual(0m, second.Tasks[0].CompletedProgressHours);
        Assert.AreEqual(1, second.CurrentWeek);
    }

    [Test]
    public void Creation_RejectsUnknownOrIncompleteDefinitions_AndProtectsCatalog()
    {
        Assert.Throws<ArgumentException>(() => ProductCatalog.Create("not-a-product"));
        Assert.Throws<ArgumentException>(() => ProductCatalog.Create(null));
        var missingTeam = new ProductDefinition("demo", "テスト", false, 0, 60, game => { });
        Assert.Throws<InvalidOperationException>(() => missingTeam.Create(1));
        Assert.Throws<NotSupportedException>(() => ((IList<ProductDefinition>)ProductCatalog.All).Clear());
    }

    [Test]
    public void Prerequisites_RejectInvalidGraphs_WithoutChangingPriorEdgesOrWork()
    {
        var game = new GameSimulation();
        var employee = new Employee("ハム", 40);
        game.AddEmployee(employee);
        var tasks = Enumerable.Range(0, 4).Select(_ => new DevelopmentTask("同名", 10, TaskType.Database)).ToArray();
        foreach (var task in tasks) game.AddTask(task);
        Assert.IsTrue(game.TrySetPrerequisites(tasks[1], new[] { tasks[0].Id }));
        var work = new[] { tasks[1].Id };
        Assert.IsTrue(game.TrySetPrerequisites(tasks[2], work));
        work[0] = Guid.Empty;
        Assert.IsTrue(game.TryAllocateHours(employee, tasks[3], 10));

        Assert.IsFalse(game.TrySetPrerequisites(tasks[0], new[] { tasks[2].Id }));
        Assert.IsFalse(game.TrySetPrerequisites(tasks[2], new[] { tasks[2].Id }));
        Assert.IsFalse(game.TrySetPrerequisites(tasks[2], new[] { tasks[0].Id, Guid.NewGuid() }));
        Assert.IsFalse(game.TrySetPrerequisites(tasks[2], new[] { tasks[0].Id, tasks[0].Id }));
        Assert.IsFalse(game.TrySetPrerequisites(tasks[3], new[] { tasks[0].Id }));
        Assert.IsFalse(game.TrySetPrerequisites(new DevelopmentTask("未登録", 10, TaskType.Database), work));
        Assert.AreEqual(4, game.Tasks.Count);
        Assert.AreEqual(30, game.AvailableHours);
        Assert.AreEqual(10, game.GetAllocatedHours(employee, tasks[3]));
        CollectionAssert.AreEqual(new[] { tasks[1].Id }, game.GetPrerequisites(tasks[2]));
        CollectionAssert.AreEqual(new[] { tasks[1] }, game.GetBlockers(tasks[2]));
        Assert.IsEmpty(game.GetBlockers(tasks[0]));
    }

    [Test]
    public void Prerequisites_OnlyOpenAfterAllParentsHaveBeenCompleted()
    {
        var game = ProductCatalog.Create("household");
        var task = game.Tasks.Single(t => t.Name.Contains("UX"));
        Assert.AreEqual(2, game.GetBlockers(task).Count);
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks[0], 40));
        Assert.IsFalse(game.TrySetAllocatedHours(game.Employees[1], task, 15, out var reason));
        Assert.AreEqual(AllocationFailure.UnmetPrerequisite, reason);
        Assert.AreEqual(40, game.AvailableHours);
        game.AdvanceWeek();
        CollectionAssert.AreEqual(new[] { game.Tasks[1] }, game.GetBlockers(task));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], game.Tasks[1], 40));
        Assert.IsFalse(game.TryAllocateHours(game.Employees[0], task, 10));
        game.AdvanceWeek();
        Assert.AreEqual(0m, task.CompletedProgressHours);
        Assert.IsEmpty(game.GetBlockers(task));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], task, 20));
    }

    [TestCase("household")]
    [TestCase("business")]
    public void Release_RequiresCompletedWork_AndIsReportedExactlyOnce(string id)
    {
        var game = ProductCatalog.Create(id);
        var feature = game.Features[0];
        Assert.IsFalse(game.TryRelease("unknown", out _));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks[0], 40));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], game.Tasks[1], 40));
        Assert.IsFalse(game.TryRelease(feature.Id, out var reason));
        StringAssert.Contains(game.Tasks[0].Name, reason);
        TestDecisions.ChooseSmallScope(game);
        Assert.IsEmpty(game.AdvanceWeek().Releases);
        var debt = game.Product.TechnicalDebt;
        var quality = game.Product.Quality;
        Assert.IsTrue(game.CanRelease(feature.Id, out _));
        Assert.IsEmpty(game.Releases);
        Assert.IsTrue(game.TryRelease(feature.Id, out _));
        Assert.IsFalse(game.TryRelease(feature.Id, out _));
        Assert.AreEqual(2, game.Releases.Single().Week);
        var report = game.AdvanceWeek();
        Assert.AreEqual(feature.Id, report.Releases.Single().FeatureId);
        Assert.AreEqual(debt, game.Product.TechnicalDebt);
        Assert.AreEqual(quality, game.Product.Quality);
        Assert.IsFalse(game.TryRelease(feature.Id, out _));
        Assert.IsEmpty(game.AdvanceWeek().Releases);
        Assert.AreEqual(1, game.Releases.Count);
        Assert.AreEqual(1, report.Releases.Count);
    }

    [Test]
    public void FeatureRegistration_RejectsDuplicateIdsOrForeignTasks_AndPreservesPriorReleases()
    {
        var game = ProductCatalog.Create("household");
        var feature = game.Features[0];
        Assert.Throws<ArgumentException>(() => game.RegisterFeature(feature.Id, "重複", 1, game.Tasks[0]));
        var foreign = ProductCatalog.Create("household").Tasks[0];
        Assert.Throws<ArgumentException>(() => game.RegisterFeature("foreign", "別ゲーム", 1, foreign));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.Tasks[0], 40));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], game.Tasks[1], 40));
        game.AdvanceWeek();
        Assert.IsTrue(game.TryRelease(feature.Id, out _));
        game.RegisterFeature("more", "追加", 2, game.Tasks[2]);
        Assert.AreEqual(feature.Id, game.Releases.Single().FeatureId);
        Assert.IsFalse(game.TryRelease("more", out _));
        Assert.IsFalse(game.TryRelease(feature.Id, out _));
    }

    [Test]
    public void Improvement_RejectsDuplicates_AllowsNewWorkAfterCompletion()
    {
        var game = ProductCatalog.Create("household");
        var start = game.Tasks.Count;
        Assert.IsFalse(game.TryAddImprovement(TaskType.Management, out _));
        Assert.IsTrue(game.TryAddImprovement(TaskType.Testing, out _));
        var test = game.Tasks.Last();
        Assert.IsTrue(game.TryAddImprovement(TaskType.Architecture, out _));
        Assert.IsFalse(game.TryAddImprovement(TaskType.Testing, out _));
        Assert.IsFalse(game.TryAddImprovement(TaskType.Architecture, out _));
        Assert.AreEqual(start + 2, game.Tasks.Count);
        Assert.AreEqual(TaskPurpose.Improvement, test.Purpose);
        Assert.IsTrue(game.TryAllocateHours(game.Employees[1], test, 30));
        var quality = game.Product.Quality;
        var report = game.AdvanceWeek();
        Assert.Greater(report.Product.QualityAfter, quality);
        Assert.IsTrue(game.TryAddImprovement(TaskType.Testing, out _));
        Assert.AreNotEqual(test.Id, game.Tasks.Last().Id);
        Assert.AreEqual(report.Product.QualityAfter, game.AdvanceWeek().Product.QualityAfter);
    }
}
