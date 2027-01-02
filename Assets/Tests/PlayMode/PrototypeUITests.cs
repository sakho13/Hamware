using System.Collections;
using System.IO;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

public class PrototypeUITests
{
    private static readonly string[] MotionButtons = { "motion-full", "motion-short", "motion" };
    private HamwareUI _ui;
    private string _slotDirectory;
    private GameSimulation Game => _ui.Session.Simulation;

    [UnitySetUp]
    public IEnumerator OpenPrototype()
    {
        yield return SceneManager.LoadSceneAsync("Hamware");
        yield return null;
        _ui = Object.FindAnyObjectByType<HamwareUI>();
        Assert.IsNotNull(_ui);
        Assert.IsNotNull(_ui.GetComponent<UIDocument>(), "UIDocumentをシーンに保持する");
        _slotDirectory = Path.Combine(Application.temporaryCachePath, "hamware-ui-" + System.Guid.NewGuid().ToString("N"));
        _ui.SaveDirectory = _slotDirectory;
        if (TestContext.CurrentContext.Test.Name == nameof(Selection_CanSwitchProducts_AndRejectsInvalidSeed))
            yield return Capture("start.png", 1280, 720);
        _ui.Root.Q<TextField>("seed").value = "1972";
        Click("start-household");
        Assert.AreEqual("household", Game.Definition.Id);
        Assert.AreEqual(1972u, Game.Seed);
    }

    [TearDown]
    public void RemoveTestSaves()
    {
        if (_slotDirectory == null || !Directory.Exists(_slotDirectory)) return;
        foreach (var file in Directory.GetFiles(_slotDirectory)) File.Delete(file);
        Directory.Delete(_slotDirectory);
    }

    [UnityTest]
    public IEnumerator Milestones_DebtChallengeCanBePlayedAndResumed()
    {
        Click("restart");
        Click("switch-inherited");
        Assert.AreEqual(92m, Game.Product.TechnicalDebt);
        for (int week = 0; week < 2; week++)
        {
            for (int i = 0; i < 2; i++)
                if (!Game.Tasks[i].IsCompleted) Allocate(Game.Employees[i], Game.Tasks[i], 40);
            Click("advance");
            Click("confirm-week");
            if (week == 0) Assert.IsNull(_ui.Root.Q("unlock-debt"));
            else
            {
                Assert.IsNotNull(_ui.Root.Q("unlock-debt"));
                yield return Capture("album-debt.png", 1280, 720);
            }
            Click("continue");
        }
        Click("load-auto");
        Click("confirm-load");
        Assert.IsNotNull(_ui.Root.Q("record-debt"));
        Assert.IsNull(_ui.Root.Q("unlock-debt"));
        Click("continue");
        Publish("release-entry");
        AdvanceAndContinue();
        Assert.AreEqual(4, Game.CurrentWeek);
    }

    [UnityTest]
    public IEnumerator Milestones_OnlyConfirmedReleasesCountAndReloadDoesNotNotifyAgain()
    {
        for (int i = 0; i < 2; i++) Allocate(Game.Employees[i], Game.Tasks[i], 40);
        AdvanceAndContinue();
        Publish("release-entry");
        Click("milestones");
        StringAssert.Contains("0 / 3", _ui.Root.Q<Label>("trio-progress").text);
        Assert.IsFalse(_ui.Root.Q("award-launch").ClassListContains("earned"));
        Click("close-modal");
        Click("advance");
        Click("confirm-week");
        Assert.IsNotNull(_ui.Root.Q("unlock-launch"));
        Assert.IsNotNull(_ui.Root.Q("unlock-incident"));
        Click("report-details");
        StringAssert.Contains("収支入力", _ui.Root.Q("record-launch").Q<Label>(className: "stamp-evidence").text);
        Click("report-back");
        Assert.IsNull(_ui.Root.Q("unlock-launch"));
        Click("continue");
        Click("load-auto");
        Click("confirm-load");
        Assert.IsNull(_ui.Root.Q("unlock-launch"));
        Assert.IsNull(_ui.Root.Q("unlock-incident"));
        Assert.IsNotNull(_ui.Root.Q("record-launch"));
        Assert.IsNotNull(_ui.Root.Q("record-incident"));
        yield return Capture("album-resume.png", 1280, 720);
        Click("continue");
        AdvanceAndContinue();
        Click("milestones");
        Assert.IsTrue(_ui.Root.Q("award-nap").ClassListContains("earned"));
        StringAssert.Contains("1 / 3", _ui.Root.Q<Label>("trio-progress").text);
        yield return Capture("album-rest.png", 1280, 720);
        Click("close-modal");

        var update = Game.Tasks.Single(t => t.Id == Game.Change.TaskId);
        var ux = Game.Tasks.Single(t => Game.Features.Single(f => f.Id == "ux").TaskIds.Contains(t.Id));
        for (int i = 0; i < 8 && (!update.IsCompleted || !ux.IsCompleted); i++)
        {
            if (!update.IsCompleted) Allocate(Game.Employees[0], update, 40);
            if (!ux.IsCompleted) Allocate(Game.Employees[1], ux, 40);
            AdvanceAndContinue();
        }
        Click("board-open");
        Click("board-draft");
        Click("draft-toggle-ux");
        Click("draft-toggle-" + Game.Change.FeatureId);
        yield return Capture("draft-update.png", 1280, 720);
        Click("draft-check");
        Assert.AreEqual(FindingKind.CopiedDate, Game.PendingFinding.Kind);
        yield return Capture("finding-date.png", 1280, 720);
        Click("finding-limit");
        StringAssert.Contains("v1.1.0", _ui.Root.Q<Label>("version-preview").text);
        Click("version-major");
        StringAssert.Contains("v2.0.0", _ui.Root.Q<Label>("version-preview").text);
        Assert.AreEqual("1.0.0", Game.ProductionVersion.ToString());
        yield return Capture("draft-confirm.png", 1280, 720);
        Assert.AreEqual(1, Game.Releases.Count);
        Click("publish-now");
        Assert.AreEqual(3, Game.Releases.Count);
        Assert.IsEmpty(Game.ReleaseDraft);
        Assert.IsNotNull(_ui.Root.Q("board"));
        Assert.AreEqual("2.0.0", Game.ProductionVersion.ToString());
        Click("ticket-note-" + update.Id);
        Assert.IsNotNull(_ui.Root.Q("note-task-" + ux.Id));
        Click("note-back");
        Click("board-close");
        StringAssert.Contains("v2.0.0", _ui.Root.Q<Button>("product").text);
        Click("product");
        Click("product-history");
        Assert.IsNotNull(_ui.Root.Q("note-entry"));
        Assert.IsNull(_ui.Root.Q("note-" + Game.Change.FeatureId));
        yield return Capture("versions.png", 1280, 720);
        Click("note-ux");
        yield return Capture("version-note.png", 1280, 720);
        Click("note-task-" + ux.Id);
        Assert.IsNotNull(_ui.Root.Q("ticket-" + ux.Id));
        Click("board-close");
        Click("advance");
        Click("confirm-week");
        Assert.IsNotNull(_ui.Root.Q("unlock-trio"));
        Click("report-note-ux");
        Assert.IsNotNull(_ui.Root.Q("release-note"));
        Assert.IsNull(_ui.Root.Q("note-task-" + ux.Id));
        Click("note-back");
        Assert.IsTrue(_ui.Session.IsShowingReport);
        Click("continue");
        Click("milestones");
        Assert.IsNull(_ui.Root.Q("trio-progress"));
        StringAssert.Contains("累計3件", _ui.Root.Q("award-trio").Q<Label>(className: "award-evidence").text);
        yield return Capture("album-trio.png", 1280, 720);
        Click("close-modal");
        Click("advance");
        Click("confirm-week");
        Assert.IsNull(_ui.Root.Q("unlock-trio"));
        Assert.IsNull(_ui.Root.Q("unlock-nap"));
    }

    [UnityTest]
    public IEnumerator Process_ScrumReviewAndPartialMeetingResume()
    {
        Click("restart");
        Click("method-Scrum");
        Click("confirm-restart");
        Assert.AreEqual(ProcessPhase.Planning, Game.Process.Phase);
        var plan = Game.ProcessSteps.Single();
        Click("work-tab");
        var blocked = _ui.Root.Q("row-" + Game.Tasks[0].Id);
        Assert.IsFalse(blocked.Q<Button>("apply-" + Game.Tasks[0].Id).enabledInHierarchy);
        Assert.IsTrue(blocked.Query<Label>().ToList().Any(l => l.text.Contains("工程待ち")));
        Allocate(Game.Employees[0], plan, 2);
        Click("cancel-" + plan.Id);
        Click("apply-" + plan.Id);
        Assert.AreEqual(0, Game.AllocatedHours);
        Allocate(Game.Employees[0], plan, 2);
        Allocate(Game.Employees[1], plan, 2);
        yield return Capture("scrum-plan.png", 1280, 720);
        AdvanceAndContinue();
        Assert.AreEqual(ProcessPhase.Development, Game.Process.Phase);
        for (int i = 0; i < 2; i++) Allocate(Game.Employees[i], Game.Tasks[i], 40);
        AdvanceAndContinue();
        Click("board-open");
        yield return Capture("board-review.png", 1280, 720);
        Click("board-draft");
        Click("draft-toggle-entry");
        yield return Capture("draft-scrum.png", 1280, 720);
        Click("draft-gate-entry");
        Assert.IsNotNull(_ui.Root.Q("focus-review"));
        Click("close-process");
        Click("board-open");
        Click("gate-" + Game.Tasks[0].Id);
        Assert.IsNotNull(_ui.Root.Q("focus-review"));
        yield return Capture("scrum-board.png", 1280, 720);
        Click("close-process");
        Assert.IsFalse(Game.CanRelease("entry", out _));
        Allocate(Game.Employees[0], Game.ProcessSteps.Single(t => t.SourceId == "review"), 4);
        Allocate(Game.Employees[1], Game.ProcessSteps.Single(t => t.SourceId == "retro"), 1);
        Click("advance");
        Click("confirm-week");
        Click("report-details");
        Assert.IsNotNull(_ui.Root.Q("process-result"));
        StringAssert.Contains("試作レビュー", Game.LastWeekResult.Feedback);
        yield return Capture("scrum-feedback.png", 1280, 720);
        Click("continue");
        Click("save");
        Click("load");
        Click("confirm-load");
        var retro = Game.ProcessSteps.Single(t => !t.IsCompleted);
        Assert.AreEqual(1, Game.RemainingFixedHours(retro));
        Allocate(Game.Employees[1], retro, 1);
        AdvanceAndContinue();
        Assert.AreEqual(2, Game.Process.Cycle);
        Publish("release-entry");
        Assert.AreEqual(1, Game.Releases.Count);
    }

    [UnityTest]
    public IEnumerator Process_WaterfallVerificationAndLateChange()
    {
        Click("restart");
        Click("method-Waterfall");
        yield return Capture("process-choice.png", 1280, 720);
        Click("confirm-restart");
        Assert.AreEqual(ProcessPhase.Design, Game.Process.Phase);
        Allocate(Game.Employees[0], Game.ProcessSteps.Single(), 12);
        AdvanceAndContinue();
        for (int i = 0; i < 2; i++) Allocate(Game.Employees[i], Game.Tasks[i], 40);
        AdvanceAndContinue();
        Assert.AreEqual(ProcessPhase.Verification, Game.Process.Phase);
        Click("board-open");
        Click("board-draft");
        Click("draft-toggle-entry");
        Click("draft-gate-entry");
        Assert.IsNotNull(_ui.Root.Q("focus-" + Game.ProcessSteps.Single().SourceId));
        Click("close-process");
        Click("service-tab");
        Assert.IsFalse(_ui.Root.Q<Button>("release-entry").enabledSelf);
        Click("work-tab");
        Allocate(Game.Employees[1], Game.ProcessSteps.Single(), 8);
        yield return Capture("waterfall-test.png", 1280, 720);
        Click("advance");
        Assert.AreEqual(FindingKind.DoubleEntry, Game.PendingFinding.Kind);
        yield return Capture("finding-verification.png", 1280, 720);
        Click("finding-limit");
        Allocate(Game.Employees[1], Game.Tasks.Last(), 4);
        AdvanceAndContinue();
        Publish("release-entry");
        Click("work-tab");
        Allocate(Game.Employees[0], Game.ProcessSteps.Single(), 12);
        AdvanceAndContinue();
        Assert.IsNull(Game.Change);
        AdvanceAndContinue();
        Assert.IsTrue(Game.Change.NeedsSurvey);
        Click("deadline");
        Click("change-work");
        Assert.IsNotNull(_ui.Root.Q("row-" + Game.Change.PlanningId));
        Click("service-tab");
        Assert.IsFalse(_ui.Root.Q<Button>("change-reduce").enabledSelf);
        Assert.IsTrue(_ui.Root.Q<Button>("change-postpone").enabledSelf);
        yield return Capture("waterfall-change.png", 1280, 720);
        Click("change-postpone");
        Assert.AreEqual(6, Game.Change.PostponedWeek);
    }

    [UnityTest]
    public IEnumerator Ai_CompareReviewResumeAndRecover()
    {
        Click("restart");
        _ui.Root.Q<TextField>("seed").value = "2400";
        Click("confirm-restart");
        Click("ai");
        Assert.IsFalse(_ui.Root.Q<Button>("apply-review").enabledInHierarchy);
        Click("ai-plan-2");
        Click("close-ai");
        for (int i = 0; i < 2; ++i) Allocate(Game.Employees[i], Game.Tasks[i], 24);
        Click("ai");
        Click("reviewer-" + Game.Employees[1].Id);
        _ui.Root.Q<IntegerField>("review-hours").value = 17;
        Click("apply-review");
        StringAssert.Contains("残り時間", _ui.Root.Q<Label>("ai-status").text);
        Assert.AreEqual(0, Game.ReviewHours());
        _ui.Root.Q<IntegerField>("review-hours").value = 10;
        Click("apply-review");
        StringAssert.Contains("未確認 0点", _ui.Root.Q<Label>("ai-preview").text);
        Assert.IsFalse(_ui.Root.Q<Button>("ai-plan-0").enabledSelf);
        yield return Capture("ai-review.png", 1280, 720);
        Click("close-ai");
        Click("save");
        Click("load");
        Click("confirm-load");
        Assert.AreEqual(58, Game.AllocatedHours);
        Assert.AreSame(AiPlan.Agent, Game.CurrentAi);
        Click("ai");
        Click("reviewer-" + Game.Employees[1].Id);
        Click("cancel-review");
        Assert.Greater(Game.PreviewAi().PendingAfter, 0);
        yield return Capture("ai-plans.png", 1280, 720);
        Click("close-ai");
        Click("advance");
        Click("confirm-week");
        Click("report-details");
        Assert.IsFalse(_ui.Session.TrySetAiPlan(1, out _));
        Assert.IsFalse(_ui.Session.TrySetReviewHours(Game.Employees[0], 1, out _));
        StringAssert.Contains("エージェント", _ui.Root.Q<Label>("ai-result").text);
        Click("continue");
        Publish("release-entry");
        Click("ai");
        Assert.IsFalse(_ui.Root.Q<Button>("ai-plan-2").enabledSelf);
        Assert.AreEqual(2, Game.AiCredits);
        yield return Capture("ai-budget.png", 1280, 720);
        Click("close-ai");
        Click("advance");
        Click("confirm-week");
        Assert.IsTrue(Game.Incidents.AiRelated);
        Assert.IsTrue(Game.Incidents.Started);
        yield return Capture("ai-incident.png", 1280, 720);
        Click("continue");
        Click("ai");
        Click("reviewer-" + Game.Employees[1].Id);
        _ui.Root.Q<IntegerField>("review-hours").value = 12;
        Click("apply-review");
        Click("close-ai");
        Allocate(Game.Employees[0], Game.Tasks.Single(t => t.Id == Game.Incidents.TaskId), 24);
        Click("advance");
        Click("confirm-week");
        Assert.IsTrue(Game.Incidents.Recovered);
        Assert.AreEqual(0m, Game.PendingReview);
        yield return Capture("ai-recovered.png", 1280, 720);
    }

    [UnityTest]
    public IEnumerator Sales_PitchAcceptPublishFollowUpAndHireFifthHamster()
    {
        Click("menu");
        Click("motion");
        Click("sales");
        var id = Game.Deals[0].Id;
        Click("seller-" + Game.Employees[1].Id);
        var hours = _ui.Root.Q<IntegerField>("sales-hours-" + id);
        int finish = hours.value;
        hours.value = 41;
        Click("pitch-" + id);
        StringAssert.Contains("残り時間", _ui.Root.Q<Label>("sales-status").text);
        Assert.AreEqual(0, Game.AllocatedHours);
        _ui.Root.Q<IntegerField>("sales-hours-" + id).value = finish;
        Click("pitch-" + id);
        Click("close-sales");
        Click("recruit");
        Click("interviewer-" + Game.Employees[0].Id);
        foreach (var c in Game.Candidates) Click("interview-" + c.Id);
        Click("close-recruit");
        Click("advance");
        Click("confirm-week");
        Click("report-details");
        Assert.IsNotNull(_ui.Root.Q("deal-report-" + id));
        Assert.IsFalse(_ui.Session.TryAcceptDeal(id, out _));
        Click("continue");
        Click("sales");
        yield return Capture("sales.png", 1280, 720);
        Click("decline-" + Game.Deals[1].Id);
        Click("decline-confirm-" + Game.Deals[1].Id);
        Click("accept-" + id);
        Assert.IsFalse(_ui.Root.Q<Button>("publish-contract").enabledSelf);
        yield return Capture("deal.png", 1280, 720);
        Click("reduce-contract");
        Click("close-sales");
        var core = Game.Tasks.Single(t => t.Id == Game.Contract.CoreId);
        Click("contract-deadline");
        Assert.IsNotNull(_ui.Root.Q("row-" + core.Id));
        Allocate(Game.Employees[0], core, 40);
        Click("recruit");
        Click("interviewer-" + Game.Employees[1].Id);
        Click("hire-engineer");
        Click("hire-pm");
        Click("close-recruit");
        AdvanceAndContinue();
        Assert.AreEqual(4, Game.Employees.Count);
        Click("sales");
        Click("publish-contract");
        Assert.IsNotNull(_ui.Root.Q("summary-" + id));
        Assert.AreEqual(0, Game.Contract.ReleasedWeek);
        yield return Capture("draft-contract.png", 1280, 720);
        Click("publish-back");
        Assert.AreEqual(0, Game.Contract.ReleasedWeek);
        Publish("publish-contract");
        Click("close-sales");
        Assert.AreEqual(0, Game.RemainingHireSlots);
        Click("advance");
        Click("confirm-week");
        Click("report-details");
        Assert.IsNotNull(_ui.Root.Q("deal-report-" + id));
        yield return Capture("sales-report.png", 1280, 720);
        Click("continue");
        Assert.AreEqual(1, Game.RemainingHireSlots);
        Assert.Greater(Game.Contract.LostUsers, 0);
        Click("sales");
        yield return Capture("contract.png", 1280, 720);
        Click("close-sales");
        Allocate(Game.Employees[1], Game.Tasks.Single(t => t.Id == Game.Contract.UxId), 24);
        Click("recruit");
        Click("hire-cs");
        Click("close-recruit");
        AdvanceAndContinue();
        Assert.IsTrue(Game.Contract.UxDone);
        Click("save");
        Click("load");
        Click("confirm-load");
        yield return AssertOffice(5);
        Click("technology");
        yield return CheckPracticeTable(5);
        Click("close-technology");
        PassMinutes(180);
        Assert.AreEqual("昼休み・もぐもぐ", StaffText(4));
        yield return Capture("day-five.png", 1280, 720);
        PassMinutes(345);
        Assert.AreEqual(.84375f, CheckWallClock(17, 45).w, .001f);
        yield return Capture("light-five.png", 1280, 720);
        Click("load");
        Click("confirm-load");
        Click("hamster-4");
        StringAssert.Contains(Game.Employees[4].Name, _ui.Root.Q<Label>("allocation-title").text);
        StringAssert.Contains("満員", _ui.Root.Q<Button>("recruit").text);
        yield return Capture("office-5.png", 1280, 720);
        Assert.AreEqual(1, Game.Releases.Count);
        Assert.AreEqual(0, Game.RemainingHireSlots);
        for (int i = 0; i < 5; i++)
        {
            Click("hamster-" + i);
            Click("schedule");
            Click(i % 2 == 0 ? "schedule-Overtime" : "schedule-Leave");
            Click("apply-schedule");
        }
        yield return Capture("hours-five.png", 1280, 720);
        Click("board-open");
        Assert.AreEqual(5, _ui.Root.Query(className: "board-person").ToList().Count);
        yield return null;
        yield return null;
        var roster = _ui.Root.Q(className: "board-people").Query(className: "board-avatar").ToList();
        Assert.AreEqual(5, roster.Select(a => a.resolvedStyle.backgroundColor).Distinct().Count());
        Assert.AreEqual(5, roster.Select(a => a.resolvedStyle.borderTopColor).Distinct().Count());
        yield return Capture("board-five.png", 1280, 720);
        Click("board-close");
        Click("advance");
        yield return Capture("hours-five-confirm.png", 1280, 720);
        Click("confirm-week");
        Assert.AreEqual(5, _ui.Root.Q("highlights").Query(className: "hamster").ToList().Count);
        yield return Capture("recap-five.png", 1280, 720);
        Click("report-details");
        Assert.AreEqual(5, Game.LastWeekResult.Employees.Count);
        foreach (var employee in Game.Employees)
            Assert.IsTrue(_ui.Root.Q("report-content").Query<Label>().ToList().Any(l => l.text.StartsWith(employee.Name + "  ·")));
    }

    [UnityTest]
    public IEnumerator Studio_ExtendsOnJoiningAndRestoresAllSeatsFromSave()
    {
        Click("menu");
        Click("motion");
        Click("recruit");
        Click("interview-cs");
        Click("interview-engineer");
        Click("close-recruit");
        AdvanceAndContinue();
        Click("recruit");
        Click("hire-cs");
        Click("close-recruit");
        yield return AssertOffice(2);
        yield return Capture("office-2.png", 1280, 720);

        AdvanceAndContinue();
        yield return AssertOffice(3);
        yield return Capture("office-3.png", 1280, 720);
        Click("save");

        Click("recruit");
        Click("hire-engineer");
        Click("close-recruit");
        Click("advance");
        Click("confirm-week");
        Assert.IsNotNull(_ui.Root.Q("unlock-team"));
        Assert.IsNull(_ui.Root.Q("unlock-welcome"));
        yield return Capture("team-welcome.png", 1280, 720);
        Click("continue");
        yield return AssertOffice(4);
        for (int i = 0; i < 4; i++)
        {
            Click("hamster-" + i);
            StringAssert.Contains(Game.Employees[i].Name, _ui.Root.Q<Label>("allocation-title").text);
            Click("desk-" + ((i + 1) % 4));
            StringAssert.Contains(Game.Employees[(i + 1) % 4].Name, _ui.Root.Q<Label>("allocation-title").text);
            Assert.IsNotNull(_ui.Root.Q("hamster-" + i));
        }
        Allocate(Game.Employees[3], Game.Tasks[0], 8);
        yield return Capture("office-4.png", 1280, 720);
        Click("phone");
        Assert.IsNotNull(_ui.Root.Q("app-preview"));
        Click("close-modal");

        Click("load");
        Click("confirm-load");
        yield return AssertOffice(3);
        Click("load-auto");
        Click("confirm-load");
        Assert.IsNull(_ui.Root.Q("unlock-team"));
        Assert.IsNotNull(_ui.Root.Q("record-team"));
        Click("continue");
        yield return AssertOffice(4);
        Click("milestones");
        Assert.IsTrue(_ui.Root.Q("award-team").ClassListContains("earned"));
        Assert.IsTrue(_ui.Root.Q("award-welcome").ClassListContains("earned"));
        yield return Capture("team-album.png", 1280, 720);
    }

    private IEnumerator AssertOffice(int count)
    {
        yield return null;
        yield return null;
        Assert.AreEqual(count, Game.Employees.Count);
        Assert.IsNull(_ui.Root.Q("planner"));
        Click("menu");
        Click("motion");
        Click("camera-focus");
        yield return null;
        Click("camera-home");
        yield return null;
        yield return Capture($"office-full-{count}.png", 1280, 720);
        yield return null;
        var office = GameObject.Find("Hamware Studio").transform;
        var image = _ui.Root.Q<Image>("studio-view");
        Assert.AreEqual(count, _ui.Root.Query(className: "staff").ToList().Count);
        for (int i = 0; i < 2 + Game.Candidates.Count; i++)
        {
            var bay = office.Find("Bay " + i);
            if (i >= count)
            {
                Assert.IsTrue(bay == null || !bay.gameObject.activeInHierarchy);
                Assert.IsNull(_ui.Root.Q("desk-" + i));
                Assert.IsNull(_ui.Root.Q("hamster-" + i));
                continue;
            }
            Assert.IsTrue(bay.Find("Workstation").gameObject.activeInHierarchy);
            Assert.IsTrue(bay.Find("Hamster").gameObject.activeInHierarchy);
            var monitor = bay.Find("Workstation/Console");
            var towardSeat = Vector3.ProjectOnPlane(bay.Find("Hamster").position - monitor.position, Vector3.up);
            Assert.Greater(Vector3.Dot(-monitor.forward, towardSeat.normalized), .99f, "モニターの正面が着席位置を向く");
            if (i >= 2) Assert.IsTrue(bay.Find("Annex").gameObject.activeInHierarchy);
            foreach (string name in new[] { "desk-" + i, "hamster-" + i })
            {
                var hit = _ui.Root.Q<Button>(name);
                Assert.IsTrue(image.worldBound.Contains(hit.worldBound.center), name);
                Assert.AreSame(hit, hit.panel.Pick(hit.worldBound.center), name);
            }
        }
    }

    private static void Drag(VisualElement target, int button, Vector2 delta)
    {
        var start = target.worldBound.center;
        var input = new Event { type = EventType.MouseDown, button = button, mousePosition = start };
        using var down = PointerDownEvent.GetPooled(input);
        down.target = target;
        target.SendEvent(down);
        input.type = EventType.MouseDrag;
        input.mousePosition = start + delta;
        using var move = PointerMoveEvent.GetPooled(input);
        move.target = target;
        target.SendEvent(move);
        input.type = EventType.MouseUp;
        using var up = PointerUpEvent.GetPooled(input);
        up.target = target;
        target.SendEvent(up);
    }

    private static void Wheel(VisualElement target, float amount)
    {
        var input = new Event { type = EventType.ScrollWheel, delta = Vector2.up * amount,
            mousePosition = target.worldBound.center };
        using var wheel = WheelEvent.GetPooled(input);
        wheel.target = target;
        target.SendEvent(wheel);
    }

    private static void LeftClick(VisualElement target)
    {
        var input = new Event { type = EventType.MouseDown, button = 0, mousePosition = target.worldBound.center };
        using var down = PointerDownEvent.GetPooled(input);
        down.target = target;
        target.SendEvent(down);
        input.type = EventType.MouseUp;
        using var up = PointerUpEvent.GetPooled(input);
        up.target = target;
        target.SendEvent(up);
    }

    private static void AssertGaze(Transform bay, Transform target)
    {
        var eyes = bay.Find("Hamster/Stride/Face/Eyes");
        Assert.Less(Vector3.Angle(-eyes.forward, target.position - eyes.position), 2f,
            bay.name + " の視線が " + target.name + " に向く");
    }

    private static Vector4 CheckWallClock(int hour, int minute)
    {
        var room = GameObject.Find("Hamware Studio").transform;
        var shortHand = room.Find("Hour hand");
        var longHand = room.Find("Minute hand");
        Assert.Less(Quaternion.Angle(shortHand.localRotation,
            Quaternion.Euler(0, 0, -(hour % 12 * 30 + minute * .5f))), .1f);
        Assert.Less(Quaternion.Angle(longHand.localRotation,
            Quaternion.Euler(0, 0, -minute * 6)), .1f);
        var material = room.Find("Studio").GetComponent<MeshRenderer>().sharedMaterial;
        Assert.AreSame(material, longHand.GetComponent<MeshRenderer>().sharedMaterial);
        return material.GetVector("_Daylight");
    }

    [UnityTest]
    public IEnumerator Studio_DaylightTracksClockAndLoad_WithMotionOff()
    {
        Click("menu");
        Click("motion");
        var seed = Game.RandomState;
        Assert.IsTrue(_ui.Session.TrySetSchedule(Game.Employees[0], 2, 0, out _));
        Allocate(Game.Employees[0], Game.Tasks[0], 42);
        Allocate(Game.Employees[1], Game.Tasks[1], 40);
        Click("close-planner");
        var morning = CheckWallClock(9, 0);
        yield return Capture("light-morning.png", 1280, 720);
        PassMinutes(180);
        Assert.Greater(CheckWallClock(12, 0).y, morning.y);
        yield return Capture("light-noon.png", 1280, 720);
        PassMinutes(300);
        Assert.AreEqual(1, CheckWallClock(17, 0).z);
        yield return Capture("light-west.png", 1280, 720);
        PassMinutes(30);
        var dusk = CheckWallClock(17, 30);
        Click("save");
        PassMinutes(75);
        Assert.AreEqual(1, CheckWallClock(18, 45).w);
        yield return Capture("light-night.png", 1280, 720);
        Assert.AreEqual(8, Game.Employees[0].SpentHours);
        Click("load");
        Click("confirm-load");
        Assert.AreEqual(0, _ui.Session.ClockSpeed);
        yield return null;
        Assert.AreEqual(dusk, CheckWallClock(17, 30));
        yield return Capture("light-dusk.png", 1280, 720);
        Assert.AreEqual(seed, Game.RandomState);
        PassMinutes(150);
        Assert.AreEqual(morning, CheckWallClock(9, 0));
        Assert.AreEqual(1, Game.Clock.Day);
        Click("advance");
        Click("close-modal");
        Assert.AreEqual(1, CheckWallClock(18, 0).w);
        Assert.AreEqual(42, Game.Employees[0].SpentHours);
    }

    [UnityTest]
    public IEnumerator Studio_DaylightFollowsMinuteChanges_DuringLunchAndOvertime()
    {
        Assert.IsTrue(_ui.Session.TrySetSchedule(Game.Employees[0], 2, 0, out _));
        Allocate(Game.Employees[0], Game.Tasks[0], 42);
        Allocate(Game.Employees[1], Game.Tasks[1], 40);
        Click("close-planner");
        var directory = System.Environment.GetEnvironmentVariable("HAMWARE_DAYLIGHT_FRAMES");
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
            yield return AtSeat(0);
            yield return AtSeat(1);
            yield return CaptureOfficeFrames(directory, "light", 216, i =>
            {
                if (i > 0) PassMinutes(3);
                CheckWallClock(Game.Clock.Hour, Game.Clock.Minute);
            });
        }
        else
        {
            PassMinutes(180);
            CheckWallClock(12, 0);
            PassMinutes(15);
            CheckWallClock(12, 15);
            PassMinutes(450);
        }
        Assert.AreEqual(1, CheckWallClock(19, 45).w);
        Assert.AreEqual(9, Game.Employees[0].SpentHours);
    }

    private void PassMinutes(int minutes)
    {
        Click("clock-10");
        var ticks = (minutes * System.TimeSpan.TicksPerSecond + 179) / 180;
        Assert.AreEqual(10, _ui.Session.ClockSpeed);
        Assert.AreEqual(ClockStop.None, _ui.Session.TickClock(System.TimeSpan.FromTicks(ticks)));
        Click("clock-0");
    }

    private static Transform Pet(int index) =>
        GameObject.Find("Hamware Studio").transform.Find($"Bay {index}/Hamster");

    private string StaffText(int index, string css = "staff-state") =>
        _ui.Root.Q("employee-" + Game.Employees[index].Id).Q<Label>(className: css).text;

    private static IEnumerator AtSeat(int index)
    {
        var pet = Pet(index);
        var desk = pet.parent.Find("Workstation");
        float until = Time.realtimeSinceStartup + 5;
        while (Time.realtimeSinceStartup < until &&
            (!pet.gameObject.activeSelf || Mathf.Abs(pet.position.x - desk.position.x) > .01f ||
            Mathf.Abs(pet.position.z - desk.position.z - .30f) > .01f)) yield return null;
        Assert.IsTrue(pet.gameObject.activeSelf);
        Assert.AreEqual(desk.position.x, pet.position.x, .01f);
        Assert.AreEqual(desk.position.z + .30f, pet.position.z, .01f);
        yield return null;
    }

    [UnityTest]
    public IEnumerator Studio_LunchWhilePaused_ShowsSeedAndNapAndResumes(
        [ValueSource(nameof(MotionButtons))] string mode)
    {
        Click("menu");
        Click(mode);
        var random = Game.RandomState;
        for (int i = 0; i < 2; i++) Allocate(Game.Employees[i], Game.Tasks[i], 8);
        Click("close-planner");
        PassMinutes(180);
        Assert.IsTrue(Game.Clock.IsLunch);
        Assert.AreEqual(0, _ui.Session.ClockSpeed);
        Assert.AreEqual("昼休み・もぐもぐ", StaffText(0));
        Assert.AreEqual("昼休み・お昼寝", StaffText(1));
        var seed = Pet(0).Find("Stride/Sunflower seed");
        var cheeks = Pet(0).Find("Stride/Face/Cheek pouches");
        var nap = Pet(1).Find("Stride/Nap");
        Assert.IsTrue(seed.gameObject.activeInHierarchy && cheeks.gameObject.activeInHierarchy);
        Assert.IsTrue(nap.gameObject.activeInHierarchy);
        Assert.Less(Pet(1).Find("Stride/Face/Eyes").localScale.y, .2f);
        var scale = cheeks.localScale;
        var dream = nap.localPosition;
        float change = 0, breath = 0;
        for (int frame = 0; frame < 15; frame++)
        {
            yield return null;
            change = Mathf.Max(change, Vector3.Distance(scale, cheeks.localScale));
            breath = Mathf.Max(breath, Vector3.Distance(dream, nap.localPosition));
        }
        Assert.AreEqual(mode != "motion", change > .0001f);
        Assert.AreEqual(mode != "motion", breath > .0001f);
        if (mode == "motion-full")
        {
            yield return Capture("day-lunch.png", 1280, 720);
            yield return CaptureDay("lunch", 60);
            Click("employee-" + Game.Employees[0].Id);
            Click("close-planner");
            Click("camera-focus");
            Click("camera-in");
            Click("camera-in");
            yield return Capture("day-seed.png", 1280, 720);
            yield return CaptureDay("seed", 84);
            Click("employee-" + Game.Employees[1].Id);
            Click("close-planner");
            yield return Capture("day-nap.png", 1280, 720);
            yield return CaptureDay("nap", 84);
            Click("camera-home");
        }
        Assert.AreEqual(12, Game.Clock.Hour);
        PassMinutes(60);
        yield return new WaitForSeconds(.4f);
        Assert.IsFalse(seed.gameObject.activeSelf || cheeks.gameObject.activeSelf || nap.gameObject.activeSelf);
        for (int i = 0; i < 2; i++)
        {
            Assert.AreEqual(3, Game.Employees[i].SpentHours);
            Assert.AreEqual(5, Game.Employees[i].PendingHours);
            AssertGaze(Pet(i).parent, Pet(i).parent.Find("Workstation/Console"));
        }
        Assert.AreEqual(random, Game.RandomState);
    }

    [UnityTest]
    public IEnumerator Studio_SalesAfterCode_ReturnsFromOutingAcrossLunch(
        [ValueSource(nameof(MotionButtons))] string mode)
    {
        Click("menu");
        Click(mode);
        if (mode == "motion-full")
        {
            Assert.Greater(Pet(0).localPosition.z, .3f);
            yield return Capture("day-arrival.png", 1280, 720);
            yield return AtSeat(0);
        }
        var id = Game.Deals[0].Id;
        Allocate(Game.Employees[0], Game.Tasks[0], 1);
        Click("close-planner");
        Click("sales");
        _ui.Root.Q<IntegerField>("sales-hours-" + id).value = 4;
        Click("pitch-" + id);
        Click("close-sales");
        Assert.IsFalse(StaffText(0).Contains("おでかけ"));
        PassMinutes(60);
        Assert.AreEqual("おでかけ中", StaffText(0));
        StringAssert.Contains("15:00", StaffText(0, "staff-hours"));
        if (mode == "motion-full") yield return CaptureDay("out", 54);
        float until = Time.realtimeSinceStartup + 4;
        while (Pet(0).gameObject.activeSelf && Time.realtimeSinceStartup < until) yield return null;
        Assert.IsFalse(Pet(0).gameObject.activeSelf);
        Assert.IsTrue(Pet(1).gameObject.activeSelf);
        Assert.AreEqual(DisplayStyle.None, _ui.Root.Q("hamster-0").style.display.value);
        if (mode == "motion-full") yield return Capture("day-sales.png", 1280, 720);
        Click("employee-" + Game.Employees[0].Id);
        Assert.IsNotNull(_ui.Root.Q("allocation-title"));
        Click("close-planner");
        PassMinutes(120);
        Click("save");
        PassMinutes(180);
        Click("load");
        Click("confirm-load");
        Assert.IsTrue(Game.Clock.IsLunch);
        Assert.IsFalse(Pet(0).gameObject.activeSelf);
        Assert.IsTrue(Pet(1).Find("Stride/Sunflower seed").gameObject.activeInHierarchy);
        Assert.AreEqual("おでかけ中・昼休み", StaffText(0));
        Assert.AreEqual(3, Game.Employees[0].SpentHours);
        if (mode == "motion-full") yield return Capture("day-away-lunch.png", 1280, 720);
        PassMinutes(180);
        Assert.AreEqual(15, Game.Clock.Hour);
        StringAssert.Contains("ただいま", _ui.Root.Q<Label>("status").text);
        StringAssert.Contains("営業済 4h", StaffText(0, "staff-hours"));
        if (mode == "motion-full") yield return CaptureDay("back", 54);
        yield return AtSeat(0);
        Assert.AreEqual(DisplayStyle.Flex, _ui.Root.Q("hamster-0").style.display.value);
        if (mode == "motion-full") yield return Capture("day-return.png", 1280, 720);
    }

    [UnityTest]
    public IEnumerator Studio_FastClock_ShowsEvenOneHourOutside()
    {
        Allocate(Game.Employees[0], Game.Tasks[0], 1);
        Click("close-planner");
        Click("sales");
        var id = Game.Deals[0].Id;
        _ui.Root.Q<IntegerField>("sales-hours-" + id).value = 1;
        Click("pitch-" + id);
        Click("close-sales");
        Click("clock-10");
        _ui.Session.TickClock(System.TimeSpan.FromSeconds(.34));
        Click("clock-10");
        Assert.AreEqual(10, Game.Clock.Hour);
        Assert.IsFalse(Pet(0).gameObject.activeSelf);
        _ui.Session.TickClock(System.TimeSpan.FromSeconds(.34));
        Click("clock-10");
        Assert.AreEqual(11, Game.Clock.Hour);
        Assert.IsTrue(Pet(0).gameObject.activeSelf);
        Click("clock-0");
        yield return null;
    }

    [UnityTest]
    public IEnumerator Studio_LeaveAndOvertime_OnlyTheWorkerStays()
    {
        Click("menu");
        Click("motion");
        Assert.IsTrue(_ui.Session.TrySetSchedule(Game.Employees[0], 2, 0, out _));
        Assert.IsTrue(_ui.Session.TrySetSchedule(Game.Employees[1], 0, 40, out _));
        Allocate(Game.Employees[0], Game.Tasks[0], 42);
        Click("close-planner");
        Assert.IsFalse(Pet(1).gameObject.activeSelf);
        StringAssert.Contains("休暇中", StaffText(1));
        PassMinutes(540);
        StringAssert.Contains("残業中", StaffText(0));
        Assert.IsTrue(Pet(0).gameObject.activeSelf);
        yield return Capture("day-overtime.png", 1280, 720);
        Click("advance");
        Click("close-modal");
        Assert.IsFalse(Pet(0).gameObject.activeSelf);
        StringAssert.Contains("退社済み", StaffText(0));
        Assert.AreEqual(42, Game.Employees[0].SpentHours);
        Assert.AreEqual(0, Game.Employees[1].SpentHours);
    }

    [UnityTest]
    public IEnumerator Studio_ChatAndMonitorGazeRemainIndependentOfCamera(
        [ValueSource(nameof(MotionButtons))] string mode)
    {
        Click("menu");
        Click(mode);
        yield return null;
        yield return AtSeat(0);
        yield return AtSeat(1);
        if (mode == "motion-full") yield return new WaitForSeconds(.4f);
        var office = GameObject.Find("Hamware Studio").transform;
        var left = office.Find("Bay 0");
        var right = office.Find("Bay 1");
        var seed = Game.RandomState;
        AssertGaze(left, right.Find("Hamster/Stride/Face/Eyes"));
        AssertGaze(right, left.Find("Hamster/Stride/Face/Eyes"));
        if (mode == "motion") yield return Capture("gaze-chat.png", 1280, 720);
        Drag(_ui.Root.Q("desk-0"), 1, new Vector2(125, 0));
        yield return null;
        AssertGaze(left, right.Find("Hamster/Stride/Face/Eyes"));
        AssertGaze(right, left.Find("Hamster/Stride/Face/Eyes"));

        Allocate(Game.Employees[0], Game.Tasks[0], 8);
        if (mode != "motion") yield return new WaitForSeconds(.4f);
        AssertGaze(left, left.Find("Workstation/Console"));
        AssertGaze(right, right.Find("Workstation/Console"));
        Allocate(Game.Employees[1], Game.Tasks[1], 8);
        Click("close-planner");
        yield return null;
        AssertGaze(left, left.Find("Workstation/Console"));
        AssertGaze(right, right.Find("Workstation/Console"));
        if (mode == "motion") yield return Capture("gaze-work.png", 1280, 720);
        Assert.AreEqual(seed, Game.RandomState);
    }

    [UnityTest]
    public IEnumerator Camera_RotatePanZoomResetAndPickWithMotionOff()
    {
        Click("menu");
        Click("motion");
        yield return null;
        yield return null;
        var lens = GameObject.Find("Studio Lens").GetComponent<Camera>();
        var home = lens.transform.localPosition;
        var size = lens.orthographicSize;
        var stage = _ui.Root.Q("office-stage");
        var seed = Game.RandomState;
        Drag(_ui.Root.Q("desk-0"), 1, new Vector2(115, -24));
        yield return null;
        var rotated = lens.transform.localPosition;
        Assert.Greater(Vector3.Distance(home, rotated), 1);
        Drag(stage, 2, new Vector2(32, 15));
        yield return null;
        Assert.Greater(Vector3.Distance(rotated, lens.transform.localPosition), .05f);
        Wheel(stage, -3);
        yield return null;
        yield return null;
        Assert.Less(lens.orthographicSize, size);
        Assert.IsNull(_ui.Root.Q("planner"));
        foreach (string id in new[] { "hamster-0", "hamster-1", "desk-0", "desk-1", "phone" })
        {
            var hit = _ui.Root.Q(id);
            Assert.AreSame(hit, hit.panel.Pick(hit.worldBound.center), id);
        }
        yield return Capture("camera-rotate.png", 1280, 720);
        Click("phone");
        Assert.IsNotNull(_ui.Root.Q("app-preview"));
        Click("close-modal");
        Click("desk-0");
        yield return null;
        yield return null;
        float zoom = lens.orthographicSize;
        Wheel(_ui.Root.Q("tasks"), 3);
        yield return null;
        Assert.AreEqual(zoom, lens.orthographicSize, .01f);
        Click("close-planner");
        Click("camera-home");
        yield return null;
        yield return null;
        Assert.Less(Vector3.Distance(home, lens.transform.localPosition), .01f);
        Assert.AreEqual(size, lens.orthographicSize, .01f);
        Assert.AreEqual(seed, Game.RandomState);
        Assert.AreEqual(0, Game.AllocatedHours);
    }

    [UnityTest]
    public IEnumerator Camera_DoubleClickFollowsAndSingleClickStillOpensWork()
    {
        yield return null;
        yield return null;
        var lens = GameObject.Find("Studio Lens").GetComponent<Camera>();
        var original = lens.orthographicSize;
        var target = _ui.Root.Q("hamster-1");
        float interval = HamwareUI.DoubleClickTimeMs / 1000f;
        LeftClick(target);
        yield return new WaitForSecondsRealtime(Mathf.Min(.35f, interval * .7f));
        Assert.IsNull(_ui.Root.Q("planner"), "2回目のクリックを待つ間は担当パネルを開かない");
        Assert.AreSame(target, _ui.Root.Q("hamster-1"));
        LeftClick(target);
        yield return new WaitForSecondsRealtime(interval + .1f);
        Assert.IsNull(_ui.Root.Q("planner"));
        Assert.Less(lens.orthographicSize, original);
        yield return new WaitForSecondsRealtime(2.2f);
        var hit = _ui.Root.Q("hamster-1");
        Assert.Less(Vector2.Distance(hit.worldBound.center, _ui.Root.Q("studio-view").worldBound.center), 30);
        Assert.AreSame(hit, hit.panel.Pick(hit.worldBound.center));
        yield return Capture("camera-follow.png", 1280, 720);
        Click("camera-home");
        yield return null;
        yield return null;
        LeftClick(_ui.Root.Q("desk-0"));
        Assert.IsNull(_ui.Root.Q("planner"));
        yield return new WaitForSecondsRealtime(interval + .1f);
        Assert.IsNotNull(_ui.Root.Q("planner"));
        StringAssert.Contains(Game.Employees[0].Name, _ui.Root.Q<Label>("allocation-title").text);
    }

    [UnityTest]
    public IEnumerator Camera_BothWorkstationsAndZoomLimits()
    {
        Click("menu");
        Click("motion");
        for (int i = 0; i < 2; i++) Allocate(Game.Employees[i], Game.Tasks[i], 8);
        Click("close-planner");
        var lens = GameObject.Find("Studio Lens").GetComponent<Camera>();
        for (int i = 0; i < 2; i++)
        {
            Click("employee-" + Game.Employees[i].Id);
            Click("close-planner");
            Click("camera-focus");
            yield return null;
            yield return null;
            Drag(_ui.Root.Q("office-stage"), 1, new Vector2(i == 0 ? -170 : 320, 25));
            yield return null;
            yield return Capture("camera-seat-" + i + ".png", 1280, 720);
            Click("camera-home");
        }
        Click("camera-focus");
        yield return Capture("camera-close.png", 1280, 720);
        for (int i = 0; i < 30; i++) Click("camera-in");
        yield return null;
        float min = lens.orthographicSize;
        Assert.Greater(min, 0);
        Click("camera-in");
        yield return null;
        Assert.AreEqual(min, lens.orthographicSize);
        for (int i = 0; i < 30; i++) Click("camera-out");
        yield return null;
        float max = lens.orthographicSize;
        Assert.Greater(max, min);
        Click("camera-out");
        yield return null;
        Assert.AreEqual(max, lens.orthographicSize);
        Assert.AreEqual(16, Game.AllocatedHours);
    }

    [UnityTest]
    public IEnumerator Studio_OverviewOpensOnlyTheRequestedPanel()
    {
        yield return null;
        Assert.IsNull(_ui.Root.Q("planner"));
        Assert.IsNull(_ui.Root.Q("tasks"));
        var fullWidth = _ui.Root.Q("studio-view").worldBound.width;
        var seed = Game.RandomState;
        yield return Capture("office-overview.png", 1280, 720);
        foreach (var id in new[] { "desk-1", "hamster-1", "employee-" + Game.Employees[1].Id })
        {
            Click(id);
            yield return null;
            yield return null;
            var planner = _ui.Root.Q("planner");
            var office = _ui.Root.Q("studio-view");
            Assert.Less(office.worldBound.width, fullWidth);
            Assert.LessOrEqual(office.worldBound.xMax, planner.worldBound.xMin);
            Assert.IsTrue(planner.Contains(planner.panel.Pick(planner.worldBound.center)));
            StringAssert.Contains(Game.Employees[1].Name, planner.Q<Label>("allocation-title").text);
            Click("close-planner");
            Assert.IsNull(_ui.Root.Q("planner"));
        }
        Click("service-tab");
        Assert.AreEqual(DisplayStyle.Flex, _ui.Root.Q("operations").style.display.value);
        Click("close-planner");
        yield return null;
        yield return null;
        Assert.AreEqual(fullWidth, _ui.Root.Q("studio-view").worldBound.width, 1);
        Assert.AreEqual(0, Game.AllocatedHours);
        Assert.AreEqual(seed, Game.RandomState);
    }

    [UnityTest]
    public IEnumerator Studio_IdleWalkTracksSelectionAndReturnsToWork()
    {
        var seed = Game.RandomState;
        yield return null;
        yield return null;
        yield return AtSeat(0);
        yield return null;
        var hit = _ui.Root.Q("hamster-0");
        var start = hit.worldBound.center;
        Assert.Greater(hit.worldBound.width, 20);
        float until = Time.realtimeSinceStartup + 6;
        while (Vector2.Distance(start, hit.worldBound.center) < 20 && Time.realtimeSinceStartup < until)
            yield return null;
        Assert.GreaterOrEqual(Vector2.Distance(start, hit.worldBound.center), 20);
        Assert.AreSame(hit, hit.panel.Pick(hit.worldBound.center));
        Click("hamster-1");
        StringAssert.Contains(Game.Employees[1].Name, _ui.Root.Q<Label>("allocation-title").text);
        Click("hamster-0");
        yield return Capture("walk.png", 1280, 720);
        Click("suggest-" + Game.Tasks[0].Id);
        Click("apply-" + Game.Tasks[0].Id);
        Click("close-planner");
        yield return null;
        yield return null;
        hit = _ui.Root.Q("hamster-0");
        until = Time.realtimeSinceStartup + 6;
        while (Vector2.Distance(start, hit.worldBound.center) > 2 && Time.realtimeSinceStartup < until)
            yield return null;
        Assert.LessOrEqual(Vector2.Distance(start, hit.worldBound.center), 2);
        Click("menu");
        Click("motion");
        yield return null;
        yield return null;
        var idle = _ui.Root.Q("hamster-1");
        var frozen = idle.worldBound.center;
        yield return new WaitForSecondsRealtime(.3f);
        Assert.AreEqual(frozen, idle.worldBound.center);
        Assert.AreEqual(seed, Game.RandomState);
        Assert.AreEqual(1, Game.CurrentWeek);
        yield return Capture("loft.png", 1280, 720);
        yield return CaptureStudioWalk();
    }

    // PR確認用。指定時だけ開発室のカメラ出力を24fpsの連番で保存する。
    private IEnumerator CaptureStudioWalk()
    {
        var directory = System.Environment.GetEnvironmentVariable("HAMWARE_WALK_FRAMES");
        if (string.IsNullOrEmpty(directory)) yield break;
        Directory.CreateDirectory(directory);
        Click("work-tab");
        Click("cancel-" + Game.Tasks[0].Id);
        Click("apply-" + Game.Tasks[0].Id);
        Click("menu");
        Click("motion-full");
        yield return CaptureOfficeFrames(directory, "walk", 240, i =>
        {
            if (i == 110) Allocate(Game.Employees[0], Game.Tasks[0], 31);
            if (i == 166) Allocate(Game.Employees[1], Game.Tasks[1], 30);
        });
    }

    private IEnumerator CaptureDay(string name, int count)
    {
        var directory = System.Environment.GetEnvironmentVariable("HAMWARE_DAY_FRAMES");
        if (string.IsNullOrEmpty(directory)) yield break;
        Directory.CreateDirectory(directory);
        yield return CaptureOfficeFrames(directory, name, count);
    }

    private IEnumerator CaptureOfficeFrames(string directory, string name, int count, System.Action<int> beforeFrame = null)
    {
        var target = (RenderTexture)_ui.Root.Q<Image>("studio-view").image;
        var previous = Time.captureDeltaTime;
        var frame = new Texture2D(target.width, target.height, TextureFormat.RGB24, false);
        try
        {
            Time.captureFramerate = 24;
            for (int i = 0; i < count; i++)
            {
                beforeFrame?.Invoke(i);
                yield return null;
                var active = RenderTexture.active;
                try
                {
                    RenderTexture.active = target;
                    frame.ReadPixels(new Rect(0, 0, frame.width, frame.height), 0, 0);
                }
                finally { RenderTexture.active = active; }
                File.WriteAllBytes(Path.Combine(directory, $"{name}-{i:D3}.png"), frame.EncodeToPNG());
            }
        }
        finally
        {
            Time.captureDeltaTime = previous;
            Object.Destroy(frame);
        }
    }

    [UnityTest]
    public IEnumerator Studio_DeskSelectionForecastAndReleaseArePlayable()
    {
        var game = Game;
        var task = game.Tasks[0];
        var seed = game.RandomState;
        Click("desk-1");
        StringAssert.Contains(game.Employees[1].Name, _ui.Root.Q<Label>("allocation-title").text);
        Click("desk-0");
        Click("plus-" + task.Id);
        Assert.AreEqual(1, _ui.Root.Q<IntegerField>("hours-" + task.Id).value);
        Click("minus-" + task.Id);
        var estimate = game.Forecast(game.Employees[0], task, 0);
        Click("suggest-" + task.Id);
        Assert.AreEqual(31, estimate.FinishHours);
        Assert.AreEqual(estimate.FinishHours, _ui.Root.Q<IntegerField>("hours-" + task.Id).value);
        StringAssert.Contains("完了見込み", _ui.Root.Q<Label>("forecast-" + task.Id).text);
        Assert.AreEqual(0, game.AllocatedHours);
        Assert.AreEqual(seed, game.RandomState);
        Click("apply-" + task.Id);
        Assert.AreEqual(estimate.FinishHours, game.AllocatedHours);
        Allocate(game.Employees[1], game.Tasks[1], 40);
        AdvanceAndContinue();
        Click("service-tab");
        Publish("release-entry");
        Click("phone");
        Assert.IsTrue(_ui.Root.Q("app-preview").Query<Label>().ToList().Any(l => l.text.Contains("支出を記録")));
        Assert.IsNull(_ui.Root.Q(className: "sample-bars"));
        yield return Capture("app.png", 1280, 720);
        Click("close-modal");
        Assert.AreEqual(0, StudioMilestone.From(game).First().Week);
        Click("advance");
        Click("confirm-week");
        Assert.IsTrue(_ui.Root.Q("highlights").Query<Label>().ToList().Any(l => l.text.Contains("はじめの一歩")));
        Assert.IsNotNull(_ui.Root.Q("unlock-launch"));
        yield return Capture("first-release.png", 1280, 720);
        Click("continue");
        Click("history");
        Assert.IsNull(_ui.Root.Q("unlock-launch"));
        Assert.IsNotNull(_ui.Root.Q("record-launch"));
        Click("continue");
        Click("milestones");
        Assert.AreEqual(10, _ui.Root.Q("album").Query(className: "award").ToList().Count);
        StringAssert.Contains("収支入力", _ui.Root.Q("award-launch").Q<Label>(className: "award-evidence").text);
        yield return Capture("medals.png", 1280, 720);
        Assert.IsTrue(_ui.Root.Q("album").Query<Label>().ToList().Any(l => l.text.Contains("第2週")));
        Click("close-modal");
        yield return Capture("office-notices.png", 1280, 720);
        Click("deadline");
        Assert.AreEqual(DisplayStyle.Flex, _ui.Root.Q("operations").style.display.value);
        Click("change-work");
        Assert.AreEqual(DisplayStyle.None, _ui.Root.Q("operations").style.display.value);
        Click("close-planner");
        Click("alert");
        Assert.IsTrue(_ui.Root.Q("row-" + game.Incidents.TaskId).ClassListContains("urgent"));
        Click("desk-0");
        Click("suggest-" + game.Incidents.TaskId);
        // The first suggestion spent 31h, below the 40h Node.js proficiency threshold.
        Assert.AreEqual(13, _ui.Root.Q<IntegerField>("hours-" + game.Incidents.TaskId).value);
        Click("apply-" + game.Incidents.TaskId);
        StringAssert.Contains("復旧", _ui.Root.Q<Label>("reaction").text);
        Click("camera-focus");
        Assert.IsTrue(GameObject.Find("Hamware Studio").transform.Find("Bay 0/Workstation/Console/Recovery").gameObject.activeInHierarchy);
        yield return Capture("studio-recovery.png", 1280, 720);
        Click("camera-home");
        Assert.IsTrue(_ui.Root.Q("employee-" + game.Employees[0].Id).Q<Label>(className: "staff-state").text.Contains("復旧"));
        Click("cancel-" + game.Incidents.TaskId);
        Click("apply-" + game.Incidents.TaskId);
        StringAssert.Contains("次は", _ui.Root.Q<Label>("reaction").text);
        Assert.AreEqual(0, game.AllocatedHours);
        Click("suggest-" + game.Incidents.TaskId);
        Click("apply-" + game.Incidents.TaskId);
        AdvanceAndContinue();
        Assert.IsTrue(game.Incidents.Recovered);
    }

    [UnityTest]
    public IEnumerator Studio_MotionAndRevisitingReportPreserveOutcomes(
        [ValueSource(nameof(MotionButtons))] string mode)
    {
        var expected = ProductCatalog.Create("household", 1972);
        Click("menu");
        Click(mode);
        for (int i = 0; i < 2; i++)
        {
            Allocate(Game.Employees[i], Game.Tasks[i], 40);
            expected.TryAllocateHours(expected.Employees[i], expected.Tasks[i], 40);
        }
        AdvanceAndContinue();
        expected.AdvanceWeek();
        Publish("release-entry");
        expected.TryRelease("entry", out _);
        AdvanceAndContinue();
        expected.AdvanceWeek();
        Click("history");
        Click("continue");
        Click("load-auto");
        Click("confirm-load");
        Click("continue");
        Assert.AreEqual(expected.RandomState, Game.RandomState);
        CollectionAssert.AreEqual(expected.Employees.Select(e => e.Fatigue), Game.Employees.Select(e => e.Fatigue));
        CollectionAssert.AreEqual(expected.Tasks.Select(t => t.CompletedProgressHours), Game.Tasks.Select(t => t.CompletedProgressHours));
        CollectionAssert.AreEqual(expected.History.Select(w => w.AppliedProgress), Game.History.Select(w => w.AppliedProgress));
        CollectionAssert.AreEqual(StudioMilestone.From(expected).Select(m => m.Week), StudioMilestone.From(Game).Select(m => m.Week));
        yield return null;
    }

    [UnityTest]
    public IEnumerator Selection_CanSwitchProducts_AndRejectsInvalidSeed()
    {
        var original = Game;
        Click("restart");
        _ui.Root.Q<TextField>("seed").value = "invalid";
        Click("switch-business");
        Assert.AreSame(original, Game);
        StringAssert.Contains("シード", _ui.Root.Q<Label>("status").text);
        Click("restart");
        Click("switch-business");
        Assert.AreEqual("business", Game.Definition.Id);
        Assert.IsTrue(Game.Tasks.Any(t => t.Name.Contains("CSV")));
        yield return null;
    }

    [UnityTest]
    public IEnumerator Change_InspectReducePostponeAndRestore()
    {
        for (int i = 0; i < 2; i++) Allocate(Game.Employees[i], Game.Tasks[i], 40);
        AdvanceAndContinue();
        Publish("release-entry");
        AdvanceAndContinue();
        Click("service-tab");
        Assert.IsTrue(_ui.Root.Q("change-card").Query<Label>().ToList().Any(l => l.text.Contains("48〜72")));
        yield return null;
        Click("service-tab");
        yield return null;
        _ui.Root.Q<ScrollView>("operations").ScrollTo(_ui.Root.Q("change-card"));
        Assert.IsNotNull(_ui.Root.Q("row-" + Game.Change.TaskId));
        StringAssert.Contains("〜", _ui.Root.Q<Label>("forecast-" + Game.Change.TaskId).text);
        yield return Capture("change.png", 1280, 720);
        Click("change-reduce");
        Click("change-postpone");
        Assert.AreEqual(7, Game.Change.DueWeek);
        Assert.IsNull(_ui.Root.Q("change-reduce"));
        Click("history");
        Click("report-details");
        var history = _ui.Root.Q("report-content").Query<Label>().ToList();
        Assert.IsTrue(history.Any(l => l.text.Contains("祝日の振替")));
        Assert.IsFalse(history.Any(l => l.text.Contains("W7")));
        Click("continue");
        Allocate(Game.Employees[1], Game.Tasks.Single(t => t.Id == Game.Change.PlanningId), 20);
        Click("save");
        Click("load");
        Click("confirm-load");
        Assert.AreEqual(7, Game.Change.DueWeek);
        Assert.AreEqual(20, Game.AllocatedHours);
        Click("advance");
        Click("confirm-week");
        Click("report-details");
        var lines = _ui.Root.Q("report-content").Query<Label>().ToList();
        Assert.IsTrue(lines.Any(l => l.text.Contains("確定）")));
        Assert.IsTrue(lines.Any(l => l.text.Contains("除外")));
        yield return Capture("change-report.png", 1280, 720);
        Click("continue");
        Assert.IsTrue(Game.Change.Known);
        Click("service-tab");
        Assert.IsFalse(_ui.Root.Q<Button>("release-" + Game.Change.FeatureId).enabledInHierarchy);
        while (Game.CurrentWeek < Game.Change.DueWeek - 1) AdvanceAndContinue();
        Click("advance");
        Click("confirm-week");
        Click("report-details");
        Assert.IsTrue(_ui.Root.Q("report-content").Query<Label>().ToList().Any(l => l.text.Contains("次週が期限")));
        Click("report-back");
        Click("recap-change");
        Assert.IsTrue(_ui.Root.Q("change-card").Query<Label>().ToList().Any(l => l.text.Contains("今週が期限")));
    }

    private IEnumerator CheckPracticeTable(int members)
    {
        yield return null;
        yield return null;
        var table = _ui.Root.Q("practice-table");
        var rows = table.Query(className: "practice-row").ToList();
        Assert.AreEqual(members + 1, rows.Count);
        Assert.AreEqual(5, rows[0].Query<TechnologyIcon>().ToList().Count);
        for (int i = 0; i < members; i++)
        {
            var row = rows[i + 1];
            Assert.AreEqual(Game.Employees[i].Name, row.Q<Label>(className: "practice-person").text);
            Assert.AreEqual(5, row.Query<Label>(className: "practice-cell").ToList().Count);
        }
        _ui.Root.Q<ScrollView>("technology-scroll").ScrollTo(table);
        yield return Capture($"practice-{members}.png", 1280, 720);
    }

    [UnityTest]
    public IEnumerator Technology_SameIconsAndRolesOnCardsAndInService()
    {
        Click("technology");
        foreach (var key in new[] { "aws-ec2", "aws-fargate", "firebase-managed" })
        {
            var card = _ui.Root.Q("platform-" + key);
            Assert.IsNotNull(card.Q("tech-React").Q<TechnologyIcon>());
            if (key == "firebase-managed")
            {
                Assert.AreEqual(1, card.Query("tech-Firebase").ToList().Count);
                Assert.AreEqual("API・DB", card.Q("tech-Firebase").Q<Label>(className: "tech-role").text);
            }
            else
            {
                Assert.AreEqual("API", card.Q("tech-NodeJs").Q<Label>(className: "tech-role").text);
                Assert.AreEqual("DB", card.Q("tech-PostgreSql").Q<Label>(className: "tech-role").text);
            }
        }
        StringAssert.Contains("未導入", _ui.Root.Q<Label>("platform-status").text);
        Click("choose-firebase");
        Click("service-tab");
        var service = _ui.Root.Q("operations");
        Assert.IsNotNull(service.Q("tech-Firebase").Q<TechnologyIcon>());
        Assert.IsNull(service.Q("tech-NodeJs"));
        Click("work-tab");
        Click("technology");
        Click("add-monitoring");
        Click("technology");
        StringAssert.Contains("API監視を導入中", _ui.Root.Q<Label>("platform-status").text);
        yield return null;
    }

    private void LaunchGroupContract()
    {
        var id = Game.Deals[1].Id;
        foreach (var employee in Game.Employees)
            Assert.IsTrue(_ui.Session.TrySetSalesHours(employee, id, 28, out _));
        AdvanceAndContinue();
        Assert.IsTrue(_ui.Session.TryAcceptDeal(id, out _));
        for (int i = 0; i < 5 && (!Game.Contract.UxDone || Game.Contract.CoreProgress < Game.Contract.CoreHours); i++)
        {
            foreach (var task in Game.Tasks.Where(t => t.Purpose == TaskPurpose.Contract && !t.IsCompleted))
                Assert.IsTrue(_ui.Session.TrySetHours(Game.Employees[task.Id == Game.Contract.CoreId ? 0 : 1], task, 40, out _));
            AdvanceAndContinue();
        }
        Assert.IsTrue(_ui.Session.TryRelease(id, out _));
    }

    [UnityTest]
    public IEnumerator Budget_ConfirmOrCancelOverspendAndSeeNextWeekRates()
    {
        LaunchGroupContract();
        Click("technology");
        Click("add-monitoring");
        Allocate(Game.Employees[0], Game.MonitoringTask, 12);
        Click("close-planner");
        AdvanceAndContinue();
        Click("service-tab");
        StringAssert.Contains("14,152円", _ui.Root.Q<Button>("service-budget").text);
        PassMinutes(180);
        Click("service-budget");
        Assert.AreEqual("0円", _ui.Root.Q("cost-paid").Q<Label>(className: "cost-value").text);
        Assert.AreEqual("1,333円", _ui.Root.Q("cost-running").Q<Label>(className: "cost-value").text);
        StringAssert.Contains("14,152円", _ui.Root.Q("cost-forecast").Q<Label>(className: "cost-value").text);
        yield return Capture("cost-overview.png", 1280, 720);
        Click("budget-architecture");
        Click("boost-db");
        Assert.IsTrue(_ui.Root.Q("diagram-cost").ClassListContains("cost-caution"));
        StringAssert.Contains("18,152", _ui.Root.Q("diagram-cost").Q<Label>().text);
        yield return Capture("cost-boost.png", 1280, 720);
        Click("boost-db");
        Click("optimize-query");
        StringAssert.Contains("12,780", _ui.Root.Q("diagram-cost").Q<Label>().text);
        yield return Capture("cost-query.png", 1280, 720);
        Click("optimize-query");
        Click("select-aws-fargate");
        Assert.IsTrue(_ui.Root.Q("diagram-cost").ClassListContains("cost-over"));
        Click("apply-architecture");
        Assert.IsNull(Game.Migration);
        yield return Capture("cost-warning.png", 1280, 720);
        Click("cost-cancel");
        Assert.IsNull(Game.Migration);
        Assert.AreEqual(0, Game.PreviewBudget().Confirmed);
        Click("close-architecture");
        Click("migrate-aws-fargate");
        Assert.IsNotNull(_ui.Root.Q("cost-confirm"));
        Click("cost-accept");
        Allocate(Game.Employees[0], Game.Migration, 24);
        Click("close-planner");
        Click("save");
        Click("load");
        Click("confirm-load");
        Click("advance");
        Click("confirm-week");
        Click("report-details");
        StringAssert.Contains("3,538円", _ui.Root.Q<Label>("cost-result").text);
        Click("continue");
        Click("service-tab");
        Click("service-budget");
        StringAssert.Contains("3,538円", _ui.Root.Q("cost-paid").Q<Label>(className: "cost-value").text);
        yield return Capture("cost-moved.png", 1280, 720);
        Click("close-budget");
        Click("advance");
        Click("confirm-week");
        Click("report-details");
        StringAssert.Contains("RDS", _ui.Root.Q<Label>("cost-result").text);
        StringAssert.Contains("EC2", _ui.Root.Q<Label>("cost-result").text);
    }

    [UnityTest]
    public IEnumerator Budget_DownsizingNeedsWorkBeforeReducingFixedCost()
    {
        Click("technology");
        Click("choose-aws-fargate");
        AdvanceAndContinue();
        Click("technology");
        Click("open-architecture");
        Click("scale-api");
        Click("boost-db");
        Click("apply-architecture");
        Allocate(Game.Employees[0], Game.Migration, 16);
        Click("close-planner");
        AdvanceAndContinue();
        Click("technology");
        Click("open-architecture");
        Click("reduce-api");
        Click("boost-db");
        Assert.IsFalse(_ui.Root.Q<Button>("reduce-api").enabledInHierarchy);
        StringAssert.Contains("8h", _ui.Root.Q<Label>("diagram-total").text);
        StringAssert.Contains("−7,000円", _ui.Root.Q("diagram-cost").Q<Label>().text);
        yield return Capture("cost-downsize.png", 1280, 720);
        Click("apply-architecture");
        Assert.AreEqual(17000, Game.EstimateInfrastructure(Game.CurrentDeployment).FourWeeks);
        Allocate(Game.Employees[0], Game.Migration, 8);
        Click("close-planner");
        AdvanceAndContinue();
        Assert.AreEqual(10000, Game.EstimateInfrastructure(Game.CurrentDeployment).FourWeeks);
    }

    [UnityTest]
    public IEnumerator Load_CompareMonitoringAndScalingDuringLargeContract()
    {
        LaunchGroupContract();
        Click("technology");
        Click("open-architecture");
        Assert.IsNull(_ui.Root.Q("load-db"));
        StringAssert.Contains("応答が遅れ", _ui.Root.Q("load-comparison").Q<Label>().text);
        Assert.IsNull(_ui.Root.Q("diagram-metrics"));
        yield return Capture("load-symptom.png", 1280, 720);
        Click("close-architecture");
        Click("add-monitoring");
        Allocate(Game.Employees[0], Game.MonitoringTask, 12);
        Click("close-planner");
        AdvanceAndContinue();
        Click("technology");
        Click("open-architecture");
        Assert.IsTrue(_ui.Root.Q("load-db").ClassListContains("load-high"));
        Assert.IsNull(_ui.Root.Q("scale-api"));
        yield return Capture("load-current.png", 1280, 720);
        Click("boost-db");
        Assert.IsFalse(_ui.Root.Q("load-db").ClassListContains("load-high"));
        StringAssert.Contains("8h", _ui.Root.Q<Label>("diagram-total").text);
        yield return Capture("load-upgrade.png", 1280, 720);
        Click("diagram-metrics");
        Assert.AreEqual(9, _ui.Root.Query(className: "metric-card").ToList().Count);
        Assert.IsNull(Game.Migration);
        var cursor = _ui.Root.Q<SliderInt>("metrics-cursor");
        Assert.AreEqual(1259, cursor.highValue);
        cursor.value = 36;
        StringAssert.Contains("12:00", _ui.Root.Q<Label>("metrics-time").text);
        StringAssert.Contains("→", _ui.Root.Q("metric-db-memory").Q<Label>(className: "metric-reading").text);
        yield return Capture("metrics-compare.png", 1280, 720);
        Click("close-metrics");
        StringAssert.Contains("8h", _ui.Root.Q<Label>("diagram-total").text);
        Click("boost-db");
        Click("optimize-query");
        StringAssert.Contains("24h", _ui.Root.Q<Label>("diagram-total").text);
        yield return Capture("load-query.png", 1280, 720);
        Click("select-aws-fargate");
        string db = _ui.Root.Q("load-db").Q<Label>().text;
        Click("scale-api");
        Assert.AreEqual(db, _ui.Root.Q("load-db").Q<Label>().text);
        StringAssert.Contains("56h", _ui.Root.Q<Label>("diagram-total").text);
        yield return Capture("load-ecs.png", 1280, 720);
        Click("close-architecture");
        Assert.IsNull(Game.Migration);
        Click("open-architecture");
        Click("boost-db");
        Click("apply-architecture");
        Allocate(Game.Employees[0], Game.Migration, 8);
        Click("close-planner");
        Click("save");
        Click("load");
        Click("confirm-load");
        Assert.IsFalse(Game.CurrentDeployment.DatabaseBoost);
        Assert.IsTrue(Game.PlannedDeployment.DatabaseBoost);
        AdvanceAndContinue();
        Click("service-tab");
        StringAssert.Contains("DB", _ui.Root.Q<Label>("service-load").text);
        yield return Capture("load-live.png", 1280, 720);
        Click("service-metrics");
        Assert.IsNull(_ui.Root.Q("metrics-cursor"));
        Click("metrics-previous");
        Assert.AreEqual(1259, _ui.Root.Q<SliderInt>("metrics-cursor").highValue);
        yield return Capture("metrics-previous.png", 1280, 720);
        Click("close-metrics");
        Game.AdvanceClock(System.TimeSpan.FromSeconds(25), 1);
        Click("service-metrics");
        Assert.AreEqual(89, _ui.Root.Q<SliderInt>("metrics-cursor").highValue);
        yield return Capture("metrics-day.png", 1280, 720);
        var graph = _ui.Root.Q("metric-p95").Q(className: "metric-chart");
        Assert.Greater(graph.resolvedStyle.height, 40);
        Assert.Less(graph.worldBound.yMax, _ui.Root.Q("metrics-cursor").worldBound.yMin);
        Click("metrics-week");
        Click("close-metrics");
        Click("advance");
        if (_ui.Root.Q("deadline-stop") != null) Click("clock-weekend");
        Click("confirm-week");
        Click("report-details");
        StringAssert.Contains("解消", _ui.Root.Q<Label>("load-result").text);
        StringAssert.Contains("過負荷 累計 0分", _ui.Root.Q<Label>("load-result").text);
        Click("report-metrics");
        yield return Capture("metrics-report.png", 1280, 720);
        Click("close-metrics");
        Assert.IsNotNull(_ui.Root.Q("load-result"));
    }

    [UnityTest]
    public IEnumerator Diagram_PreviewCancelAndResumeCombinedMigration()
    {
        Click("technology");
        Click("open-architecture");
        Assert.IsNull(_ui.Root.Q("node-alb"));
        Assert.IsNull(_ui.Root.Q("node-redis"));
        Assert.IsNull(_ui.Root.Q("apply-architecture"));
        Click("node-db");
        StringAssert.Contains("同じEC2", _ui.Root.Q<Label>("diagram-detail").text);
        yield return Capture("diagram-ec2.png", 1280, 720);
        Click("close-architecture");
        Click("close-technology");
        AdvanceAndContinue();
        Click("technology");
        Click("open-architecture");
        Click("select-firebase-managed");
        Assert.IsNotNull(_ui.Root.Q("node-firebase"));
        Assert.IsNull(_ui.Root.Q("node-db"));
        Click("toggle-redis");
        StringAssert.Contains("Redis", _ui.Root.Q<Label>("diagram-notice").text);
        Assert.IsNull(_ui.Root.Q("node-redis"));
        yield return Capture("diagram-firebase.png", 1280, 720);
        Click("select-aws-fargate");
        Click("remove-database");
        StringAssert.Contains("DB", _ui.Root.Q<Label>("diagram-notice").text);
        Click("select-node-mysql");
        Click("toggle-redis");
        Click("node-redis");
        Assert.IsNotNull(_ui.Root.Q("node-alb"));
        StringAssert.Contains("60h", _ui.Root.Q<Label>("diagram-total").text);
        yield return Capture("diagram-preview.png", 1280, 720);
        Click("diagram-zoom");
        Assert.IsTrue(_ui.Root.Q("request-path").ClassListContains("zoomed-path"));
        Assert.IsTrue(_ui.Root.Q("node-redis").ClassListContains("node-selected"));
        yield return Capture("diagram-zoom.png", 1280, 720);
        var path = _ui.Root.Q<ScrollView>("request-path");
        yield return null;
        yield return null;
        Assert.LessOrEqual(_ui.Root.Q("node-redis").worldBound.xMax, path.contentViewport.worldBound.xMax + 1);
        Click("diagram-live");
        Assert.IsNull(_ui.Root.Q("node-redis"));
        Assert.IsFalse(_ui.Root.Q<Button>("apply-architecture").enabledInHierarchy);
        Click("close-architecture");
        Assert.IsNull(Game.Migration);
        Click("open-architecture");
        Click("select-aws-fargate");
        Click("select-node-mysql");
        Click("toggle-redis");
        Click("apply-architecture");
        Assert.AreEqual(60, Game.Migration.RequiredProgressHours);
        Allocate(Game.Employees[0], Game.Migration, 40);
        Allocate(Game.Employees[1], Game.Migration, 20);
        Click("close-planner");
        PassMinutes(180);
        Click("save");
        Click("load");
        Click("confirm-load");
        Click("technology");
        Click("open-architecture");
        Assert.IsNull(_ui.Root.Q("apply-architecture"));
        Assert.IsTrue(Game.PlannedDeployment.Redis);
        Assert.IsFalse(Game.CurrentDeployment.Redis);
        StringAssert.Contains("6/60h", _ui.Root.Q<Label>("diagram-total").text);
        yield return Capture("diagram-resume.png", 1280, 720);
        Click("close-architecture");
        Click("close-technology");
        Click("advance");
        Click("confirm-week");
        Click("report-details");
        StringAssert.Contains("MySQL + Redis", _ui.Root.Q<Label>("stack-result").text);
        Click("continue");
        Click("technology");
        Click("open-architecture");
        Assert.IsTrue(Game.CurrentDeployment.Redis);
        Assert.IsNull(Game.Migration);
        Click("node-db");
        yield return Capture("diagram-live.png", 1280, 720);
        Click("toggle-redis");
        StringAssert.Contains("4h", _ui.Root.Q<Label>("diagram-total").text);
    }

    [UnityTest]
    public IEnumerator Platform_KeepNodeAndPostgresDuringMoveToFargate()
    {
        Click("technology");
        Click("choose-aws-fargate");
        Assert.AreSame(HostingPlatform.Fargate, Game.Platform);
        Assert.AreEqual(0, Game.AllocatedHours);
        Click("technology");
        Click("choose-node-pg");
        Assert.AreSame(HostingPlatform.Ec2, Game.Platform);
        AdvanceAndContinue();
        Click("technology");
        Assert.AreEqual(3, _ui.Root.Query(className: "stack-card").ToList().Count);
        yield return Capture("platform-routes.png", 1280, 720);
        Click("migrate-aws-fargate");
        Assert.AreEqual(24, Game.Migration.RequiredProgressHours);
        Allocate(Game.Employees[0], Game.Migration, 24);
        Click("close-planner");
        PassMinutes(180);
        Click("save");
        Click("load");
        Click("confirm-load");
        Click("technology");
        Assert.AreSame(HostingPlatform.Ec2, Game.Platform);
        Assert.IsFalse(_ui.Root.Q<Button>("migrate-firebase").enabledInHierarchy);
        StringAssert.Contains("3/24h", _ui.Root.Q<Label>("platform-status").text);
        Assert.IsTrue(_ui.Root.Q("platform-aws-ec2").ClassListContains("active-stack"));
        Assert.IsTrue(_ui.Root.Q("platform-aws-fargate").ClassListContains("planned-stack"));
        yield return Capture("platform-progress.png", 1280, 720);
        Click("close-technology");
        Click("advance");
        Click("confirm-week");
        Click("report-details");
        var line = _ui.Root.Q<Label>("stack-result").text;
        StringAssert.Contains("EC2", line);
        StringAssert.Contains("Fargate", line);
        Click("continue");
        Click("load-auto");
        Click("confirm-load");
        Click("continue");
        Assert.AreSame(HostingPlatform.Fargate, Game.Platform);
        Assert.AreSame(TechnologyStack.Sql, Game.Stack);
        Click("technology");
        StringAssert.Contains("16h", string.Join(" ", _ui.Root.Q("platform-aws-ec2").Query<Label>().ToList().Select(l => l.text)));
        yield return Capture("platform-live.png", 1280, 720);
        Click("close-technology");
    }

    [UnityTest]
    public IEnumerator Technology_CompareMigrateMonitorAndResume()
    {
        Click("technology");
        yield return Capture("technology.png");
        yield return Capture("technology-1280x720.png", 1280, 720);
        Click("choose-firebase");
        Assert.AreSame(TechnologyStack.Firebase, Game.Stack);
        Allocate(Game.Employees[0], Game.Tasks[0], 40);
        Allocate(Game.Employees[1], Game.Tasks[1], 40);
        Click("technology");
        Assert.IsFalse(_ui.Root.Q<Button>("choose-node-pg").enabledInHierarchy);
        Click("close-technology");
        Click("advance");
        Click("confirm-week");
        Click("report-details");
        var lines = _ui.Root.Q("report-content").Query<Label>().ToList();
        Assert.IsTrue(lines.Any(l => l.text.Contains("構成1.2") && l.text.Contains("Firebase習熟1")));
        Assert.IsTrue(lines.Any(l => l.text.Contains("翌週 ×1.05")));
        Click("continue");
        Publish("release-" + Game.Features[0].Id);
        Click("technology");
        Assert.IsTrue(_ui.Root.Q("platform-aws-fargate").Query<Label>().ToList().Any(l => l.text == "72h"));
        yield return Capture("platform-firebase.png", 1280, 720);
        yield return CheckPracticeTable(2);
        Assert.IsTrue(_ui.Root.Q("practice-table").Query<Label>(className: "practiced").ToList()
            .Any(l => l.text.Contains("40h")));
        Click("migrate-node-pg");
        Click("technology");
        Assert.IsFalse(_ui.Root.Q<Button>("migrate-node-pg").enabledInHierarchy);
        Click("add-monitoring");
        Allocate(Game.Employees[0], Game.Migration, 30);
        Allocate(Game.Employees[1], Game.Migration, 19);
        StringAssert.Contains("残り時間", _ui.Root.Q<Label>("forecast-" + Game.Migration.Id).text);
        Assert.IsFalse(_ui.Root.Q<Button>("apply-" + Game.Migration.Id).enabledInHierarchy);
        Assert.AreEqual(30, Game.AllocatedHours);
        Allocate(Game.Employees[1], Game.Migration, 18);
        Allocate(Game.Employees[1], Game.MonitoringTask, 20);
        Click("save");
        Click("load");
        Click("confirm-load");
        Assert.AreEqual(68, Game.AllocatedHours);
        Assert.AreSame(TechnologyStack.Firebase, Game.Stack);
        Click("advance");
        Click("confirm-week");
        Click("report-details");
        StringAssert.Contains("翌週から Node.js", _ui.Root.Q<Label>("stack-result").text);
        StringAssert.Contains("翌週から監視開始", _ui.Root.Q<Label>("stack-result").text);
        yield return Capture("technology-report.png");
        Click("continue");
        Click("load-auto");
        Click("confirm-load");
        Click("continue");
        Assert.IsTrue(Game.Monitoring);
        Assert.IsNull(Game.Migration);
        Assert.AreSame(TechnologyStack.Sql, Game.Stack);
        Assert.AreEqual(1, Game.Releases.Count);
        Assert.AreEqual(40, Game.Employees[0].TechnologyHours(TechnologyId.Firebase));
        Click("service-tab");
        Assert.IsTrue(_ui.Root.Q("operations").Query<Label>().ToList().Any(l => l.text.Contains("タイムアウト")));
        StringAssert.Contains("API監視中", _ui.Root.Q<Label>("service-platform-status").text);
        yield return Capture("technology-operations.png", 1280, 720);
    }

    [UnityTest]
    public IEnumerator Recruitment_CompareInterviewHireAndResumeWithoutDuplicatingStaff()
    {
        Click("recruit");
        Assert.AreEqual(3, _ui.Root.Query(className: "candidate").ToList().Count);
        _ui.Root.Q<IntegerField>("interview-hours-engineer").value = 9;
        Click("interview-engineer");
        StringAssert.Contains("0〜8h", _ui.Root.Q<Label>("recruit-status").text);
        Assert.AreEqual(0, Game.AllocatedHours);
        _ui.Root.Q<IntegerField>("interview-hours-engineer").value = 3;
        Click("interview-engineer");
        Click("interviewer-" + Game.Employees[1].Id);
        Assert.AreEqual(5, _ui.Root.Q<IntegerField>("interview-hours-engineer").value);
        Click("interview-engineer");
        Click("interview-pm");
        Assert.AreEqual(16, Game.AllocatedHours);
        Click("close-recruit");
        Click("advance");
        Click("confirm-week");
        Click("report-details");
        var interview = _ui.Root.Q<Label>("recruit-result-engineer").text;
        StringAssert.Contains("ハム森とおはなし", interview);
        StringAssert.Contains("おはなし完了", interview);
        Click("continue");
        Allocate(Game.Employees[0], Game.Tasks[0], 37);
        Click("recruit");
        Assert.IsFalse(_ui.Root.Q<Button>("hire-engineer").enabledInHierarchy);
        StringAssert.Contains("4h", _ui.Root.Q("candidate-engineer").Q<Label>(className: "warning").text);
        Click("interviewer-" + Game.Employees[1].Id);
        Click("hire-engineer");
        Click("cancel-hire-engineer");
        Assert.AreEqual(2, Game.RemainingHireSlots);
        Click("hire-engineer");
        Assert.AreEqual(2, Game.Employees.Count);
        Assert.AreEqual("41 / 80 h", _ui.Root.Q<Label>(className: "metric-value").text);
        StringAssert.Contains("あと1人", _ui.Root.Q<Button>("recruit").text);
        yield return Capture("recruitment.png");
        yield return Capture("recruitment-1280x720.png", 1280, 720);
        Click("hire-pm");
        StringAssert.Contains("満員", _ui.Root.Q("candidate-cs").Q<Label>(className: "warning").text);
        Click("close-recruit");
        Click("save");
        Click("load");
        Click("confirm-load");
        Assert.AreEqual(35, Game.AvailableHours);
        Click("advance");
        Click("confirm-week");
        Click("report-details");
        StringAssert.Contains("第3週", _ui.Root.Q<Label>("recruit-result-engineer").text);
        StringAssert.Contains("お迎え準備", _ui.Root.Q("record-welcome").Q<Label>(className: "stamp-evidence").text);
        yield return Capture("recruitment-report.png");
        Click("continue");
        Click("load-auto");
        Click("confirm-load");
        Click("continue");
        Assert.AreEqual(4, Game.Employees.Count);
        Assert.AreEqual(160, Game.TotalWeeklyHours);
        yield return AssertOffice(4);
        var starter = Game.Employees[2];
        Allocate(starter, Game.Tasks[1], 10);
        Assert.AreEqual(30, starter.AvailableHours);
        yield return Capture("recruitment-team.png", 1280, 720);
    }

    [UnityTest]
    public IEnumerator PracticeAppearsOnReportAndCardOnceAfterReload()
    {
        var task = Game.Tasks[1];
        Allocate(Game.Employees[0], task, 40);
        Click("advance");
        Click("confirm-week");
        for (int i = 0; i < 2; i++)
        {
            yield return null;
            var report = _ui.Root.Q("report-content");
            Assert.IsNotNull(report.Q(i == 0 ? "unlock-growth" : "record-growth"));
            Click("report-details");
            report = _ui.Root.Q("report-content");
            StringAssert.Contains("未習得 → Lv1", report.Q<Label>(className: "growth-note").text);
            Assert.IsTrue(report.Query<Label>().ToList().Any(l => l.text.Contains(task.Name + " 40h × 1")));
            Click("continue");
            var employee = Game.Employees[0];
            Click("profile");
            var card = _ui.Root.Q("overlay");
            StringAssert.Contains("Frontend  Lv1  0/80 XP", card.Q<Label>(className: "skills").text);
            StringAssert.Contains("+40 XP", card.Q<Label>(className: "growth-note").text);
            Click("close-modal");
            Assert.AreEqual(0m, employee.GetExperience(SkillType.Frontend));
            if (i == 0)
            {
                Click("load-auto");
                Click("confirm-load");
            }
        }
    }

    [UnityTest]
    public IEnumerator SaveAndReload_KeepPartialPlansSeparateFromAutoReports()
    {
        var task = Game.Tasks.First();
        Allocate(Game.Employees.First(), task, 13);
        Click("save");
        StringAssert.Contains("第1週の予定を手動保存したよ", _ui.Root.Q<Label>("status").text);
        AdvanceAndContinue();
        Click("load");
        Click("confirm-load");
        Assert.AreEqual(1, Game.CurrentWeek);
        Assert.AreEqual(13, Game.AllocatedHours);
        Assert.IsFalse(_ui.Session.IsShowingReport);
        Click("load-auto");
        Click("confirm-load");
        Assert.AreEqual(2, Game.CurrentWeek);
        Assert.IsTrue(_ui.Session.IsShowingReport);
        Assert.IsNotNull(_ui.Root.Q("report-content"));
        Click("advance");
        Assert.AreEqual(2, Game.CurrentWeek);
        Click("continue");
        _ui.SaveDirectory = Path.Combine(_slotDirectory, "empty");
        var loaded = Game;
        Click("load");
        Click("confirm-load");
        Assert.AreSame(loaded, Game);
        StringAssert.Contains("読み込めません", _ui.Root.Q<Label>("status").text);
        yield return null;
    }

    [UnityTest]
    public IEnumerator Publication_UnlocksRecoveryAndSupportForTheNextPlan()
    {
        var first = Game.Features.First();
        var blocked = Game.Tasks.First(t => Game.GetBlockers(t).Count > 0);
        Click("work-tab");
        Assert.IsFalse(_ui.Root.Q<Button>("apply-" + blocked.Id).enabledInHierarchy);
        Assert.IsFalse(_ui.Root.Q<Button>("release-" + first.Id).enabledInHierarchy);
        StringAssert.Contains(Game.GetBlockers(blocked).First().Name,
            _ui.Root.Q("row-" + blocked.Id).Q<Label>(className: "warning").text);
        for (int i = 0; i < 5 && !Game.CanRelease(first.Id, out _); i++)
        {
            var task = Game.Tasks.First(t => first.TaskIds.Contains(t.Id) && !t.IsCompleted);
            foreach (var employee in Game.Employees) Allocate(employee, task, 40);
            AdvanceAndContinue();
        }
        Click("service-tab");
        Assert.IsTrue(_ui.Root.Q<Button>("release-" + first.Id).enabledInHierarchy);
        Click("release-" + first.Id);
        Assert.IsEmpty(Game.Releases);
        Click("publish-back");
        Assert.IsEmpty(Game.Releases);
        Publish("release-" + first.Id);
        Assert.AreEqual(1, Game.Releases.Count);
        Assert.IsNull(_ui.Root.Q<Button>("release-" + first.Id));
        Assert.IsFalse(Game.Incidents.Active);
        AdvanceAndContinue();
        Assert.IsTrue(Game.Incidents.Started);
        Assert.AreEqual(1, Game.LastWeekResult.Releases.Count);
        var question = Game.Customers.Inquiries.Single();
        Click("alert");
        Assert.IsNotNull(_ui.Root.Q("row-" + Game.Incidents.TaskId));
        Assert.IsNotNull(_ui.Root.Q("row-" + question.TaskId));
        var recovery = Game.Tasks.Single(t => t.Id == Game.Incidents.TaskId);
        var answer = Game.Tasks.Single(t => t.Id == question.TaskId);
        var faq = Game.Tasks.Single(t => t.Purpose == TaskPurpose.Faq);
        Allocate(Game.Employees[0], recovery, 40);
        Allocate(Game.Employees[1], answer, 10);
        Allocate(Game.Employees[1], faq, 30);
        yield return Capture("operations.png");
        AdvanceAndContinue();
        Assert.IsTrue(Game.Incidents.Recovered);
        Assert.IsTrue(Game.Customers.Inquiries.Single(q => q.Id == question.Id).Resolved);
        Assert.IsTrue(faq.IsCompleted);
        Click("history");
        Click("report-details");
        var lines = _ui.Root.Q("report-content").Query<Label>().ToList();
        Assert.IsTrue(lines.Any(l => l.text.Contains("復旧済み")));
        Assert.IsTrue(lines.Any(l => l.text.Contains("個別回答で解決")));
        Assert.IsTrue(lines.Any(l => l.text.Contains("公開履歴")));
        Click("continue");
        Assert.AreEqual(1, Game.Releases.Count);
    }

    [UnityTest]
    public IEnumerator ReleaseCalendar_FridayToMonday_ReloadAndConfirmOnce()
    {
        for (int i = 0; i < 2; ++i) Allocate(Game.Employees[i], Game.Tasks[i], 40);
        Click("board-open");
        Click("board-draft");
        Click("draft-toggle-entry");
        Click("draft-calendar");
        Assert.IsFalse(_ui.Root.Q<Button>("calendar-hour-9").enabledSelf);
        Click("calendar-day-4");
        Click("calendar-hour-17");
        Click("calendar-save");
        Assert.IsNotNull(Game.Booking);
        Assert.IsNull(Game.ProductionVersion);
        Click("advance");
        Assert.AreEqual(17, Game.Clock.Hour);
        Assert.IsFalse(_ui.Root.Q<Button>("booking-publish").enabledSelf);
        StringAssert.Contains("未完了", _ui.Root.Q<Label>("booking-status").text);
        yield return Capture("calendar-held.png", 1280, 720);
        Click("booking-edit");
        Click("calendar-next");
        Click("calendar-day-0");
        Click("calendar-hour-9");
        StringAssert.Contains("W2", _ui.Root.Q<Label>("calendar-selection").text);
        yield return Capture("calendar-monday.png", 1280, 720);
        Click("calendar-save");
        Assert.AreEqual(2, Game.Booking.Week);
        Click("advance");
        Click("confirm-week");
        Assert.IsNotNull(_ui.Root.Q("continue"));
        Assert.IsNull(_ui.Root.Q("booking-due"));
        Click("continue");
        Assert.IsNotNull(_ui.Root.Q("booking-due"));
        Click("booking-draft");
        Click("draft-back");
        Click("board-close");
        Click("load-auto");
        Click("confirm-load");
        Assert.IsNotNull(_ui.Root.Q("continue"));
        Click("continue");
        var button = _ui.Root.Q<Button>("booking-publish");
        Assert.IsTrue(button.enabledInHierarchy);
        yield return Capture("calendar-confirm.png", 1280, 720);
        Click("booking-publish");
        using (var repeat = ClickEvent.GetPooled())
        {
            repeat.target = button;
            button.SendEvent(repeat);
        }
        Assert.AreEqual(1, Game.Releases.Count);
        Assert.AreEqual(9, Game.Releases.Single().PublishedAt.Value.Hour);
        Assert.IsNull(Game.Booking);
        Click("advance");
        Click("confirm-week");
        StringAssert.Contains("月曜 09:00", _ui.Root.Q<Button>("report-note-entry").text);
        Click("report-note-entry");
        yield return Capture("calendar-note.png", 1280, 720);
    }

    [UnityTest]
    public IEnumerator ReleaseCalendar_DeadlineWarningAndCancellation_KeepProduction()
    {
        for (int i = 0; i < 2; ++i) Allocate(Game.Employees[i], Game.Tasks[i], 40);
        AdvanceAndContinue();
        Publish("release-entry");
        AdvanceAndContinue();
        var version = Game.ProductionVersion;
        Click("board-open");
        Click("board-draft");
        Click("draft-toggle-" + Game.Change.FeatureId);
        Click("draft-calendar");
        for (int week = Game.CurrentWeek; week <= Game.Change.DueWeek; ++week) Click("calendar-next");
        Click("calendar-major");
        string impact = _ui.Root.Q<Label>(className: "calendar-impact").text;
        StringAssert.Contains("期限超過", impact);
        StringAssert.Contains("今週 ＋4 → 予約週 ＋3", impact);
        yield return Capture("calendar-late.png", 1280, 720);
        Click("calendar-save");
        Assert.AreEqual(Game.NextMajorVersion, Game.Booking.TargetVersion);
        Click("office-booking");
        Click("calendar-cancel");
        Assert.IsNull(Game.Booking);
        Assert.AreEqual(version, Game.ProductionVersion);
        Assert.AreEqual(Game.Change.FeatureId, Game.ReleaseDraft.Single());
    }

    [UnityTest]
    public IEnumerator ReleaseDraft_UnfinishedAndReady_OnlyPublishesConfirmedSelection()
    {
        Click("board-open");
        _ui.Root.Q<TextField>("board-search").value = "API";
        Click("board-draft");
        Assert.IsFalse(_ui.Root.Q<Button>("draft-check").enabledSelf);
        Click("draft-toggle-entry");
        Click("draft-toggle-chart");
        Click("draft-back");
        Assert.AreEqual("API", _ui.Root.Q<TextField>("board-search").value);
        StringAssert.Contains("公開候補", _ui.Root.Q<Label>(className: "ticket-feature").text);
        Click("board-close");
        Click("save");
        Click("board-open");
        Click("board-draft");
        Click("draft-toggle-chart");
        Click("draft-back");
        Click("board-close");
        Click("load");
        Click("confirm-load");
        CollectionAssert.AreEqual(new[] { "entry", "chart" }, Game.ReleaseDraft);
        for (int i = 0; i < 2; i++)
        {
            Allocate(Game.Employees[i], Game.Tasks[i], 40);
        }
        AdvanceAndContinue();
        Click("board-open");
        Click("board-draft");
        yield return Capture("draft-mixed.png", 1280, 720);
        Click("draft-check");
        Assert.IsFalse(_ui.Root.Q<Button>("publish-now").enabledSelf);
        Click("publish-now");
        Assert.IsEmpty(Game.Releases);
        Click("publish-back");
        string taskId = Game.Features.Single(f => f.Id == "chart").TaskIds.First().ToString();
        Click("draft-task-" + taskId);
        Assert.IsTrue(_ui.Root.Q("ticket-" + taskId).ClassListContains("ticket-revealed"));
        Click("board-draft");
        Click("draft-toggle-chart");
        Click("draft-check");
        Click("publish-back");
        Assert.IsEmpty(Game.Releases);
        Assert.AreEqual("entry", Game.ReleaseDraft.Single());
        Click("draft-check");
        StringAssert.Contains("未公開 → v1.0.0", _ui.Root.Q<Label>("version-preview").text);
        Assert.IsNull(_ui.Root.Q("version-major"));
        var button = _ui.Root.Q<Button>("publish-now");
        Click("publish-now");
        using (var repeat = ClickEvent.GetPooled())
        {
            repeat.target = button;
            button.SendEvent(repeat);
        }
        Assert.AreEqual("entry", Game.Releases.Single().FeatureId);
        Assert.IsEmpty(Game.ReleaseDraft);
        Click("board-draft");
        Assert.IsNull(_ui.Root.Q("draft-toggle-entry"));
        yield return Capture("draft-live.png", 1280, 720);
    }

    [UnityTest]
    public IEnumerator Board_DragAndMenuShareConfirmationAndRestoreSavedAssignments()
    {
        var task = Game.Tasks[0];
        var owner = Game.Employees[1];
        string cardId = "ticket-" + task.Id;
        Assert.IsNull(_ui.Root.Q("board"));
        Click("board-open");
        yield return null;
        yield return null;
        yield return Capture("board-start.png", 1280, 720);
        var card = _ui.Root.Q("lane-Todo").Q(cardId);
        var source = _ui.Root.Q("drag-" + owner.Id);
        var seed = Game.RandomState;
        Drag(card, 0, source.worldBound.center - card.worldBound.center);
        Assert.IsNull(_ui.Root.Q("board-assignment"));
        Drag(source, 0, _ui.Root.Q("lane-Done").worldBound.center - source.worldBound.center);
        Assert.IsNull(_ui.Root.Q("board-assignment"));
        Assert.IsFalse(task.IsCompleted);
        var title = card.Q<Label>(className: "ticket-title");
        var face = source.Q(className: "board-avatar");
        Drag(face, 0, title.worldBound.center - face.worldBound.center);
        Assert.IsNull(_ui.Root.Q(className: "board-drag"));
        Assert.IsNull(_ui.Root.Q(className: "drop-active"));
        var panel = _ui.Root.Q("board-assignment");
        Assert.IsNotNull(panel);
        Assert.IsTrue(panel.Q("pick-" + owner.Id).ClassListContains("primary"));
        panel.Q<SliderInt>("slider-" + task.Id).value = 12;
        Assert.AreEqual(0, Game.AllocatedHours);
        yield return Capture("board-confirm.png", 1280, 720);
        Click("board-back");
        Assert.AreEqual(0, Game.AllocatedHours);
        _ui.Root.Q<TextField>("board-search").value = "API";
        Click("assign-" + task.Id);
        Click("pick-" + owner.Id);
        _ui.Root.Q<SliderInt>("slider-" + task.Id).value = 12;
        Click("apply-" + task.Id);
        Assert.IsNotNull(_ui.Root.Q("board"));
        Assert.AreEqual("API", _ui.Root.Q<TextField>("board-search").value);
        Assert.AreEqual(12, Game.GetAllocatedHours(owner, task));
        Assert.AreEqual(seed, Game.RandomState);
        Assert.AreEqual(0, Game.Releases.Count);
        Assert.IsNotNull(_ui.Root.Q("lane-Todo").Q(cardId));
        Assert.IsTrue(_ui.Root.Q(cardId).Q("owner-" + owner.Id).ClassListContains("member-1"));
        Click("board-close");
        Click("save");
        Click("board-open");
        Click("assign-" + task.Id);
        Assert.AreEqual(12, _ui.Root.Q<SliderInt>("slider-" + task.Id).value);
        Click("cancel-" + task.Id);
        Assert.AreEqual(12, Game.AllocatedHours);
        Click("apply-" + task.Id);
        Assert.AreEqual(0, Game.AllocatedHours);
        Assert.IsNull(_ui.Root.Q(cardId).Q(className: "board-avatar"));
        Click("board-close");
        Click("load");
        Click("confirm-load");
        // 再読込では作業オブジェクトが作り直される。保存したIDで現在の作業を取得する。
        var savedId = task.Id;
        task = Game.Tasks.Single(t => t.Id == savedId);
        Click("board-open");
        StringAssert.Contains("12h", _ui.Root.Q(cardId).Q<Label>(className: "ticket-assignment").text);
        Assert.IsTrue(_ui.Root.Q(cardId).Q("owner-" + owner.Id).ClassListContains("member-1"));
        Click("board-close");
        Click("employee-" + Game.Employees[1].Id);
        Assert.AreEqual(12, _ui.Root.Q<SliderInt>("slider-" + task.Id).value);
        Click("board-open");
        yield return null;
        yield return null;
        card = _ui.Root.Q(cardId);
        source = _ui.Root.Q("drag-" + Game.Employees[0].Id);
        Drag(source, 0, card.worldBound.center - source.worldBound.center);
        var editor = _ui.Root.Q("board-assignment");
        editor.Q<SliderInt>("slider-" + task.Id).value = 8;
        Assert.AreEqual(12, Game.AllocatedHours);
        var apply = editor.Q<Button>("apply-" + task.Id);
        using (var click = ClickEvent.GetPooled())
        {
            click.target = apply;
            apply.SendEvent(click);
        }
        Assert.AreEqual(20, Game.AllocatedHours);
        Assert.AreEqual(8, Game.GetAllocatedHours(Game.Employees[0], task));
        Assert.AreEqual(12, Game.GetAllocatedHours(Game.Employees[1], task));
        Assert.AreEqual(2, _ui.Root.Q(cardId).Query(className: "board-avatar").ToList().Count);
        for (int i = 0; i < 2; i++)
            Assert.IsTrue(_ui.Root.Q(cardId).Q("owner-" + Game.Employees[i].Id).ClassListContains("member-" + i));
        yield return Capture("board-shared.png", 1280, 720);
    }

    [UnityTest]
    public IEnumerator Board_FiltersAndPrerequisitesLeadToRealCardsAfterWeekEnd()
    {
        var api = Game.Tasks[0];
        var form = Game.Tasks[1];
        var totals = Game.Tasks[2];
        Allocate(Game.Employees[0], api, 8);
        Allocate(Game.Employees[1], form, 40);
        AdvanceAndContinue();
        Click("board-open");
        Assert.IsNotNull(_ui.Root.Q("lane-Doing").Q("ticket-" + api.Id));
        Assert.IsNotNull(_ui.Root.Q("lane-Done").Q("ticket-" + form.Id));
        Assert.IsNull(_ui.Root.Q("assign-" + form.Id));
        Assert.IsNull(_ui.Root.Q("assign-" + totals.Id));
        yield return null;
        yield return null;
        var source = _ui.Root.Q("drag-" + Game.Employees[0].Id);
        var done = _ui.Root.Q("ticket-" + form.Id);
        Assert.IsNotNull(done.Q("owner-" + Game.Employees[1].Id));
        Drag(source, 0, done.worldBound.center - source.worldBound.center);
        Assert.IsNull(_ui.Root.Q("board-assignment"));
        Drag(source, 0, _ui.Root.Q("ticket-" + totals.Id).worldBound.center - source.worldBound.center);
        Assert.IsNull(_ui.Root.Q("board-assignment"));
        yield return Capture("board-columns.png", 1280, 720);
        _ui.Root.Q<DropdownField>("board-feature").index = 3;
        Assert.IsNull(_ui.Root.Q("ticket-" + api.Id));
        Click($"jump-{totals.Id}-{api.Id}");
        Assert.IsTrue(_ui.Root.Q("ticket-" + api.Id).ClassListContains("ticket-revealed"));
        _ui.Root.Q<TextField>("board-search").value = "入力画面";
        _ui.Root.Q<DropdownField>("board-owner").index = 3;
        _ui.Root.Q<DropdownField>("board-kind").index = 1;
        Assert.AreEqual(1, _ui.Root.Query(className: "ticket").ToList().Count);
        Assert.IsNotNull(_ui.Root.Q("ticket-" + form.Id));
        yield return Capture("board-filter.png", 1280, 720);
        Click("board-reset");
        Click("board-sales");
        Assert.IsNotNull(_ui.Root.Q("close-sales"));
    }

    [UnityTest]
    public IEnumerator Hours_DragStepPreviewAndConfirmWithKeyboard()
    {
        var t = Game.Tasks[0];
        var e = Game.Employees[0];
        var seed = Game.RandomState;
        Click("work-tab");
        yield return null;
        yield return null;
        var slider = _ui.Root.Q<SliderInt>("slider-" + t.Id);
        var input = _ui.Root.Q<IntegerField>("hours-" + t.Id);
        var line = _ui.Root.Q<Label>("forecast-" + t.Id);
        Assert.AreEqual(40, slider.highValue);
        var handle = slider.Q("unity-dragger");
        Drag(handle, 0, Vector2.right * slider.worldBound.width * .45f);
        Assert.That(slider.value, Is.InRange(10, 30));
        Assert.AreEqual(slider.value, input.value);
        input.value = 15;
        Assert.AreEqual(15, slider.value);
        slider.Focus();
        using (var right = NavigationMoveEvent.GetPooled(NavigationMoveEvent.Direction.Right))
        {
            right.target = slider;
            slider.SendEvent(right);
        }
        Assert.AreSame(slider, slider.focusController.focusedElement);
        Assert.AreEqual(16, input.value);
        var progress = _ui.Root.Q<ProgressBar>("progress-" + t.Id);
        Assert.That(progress.value, Is.InRange(1f, 99f));
        Assert.AreEqual(0m, t.CompletedProgressHours);
        StringAssert.Contains("空き 24h", line.text);
        StringAssert.Contains("h相当", line.text);
        yield return Capture("slider-preview.png", 1280, 720);
        Click("all-" + t.Id);
        Assert.AreEqual(40, input.value);
        Assert.AreEqual(100f, progress.value);
        StringAssert.Contains("完了見込み", line.text);
        StringAssert.Contains("つかれ 0 → 10", line.text);
        Click("suggest-" + t.Id);
        Assert.AreEqual(31, slider.value);
        Assert.AreEqual(0, Game.AllocatedHours);
        Assert.AreEqual(seed, Game.RandomState);
        yield return Capture("slider-finish.png", 1280, 720);
        var apply = _ui.Root.Q<Button>("apply-" + t.Id);
        apply.Focus();
        using (var submit = NavigationSubmitEvent.GetPooled())
        {
            submit.target = apply;
            apply.SendEvent(submit);
        }
        Assert.AreEqual(31, Game.GetAllocatedHours(e, t));
    }

    [UnityTest]
    public IEnumerator Hours_RemoveIsADraftUntilConfirmedAndSwitchingDiscardsEdits()
    {
        var t = Game.Tasks[0];
        var e = Game.Employees[0];
        Allocate(e, t, 20);
        Allocate(e, Game.Tasks[1], 8);
        Allocate(Game.Employees[1], t, 4);
        Click("employee-" + e.Id);
        string key = "slider-" + t.Id;
        var slider = _ui.Root.Q<SliderInt>(key);
        Assert.AreEqual(32, slider.highValue);
        Click("all-" + t.Id);
        Assert.AreEqual(32, slider.value);
        Click("revert-" + t.Id);
        Assert.AreEqual(20, slider.value);
        Click("cancel-" + t.Id);
        Assert.AreEqual(0, slider.value);
        Assert.AreEqual(20, Game.GetAllocatedHours(e, t));
        Click("menu");
        Click("close-modal");
        Assert.AreEqual(20, slider.value);
        slider.value = 9;
        Click("service-tab");
        Click("work-tab");
        Assert.AreEqual(20, _ui.Root.Q<SliderInt>(key).value);
        Click("cancel-" + t.Id);
        yield return Capture("slider-remove.png", 1280, 720);
        Click("apply-" + t.Id);
        Assert.AreEqual(0, Game.GetAllocatedHours(e, t));
        Assert.AreEqual(4, Game.GetAllocatedHours(Game.Employees[1], t));
        Assert.AreEqual(12, Game.AllocatedHours);
    }

    [UnityTest]
    public IEnumerator Hours_FullLeaveAndOvertimeRespectTheSelectedSchedule()
    {
        var id = Game.Tasks[0].Id;
        Click("work-tab");
        Click("schedule");
        Click("schedule-Leave");
        _ui.Root.Q<IntegerField>("schedule-hours").value = 40;
        Click("apply-schedule");
        var slider = _ui.Root.Q<SliderInt>("slider-" + id);
        Assert.AreEqual(0, slider.highValue);
        Assert.AreEqual(DisplayStyle.None, slider.parent.style.display.value);
        Assert.IsFalse(slider.enabledInHierarchy);
        StringAssert.Contains("休暇", _ui.Root.Q<Label>("forecast-" + id).text);
        yield return Capture("slider-leave.png", 1280, 720);
        Click("schedule");
        Click("schedule-Overtime");
        _ui.Root.Q<IntegerField>("schedule-hours").value = 8;
        Click("apply-schedule");
        Click("all-" + id);
        Assert.AreEqual(48, _ui.Root.Q<SliderInt>("slider-" + id).value);
        StringAssert.Contains("つかれ 0 → 26", _ui.Root.Q<Label>("forecast-" + id).text);
        Assert.AreEqual(0, Game.AllocatedHours);
        yield return Capture("slider-48.png", 1280, 720);
        Click("apply-" + id);
        Assert.AreEqual(48, Game.AllocatedHours);
    }

    [UnityTest]
    public IEnumerator Allocations_CanBeEditedRejectedCancelledAndReassigned()
    {
        var backend = Game.Tasks.First(t => t.Type == TaskType.BackendImplementation);
        var frontend = Game.Tasks.First(t => t.Type == TaskType.FrontendImplementation);
        var backendEmployee = Game.Employees.Single(e => e.TryGetSkill(SkillType.Backend, out var s) && s.Level == 4);
        var frontendEmployee = Game.Employees.Single(e => e.TryGetSkill(SkillType.Frontend, out _));

        Allocate(backendEmployee, backend, 20);
        Assert.AreEqual(20, Game.AllocatedHours);
        Allocate(backendEmployee, backend, 50);
        Assert.AreEqual(20, Game.AllocatedHours);
        StringAssert.Contains("残り時間", _ui.Root.Q<Label>("forecast-" + backend.Id).text);
        Assert.IsFalse(_ui.Root.Q<Button>("apply-" + backend.Id).enabledInHierarchy);
        Click("cancel-" + backend.Id);
        Click("apply-" + backend.Id);
        Assert.AreEqual(80, Game.AvailableHours);
        Allocate(frontendEmployee, frontend, 30);
        Assert.AreEqual(30, Game.GetAllocatedHours(frontendEmployee, frontend));
        StringAssert.Contains(frontendEmployee.Name, _ui.Root.Q<Label>("allocation-title").text);
        yield return Capture("planning.png");
        yield return Capture("planning-1280x720.png", 1280, 720);
    }

    [UnityTest]
    public IEnumerator WeeklySchedule_PreviewLimitConflictAndRestoreReport()
    {
        var e = Game.Employees[0];
        Allocate(e, Game.Tasks[0], 40);
        Click("schedule");
        Click("schedule-Overtime");
        Click("schedule-minus");
        StringAssert.Contains("40 / 47h", _ui.Root.Q<Label>("schedule-budget").text);
        Click("schedule-plus");
        StringAssert.Contains("48h働くと 26", _ui.Root.Q<Label>("schedule-fatigue").text);
        Assert.AreEqual(0, e.AvailableHours);
        yield return Capture("hours-overtime.png", 1280, 720);
        Click("apply-schedule");
        Assert.AreEqual(8, e.AvailableHours);
        Allocate(e, Game.Tasks[0], 48);
        Click("schedule");
        Click("schedule-Regular");
        StringAssert.Contains("8h減らして", _ui.Root.Q<Label>("schedule-warning").text);
        Assert.IsFalse(_ui.Root.Q<Button>("apply-schedule").enabledSelf);
        yield return Capture("hours-conflict.png", 1280, 720);
        Click("cancel-schedule");
        Assert.AreEqual(8, e.OvertimeHours);
        Click("employee-" + Game.Employees[1].Id);
        Click("schedule");
        Click("schedule-Leave");
        Click("schedule-max");
        Click("apply-schedule");
        Click("save");
        Click("load");
        Click("confirm-load");
        Assert.AreEqual(0, Game.AvailableHours);
        Assert.AreEqual(40, Game.Employees[1].Schedule.LeaveHours);
        Assert.AreEqual(8, Game.Employees[0].OvertimeHours);
        Click("employee-" + Game.Employees[0].Id);
        yield return Capture("hours-team.png", 1280, 720);
        Click("advance");
        yield return Capture("hours-confirm.png", 1280, 720);
        Click("confirm-week");
        Click("report-details");
        Assert.IsFalse(_ui.Session.TrySetSchedule(Game.Employees[0], 0, 8, out _));
        Assert.IsTrue(_ui.Root.Q("schedule-report").Query<Label>().ToList()
            .Any(l => l.text.Contains("残業 8h") && l.text.Contains("つかれ 0 → 26")));
        yield return Capture("hours-report.png", 1280, 720);
        Click("continue");
        Click("load-auto");
        Click("confirm-load");
        Click("report-details");
        Assert.IsTrue(_ui.Root.Q("schedule-report").Query<Label>().ToList().Any(l => l.text.Contains("休暇 40h")));
        Click("continue");
        Assert.AreEqual(26m, Game.Employees[0].Fatigue);
        Assert.IsTrue(Game.Employees.All(x => x.Schedule.IsStandard && x.AvailableHours == 40));
    }

    [UnityTest]
    public IEnumerator WeeklySchedule_LeaveRecoveryMatchesPreview()
    {
        var e = Game.Employees[0];
        Allocate(e, Game.Tasks[0], 40);
        AdvanceAndContinue();
        Allocate(e, Game.Tasks[1], 28);
        Click("schedule");
        StringAssert.Contains("10 → 8", _ui.Root.Q<Label>("schedule-fatigue").text);
        Click("schedule-Leave");
        var hours = _ui.Root.Q<IntegerField>("schedule-hours");
        hours.value = 16;
        StringAssert.Contains("4h減らして", _ui.Root.Q<Label>("schedule-warning").text);
        Assert.IsFalse(_ui.Root.Q<Button>("apply-schedule").enabledSelf);
        hours.value = 8;
        StringAssert.Contains("10 → 4", _ui.Root.Q<Label>("schedule-fatigue").text);
        StringAssert.Contains("28 / 32h", _ui.Root.Q<Label>("schedule-budget").text);
        yield return Capture("hours-leave.png", 1280, 720);
        Click("apply-schedule");
        Assert.AreEqual(4, e.AvailableHours);
        Click("profile");
        Assert.IsTrue(_ui.Root.Query<Label>().ToList().Any(l => l.text.Contains("今週は休暇が8h")));
        Assert.IsTrue(_ui.Root.Query<Label>().ToList().Any(l => l.text.Contains("おやすみ 4h")));
        yield return Capture("hours-profile.png", 1280, 720);
        Click("close-modal");
        AdvanceAndContinue();
        Assert.AreEqual(4m, e.Fatigue);
        Assert.AreEqual(40, e.AvailableHours);
    }

    [UnityTest]
    public IEnumerator FriendlyPlanningKeepsTechnicalTermsAndSeparatesTimeFromProgress()
    {
        Assert.AreEqual("今週のおしごと", _ui.Root.Q<Button>("work-tab").text);
        StringAssert.Contains("なかま", _ui.Root.Q<Label>("status").text);
        var worker = Game.Employees[0];
        var task = Game.Tasks[0];
        Allocate(worker, task, 16);
        StringAssert.Contains("APIの実装", _ui.Root.Q<Label>("reaction").text);
        StringAssert.Contains("つかれ", _ui.Root.Q<Label>("forecast-" + task.Id).text);
        yield return Capture("words-work.png", 1280, 720);
        Click("profile");
        Assert.IsTrue(_ui.Root.Query<Label>().ToList().Any(l => l.text.Contains("おやすみ") && l.text.Contains("24h")));
        yield return Capture("words-profile.png", 1280, 720);
        Click("close-modal");
        Click("advance");
        Assert.IsTrue(_ui.Root.Query<Label>().ToList().Any(l => l.text.Contains("おしごと 16h") && l.text.Contains("おやすみ 64h")));
        yield return Capture("words-confirm.png", 1280, 720);
        Click("confirm-week");
        Click("report-details");
        var summary = _ui.Root.Q<Label>(className: "report-summary").text;
        StringAssert.Contains("おしごと時間 16h", summary);
        StringAssert.Contains("進んだ量", summary);
        Assert.AreNotEqual(16m, Game.LastWeekResult.AppliedProgress);
        Assert.IsTrue(_ui.Root.Q("report-content").Query<Label>().ToList().Any(l => l.text.Contains("技術的負債")));
        yield return Capture("words-report.png", 1280, 720);
    }

    [UnityTest]
    public IEnumerator WorkProgress_MondayThenReassign_OnlyFutureHoursAreEditable()
    {
        var e = Game.Employees[0];
        var first = Game.Tasks[0];
        var second = Game.Tasks[1];
        Allocate(e, first, 24);
        Allocate(e, second, 16);
        Click("clock-3");
        _ui.Session.TickClock(System.TimeSpan.FromSeconds(10));
        Click("clock-0");
        Assert.AreEqual(8, e.SpentHours);
        Assert.AreEqual(16, _ui.Root.Q<IntegerField>("hours-" + first.Id).value);
        Assert.Greater(_ui.Root.Q<ProgressBar>("progress-" + first.Id).value, 0);
        yield return Capture("progress-tuesday.png", 1280, 720);
        Click("work-order");
        StringAssert.Contains("これから 32h", _ui.Root.Q<Label>("work-summary").text);
        Assert.AreEqual(2, _ui.Root.Query(className: "work-step").ToList().Count);
        yield return Capture("progress-order.png", 1280, 720);
        Click("close-modal");
        Click("cancel-" + first.Id);
        Click("apply-" + first.Id);
        Assert.AreEqual(8, Game.GetAllocatedHours(e, first));
        Assert.AreEqual(16, e.AvailableHours);
        Click("all-" + second.Id);
        Click("apply-" + second.Id);
        Assert.AreEqual(32, Game.GetAllocatedHours(e, second));
        Click("board-open");
        StringAssert.Contains("済8h", _ui.Root.Q("ticket-" + first.Id).Q<Label>(className: "ticket-assignment").text);
        yield return Capture("progress-board.png", 1280, 720);
        Click("board-close");
        Click("save");
        Click("load");
        Click("confirm-load");
        Assert.AreEqual(8, Game.Employees[0].SpentHours);
        Assert.AreEqual(32, Game.Employees[0].PendingHours);
        Click("advance");
        Click("confirm-week");
        Assert.AreEqual(40, Game.LastWeekResult.WorkedHours);
        yield return Capture("progress-report.png", 1280, 720);
    }

    [UnityTest]
    public IEnumerator Clock_SpeedPauseLunchAndLoad_KeepCameraAndConfirmOnce()
    {
        var random = Game.RandomState;
        Assert.AreEqual("月曜 09:00", _ui.Root.Q<Label>("clock-time").text);
        Click("clock-1");
        yield return null;
        yield return null;
        Assert.AreEqual(1, _ui.Session.ClockSpeed);
        Click("clock-3");
        Assert.AreEqual(3, _ui.Session.ClockSpeed);
        Click("board-open");
        Assert.AreEqual(0, _ui.Session.ClockSpeed);
        Click("board-close");
        Click("restart");
        Click("confirm-restart");
        Click("clock-10");
        _ui.Session.TickClock(System.TimeSpan.FromSeconds(1));
        Click("clock-0");
        Assert.IsTrue(Game.Clock.IsLunch);
        Assert.AreEqual("昼休み", _ui.Root.Q<Label>("clock-period").text);
        Click("camera-in");
        yield return Capture("clock-lunch.png", 1280, 720);
        Assert.AreEqual(0, Game.Clock.Minute);
        Click("save");
        Click("clock-10");
        _ui.Session.TickClock(System.TimeSpan.FromSeconds(4));
        Click("load");
        Click("confirm-load");
        Assert.AreEqual(0, _ui.Session.ClockSpeed);
        Assert.AreEqual("月曜 12:00", _ui.Root.Q<Label>("clock-time").text);
        Assert.AreEqual(random, Game.RandomState);
        Click("advance");
        Assert.IsTrue(Game.Clock.IsWeekEnd);
        Click("close-modal");
        Assert.IsEmpty(Game.History);
        Click("advance");
        Click("confirm-week");
        Click("advance");
        Assert.AreEqual(1, Game.History.Count);
        Click("continue");
        Assert.AreEqual("月曜 09:00", _ui.Root.Q<Label>("clock-time").text);
    }

    [UnityTest]
    public IEnumerator Clock_DeadlineSkip_StopsBeforeWeekEnd()
    {
        for (int i = 0; i < 2; i++) Allocate(Game.Employees[i], Game.Tasks[i], 40);
        AdvanceAndContinue();
        Publish("release-entry");
        AdvanceAndContinue();
        while (Game.CurrentWeek < Game.Change.DueWeek) AdvanceAndContinue();
        int week = Game.CurrentWeek;
        Assert.IsFalse(_ui.Session.TryAdvanceWeek());
        Click("advance");
        Assert.IsNotNull(_ui.Root.Q("deadline-stop"));
        Assert.AreEqual("金曜 09:00", _ui.Root.Q<Label>("clock-time").text);
        Assert.AreEqual(0, _ui.Session.ClockSpeed);
        Assert.IsNull(_ui.Root.Q("confirm-week"));
        yield return Capture("clock-deadline.png", 1280, 720);
        Click("clock-change");
        Assert.IsNotNull(_ui.Root.Q("change-card"));
        Assert.AreEqual(week, Game.CurrentWeek);
        Click("advance");
        Assert.IsNotNull(_ui.Root.Q("confirm-week"));
        Click("confirm-week");
        Assert.AreEqual(week + 1, Game.CurrentWeek);
    }

    [UnityTest]
    public IEnumerator Recap_AutoSaveOpensRecoveryOnce_HistoryOnlyReadsTheNote()
    {
        for (int i = 0; i < 2; ++i) Allocate(Game.Employees[i], Game.Tasks[i], 40);
        AdvanceAndContinue();
        Publish("release-entry");
        Click("advance");
        Click("confirm-week");
        uint state = Game.RandomState;
        Assert.IsNotNull(_ui.Root.Q("recap-recovery"));
        yield return Capture("recap-release.png", 1280, 720);
        Click("report-details");
        Assert.IsNull(_ui.Root.Q("recap-recovery"));
        yield return Capture("recap-details.png", 1280, 720);
        Click("report-back");
        Click("continue");
        Click("load-auto");
        Click("confirm-load");
        Assert.IsNull(_ui.Root.Q("unlock-launch"));
        var button = _ui.Root.Q<Button>("recap-recovery");
        Click("recap-recovery");
        using (var repeat = ClickEvent.GetPooled())
        {
            repeat.target = button;
            button.SendEvent(repeat);
        }
        Assert.IsFalse(_ui.Session.IsShowingReport);
        Assert.IsNotNull(_ui.Root.Q("row-" + Game.Incidents.TaskId));
        yield return Capture("recap-work.png", 1280, 720);
        Click("history");
        Assert.IsNull(_ui.Root.Q("recap-recovery"));
        Assert.IsNotNull(_ui.Root.Q(className: "recap-record"));
        Click("report-note-entry");
        Assert.IsNull(_ui.Root.Q("note-task-" + Game.Tasks[0].Id));
        Click("note-back");
        Click("report-details");
        Click("report-note-entry");
        Assert.IsNull(_ui.Root.Q("note-task-" + Game.Tasks[0].Id));
        Click("note-back");
        Assert.IsNotNull(_ui.Root.Q("report-back"));
        Click("continue");
        Assert.AreEqual(2, Game.History.Count);
        Assert.AreEqual(state, Game.RandomState);
        Assert.Zero(Game.AllocatedHours);
    }

    [UnityTest]
    public IEnumerator Recap_MondayPublicationResolvesContract_ReturnsToOffice()
    {
        var id = Game.Deals[0].Id;
        foreach (var e in Game.Employees) Assert.IsTrue(_ui.Session.TrySetSalesHours(e, id, 28, out _));
        AdvanceAndContinue();
        Assert.IsTrue(_ui.Session.TryAcceptDeal(id, out _));
        Assert.IsTrue(_ui.Session.TryAmendContract(ChangeDecision.Reduce, out _));
        Allocate(Game.Employees[0], Game.Tasks.Single(t => t.Id == Game.Contract.CoreId), 40);
        AdvanceAndContinue();
        Assert.IsTrue(_ui.Session.TryToggleCandidate(id));
        Assert.IsTrue(_ui.Session.TryBookRelease(Game.Contract.DueWeek, 0, 9, Game.NextFeatureVersion, out _));
        Click("advance");
        Click("confirm-week");
        Click("recap-contract");
        Assert.IsNotNull(_ui.Root.Q("booking-due"));
        Click("booking-publish");
        yield return null;
        Assert.AreEqual(Game.CurrentWeek, Game.Contract.ReleasedWeek);
        Assert.IsNull(_ui.Root.Q("overlay"));
        Assert.IsNull(_ui.Root.Q("planner"));
        Assert.AreEqual(1, Game.Releases.Count);
    }

    [UnityTest]
    public IEnumerator Recap_ThreeNotices_MondayBookingPrecedesContractWork()
    {
        for (int i = 0; i < 2; i++) Allocate(Game.Employees[i], Game.Tasks[i], 40);
        AdvanceAndContinue();
        Publish("release-entry");
        var id = Game.Deals[0].Id;
        foreach (var e in Game.Employees) Assert.IsTrue(_ui.Session.TrySetSalesHours(e, id, 28, out _));
        AdvanceAndContinue();
        Assert.IsTrue(_ui.Session.TryAcceptDeal(id, out _));
        AdvanceAndContinue();
        Click("board-open");
        Click("board-draft");
        Click("draft-toggle-" + id);
        Click("draft-calendar");
        Click("calendar-next");
        Click("calendar-day-0");
        Click("calendar-hour-9");
        Click("calendar-save");
        Click("advance");
        Click("confirm-week");
        CollectionAssert.AreEqual(new[] { "recap-recovery", "recap-change", "recap-contract" },
            _ui.Root.Query<Button>(className: "recap-action").ToList().Select(b => b.name));
        yield return Capture("recap-three.png", 1280, 720);
        Click("recap-contract");
        Assert.IsNotNull(_ui.Root.Q("booking-due"));
        Assert.IsNull(_ui.Root.Q("planner"));
        Click("booking-cancel");
        Assert.IsNotNull(_ui.Root.Q("row-" + Game.Contract.CoreId));
        Assert.IsNull(Game.Booking);
        Assert.AreEqual(5, Game.CurrentWeek);
        Assert.Zero(Game.AllocatedHours);
    }

    [UnityTest]
    public IEnumerator ConfirmationAndReport_BlockBackgroundControls()
    {
        Click("advance");
        Assert.AreEqual(1, Game.CurrentWeek);
        Assert.IsFalse(_ui.Root.Q<Button>("menu").enabledInHierarchy);
        Click("close-modal");
        Assert.AreEqual(1, Game.CurrentWeek);
        Assert.IsTrue(_ui.Root.Q<Button>("advance").enabledInHierarchy);

        Click("advance");
        Click("confirm-week");

        Assert.AreEqual(2, Game.CurrentWeek);
        Assert.AreEqual(1, Game.History.Count);
        Assert.IsNotNull(_ui.Root.Q("report-content"));
        Assert.IsFalse(_ui.Root.Q<Button>("advance").enabledInHierarchy);
        // 現在のパネル上の無効なボタンを操作する。削除済みの確認ボタンには送らない。
        Click("advance");
        Assert.AreEqual(2, Game.CurrentWeek);
        Assert.AreEqual(3, _ui.Root.Query(className: "recap-same").ToList().Count);
        StringAssert.Contains("おやすみ", _ui.Root.Q<Label>(className: "recap-headline").text);
        yield return Capture("week-report.png", 1280, 720);
        Click("continue");
        Assert.IsTrue(_ui.Root.Q<Button>("advance").enabledInHierarchy);
        Assert.IsFalse(_ui.Session.IsShowingReport);
    }

    [UnityTest]
    public IEnumerator TwelveWeeks_KeepReportsConsistent_AndShowFatigueAndRecovery()
    {
        Click("add-testing");
        Click("add-architecture");
        Click("add-testing");
        Assert.AreEqual(2, Game.Tasks.Count(t => t.Purpose == TaskPurpose.Improvement));
        for (int week = 1; week <= 12; week++)
        {
            if (week != 7)
            {
                var task = week == 1 ? Game.Tasks.First(t => t.Type == TaskType.Testing) :
                    week == 2 ? Game.Tasks.First(t => t.Type == TaskType.Architecture) :
                    Game.Tasks.FirstOrDefault(t => !t.IsCompleted && Game.GetBlockers(t).Count == 0);
                if (task != null && !task.IsCompleted)
                {
                    foreach (var employee in Game.Employees) Allocate(employee, task, 40);
                    ChooseMissingMonthIfDrawing(task);
                }
            }
            if (week == 6)
            {
                Click("advance");
                Click("confirm-week");
                Assert.AreEqual(2, _ui.Root.Query(className: "recap-action").ToList().Count);
                yield return Capture("recap-rest.png", 1280, 720);
                Click("recap-rest-" + Game.Employees[1].Id);
                Assert.IsNotNull(_ui.Root.Q("schedule-hours"));
                StringAssert.Contains(Game.Employees[1].Name, _ui.Root.Q<Label>(className: "modal-title").text);
                Click("cancel-schedule");
            }
            else AdvanceAndContinue();
            AssertReportMatchesGame();
            if (week == 6)
            {
                Assert.AreEqual(2, _ui.Root.Query(className: "sleepy").ToList().Count);
                StringAssert.Contains("休みたい", _ui.Root.Q<Label>("reaction").text);
                yield return Capture("fatigue.png");
            }
            if (week == 7)
            {
                Assert.IsTrue(Game.Employees.All(e => e.Fatigue == 30m));
                StringAssert.DoesNotContain("休みたい", _ui.Root.Q<Label>("reaction").text);
                Assert.AreEqual(0, _ui.Root.Query(className: "sleepy").ToList().Count);
            }
        }
        Assert.AreEqual(13, Game.CurrentWeek);
        Assert.AreEqual(12, Game.History.Count);
        Assert.AreEqual(80, Game.AvailableHours);
    }

    [UnityTest]
    public IEnumerator CompletedBacklog_AllowsAnotherWeek_AndRestartRequiresConfirmation()
    {
        for (int week = 0; week < 60 && Game.Tasks.Any(t => !t.IsCompleted); week++)
        {
            var task = Game.Tasks.First(t => !t.IsCompleted);
            foreach (var employee in Game.Employees) Allocate(employee, task, 40);
            ChooseMissingMonthIfDrawing(task);
            AdvanceAndContinue();
        }
        Assert.IsTrue(Game.Tasks.All(t => t.IsCompleted));
        Click("work-tab");
        Assert.IsEmpty(_ui.Root.Query<Button>(className: "set-hours").ToList());
        StringAssert.Contains(Game.Tasks.Count.ToString(), _ui.Root.Q<Foldout>().text);
        int previous = Game.CurrentWeek;
        AdvanceAndContinue();
        Assert.AreEqual(previous + 1, Game.CurrentWeek);
        Assert.AreEqual(0, Game.LastWeekResult.WorkedHours);
        Click("restart");
        Click("close-modal");
        Assert.AreEqual(previous + 1, Game.CurrentWeek);
        Click("restart");
        Click("confirm-restart");
        Assert.AreEqual(1, Game.CurrentWeek);
        Assert.IsEmpty(Game.History);
        yield return null;
    }

    [UnityTest]
    public IEnumerator Finding_FirebaseAndDebt_InvestigateAndReadWeeklyReason()
    {
        Click("restart");
        Click("switch-inherited");
        Click("technology");
        Click("choose-firebase");
        for (int week = 0; week < 5 && (!Game.Tasks[0].IsCompleted || !Game.Tasks[1].IsCompleted); week++)
        {
            for (int i = 0; i < 2; i++)
                if (!Game.Tasks[i].IsCompleted) Allocate(Game.Employees[i], Game.Tasks[i], 40);
            AdvanceAndContinue();
        }
        for (int week = 0; week < 5 && !Game.Tasks[2].IsCompleted; week++)
        {
            foreach (var e in Game.Employees) Allocate(e, Game.Tasks[2], 40);
            AdvanceAndContinue();
        }
        Allocate(Game.Employees[1], Game.Tasks[3], 20);
        Click("advance");
        var context = _ui.Root.Q<Label>("chart-context").text;
        StringAssert.Contains("Firebase", context);
        StringAssert.Contains("＋4h", context);
        yield return Capture("tech-firebase.png", 1280, 720);
        Click("finding-investigate");
        Assert.AreEqual(10, Game.Tasks.Last().RequiredProgressHours);
        Click("advance");
        Click("confirm-week");
        yield return Capture("tech-week.png", 1280, 720);
        Click("report-details");
        var labels = _ui.Root.Query<Label>().ToList();
        Assert.IsTrue(labels.Any(l => l.text == context));
        Assert.IsTrue(labels.Any(l => l.text.Contains("調査込みで追加10h")));
        Click("continue");
    }

    [UnityTest]
    public IEnumerator Release_AiReviewPrompt_DirectAndBooked_NeverPublishesByItself()
    {
        Click("ai");
        Click("ai-plan-2");
        Click("close-ai");
        for (int i = 0; i < 2; i++) Allocate(Game.Employees[i], Game.Tasks[i], 40);
        AdvanceAndContinue();
        var pending = Game.PendingReview;
        Assert.Greater(pending, 0);
        var random = Game.RandomState;
        Click("release-entry");
        StringAssert.Contains("AIレビュー未確認", _ui.Root.Q<Label>("release-review").text);
        yield return Capture("tech-ai.png", 1280, 720);
        Click("publish-review");
        Assert.IsNotNull(_ui.Root.Q("apply-review"));
        Assert.IsEmpty(Game.Releases);
        Click("close-ai");
        Assert.IsTrue(_ui.Session.TryToggleCandidate("entry"));
        Assert.IsTrue(_ui.Session.TryBookRelease(Game.CurrentWeek, 0, 10, Game.NextFeatureVersion, out _));
        Click("advance");
        StringAssert.Contains("予約日時", _ui.Root.Q<Label>("release-review").text);
        Assert.AreEqual(random, Game.RandomState);
        Assert.IsEmpty(Game.Releases);
        yield return Capture("tech-booking.png", 1280, 720);
        Click("booking-publish");
        Assert.AreEqual(1, Game.Releases.Count);
        Assert.AreEqual(pending, Game.PendingReview);
        Click("advance");
        Click("confirm-week");
        Click("report-details");
        Assert.IsTrue(_ui.Root.Query<Label>().ToList().Any(l => l.text.Contains("公開時　AIレビュー未確認")));
        Click("continue");
    }

    [UnityTest]
    public IEnumerator Finding_ChartReloadAndTraceFix()
    {
        for (int i = 0; i < 2; i++) Allocate(Game.Employees[i], Game.Tasks[i], 40);
        AdvanceAndContinue();
        for (int week = 0; week < 4 && !Game.Tasks[2].IsCompleted; week++)
        {
            foreach (var e in Game.Employees) Allocate(e, Game.Tasks[2], 40);
            AdvanceAndContinue();
        }
        Allocate(Game.Employees[1], Game.Tasks[3], 20);
        Click("advance");
        Assert.AreEqual(FindingKind.MissingMonth, Game.PendingFinding.Kind);
        StringAssert.Contains("PostgreSQL", _ui.Root.Q<Label>("chart-context").text);
        Assert.IsNotNull(_ui.Root.Q("finding-investigate"));
        yield return Capture("finding-chart.png", 1280, 720);
        Click("finding-save");
        Click("finding-limit");
        Assert.AreEqual(6, Game.Features.Single(f => f.Id == "chart").Benefit);
        Click("load");
        Click("confirm-load");
        Assert.IsNotNull(_ui.Root.Q("finding"));
        Assert.AreEqual(0, _ui.Session.ClockSpeed);
        Click("finding-fix");
        Assert.AreEqual(20, Game.AllocatedHours);
        var fix = Game.Tasks.Last();
        Assert.AreEqual(TaskPurpose.Finding, fix.Purpose);
        Allocate(Game.Employees[1], fix, 12);
        Click("board-open");
        Assert.IsTrue(_ui.Root.Q("ticket-" + fix.Id).Query<Label>().ToList().Any(l => l.text.Contains("ゼロで補う")));
        yield return Capture("finding-board.png", 1280, 720);
        Click("board-draft");
        Click("draft-toggle-chart");
        Assert.IsNotNull(_ui.Root.Q("draft-task-" + fix.Id));
        yield return Capture("finding-draft.png", 1280, 720);
        Click("draft-back");
        Click("board-close");
        Click("advance");
        Click("confirm-week");
        Assert.AreEqual(FindingChoice.Fix, Game.LastWeekResult.Findings.Single().Choice);
        yield return Capture("finding-week.png", 1280, 720);
        Click("report-details");
        Assert.IsTrue(_ui.Root.Query<Label>().ToList().Any(l => l.text?.Contains("取引のない月をゼロ補完 完了") == true));
        Click("continue");
    }

    [UnityTest]
    public IEnumerator Finding_ScrumReview_AcceptDebtOnce()
    {
        Click("restart");
        Click("method-Scrum");
        Click("switch-business");
        foreach (int index in new[] { 0, 2, 3 })
        {
            Allocate(Game.Employees[0], Game.ProcessSteps.Single(), 4);
            AdvanceAndContinue();
            foreach (var e in Game.Employees) Allocate(e, Game.Tasks[index], 40);
            if (index == 0)
            {
                Click("advance");
                Click("csv-utf8");
            }
            AdvanceAndContinue();
            Assert.IsTrue(Game.Tasks[index].IsCompleted);
            foreach (var step in Game.ProcessSteps) Allocate(Game.Employees[0], step, step.RequiredProgressHours);
            if (index == 3) break;
            AdvanceAndContinue();
        }
        Click("advance");
        Assert.AreEqual(FindingKind.LongFunction, Game.PendingFinding.Kind);
        yield return Capture("finding-review.png", 1280, 720);
        Click("finding-limit");
        AdvanceAndContinue();
        Assert.AreEqual(2, Game.LastWeekResult.Product.RequestedTechnicalDebtChange);
        Assert.IsTrue(Game.CanRelease("roles", out _));
    }

    [UnityTest]
    public IEnumerator Csv_SavePending_ReloadAssignAndReport()
    {
        Click("restart");
        Click("switch-business");
        Allocate(Game.Employees[0], Game.Tasks[0], 20);
        Allocate(Game.Employees[1], Game.Tasks[1], 40);
        Click("advance");
        Assert.IsTrue(Game.CsvPending);
        Assert.IsNotNull(_ui.Root.Q("csv-discovery"));
        yield return Capture("csv-stop.png", 1280, 720);
        Click("csv-save");
        Click("csv-save");
        Click("close-modal");
        Click("csv-utf8");
        Assert.AreEqual(1, Game.Features[0].Benefit);
        Click("load");
        Click("confirm-load");
        Assert.IsTrue(Game.CsvPending);
        Assert.AreEqual(0, _ui.Session.ClockSpeed);
        Assert.IsNotNull(_ui.Root.Q<Button>("csv-detect"));
        Click("csv-library");
        var task = Game.Tasks.Single(t => t.Id == Game.CsvEvent.ExtraTaskId);
        Assert.IsNotNull(_ui.Root.Q("row-" + task.Id));
        Assert.AreEqual(60, Game.AllocatedHours);
        Assert.AreEqual("終業", _ui.Root.Q<Label>("clock-period").text);
        yield return Capture("csv-work.png", 1280, 720);
        Allocate(Game.Employees[0], task, 12);
        Click("board-open");
        Assert.IsNotNull(_ui.Root.Q("ticket-" + task.Id));
        yield return Capture("csv-board.png", 1280, 720);
        Click("board-close");
        Click("advance");
        Click("confirm-week");
        Assert.AreEqual(CsvChoice.Library, Game.LastWeekResult.CsvEvent.Choice);
        Assert.AreEqual(2, Game.LastWeekResult.Tasks.Single(t => t.TaskId == task.Id).TechnicalDebtChange);
        Assert.IsTrue(_ui.Root.Query<Label>().ToList().Any(l => l.text?.Contains("導入が完了") == true));
        yield return Capture("csv-report.png", 1280, 720);
        Click("report-details");
        Assert.IsTrue(_ui.Root.Query<Label>().ToList().Any(l => l.text?.Contains("文字コードの混在") == true));
        Click("continue");
        Click("load-auto");
        Click("confirm-load");
        Click("continue");
        Assert.IsFalse(Game.CsvPending);
        Assert.AreEqual(1, Game.Tasks.Count(t => t is CsvSupportTask));
    }

    [UnityTest]
    public IEnumerator Csv_SameTimeAsBooking_HoldsChangedScope()
    {
        Click("restart");
        Click("switch-business");
        Allocate(Game.Employees[0], Game.Tasks[0], 8);
        Click("board-open");
        Click("board-draft");
        Click("draft-toggle-csv");
        Click("draft-calendar");
        Click("calendar-day-0");
        Click("calendar-hour-18");
        Click("calendar-save");
        Click("advance");
        Assert.IsNull(_ui.Root.Q("booking-due"));
        Assert.IsTrue(Game.BookingDue);
        Click("csv-detect");
        Assert.IsFalse(_ui.Root.Q<Button>("booking-publish").enabledSelf);
        StringAssert.Contains("公開対象", _ui.Root.Q<Label>("booking-status").text);
        yield return Capture("csv-held.png", 1280, 720);
        Click("booking-cancel");
        Assert.AreEqual(8, Game.AllocatedHours);
        Assert.IsEmpty(Game.Releases);
    }

    [UnityTest]
    public IEnumerator Business_OperateThroughWeek26_WithBothSaveSlots()
    {
        Click("restart");
        Click("switch-business");
        Assert.AreEqual("business", Game.Definition.Id);
        for (int week = 1; week <= 26; ++week)
        {
            foreach (var feature in Game.Features)
                if (Game.CanRelease(feature.Id, out _)) Publish("release-" + feature.Id);
            if (week == 4) Click("add-testing");

            // 先に公開から復旧・個別回答まで進め、次の機能へ移る。すべての操作は画面で行う。
            var jobs = Game.Tasks.Where(t => !t.IsCompleted && Game.GetBlockers(t).Count == 0)
                .OrderBy(t => t.Purpose == TaskPurpose.Recovery ? 0 :
                    t.Purpose == TaskPurpose.Answer ? 1 : t.Purpose == TaskPurpose.Improvement ? 2 :
                    t.Purpose == TaskPurpose.Standard ? 3 : 4)
                .Take(2).ToArray();
            for (int i = 0; i < jobs.Length; ++i)
                Allocate(Game.Employees[i], jobs[i], week <= 3 ? 40 : 30);

            if (week == 3)
            {
                Assert.IsTrue(Game.Incidents.Active);
                Assert.AreEqual(80, Game.AllocatedHours);
                Click("save");
                Click("restart");
                Click("switch-household");
                Click("load");
                Click("confirm-load");
                Assert.AreEqual("business", Game.Definition.Id);
                Assert.AreEqual(80, Game.AllocatedHours);
                Assert.AreEqual(3, Game.CurrentWeek);
            }
            if (week == 1)
            {
                Click("advance");
                Click("csv-utf8");
            }
            AdvanceAndContinue();
            if (week == 12)
            {
                Click("load-auto");
                Click("confirm-load");
                Assert.IsTrue(_ui.Session.IsShowingReport);
                Click("continue");
            }
            Assert.AreEqual(week + 1, Game.CurrentWeek);
            AssertReportMatchesGame();
            yield return null;
        }

        Assert.AreEqual(Game.Features.Count, Game.Releases.Count);
        Assert.IsTrue(Game.History.Any(w => w.Incidents.Recovered));
        Assert.IsTrue(Game.History.Any(w => w.Customers.Inquiries.Any(q => q.Resolved)));
        Assert.IsTrue(Game.Tasks.Any(t => t.Purpose == TaskPurpose.Improvement && t.IsCompleted));
        Assert.Greater(Game.Customers.Count, 0);
    }

    private void AssertReportMatchesGame()
    {
        Assert.AreEqual(Game.CurrentWeek - 1, Game.LastWeekResult.Week);
        Assert.AreEqual(Game.Product.Quality, Game.LastWeekResult.Product.QualityAfter);
        Assert.AreEqual(Game.Product.TechnicalDebt, Game.LastWeekResult.Product.TechnicalDebtAfter);
        foreach (var employee in Game.Employees)
            Assert.AreEqual(employee.Fatigue, Game.LastWeekResult.Employees.Single(e => e.EmployeeId == employee.Id).FatigueAfter);
    }

    private void Allocate(Employee employee, DevelopmentTask task, int hours)
    {
        Click("employee-" + employee.Id);
        _ui.Root.Q<IntegerField>("hours-" + task.Id).value = hours;
        Click("apply-" + task.Id);
    }

    private void ChooseMissingMonthIfDrawing(DevelopmentTask task)
    {
        if (task != Game.Tasks[3] || Game.Findings.Any(f => f.Kind == FindingKind.MissingMonth)) return;
        Click("advance");
        Assert.AreEqual(FindingKind.MissingMonth, Game.PendingFinding.Kind);
        Click("finding-limit");
        Assert.IsNull(Game.PendingFinding);
    }

    private void AdvanceAndContinue()
    {
        Click("advance");
        if (_ui.Root.Q("deadline-stop") != null) Click("clock-weekend");
        Click("confirm-week");
        Click("continue");
    }

    private void Publish(string button)
    {
        Click(button);
        Assert.IsNotNull(_ui.Root.Q("publish-confirm"));
        if (Game.PendingReview == 0) Assert.IsNull(_ui.Root.Q("release-review"));
        Click("publish-now");
    }

    private void Click(string name)
    {
        if (name == "save" || name == "load" || name == "load-auto" || name == "restart") Click("menu");
        if (name.StartsWith("release-") || name.StartsWith("change-"))
        {
            if (_ui.Root.Q("operations")?.style.display.value != DisplayStyle.Flex) Click("service-tab");
        }
        if (name.StartsWith("add-") || name == "recruit")
        {
            if (_ui.Root.Q("operations")?.style.display.value == DisplayStyle.Flex ||
                _ui.Root.Q<Button>(name) == null) Click("work-tab");
        }
        var button = _ui.Root.Q<Button>(name);
        Assert.IsNotNull(button, name);
        Assert.IsNotNull(button.panel, "現在表示中のボタンだけにイベントを送る");
        using (var click = ClickEvent.GetPooled())
        {
            click.target = button;
            button.SendEvent(click);
        }
    }

    private IEnumerator Capture(string name, int width = 1600, int height = 1000)
    {
        var directory = System.Environment.GetEnvironmentVariable("HAMWARE_CAPTURE_DIR");
        bool capture = !string.IsNullOrEmpty(directory);
        // 週報の表示領域は画像の保存先が未指定でも検証する。
        if (!capture && _ui.Root.Q("highlights") == null) yield break;
        if (capture) Directory.CreateDirectory(directory);
        var panel = _ui.GetComponent<UIDocument>().panelSettings;
        var target = new RenderTexture(width, height, 24);
        target.Create();
        var previousTarget = panel.targetTexture;
        var previous = RenderTexture.active;
        Texture2D texture = null;
        panel.targetTexture = target;
        try
        {
            for (int i = 0; i < 10; i++) yield return null;
            if (_ui.Root.Q("highlights") != null) yield return new WaitForSecondsRealtime(.4f);
            foreach (var staff in _ui.Root.Query(className: "staff").ToList())
            {
                Assert.Greater(staff.worldBound.width, 0);
                var time = staff.Q(className: "staff-hours");
                Assert.LessOrEqual(time.worldBound.yMax, staff.Q(className: "capacity").worldBound.yMin,
                    "予定の内訳は残り時間のバーより上に収める");
                Assert.LessOrEqual(staff.worldBound.yMax, _ui.Root.worldBound.yMax);
            }
            var footer = _ui.Root.Q(className: "footer");
            if (footer != null) Assert.LessOrEqual(footer.worldBound.yMax, _ui.Root.worldBound.yMax);
            else
            {
                foreach (string key in new[] { "start-household", "start-business", "seed", "load", "load-auto" })
                {
                    var bounds = _ui.Root.Q(key).worldBound;
                    Assert.Greater(bounds.width, 0f);
                    Assert.GreaterOrEqual(bounds.yMin, 0f);
                    Assert.LessOrEqual(bounds.yMax, _ui.Root.worldBound.yMax);
                }
            }
            var recap = _ui.Root.Q("highlights");
            if (recap != null)
            {
                var viewport = _ui.Root.Q<ScrollView>("report-content").contentViewport.worldBound;
                foreach (var item in recap.Query(className: "recap-action").ToList()
                    .Concat(new[] { recap.Q(className: "recap-banner"), recap.Q(className: "recap-body") }))
                {
                    Assert.Greater(item.worldBound.height, 0, name);
                    Assert.GreaterOrEqual(item.worldBound.yMin, viewport.yMin - 1, name);
                    Assert.LessOrEqual(item.worldBound.yMax, viewport.yMax + 1, name + " で全件表示");
                }
                Assert.LessOrEqual(_ui.Root.Q("continue").worldBound.yMax, _ui.Root.worldBound.yMax);
            }
            if (!capture) yield break;
            RenderTexture.active = target;
            texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            texture.Apply();
            File.WriteAllBytes(Path.Combine(directory, name), texture.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active = previous;
            panel.targetTexture = previousTarget;
            if (texture != null) Object.Destroy(texture);
            target.Release();
            Object.Destroy(target);
        }
        yield return null;
    }
}
