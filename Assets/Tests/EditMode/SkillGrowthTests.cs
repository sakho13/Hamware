using System;
using System.Linq;
using NUnit.Framework;

public class SkillGrowthTests
{
    private static DevelopmentTask Assign(GameSimulation game, Employee employee, int hours,
        TaskType kind = TaskType.FrontendImplementation, int required = 1000)
    {
        var task = new DevelopmentTask("実務", required, kind);
        game.AddTask(task);
        Assert.IsTrue(game.TryAllocateHours(employee, task, hours));
        return task;
    }

    [Test]
    public void SplitAndRepeatedAssignmentsUseOnlyFinalWorkedHours()
    {
        var game = new GameSimulation();
        var single = new Employee("一括", 40);
        var split = new Employee("分割", 40);
        var idle = new Employee("休養", 40);
        foreach (var employee in new[] { single, split, idle }) game.AddEmployee(employee);
        var task = Assign(game, single, 7, TaskType.BackendImplementation);
        Assert.IsTrue(game.TryAllocateHours(single, task, 3));
        for (int i = 0; i < 10; i++) Assign(game, split, 1, TaskType.BackendImplementation);
        Assert.IsFalse(game.TryAllocateHours(split, task, 31));
        game.AdvanceWeek();
        foreach (var employee in new[] { single, split })
        {
            Assert.AreEqual(7m, employee.GetExperience(SkillType.Backend));
            Assert.AreEqual(2m, employee.GetExperience(SkillType.Database));
            Assert.AreEqual(1m, employee.GetExperience(SkillType.Testing));
            Assert.AreEqual(0m, employee.GetExperience(SkillType.Frontend));
            Assert.IsEmpty(employee.Skills);
        }
        var result = game.LastWeekResult.Employees.Single(e => e.EmployeeId == split.Id);
        var testing = result.Growth.Single(g => g.Type == SkillType.Testing);
        Assert.AreEqual(10, testing.Sources.Select(s => s.TaskId).Distinct().Count());
        Assert.IsTrue(testing.Sources.All(s => s.Points == 0.1m));
        Assert.IsEmpty(game.LastWeekResult.Employees.Single(e => e.EmployeeId == idle.Id).Growth);
    }

    [Test]
    public void UnlockAtWeekEnd_AllTasksKeepOriginalRate_AndRemainderCarries()
    {
        var game = new GameSimulation(initialTechnicalDebt: 0m);
        var employee = new Employee("新人", 40);
        game.AddEmployee(employee);
        Assign(game, employee, 20);
        game.AdvanceWeek();
        var first = game.LastWeekResult.Employees.Single().Growth.Single();
        Assert.IsNull(first.LevelAfter);
        Assert.IsFalse(employee.TryGetSkill(SkillType.Frontend, out _));
        Assert.AreEqual(20m, employee.GetExperience(SkillType.Frontend));
        var left = Assign(game, employee, 20);
        var right = Assign(game, employee, 8);
        Assert.IsEmpty(employee.Skills);
        game.AdvanceWeek();
        Assert.AreEqual(10m, left.CompletedProgressHours);
        Assert.AreEqual(4m, right.CompletedProgressHours);
        var gain = game.LastWeekResult.Employees.Single().Growth.Single();
        Assert.AreEqual(20m, gain.ExperienceBefore);
        Assert.AreEqual(28m, gain.Earned);
        Assert.IsNull(gain.LevelBefore);
        Assert.AreEqual(1, gain.LevelAfter);
        Assert.AreEqual(8m, employee.GetExperience(SkillType.Frontend));
        Assert.AreEqual(1, employee.Skills.Single().Level);
        var next = Assign(game, employee, 8);
        game.AdvanceWeek();
        Assert.AreEqual(6m, next.CompletedProgressHours);
        game.AdvanceWeek();
        Assert.AreEqual(16m, employee.GetExperience(SkillType.Frontend));
        Assert.IsEmpty(game.LastWeekResult.Employees.Single().Growth);
        Assert.AreEqual(20m, first.ExperienceAfter);
        Assert.IsNull(first.LevelAfter);
    }

    [Test]
    public void ActualHoursIgnoreDebtFatigueAndProgressCap()
    {
        var game = new GameSimulation(initialTechnicalDebt: 80m);
        var employee = new Employee("先輩", 40, new[] { new Skill(SkillType.Frontend, 2) }, 80m);
        game.AddEmployee(employee);
        var capped = Assign(game, employee, 10, required: 1);
        var ordinary = Assign(game, employee, 10);
        game.AdvanceWeek();
        Assert.AreEqual(1m, capped.CompletedProgressHours);
        Assert.Less(ordinary.CompletedProgressHours, 10m);
        Assert.AreEqual(20m, employee.GetExperience(SkillType.Frontend));
        Assert.AreEqual(2, employee.Skills.Single().Level);
        employee.AddSkill(new Skill(SkillType.Frontend, 2));
        Assert.AreEqual(20m, employee.GetExperience(SkillType.Frontend));
        employee.AddSkill(new Skill(SkillType.Frontend, 3));
        Assert.AreEqual(0m, employee.GetExperience(SkillType.Frontend));
        Assert.AreEqual(3, employee.Skills.Single().Level);
    }

    [Test]
    public void CapDiscardsOverflowAndDoesNotRedistributeIt()
    {
        var game = new GameSimulation();
        var employee = new Employee("熟練", 700);
        game.AddEmployee(employee);
        Assign(game, employee, 700);
        game.AdvanceWeek();
        var growth = game.LastWeekResult.Employees.Single().Growth.Single();
        Assert.AreEqual(600m, growth.Earned);
        Assert.AreEqual(700m, growth.Sources.Single().Points);
        Assert.AreEqual(5, employee.Skills.Single().Level);
        Assert.AreEqual(0m, employee.GetExperience(SkillType.Frontend));
        Assign(game, employee, 1);
        game.AdvanceWeek();
        Assert.IsEmpty(game.LastWeekResult.Employees.Single().Growth);
        Assert.AreEqual(5, employee.Skills.Single().Level);
        Assert.AreEqual(0, SkillGrowth.Threshold(5));
        Assert.Throws<ArgumentOutOfRangeException>(() => SkillGrowth.Threshold(0));
        Assert.Throws<ArgumentOutOfRangeException>(() => SkillGrowth.Threshold(6));
    }

    [Test]
    public void InconsistentHoursAndStalePreparationCannotOverwriteSkills()
    {
        var employee = new Employee("検証", 40);
        Assert.IsTrue(employee.TryConsumeHours(2));
        Assert.Throws<InvalidOperationException>(() => employee.PrepareWeekCompletion(Array.Empty<TaskWeekResult>()));
        var pending = employee.PrepareWeekCompletion();
        employee.AddSkill(new Skill(SkillType.Backend, 3));
        Assert.Throws<InvalidOperationException>(() => pending.Commit());
        Assert.AreEqual(38, employee.AvailableHours);
        Assert.AreEqual(3, employee.Skills.Single().Level);
    }
}
