using System;
using System.Linq;
using System.Runtime.CompilerServices;
using NUnit.Framework;

public class PrototypeSessionTests
{
    [Test]
    public void Technology_RolesKeepSqlSeparateAndCombineFirebase()
    {
        CollectionAssert.AreEqual(new[] { (TechnologyId.React, "画面"), (TechnologyId.NodeJs, "API"),
            (TechnologyId.PostgreSql, "DB") }, PrototypePresentation.StackRoles(TechnologyStack.Sql));
        CollectionAssert.AreEqual(new[] { (TechnologyId.React, "画面"), (TechnologyId.Firebase, "API・DB") },
            PrototypePresentation.StackRoles(TechnologyStack.Firebase));
    }

    [Test]
    public void Technology_UnknownIdKeepsLabelAndFallbackIcon()
    {
        var unknown = (TechnologyId)999;
        Assert.AreEqual("未登録の技術 (999)", PrototypePresentation.TechnologyName(unknown));
        Assert.IsTrue(new TechnologyIcon(unknown).ClassListContains("tech-icon"));
    }

    [Test]
    public void Technology_PracticeOnlyChangesAfterWeekIsCommitted()
    {
        var game = ProductCatalog.Create("household", 1972);
        var session = new PrototypeSession(game);
        var member = game.Employees[0];
        Assert.IsTrue(session.TrySetHours(member, game.Tasks[0], 40, out _));
        session.SkipClock();
        Assert.AreEqual("0h   ×1", PrototypePresentation.PracticeValue(member, TechnologyId.NodeJs));
        Assert.IsTrue(session.TryAdvanceWeek());
        Assert.AreEqual($"40h   ×{1.05m:0.##}", PrototypePresentation.PracticeValue(member, TechnologyId.NodeJs));
        Assert.AreEqual("0h   ×1", PrototypePresentation.PracticeValue(member, TechnologyId.PostgreSql));
    }

    [Test]
    public void Development_PausesAndRequiresChoiceBeforeWeekEnd()
    {
        var game = ProductCatalog.Create("business", 1972);
        var session = new PrototypeSession(game);
        Assert.IsTrue(session.TrySetHours(game.Employees[0], game.Tasks[0], 20, out _));
        Assert.IsTrue(session.TryPlayClock(10));
        Assert.AreEqual(ClockStop.Development, session.TickClock(TimeSpan.FromSeconds(8)));
        Assert.AreEqual(0, session.ClockSpeed);
        Assert.IsFalse(session.TryPlayClock(1));
        Assert.IsFalse(session.TryAdvanceWeek());
        Assert.IsTrue(session.TryResolveCsv(game.CsvEvent, CsvChoice.Detect));
        Assert.AreEqual(0, session.ClockSpeed);
        Assert.AreEqual(ClockStop.WeekEnd, session.SkipClock());
        Assert.IsTrue(session.TryAdvanceWeek());
        StringAssert.Contains("持ち越し", new WeeklyRecap(game.LastWeekResult, CustomerState.Empty).Event);
    }

    [Test]
    public void ReleaseBooking_NextMonday_WaitsForReportAndPublishesOnlyOnce()
    {
        var session = new PrototypeSession(ProductCatalog.Create("household", 1972));
        var game = session.Simulation;
        Assert.IsTrue(session.TryToggleCandidate("entry"));
        Assert.IsTrue(session.TryBookRelease(2, 0, 9, game.NextFeatureVersion, out _));
        var booking = game.Booking;
        for (int i = 0; i < 2; ++i)
            Assert.IsTrue(session.TrySetHours(game.Employees[i], game.Tasks[i], 40, out _));
        Assert.AreEqual(ClockStop.WeekEnd, session.SkipClock());
        Assert.IsTrue(session.TryAdvanceWeek());
        Assert.IsTrue(game.BookingDue);
        Assert.IsFalse(session.TryPublishBooking(booking, out _));
        Assert.IsFalse(session.TryCancelBooking(booking));
        Assert.IsFalse(session.TryBookRelease(3, 0, 9, game.NextFeatureVersion, out _));
        Assert.AreEqual(ClockStop.None, session.SkipClock());
        session.ContinuePlanning();
        Assert.IsFalse(session.TryPlayClock(10));
        Assert.IsFalse(session.TryAdvanceWeek());
        Assert.AreEqual(ClockStop.Release, session.SkipClock());
        Assert.IsTrue(session.TryPublishBooking(booking, out _));
        Assert.IsFalse(session.TryPublishBooking(booking, out _));
        Assert.AreEqual(1, game.Releases.Count);
        Assert.IsEmpty(game.LastWeekResult.Releases);
        Assert.AreEqual(ClockStop.WeekEnd, session.SkipClock());
        Assert.IsTrue(session.TryAdvanceWeek());
        Assert.AreEqual(1, game.LastWeekResult.Releases.Count);
    }

    [Test]
    public void WorkProgress_CancelPending_LeavesSpentHoursOnTheBoard()
    {
        var session = new PrototypeSession(ProductCatalog.Create("household", 1972));
        var game = session.Simulation;
        var employee = game.Employees[0];
        var task = game.Tasks[0];
        Assert.IsTrue(session.TrySetHours(employee, task, 40, out _));
        Assert.IsTrue(session.TryPlayClock(3));
        session.TickClock(TimeSpan.FromSeconds(10));
        session.PauseClock();
        Assert.IsTrue(session.TrySetHours(employee, task, 0, out _));
        var ticket = new TicketBoard(game).Tickets.Single(t => t.Id == task.Id);
        Assert.AreEqual(TicketBoard.Lane.Doing, ticket.Column);
        StringAssert.Contains("済8h", ticket.Assignment);
        Assert.IsFalse(session.TrySetHours(employee, game.Tasks[1], 33, out _));
        Assert.IsTrue(session.TrySetHours(employee, game.Tasks[1], 32, out _));
        Assert.AreEqual(32, employee.PendingHours);
        session.SkipClock();
        Assert.IsTrue(session.TrySetHours(employee, game.Tasks[1], 0, out _));
        Assert.AreEqual(40, employee.SpentHours);
        Assert.IsTrue(session.TryAdvanceWeek());
        Assert.AreEqual(40, game.LastWeekResult.WorkedHours);
    }

    [Test]
    public void Clock_PauseAndReport_BlockTimeAndRepeatedCommit()
    {
        var session = new PrototypeSession();
        var game = session.Simulation;
        Assert.IsFalse(session.TryPlayClock(2));
        session.TickClock(TimeSpan.FromSeconds(30));
        Assert.AreEqual(9, game.Clock.Hour);
        Assert.IsTrue(session.TryPlayClock(3));
        session.TickClock(TimeSpan.FromSeconds(4));
        Assert.IsTrue(game.Clock.IsLunch);
        session.PauseClock();
        session.TickClock(TimeSpan.MaxValue);
        Assert.AreEqual(36, game.Clock.Minute);
        Assert.IsTrue(session.TryPlayClock(10));
        Assert.AreEqual(ClockStop.WeekEnd, session.TickClock(TimeSpan.MaxValue));
        Assert.AreEqual(0, session.ClockSpeed);
        Assert.IsFalse(session.TryPlayClock(1));
        Assert.AreEqual(ClockStop.None, session.TickClock(TimeSpan.MaxValue));
        Assert.IsEmpty(game.History);
        Assert.IsTrue(session.TryAdvanceWeek());
        Assert.IsFalse(session.TryAdvanceWeek());
        Assert.IsFalse(session.TryPlayClock(1));
        Assert.AreEqual(ClockStop.None, session.SkipClock());
        Assert.AreEqual(1, game.History.Count);
        Assert.AreEqual(0, game.Clock.Day);
        session.ContinuePlanning();
        Assert.IsTrue(session.TryPlayClock(1));
        session.Restart();
        Assert.AreEqual(0, session.ClockSpeed);
    }

    [Test]
    public void Clock_SaveDuringPlayback_RestoresPausedAtSameTime()
    {
        var session = new PrototypeSession();
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".sav");
        try
        {
            Assert.IsTrue(session.TryPlayClock(1));
            session.TickClock(TimeSpan.FromSeconds(45));
            Assert.IsTrue(session.TrySave(path, out var message), message);
            session.TickClock(TimeSpan.FromSeconds(30));
            Assert.IsTrue(session.TryLoad(path, out message), message);
            Assert.AreEqual(0, session.ClockSpeed);
            Assert.AreEqual(1, session.Simulation.Clock.Day);
            Assert.AreEqual(13, session.Simulation.Clock.Hour);
            Assert.AreEqual(30, session.Simulation.Clock.Minute);
        }
        finally { System.IO.File.Delete(path); }
    }

    [Test]
    public void ReleaseDraft_ReportOrInvalidSelection_CannotPartiallyPublish()
    {
        var game = ProductCatalog.Create("household", 1972);
        var session = new PrototypeSession(game);
        Assert.IsTrue(session.TryToggleCandidate("entry"));
        Assert.IsTrue(session.TryToggleCandidate("chart"));
        for (int i = 0; i < 2; i++)
        {
            Assert.IsTrue(game.TryAllocateHours(game.Employees[i], game.Tasks[i], 40));
        }
        Assert.IsTrue(session.TryAdvanceWeek());
        Assert.IsFalse(session.TryToggleCandidate("entry"));
        Assert.IsFalse(session.TryReleaseTogether(new[] { "entry" }, out var reason));
        StringAssert.Contains("ふりかえり", reason);
        session.ContinuePlanning();
        Assert.IsFalse(session.TryReleaseTogether(game.ReleaseDraft, out reason));
        StringAssert.Contains("月別グラフ", reason);
        Assert.IsFalse(session.TryReleaseTogether(new[] { "entry", "entry" }, out _));
        Assert.IsFalse(session.TryReleaseTogether(new[] { "entry", "unknown" }, out _));
        Assert.IsFalse(session.TryReleaseTogether(Array.Empty<string>(), out _));
        Assert.IsEmpty(game.Releases);
        Assert.AreEqual(2, game.ReleaseDraft.Count);
        Assert.IsTrue(session.TryToggleCandidate("chart"));
        Assert.IsTrue(session.TryReleaseTogether(game.ReleaseDraft, out _));
        Assert.IsEmpty(game.ReleaseDraft);
        Assert.AreEqual("entry", game.Releases.Single().FeatureId);
    }

    [Test]
    public void ReportPreventsChangingTheNextPlan()
    {
        var g = ProductCatalog.Create("household");
        var s = new PrototypeSession(g);
        for (int i = 0; i < 2; i++) Assert.IsTrue(g.TryAllocateHours(g.Employees[i], g.Tasks[i], 40));
        g.AdvanceWeek();
        Assert.IsTrue(s.TryRelease("entry", out _));
        Assert.IsTrue(s.TryAdvanceWeek());
        Assert.IsFalse(s.TryDecideChange(ChangeDecision.Reduce, out var reason));
        StringAssert.Contains("ふりかえり", reason);
        s.ContinuePlanning();
        Assert.IsTrue(s.TryDecideChange(ChangeDecision.Reduce, out _));
        Assert.AreEqual(0, g.LastWeekResult.Change.ReducedWeek);
    }

    [Test]
    public void TechnicalActionsRespectReportAndDiagnosticSnapshot()
    {
        var game = ProductCatalog.Create("household", 1972);
        var session = new PrototypeSession(game);
        Assert.IsTrue(session.TryChooseInitialStack("firebase", out _));
        for (int i = 0; i < 2; i++) Assert.IsTrue(game.TryAllocateHours(game.Employees[i], game.Tasks[i], 40));
        Assert.IsTrue(session.TryAdvanceWeek());
        Assert.IsFalse(session.TryMigrate("node-pg", out var message));
        StringAssert.Contains("ふりかえり", message);
        Assert.IsFalse(session.TryChooseInitialStack("node-pg", out _));
        Assert.IsFalse(session.TryChoosePlatform(HostingPlatform.Ec2, out _));
        Assert.IsFalse(session.TryMigrateTo(HostingPlatform.Fargate, out _));
        Assert.IsNull(game.Migration);
        Assert.IsFalse(session.TryAddMonitoring(out _));
        session.ContinuePlanning();
        Assert.IsTrue(session.TryRelease(game.Features[0].Id, out _));
        Assert.IsTrue(session.TryAddMonitoring(out _));
        Assert.IsTrue(game.TryAllocateHours(game.Employees[0], game.MonitoringTask, 20));
        Assert.IsTrue(session.TryAdvanceWeek());
        StringAssert.Contains("Firebase", PrototypePresentation.PracticeSummary(game.Employees[0]));
        StringAssert.Contains("×1.05", PrototypePresentation.PracticeSummary(game.Employees[0]));
        Assert.IsTrue(game.Incidents.Active);
        StringAssert.Contains("原因未特定", PrototypePresentation.Incident(game.Incidents, true, game.LastWeekResult.Monitoring));
        StringAssert.Contains("タイムアウト", PrototypePresentation.Incident(game.Incidents, true, game.Monitoring));
    }

    [Test]
    public void ReportBlocksInterviewsHiringAndCancellation()
    {
        var g = ProductCatalog.Create("household");
        var session = new PrototypeSession(g);
        var e = g.Employees[0];
        Assert.IsTrue(session.TrySetInterviewHours(e, "engineer", 8, out _));
        Assert.IsTrue(session.TryAdvanceWeek());
        Assert.IsFalse(session.TrySetInterviewHours(e, "pm", 8, out var reason));
        StringAssert.Contains("ふりかえり", reason);
        Assert.IsFalse(session.TryHire(e, "engineer", out reason));
        StringAssert.Contains("ふりかえり", reason);
        Assert.IsFalse(session.TryCancelHire("engineer", out reason));
        StringAssert.Contains("ふりかえり", reason);
        Assert.AreEqual(80, g.AvailableHours);
        session.ContinuePlanning();
        Assert.IsTrue(session.TryHire(e, "engineer", out _));
        Assert.IsTrue(session.TryCancelHire("engineer", out _));
        Assert.AreEqual(80, g.AvailableHours);
    }

    [Test]
    public void GrowthTextShowsPracticeBeforeUnlockAndTheNextThreshold()
    {
        var game = ProductCatalog.Create("household", 1972);
        var employee = game.Employees[0];
        var task = game.Tasks[1];
        Assert.IsTrue(game.TryAllocateHours(employee, task, 15));
        game.AdvanceWeek();
        StringAssert.Contains("Frontend  習得中  15/40 XP", PrototypePresentation.SkillSummary(employee));
        Assert.IsTrue(game.TryAllocateHours(employee, task, 30));
        game.AdvanceWeek();
        var gain = game.LastWeekResult.Employees.SelectMany(e => e.Growth).Single();
        StringAssert.Contains("未習得 → Lv1", PrototypePresentation.GrowthLine(gain));
        StringAssert.Contains("5/80 XP", PrototypePresentation.SkillSummary(employee));
        StringAssert.Contains(task.Name + " 30h × 1", PrototypePresentation.GrowthSources(gain));
        employee.AddSkill(new Skill(SkillType.Frontend, 5));
        StringAssert.Contains("Lv5  MAX", PrototypePresentation.SkillSummary(employee));
    }

    [Test]
    public void UIAssembly_CannotAccessDomainInternals()
    {
        var game = typeof(GameSimulation).Assembly;
        var ui = typeof(HamwareUI).Assembly;
        Assert.AreEqual("Hamware.UI", ui.GetName().Name);
        Assert.AreNotSame(game, ui);
        Assert.AreSame(ui, typeof(PrototypeSession).Assembly);
        Assert.IsFalse(game.GetReferencedAssemblies().Any(a => a.Name == ui.GetName().Name));
        Assert.IsFalse(game.GetCustomAttributes(typeof(InternalsVisibleToAttribute), false)
            .Cast<InternalsVisibleToAttribute>().Any(a => a.AssemblyName == ui.GetName().Name));
    }

    [Test]
    public void ReportOpen_RejectsRepeatedConfirmationAndEditing_UntilContinue()
    {
        var game = new GameSimulation();
        var employee = new Employee("社員", 40);
        var task = new DevelopmentTask("テスト", 100, TaskType.Testing);
        game.AddEmployee(employee);
        game.AddTask(task);
        var session = new PrototypeSession(game);
        Assert.IsTrue(session.TrySetHours(employee, task, 10, out _));

        Assert.IsTrue(session.TryAdvanceWeek());
        for (int i = 0; i < 3; i++) Assert.IsFalse(session.TryAdvanceWeek());
        Assert.IsFalse(session.TrySetHours(employee, task, 5, out var failure));

        Assert.IsTrue(failure.IsReportOpen);
        Assert.AreEqual(AllocationFailure.None, failure.AllocationReason);
        Assert.AreEqual(2, game.CurrentWeek);
        Assert.AreEqual(1, game.History.Count);
        Assert.AreEqual(0, game.AllocatedHours);
        session.ContinuePlanning();
        Assert.IsTrue(session.TrySetHours(employee, task, 5, out _));
        Assert.IsTrue(session.TryAdvanceWeek());
        Assert.AreEqual(3, game.CurrentWeek);
    }

    [Test]
    public void InvalidHours_KeepTheDomainReason()
    {
        var game = new GameSimulation();
        var employee = new Employee("社員", 40);
        var task = new DevelopmentTask("テスト", 100, TaskType.Testing);
        game.AddEmployee(employee);
        game.AddTask(task);
        var session = new PrototypeSession(game);

        Assert.IsFalse(session.TrySetHours(employee, task, -1, out var failure));

        Assert.IsFalse(failure.IsReportOpen);
        Assert.AreEqual(AllocationFailure.InvalidHours, failure.AllocationReason);
        Assert.AreEqual(40, employee.AvailableHours);
    }

    [Test]
    public void Restart_CreatesAFreshScenarioAndClearsTheReport()
    {
        var session = new PrototypeSession();
        var original = session.Simulation;
        Assert.IsTrue(session.TryAdvanceWeek());

        session.Restart();

        Assert.AreNotSame(original, session.Simulation);
        Assert.AreEqual(1, session.Simulation.CurrentWeek);
        Assert.IsEmpty(session.Simulation.History);
        Assert.IsFalse(session.IsShowingReport);
    }

    [Test]
    public void Start_SwitchesOnlyAfterValidation_AndKeepsSelectedDefinitionOnRestart()
    {
        var session = new PrototypeSession();
        var original = session.Simulation;
        Assert.IsTrue(session.TrySetHours(original.Employees[0], original.Tasks[0], 7, out _));
        Assert.IsFalse(session.TryStart("missing", 15, out var error));
        Assert.IsNotEmpty(error);
        Assert.AreSame(original, session.Simulation);
        Assert.AreEqual(7, original.AllocatedHours);
        Assert.IsTrue(session.TryStart("business", 15, out _));
        var business = session.Simulation;
        Assert.AreNotSame(original, business);
        session.Restart();
        Assert.AreNotSame(business, session.Simulation);
        Assert.AreEqual("business", session.Simulation.Definition.Id);
        Assert.AreEqual(15u, session.Simulation.Seed);
    }

    [Test]
    public void ReportOpen_BlocksReleaseAndImprovement_EvenIfEligible()
    {
        var session = new PrototypeSession();
        var feature = PrepareFirstFeature(session);
        var game = session.Simulation;
        Assert.IsFalse(session.TryRelease(feature.Id, out var refusal));
        StringAssert.Contains("ふりかえり", refusal);
        Assert.IsFalse(session.TryAddImprovement(TaskType.Testing, out _));
        Assert.IsEmpty(game.Releases);
        session.ContinuePlanning();
        Assert.IsTrue(session.TryRelease(feature.Id, out _));
        Assert.IsTrue(session.TryAddImprovement(TaskType.Testing, out _));
    }

    private static Feature PrepareFirstFeature(PrototypeSession session)
    {
        var game = session.Simulation;
        var feature = game.Features.First();
        for (int week = 0; week < 5; week++)
        {
            var task = game.Tasks.First(t => feature.TaskIds.Contains(t.Id) && !t.IsCompleted);
            foreach (var employee in game.Employees)
                Assert.IsTrue(session.TrySetHours(employee, task, 40, out _));
            Assert.IsTrue(session.TryAdvanceWeek());
            if (game.CanRelease(feature.Id, out _)) break;
            session.ContinuePlanning();
        }
        Assert.IsTrue(game.CanRelease(feature.Id, out _));
        return feature;
    }

    [Test]
    public void ServiceLabels_MatchActualIncidentAnswerAndFaqResults()
    {
        var session = new PrototypeSession(ProductCatalog.Create("household", 1972));
        var game = session.Simulation;
        var feature = PrepareFirstFeature(session);
        session.ContinuePlanning();
        Assert.IsTrue(session.TryRelease(feature.Id, out _));
        Assert.IsTrue(session.TryAdvanceWeek());
        StringAssert.Contains("新規障害", PrototypePresentation.Incident(game.Incidents, true));
        var question = game.Customers.Inquiries.Single();
        StringAssert.Contains("新着", PrototypePresentation.InquiryLine(question));
        var recovery = game.Tasks.Single(t => t.Id == game.Incidents.TaskId);
        var answer = game.Tasks.Single(t => t.Id == question.TaskId);
        var faq = game.Tasks.Single(t => t.Purpose == TaskPurpose.Faq);
        StringAssert.Contains("復旧", PrototypePresentation.Effect(recovery, game.Customers));
        StringAssert.Contains(question.Source, PrototypePresentation.Effect(answer, game.Customers));
        StringAssert.Contains(question.Topic, PrototypePresentation.Effect(faq, game.Customers));

        session.ContinuePlanning();
        Assert.IsTrue(session.TrySetHours(game.Employees[0], recovery, 40, out _));
        Assert.IsTrue(session.TrySetHours(game.Employees[1], answer, 10, out _));
        Assert.IsTrue(session.TrySetHours(game.Employees[1], faq, 30, out _));
        Assert.IsTrue(session.TryAdvanceWeek());

        Assert.IsTrue(faq.IsCompleted);
        StringAssert.Contains("復旧済み", PrototypePresentation.Incident(game.Incidents, true));
        var answered = game.Customers.Inquiries.Single(q => q.Id == question.Id);
        StringAssert.Contains("個別回答で解決", PrototypePresentation.InquiryLine(answered));
    }

    [Test]
    public void SaveSlots_KeepTheReportLockAndPlanningHoursIndependent()
    {
        var session = new PrototypeSession();
        var game = session.Simulation;
        string prefix = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        string manual = prefix + "-manual.sav";
        string automatic = prefix + "-auto.sav";
        try
        {
            Assert.IsTrue(session.TrySetHours(game.Employees[0], game.Tasks[0], 13, out _));
            Assert.IsTrue(session.TrySave(manual, out var saveError), saveError);
            Assert.IsTrue(session.TryAdvanceWeek());
            Assert.IsTrue(session.TrySave(automatic, out var autoError), autoError);

            Assert.IsTrue(session.TryLoad(manual, out var manualError), manualError);
            Assert.AreEqual(13, session.Simulation.AllocatedHours);
            Assert.IsFalse(session.IsShowingReport);
            Assert.IsTrue(session.TryLoad(automatic, out var loadError), loadError);
            Assert.IsTrue(session.IsShowingReport);
            Assert.IsFalse(session.TryAdvanceWeek());
            Assert.AreEqual(2, session.Simulation.CurrentWeek);
            Assert.AreEqual(13, session.Simulation.LastWeekResult.WorkedHours);
        }
        finally
        {
            System.IO.File.Delete(manual);
            System.IO.File.Delete(automatic);
        }
    }

    [Test]
    public void FailedLoad_KeepsTheCurrentReportAndGame()
    {
        var session = new PrototypeSession();
        var game = session.Simulation;
        Assert.IsTrue(session.TryAdvanceWeek());
        var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".sav");
        Assert.IsFalse(session.TryLoad(path, out var error));
        Assert.IsNotEmpty(error);
        Assert.AreSame(game, session.Simulation);
        Assert.IsTrue(session.IsShowingReport);
    }

    [TestCase(40)]
    [TestCase(32)]
    public void RestHint_UsesTheDomainUtilization(int weeklyHours)
    {
        string expected = (weeklyHours * FatigueCalculator.NeutralUtilization).ToString("0.###");
        StringAssert.Contains("おしごとが" + expected + "h", PrototypePresentation.RestHint(weeklyHours));
    }

    [Test]
    public void EveryTaskEffect_DescribesTheProfileSigns()
    {
        foreach (TaskType type in Enum.GetValues(typeof(TaskType)))
        {
            var profile = TaskProductProfiles.Get(type);
            string text = PrototypePresentation.Effect(type);
            Assert.AreEqual(profile.TechnicalDebtChangePerProgressHour < 0m, text.Contains("負債が減"));
            Assert.AreEqual(profile.TechnicalDebtChangePerProgressHour > 0m, text.Contains("負債が増"));
            Assert.AreEqual(profile.QualityChangePerProgressHour < 0m, text.Contains("品質が下"));
            Assert.AreEqual(profile.QualityChangePerProgressHour > 0m, text.Contains("品質が上"));
        }
        Assert.AreEqual("品質改善", PrototypePresentation.Kind(TaskType.Security));
        Assert.AreEqual("開発・運用", PrototypePresentation.Kind(TaskType.CustomerSupport));
    }
}
