using System;
using System.Linq;
using NUnit.Framework;

public class RecruitmentTests
{
    [TestCase("household", 0u)]
    [TestCase("business", uint.MaxValue)]
    public void CandidateTemplatesAreReproducibleAndDoNotConsumeEventDraws(string product, uint seed)
    {
        var a = ProductCatalog.Create(product, seed);
        var b = ProductCatalog.Create(product, seed);
        Assert.AreEqual(seed, a.RandomState);
        Assert.AreEqual(3, a.Candidates.Count);
        Assert.AreEqual(3, a.Candidates.Select(c => c.Skills[0].Type).Distinct().Count());
        CollectionAssert.AreEqual(a.Candidates.Select(c => (c.Id, c.EmployeeId, c.Name, c.Template)),
            b.Candidates.Select(c => (c.Id, c.EmployeeId, c.Name, c.Template)));
        CollectionAssert.AreEqual(a.Candidates.SelectMany(c => c.Skills).Select(s => (s.Type, s.Level)),
            b.Candidates.SelectMany(c => c.Skills).Select(s => (s.Type, s.Level)));
        Assert.IsTrue(a.Candidates.All(c => c.Skills.All(s => s.Level >= 1 && s.Level <= 5)));
        Assert.AreEqual(2, a.RemainingHireSlots);
        Assert.AreEqual(80, a.TotalWeeklyHours);
    }

    [Test]
    public void InterviewSharesHoursWithDevelopmentAndUsesExactTimeAcrossWeeks()
    {
        var g = ProductCatalog.Create("household");
        var a = g.Employees[0];
        var b = g.Employees[1];
        var c = g.Candidates.First();
        Assert.IsFalse(g.TrySetInterviewHours(a, "missing", 1, out _));
        Assert.IsFalse(g.TrySetInterviewHours(new Employee(a.Name, 40), c.Id, 1, out _));
        Assert.IsFalse(g.TrySetInterviewHours(a, c.Id, -1, out _));
        Assert.IsTrue(g.TryAllocateHours(a, g.Tasks[0], 38));
        Assert.IsFalse(g.TrySetInterviewHours(a, c.Id, 3, out var message));
        StringAssert.Contains("残り", message);
        Assert.IsTrue(g.TrySetInterviewHours(a, c.Id, 2, out _));
        Assert.IsTrue(g.TrySetInterviewHours(b, c.Id, 4, out _));
        Assert.IsFalse(g.TrySetInterviewHours(a, c.Id, int.MaxValue, out _));
        Assert.IsTrue(g.TrySetInterviewHours(b, c.Id, 0, out _));
        Assert.AreEqual(40, b.AvailableHours);
        Assert.AreEqual(40, g.AllocatedHours);
        Assert.IsFalse(g.TryHire(b, c.Id, out _));
        g.AdvanceWeek();
        Assert.AreEqual(2, c.InterviewedHours);
        Assert.AreEqual(2m, a.GetExperience(SkillType.Management));
        Assert.Greater(a.Fatigue, 0m);
        Assert.IsTrue(g.TrySetInterviewHours(a, c.Id, 3, out _));
        Assert.IsFalse(g.TrySetInterviewHours(b, c.Id, 4, out _));
        Assert.AreEqual(40, b.AvailableHours);
        Assert.IsTrue(g.TrySetInterviewHours(b, c.Id, 3, out _));
        Assert.IsFalse(g.TryHire(b, c.Id, out _));
        var report = g.AdvanceWeek();
        Assert.AreEqual(6, report.WorkedHours);
        Assert.AreEqual(6m, report.Tasks.Single().AppliedProgress);
        Assert.AreEqual(2, report.Tasks.Single().Contributions.Count);
        Assert.IsTrue(c.Interviewed);
        Assert.IsFalse(g.TrySetInterviewHours(a, c.Id, 1, out _));
        Assert.AreEqual(0, g.AllocatedHours);
    }

    [Test]
    public void ReservationsCanBeCancelledAndNewStaffWorkOnlyFromFollowingWeek()
    {
        var g = ProductCatalog.Create("business");
        var a = g.Employees[0];
        var b = g.Employees[1];
        var c = g.Candidates.Last();
        Assert.IsTrue(g.TrySetInterviewHours(a, c.Id, 8, out _));
        g.AdvanceWeek();
        Assert.IsTrue(g.TryAllocateHours(a, g.Tasks[0], 37));
        Assert.IsFalse(g.TryHire(a, c.Id, out var reason));
        StringAssert.Contains("4h", reason);
        Assert.AreEqual(3, a.AvailableHours);
        Assert.AreEqual(2, g.RemainingHireSlots);
        Assert.IsTrue(g.TryHire(b, c.Id, out _));
        Assert.IsFalse(g.TryHire(b, c.Id, out _));
        Assert.IsFalse(g.TryHire(a, c.Id, out _));
        Assert.AreEqual(36, b.AvailableHours);
        Assert.IsTrue(g.TryCancelHire(c.Id, out _));
        Assert.AreEqual(40, b.AvailableHours);
        Assert.AreEqual(2, g.RemainingHireSlots);
        Assert.IsFalse(g.TryCancelHire(c.Id, out _));
        Assert.IsTrue(g.TryHire(b, c.Id, out _));
        Assert.AreEqual(80, g.TotalWeeklyHours);
        Assert.AreEqual(39, g.AvailableHours);
        Assert.AreEqual(2, g.Employees.Count);
        TestDecisions.ChooseSmallScope(g);
        var report = g.AdvanceWeek();
        Assert.AreEqual(2, report.Employees.Count);
        Assert.AreEqual(41, report.WorkedHours);
        Assert.IsTrue(c.Joined);
        Assert.IsNull(g.HiringOwner(c.Id));
        Assert.AreEqual(120, g.AvailableHours);
        Assert.AreEqual(1, g.RemainingHireSlots);
        Assert.IsFalse(g.TryCancelHire(c.Id, out _));
        Assert.IsFalse(g.TryHire(b, c.Id, out _));
        var employee = g.Employees.Single(e => e.Id == c.EmployeeId);
        Assert.AreEqual(c.Name, employee.Name);
        Assert.AreEqual(0m, employee.Fatigue);
        Assert.AreEqual(40, employee.AvailableHours);
        CollectionAssert.AreEqual(c.Skills.Select(s => (s.Type, s.Level)),
            employee.Skills.Select(s => (s.Type, s.Level)));
        Assert.IsTrue(Enum.GetValues(typeof(SkillType)).Cast<SkillType>().All(t => employee.GetExperience(t) == 0m));
        // CS候補も未習得の開発業務を担当し、通常の社員として成長する。
        var task = new DevelopmentTask("画面", 100, TaskType.FrontendImplementation);
        g.AddTask(task);
        Assert.IsTrue(g.TryAllocateHours(employee, task, 40));
        g.AdvanceWeek();
        Assert.IsTrue(employee.TryGetSkill(SkillType.Frontend, out var frontend));
        Assert.AreEqual(1, frontend.Level);
        Assert.IsFalse(c.Skills.Any(s => s.Type == SkillType.Frontend));
    }

    [Test]
    public void LastSlotBlocksWastedInterviewsAndThirdHire()
    {
        var g = ProductCatalog.Create("household");
        var e = g.Employees[0];
        foreach (var c in g.Candidates.Take(2)) Assert.IsTrue(g.TrySetInterviewHours(e, c.Id, 8, out _));
        g.AdvanceWeek();
        Assert.IsTrue(g.TryHire(e, "engineer", out _));
        Assert.IsTrue(g.TrySetInterviewHours(e, "cs", 2, out _));
        Assert.IsFalse(g.TryHire(e, "pm", out var conflict));
        StringAssert.Contains("おはなし", conflict);
        Assert.AreEqual(34, e.AvailableHours);
        Assert.IsTrue(g.TrySetInterviewHours(e, "cs", 0, out _));
        Assert.IsTrue(g.TryHire(e, "pm", out _));
        Assert.IsFalse(g.TrySetInterviewHours(e, "cs", 1, out var full));
        StringAssert.Contains("満員", full);
        Assert.AreEqual(0, g.RemainingHireSlots);
        Assert.AreEqual(32, e.AvailableHours);
        g.AdvanceWeek();
        Assert.AreEqual(4, g.Employees.Select(x => x.Id).Distinct().Count());
        Assert.AreEqual(160, g.TotalWeeklyHours);
        Assert.IsFalse(g.TryHire(e, "cs", out full));
        StringAssert.Contains("満員", full);
        Assert.AreEqual(0, g.AllocatedHours);
    }

    [Test]
    public void FailureDuringWeeklyDrawPreservesReservationUntilSuccessfulRetry()
    {
        var g = ProductCatalog.Create("household", 17);
        for (int i = 0; i < 2; i++) Assert.IsTrue(g.TryAllocateHours(g.Employees[i], g.Tasks[i], 40));
        g.AdvanceWeek();
        Assert.IsTrue(g.TryRelease(g.Features[0].Id, out _));
        var a = g.Employees[0];
        Assert.IsTrue(g.TrySetInterviewHours(a, "pm", 8, out _));
        g.AdvanceWeek();
        Assert.IsTrue(g.TryHire(a, "pm", out _));
        uint state = g.RandomState;
        g.DrawOverride = () => throw new InvalidOperationException();
        Assert.Throws<InvalidOperationException>(() => g.AdvanceWeek());
        Assert.AreEqual(2, g.Employees.Count);
        Assert.AreEqual(state, g.RandomState);
        Assert.AreSame(a, g.HiringOwner("pm"));
        Assert.AreEqual(36, a.AvailableHours);
        Assert.AreEqual(1, g.RemainingHireSlots);
        g.DrawOverride = null;
        g.AdvanceWeek();
        Assert.AreEqual(3, g.Employees.Count);
        Assert.AreEqual(1, g.RemainingHireSlots);
    }
}
