using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private StudioOffice _studio;
    private enum OfficeView { Overview, Work, Service }
    private OfficeView _view;
    private bool _celebrate;

    private void SwitchView(OfficeView view)
    {
        PauseClock();
        RememberTaskScroll();
        _view = view;
        Render();
    }

    private VisualElement PlannerLinks()
    {
        var links = Box(_view == OfficeView.Overview ? "office-links" : "planner-tabs");
        int ready = Game.Features.Count(f => Game.CanRelease(f.Id, out _));
        links.Add(ActionButton("今週のおしごと", "work-tab", () => SwitchView(OfficeView.Work),
            _view == OfficeView.Service ? "quiet" : "primary"));
        links.Add(ActionButton("カンバン", "board-open", () => ShowBoard(), "quiet"));
        links.Add(ActionButton(ready > 0 ? $"公開・運用  ({ready})" : "公開・運用", "service-tab",
            () => SwitchView(OfficeView.Service), _view == OfficeView.Service ? "primary" : "quiet"));
        if (_view == OfficeView.Overview)
        {
            links.Add(RecruitButton());
            if (!Game.Process.IsFree)
                links.Add(ActionButton("工程  ›  " + PhaseName(Game.Process.Phase), "process", ShowProcess));
        }
        return links;
    }

    private Button RecruitButton() => ActionButton($"なかま探し  {RoomForFriends}", "recruit", () =>
    {
        RememberTaskScroll();
        ShowRecruitment();
    }, "recruit-button");

    private static string ForecastText(WorkForecast f, Employee employee, int hours, int saved)
    {
        decimal low = Math.Max(0m, f.Low - f.Progress);
        decimal high = Math.Max(0m, f.High - f.Progress);
        string remaining = high == 0 ? "完了見込み" : f.Uncertain
            ? $"残り {N(low)}〜{N(high)}h相当（見積）" : $"残り {N(high)}h相当";
        string time = employee.Schedule.Capacity == 0 ? "今週は休暇" : $"これから {hours}h　 空き {f.AvailableHoursAfter}h";
        if (f.MaxHours == 0 && employee.Schedule.Capacity > 0)
            time = f.AvailableHoursAfter == 0 ? "今週の空きは 0h" : "この作業は割り当て済み";
        if (hours == 0 && saved > 0) time = $"残りの予定を外す　 空き {f.AvailableHoursAfter}h";
        return $"{time}　 来週のつかれ {N(employee.Fatigue)} → {N(f.Fatigue)}\n" +
            $"今週の見込み ＋{N(f.Progress)}h相当（上限適用前）　{remaining}";
    }

    private void DrawHud(VisualElement page)
    {
        page.AddToClassList("studio-page");
        var hud = Box("studio-head");
        hud.Add(Text("HAMWARE", "logo"));
        hud.Add(Text($"第 {Game.CurrentWeek} 週", "week"));
        hud.Add(Text($"{(Game.Definition.IsBusiness ? "顧客" : "利用者")}  {Game.Customers.Count:N0}{(Game.Definition.IsBusiness ? "社" : "人")}", "counter"));
        hud.Add(Text("満足度  " + N(Game.Customers.Satisfaction), "counter"));
        hud.Add(Text("品質  " + N(Game.Product.Quality), "counter"));
        hud.Add(Text("負債  " + N(Game.Product.TechnicalDebt), "counter"));
        var contract = Game.Contract;
        string sales = contract == null ? (Game.Deals.Any(d => d.Ready && d.DeclinedWeek == 0) ? "営業・受注可" : "営業")
            : contract.ReleasedWeek > 0 ? "契約" : $"納期 W{contract.DueWeek}";
        hud.Add(ActionButton(sales, "sales", () => { RememberTaskScroll(); ShowSales(); }));
        var ai = ActionButton(Game.CurrentAi == AiPlan.Off ? "AI方針" : "AI方針 ×" + N(Game.CurrentAi.Speed),
            "ai", () => { RememberTaskScroll(); ShowAi(); });
        if (Game.PendingReview > 0) ai.AddToClassList("pending-ai");
        hud.Add(ai);
        hud.Add(ActionButton("技術構成", "technology", OpenTechnology));
        hud.Add(ActionButton("実績", "milestones", ShowMilestones));
        hud.Add(ActionButton("メニュー", "menu", ShowMenu));
        page.Add(hud);
    }

    private void ShowMenu()
    {
        var panel = Modal("ゲームメニュー");
        panel.Add(Text($"{Game.Definition.Name}   ／   シード {Game.Seed}", "modal-copy"));
        panel.Add(ActionButton("今の予定を保存", "save", SaveManual, "primary"));
        AddLoadButtons(panel);
        var motion = Box("actions");
        motion.Add(Text("演出", "section-title"));
        void Option(string label, string id, StudioMotion mode)
        {
            var option = ActionButton(label, id, () =>
            {
                _studio.Motion = mode;
                CloseModal();
            }, _studio.Motion == mode ? "primary" : "quiet");
            option.tooltip = mode == StudioMotion.Short ? "席にとどまり、ふりかえりの演出を短縮します。" :
                mode == StudioMotion.Off ? "姿勢を固定し、ふりかえりの演出を省略します。" : "散歩や休憩の様子も表示します。";
            motion.Add(option);
        }
        Option("通常", "motion-full", StudioMotion.Full);
        Option("短縮", "motion-short", StudioMotion.Short);
        Option("オフ", "motion", StudioMotion.Off);
        panel.Add(motion);
        panel.Add(ActionButton("新規ゲーム", "restart", ConfirmRestart, "quiet"));
        panel.Add(ActionButton("戻る", "close-modal", CloseModal, "quiet"));
    }

    private void Choose(int index)
    {
        _selected = index;
        SwitchView(OfficeView.Work);
    }

    private VisualElement CameraTools()
    {
        var tools = Box("camera-tools");
        var camera = _studio.Viewpoint;
        tools.Add(ActionButton("−", "camera-out", () => camera.Zoom(1)));
        tools.Add(ActionButton("＋", "camera-in", () => camera.Zoom(-1)));
        tools.Add(ActionButton("注目", "camera-focus", () => _studio.Focus(_selected)));
        tools.Add(ActionButton("全景", "camera-home", _studio.Home));
        if (_view == OfficeView.Overview)
            tools.Add(Text("右ドラッグで回転　中ドラッグで移動", "camera-help"));
        tools.tooltip = "ホイールでズーム。ハムちゃんか机をダブルクリックで注目します。";
        return tools;
    }

    // UI Toolkit の判定時間は公開されていないため、Windows ではマウスの設定を参照する。
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern uint GetDoubleClickTime();

    public static int DoubleClickTimeMs => (int)GetDoubleClickTime();
#else
    public static int DoubleClickTimeMs => 500;
#endif

    private VisualElement DrawStudio(StudioActivity[] activities)
    {
        if (_studio == null)
        {
            _studio = new GameObject("Hamware Studio").AddComponent<StudioOffice>();
            _studio.Build();
        }
        _studio.Bind(Game, _selected, activities);
        var scene = Box("diorama");
        var stage = Box("stage");
        scene.Add(stage);
        _studio.Viewpoint.Bind(stage);
        stage.name = "office-stage";
        var image = new Image { name = "studio-view", image = _studio.Image, scaleMode = ScaleMode.ScaleAndCrop };
        image.StretchToParentSize();
        stage.Add(image);

        // 単クリックでパネルが開くと座標が変わる。ダブルクリックの判定までは同じ画面を維持。
        IVisualElementScheduledItem pending = null;
        int waitingFor = -1;
        Button Target(string name, int index)
        {
            var target = ActionButton("", name, () => Choose(index), "desk-hit");
            target.tooltip = Game.Employees[index].Name + "　クリックでおしごと、ダブルクリックで注目";
            // 判定は押した時点、ClickEvent は離した時点。2回目を押している間も画面を維持する。
            target.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button == 0 && waitingFor == index) pending?.Pause();
            }, TrickleDown.TrickleDown);
            target.RegisterCallback<ClickEvent>(evt =>
            {
                if (evt.clickCount == 0 || !target.enabledInHierarchy) return;
                evt.StopImmediatePropagation();
                pending?.Pause();
                if (waitingFor == index && evt.clickCount >= 2)
                {
                    waitingFor = -1;
                    _studio.Focus(index);
                    if (_selected == index) return;
                    RememberTaskScroll();
                    _selected = index;
                    Render();
                    return;
                }
                waitingFor = index;
                pending = stage.schedule.Execute(() =>
                {
                    waitingFor = -1;
                    if (stage.enabledInHierarchy) Choose(index);
                }).StartingIn(DoubleClickTimeMs + 1);
            }, TrickleDown.TrickleDown);
            return target;
        }
        for (int i = 0; i < Game.Employees.Count; i++)
        {
            var hit = Target("desk-" + i, i);
            var pet = Target("hamster-" + i, i);
            stage.Add(hit);
            stage.Add(pet);
            _studio.TrackSeat(i, hit, pet);
        }
        var phone = ActionButton("", "phone", ShowProduct, "phone-hit");
        phone.tooltip = "サービスを開く";
        stage.Add(phone);
        _studio.Track(image, phone);
        var caption = Box("scene-caption");
        string product = _view == OfficeView.Overview ? $"{Game.Definition.Name}　{ProductionLabel}" : Game.Definition.Name;
        caption.Add(ActionButton(product + "  ›", "product", ShowProduct, "product-link"));
        if (Game.Booking != null)
            caption.Add(ActionButton("公開予約　" + BookingTime(Game.Booking) + "  ›", "office-booking", () =>
            {
                if (Game.BookingDue) ShowBookingDue();
                else ShowReleaseCalendar(CloseModal);
            }, "product-link"));
        if (Game.Incidents.Active)
            caption.Add(ActionButton("！ 本番障害  ›", "alert", () => FocusTask(Game.Incidents.TaskId), "incident-link"));
        var change = Game.Change;
        if (change != null && change.ReleasedWeek == 0)
            caption.Add(DeadlineButton("追加要望", change.DueWeek, "deadline", ShowChange));
        var deal = Game.Contract;
        if (deal != null && deal.ReleasedWeek == 0)
            caption.Add(DeadlineButton("契約", deal.DueWeek, "contract-deadline", () =>
            {
                if (deal.CoreProgress < deal.CoreHours) FocusTask(deal.CoreId);
                else if (!deal.UxDone && deal.ReducedWeek == 0) FocusTask(deal.UxId);
                else ShowSales();
            }));
        scene.Add(caption);
        scene.Add(CameraTools());
        if (_view == OfficeView.Overview)
        {
            scene.AddToClassList("overview");
            scene.Add(PlannerLinks());
        }
        return scene;
    }

    private Button DeadlineButton(string label, int due, string id, Action open)
    {
        string when = due < Game.CurrentWeek ? "期限超過" : due == Game.CurrentWeek ? "今週まで" : $"W{due}まで";
        return ActionButton($"{label}  {when}  ›", id, open, due <= Game.CurrentWeek ? "incident-link" : "product-link");
    }

    private void ShowChange()
    {
        SwitchView(OfficeView.Service);
        var list = Root.Q<ScrollView>("operations");
        list.schedule.Execute(() => list.ScrollTo(list.Q("change-card")));
    }

    private VisualElement DrawTeam(StudioActivity[] activities)
    {
        var team = Box("team-dock");
        var line = Box("team-heading");
        var selected = activities[_selected];
        var speech = Text(Game.Employees[_selected].Name + " 「" + selected.Reaction + "」", "reaction");
        speech.name = "reaction";
        if (selected.Tired) speech.AddToClassList("resting");
        else if (selected.Repairing) speech.AddToClassList("rescue");
        line.Add(speech);
        var actions = Box("team-actions");
        actions.Add(Text("今週", "muted"));
        actions.Add(Text($"{Game.AllocatedHours} / {Game.TotalWeeklyHours} h", "metric-value"));
        actions.Add(ActionButton("プロフィール", "profile", ShowProfile, "quiet"));
        line.Add(actions);
        team.Add(line);
        var row = Box("roster");
        if (Game.Employees.Count >= 5) row.AddToClassList("full-team");
        for (int i = 0; i < Game.Employees.Count; i++)
        {
            int index = i;
            var e = Game.Employees[i];
            var btn = ActionButton("", "employee-" + e.Id, () => Choose(index), "staff");
            if (i == _selected) btn.AddToClassList("chosen");
            var activity = activities[i];
            if (activity.Tired) btn.AddToClassList("sleepy");
            if (activity.Repairing) btn.AddToClassList("repairing");
            var jobs = activity.Jobs;
            btn.Add(Text(e.Name + "   空き " + e.AvailableHours + "h", "staff-name"));
            var plan = e.Schedule;
            var status = plan.LeaveHours == plan.RegularHours ? "休暇中" : activity.Label;
            btn.Add(Text($"{status}  つかれ {N(e.Fatigue)}", "staff-state"));
            string timing = plan.LeaveHours > 0 ? $"通常{e.RegularWorkedHours}h　休暇{plan.LeaveHours}h"
                : plan.OvertimeLimit > 0 ? $"通常{e.RegularWorkedHours}h　残業{e.OvertimeHours}/{plan.OvertimeLimit}h"
                : $"通常 {e.RegularWorkedHours}/{plan.RegularHours}h";
            if (Game.Clock.RegularMinutes >= 60)
                timing = $"済 {e.SpentHours}h　予定 {e.PendingHours}h";
            var time = Text(timing, "staff-hours");
            if (!plan.IsStandard) time.AddToClassList(plan.LeaveHours > 0 ? "on-leave" : "on-extra");
            btn.Add(time);
            var track = Box("capacity");
            track.style.width = Length.Percent(88);
            var fill = Box("capacity-fill");
            fill.style.width = Length.Percent(plan.Capacity == 0 ? 0f : 100f * e.AvailableHours / plan.Capacity);
            track.Add(fill);
            btn.Add(track);
            btn.tooltip = plan.Capacity == 0 ? "今週は休暇だよ" : jobs.Count > 0 ? string.Join("\n", jobs.Select(a => $"{PrototypePresentation.WorkName(a.TaskName)}  {a.Hours}h")) : "あいた時間はおやすみだよ";
            row.Add(btn);
        }
        team.Add(row);
        return team;
    }

    private void FocusTask(Guid id)
    {
        SwitchView(OfficeView.Work);
        var list = Root.Q<ScrollView>("tasks");
        list.schedule.Execute(() => list.ScrollTo(list.Q("row-" + id)));
    }

    private void ShowProfile()
    {
        var e = Game.Employees[_selected];
        var card = Modal(e.Name + "のプロフィール");
        var list = new ScrollView();
        list.style.flexShrink = 1;
        list.Add(Text($"つかれ {N(e.Fatigue)}   ／   " + PrototypePresentation.FatigueMessage(e.Fatigue), "section-title"));
        list.Add(Text(e.Schedule.LeaveHours > 0
            ? $"今週は休暇が{e.Schedule.LeaveHours}h。おしごとの時間が同じなら、休暇を入れたほうがつかれがよく取れるよ。"
            : PrototypePresentation.RestHint(e.WeeklyAvailableHours), "tip"));
        list.Add(Text("今週のおしごと", "section-title"));
        foreach (var a in Game.GetAllocations().Where(a => a.EmployeeId == e.Id))
            list.Add(Text($"{PrototypePresentation.WorkName(a.TaskName)}    {a.Hours}h"));
        list.Add(Text($"おやすみ {RestHours(e)}h", "small"));
        list.Add(Text(Breakdown(e.RegularWorkedHours, e.OvertimeHours, e.Schedule.LeaveHours), "time-detail"));
        list.Add(Text($"来週のつかれ　{N(e.Fatigue)} → {FatiguePreview(e, e.Schedule, e.AssignedHours)}", "small"));
        list.Add(Text("基本スキル", "section-title"));
        list.Add(Text(PrototypePresentation.SkillSummary(e), "skills"));
        var last = Game.LastWeekResult?.Employees.FirstOrDefault(x => x.EmployeeId == e.Id);
        if (last != null)
            foreach (var g in last.Growth.OrderByDescending(g => g.LeveledUp))
            {
                list.Add(Text("先週    " + PrototypePresentation.GrowthLine(g), "growth-note"));
                list.Add(Text(PrototypePresentation.GrowthSources(g), "small"));
            }
        var skills = PrototypePresentation.PracticeSummary(e);
        if (skills.Length > 0) list.Add(Text("技術習熟\n" + skills, "practice"));
        card.Add(list);
        card.Add(ActionButton("戻る", "close-modal", CloseModal, "primary"));
    }

    private void ShowProduct()
    {
        var modal = Modal($"{Game.Definition.Name} のプレビュー　{ProductionLabel}");
        var body = new ScrollView();
        body.style.flexShrink = 1;
        var app = Box("preview-app");
        app.name = "app-preview";
        bool Live(string id) => Game.Releases.Any(r => r.FeatureId == id);
        if (Game.Incidents.Active) app.Add(Text("障害発生中   " + Game.Incidents.Source, "warning"));
        if (Game.Releases.Count == 0) app.Add(Text("ただいま開発中。最初の機能を公開しましょう。", "modal-copy"));
        else
        {
            app.Add(Text("画面サンプル   ／   公開した機能を表示中", "muted"));
            if (Live("entry")) app.Add(Text("支出を記録    カフェ   −480 円    ＋ 登録", "mock-row"));
            if (Live("ux")) app.Add(Text("履歴から再入力    コーヒー   /   ランチ", "tech-note"));
            if (Live("chart"))
            {
                app.Add(Text("月別グラフ", "section-title"));
                var graph = Box("sample-bars");
                foreach (int value in new[] { 48, 68, 36, 50, 86, 56 })
                {
                    var bar = Box("sample-bar");
                    bar.style.height = value;
                    graph.Add(bar);
                }
                app.Add(graph);
            }
            if (Game.Contract?.ReleasedWeek > 0)
                app.Add(Text(Game.Contract.Requirement + (Game.Contract.UxDone ? "　／　" + Game.Contract.Usability : ""), "mock-row"));
            if (Live("csv")) app.Add(Text("CSV 取込    members.csv    12行を確認", "mock-row"));
            if (Live("roles")) app.Add(Text("権限管理    開発部   編集可    /    営業部   閲覧のみ", "mock-row"));
            if (Live("audit")) app.Add(Text("監査ログ    ユーザーを追加    検索 …", "mock-row"));
            if (Game.Change?.ReleasedWeek > 0) app.Add(Text(Game.Change.Name, "mock-row"));
        }
        body.Add(app);
        modal.Add(body);
        modal.Add(ActionButton("リリース履歴", "product-history", () => ShowReleaseHistory(ShowProduct), "quiet"));
        modal.Add(ActionButton("公開・運用を見る", "go-service", () => SwitchView(OfficeView.Service), "primary"));
        modal.Add(ActionButton("戻る", "close-modal", CloseModal, "quiet"));
    }

    private void DrawHighlights(ScrollView view, WeekResult report, bool firstView)
    {
        var tile = Box("recap");
        tile.name = "highlights";
        var complete = report.Tasks.Where(t => t.CompletedThisWeek).ToList();
        var previous = report.Week > 1 ? Game.History[report.Week - 2].Customers.Count : 0;
        int delta = report.Customers.Count - previous;
        tile.Add(Text($"完了  {complete.Count}件     公開  {report.Releases.Count}件     " +
            (Game.Definition.IsBusiness ? "法人顧客" : "利用者") + $"  {delta:+0;-0;0}", "recap-title"));
        foreach (var release in PrototypePresentation.NoteHeads(report.Releases))
        {
            string names = string.Join("、", NoteEntries(release).Select(r => r.Name));
            tile.Add(ActionButton($"公開！　{PrototypePresentation.VersionLabel(release)}　{PublishedTime(release)}　{names}　›",
                "report-note-" + release.FeatureId, () => ShowReleaseNote(release, () => ShowReport(Session.IsShowingReport)),
                "draft-task"));
        }
        if (complete.Count > 0) tile.Add(Text(string.Join("、", complete.Select(t => PrototypePresentation.WorkName(t.Name))) + " が完了！", "recap-copy"));
        foreach (var e in report.Employees)
            foreach (var growth in e.Growth.Where(g => g.LeveledUp))
                tile.Add(Text($"{e.Name}   {growth.Type} が Lv{growth.LevelAfter} に成長！", "recap-copy"));
        if (report.Incidents.Started) tile.Add(Text("本番障害   " + report.Incidents.Source + "   来週から復旧に取りかかれるよ。", "warning"));
        if (report.Incidents.Recovered) tile.Add(Text("復旧完了！   " + report.Incidents.Source, "recap-copy"));
        var hires = report.Hires.ToList();
        if (hires.Count > 0)
        {
            var names = hires.Select(h => Game.Candidates.Single(c => c.Id == h.SourceId).Name);
            tile.Add(Text($"第{report.Week + 1}週から{string.Join("・", names)}がなかま入り！  開発室が{report.Employees.Count + hires.Count}席に広がったよ", "recap-copy"));
        }
        bool notify = firstView && Game.Milestones.LastNotificationWeek == report.Week;
        foreach (var m in Game.Milestones.Entries.Where(m => m.Week == report.Week))
        {
            var stamp = Box("award-stamp");
            stamp.name = (notify ? "unlock-" : "record-") + m.Id;
            stamp.Add(new StudioMedal(m));
            var detail = Box("award-body");
            detail.Add(Text((notify ? "実績達成！   " : "この週の実績   ") + m.Name, "stamp"));
            detail.Add(Text(PrototypePresentation.AwardEvidence(m), "stamp-evidence"));
            stamp.Add(detail);
            tile.Add(stamp);
        }
        view.Add(tile);
        if (!firstView || _studio.Motion == StudioMotion.Off) return;
        float duration = _studio.Motion == StudioMotion.Short ? .12f : .38f;
        float start = Time.unscaledTime;
        IVisualElementScheduledItem item = null;
        item = tile.schedule.Execute(() =>
        {
            float t = Mathf.Clamp01((Time.unscaledTime - start) / duration);
            tile.style.opacity = .91f + .09f * t;
            tile.style.translate = new Translate(0, 12 * (1 - t) * (1 - t));
            if (t >= 1) item.Pause();
        }).Every(16);
    }
}
