using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>UI Toolkitによる試作画面。計算はSimulation、画面の進行制御はPrototypeSessionが担当する。</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(UIDocument))]
public sealed partial class HamwareUI : MonoBehaviour
{
    public PrototypeSession Session { get; private set; }
    public VisualElement Root { get; private set; }
    private PanelSettings _panel;
    private Font _font;
    private GameObject _camera;
    private int _selected;
    private string _message = "";
    private Vector2 _scroll;
    private Action _discardHourDrafts;
    private GameSimulation Game => Session.Simulation;

    private void OnEnable()
    {
        if (!Application.isPlaying) return;
        Session = new PrototypeSession();
        SaveDirectory = Application.persistentDataPath;
        _choosing = true;
        _panel = ScriptableObject.CreateInstance<PanelSettings>();
        _panel.themeStyleSheet = Resources.Load<ThemeStyleSheet>("HamwareTheme");
        _panel.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        _panel.referenceResolution = new Vector2Int(1600, 1000);
        _panel.match = 0.5f;
        var document = GetComponent<UIDocument>();
        document.panelSettings = _panel;
        Root = document.rootVisualElement;
        Root.styleSheets.Add(Resources.Load<StyleSheet>("Hamware"));
        // OSにインストールされた日本語フォントを使用。フォントファイルは再配布しない。
        _font = Font.CreateDynamicFontFromOSFont(new[] { "Meiryo", "Yu Gothic", "Noto Sans CJK JP", "Hiragino Sans" }, 18);
        Root.style.unityFontDefinition = FontDefinition.FromFont(_font);
        if (Camera.main == null)
        {
            _camera = new GameObject("Hamware Camera");
            var camera = _camera.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.96f, 0.95f, 0.91f);
            camera.cullingMask = 0;
        }
        Render();
    }

    private void OnDisable()
    {
        _discardHourDrafts = null;
        if (_studio != null) Destroy(_studio.gameObject);
        Root?.Clear();
        if (_panel != null) Destroy(_panel);
        if (_font != null) Destroy(_font);
        if (_camera != null) Destroy(_camera);
    }

    private static Label Text(string value, string css = null)
    {
        var label = new Label(value);
        if (css != null) label.AddToClassList(css);
        return label;
    }

    private static VisualElement Box(string css)
    {
        var element = new VisualElement();
        element.AddToClassList(css);
        return element;
    }

    private static Button ActionButton(string value, string name, Action action, string css = null)
    {
        var button = new Button { text = value, name = name };
        if (css != null) button.AddToClassList(css);
        button.RegisterCallback<ClickEvent>(evt =>
        {
            if (button.panel != null && button.enabledInHierarchy) action();
            evt.StopPropagation();
        });
        button.RegisterCallback<NavigationSubmitEvent>(evt =>
        {
            if (button.panel != null && button.enabledInHierarchy) action();
            evt.StopPropagation();
        });
        return button;
    }

    private void Render()
    {
        _discardHourDrafts = null;
        Root.Clear();
        var page = Box("page");
        Root.Add(page);
        if (_choosing)
        {
            DrawStart(page);
            return;
        }

        DrawHud(page);
        var workspace = Box("workspace");
        var activities = StudioActivity.From(Game);
        workspace.Add(DrawStudio(activities));
        if (_view != OfficeView.Overview) workspace.Add(DrawPlanner());
        page.Add(workspace);
        page.Add(DrawTeam(activities));
        var footer = Box("footer");
        AddClock(footer);
        var status = Text(_message, "status");
        status.name = "status";
        footer.Add(status);
        var history = ActionButton("先週のふりかえり", "history", () => ShowReport(false), "quiet");
        history.SetEnabled(Game.LastWeekResult != null);
        footer.Add(history);
        page.Add(footer);
        if (Session.IsShowingReport) ShowReport(true);
        else if (Game.BookingDue) ShowBookingDue();
    }

    private VisualElement DrawPlanner()
    {
        var planner = Box("planner");
        planner.name = "planner";
        var tabs = PlannerLinks();
        tabs.Add(ActionButton("閉じる", "close-planner", () => SwitchView(OfficeView.Overview), "close-planner"));
        planner.Add(tabs);
        if (!Game.Process.IsFree) planner.Add(ProcessBar());
        var backlog = Box("backlog");
        var title = Text($"{Game.Employees[_selected].Name}のおしごとを決めよう", "section-title");
        title.name = "allocation-title";
        var header = Box("schedule-header");
        header.Add(title);
        var selected = Game.Employees[_selected];
        header.Add(ActionButton("おしごと順", "work-order", ShowWorkOrder, "schedule-open"));
        header.Add(ActionButton(selected.Schedule.IsStandard ? "残業・休暇" : ScheduleLabel(selected.Schedule) + "  ›",
            "schedule", ShowSchedule, "schedule-open"));
        backlog.Add(header);
        if (Game.Process.IsFree) backlog.Add(Text("これからの時間を選んで「決定」。使った時間はそのままだよ。", "muted"));
        var improvements = Box("actions");
        improvements.Add(ActionButton("＋ テストを追加", "add-testing", () => AddWork(TaskType.Testing)));
        improvements.Add(ActionButton("＋ 設計改善を追加", "add-architecture", () => AddWork(TaskType.Architecture)));
        improvements.Add(RecruitButton());
        backlog.Add(improvements);
        var scroll = new ScrollView { name = "tasks" };
        scroll.AddToClassList("tasks");
        var pending = Game.Tasks.Where(t => !t.IsCompleted)
            .OrderBy(t => t.Purpose == TaskPurpose.Process ? -1 : t.Purpose == TaskPurpose.Recovery ? 0 : t.Purpose == TaskPurpose.Answer ? 1 :
                t.Purpose == TaskPurpose.Contract || t.Id == Game.Change?.TaskId || t.Id == Game.Change?.PlanningId ? 2 : 3).ToList();
        foreach (var task in pending) AddTask(scroll, task);
        if (pending.Count == 0) scroll.Add(Text("おしごとが全部終わったよ！ 機能を公開する？ それとも、もう少し改善する？", "tip"));
        int done = Game.Tasks.Count - pending.Count;
        if (done > 0)
        {
            var completed = new Foldout { text = $"終わったおしごと（{done}件）", value = false };
            completed.RegisterValueChangedCallback(e =>
            {
                if (!e.newValue || completed.contentContainer.childCount > 0) return;
                foreach (var task in Game.Tasks.Where(t => t.IsCompleted).Reverse())
                    completed.Add(Text(task.Name + "  ·  " + task.RequiredProgressHours + "h相当", "small"));
            });
            scroll.Add(completed);
        }
        backlog.Add(scroll);
        scroll.schedule.Execute(() => scroll.scrollOffset = _scroll);
        planner.Add(backlog);
        var operations = Operations();
        planner.Add(operations);
        backlog.style.display = _view == OfficeView.Service ? DisplayStyle.None : DisplayStyle.Flex;
        operations.style.display = _view == OfficeView.Service ? DisplayStyle.Flex : DisplayStyle.None;
        return planner;
    }

    private static VisualElement Hamster(decimal fatigue, int variant)
    {
        var hamster = Box("hamster");
        if (variant == 1) hamster.AddToClassList("gray");
        if (variant == 2) hamster.AddToClassList("chestnut");
        if (variant == 3) hamster.AddToClassList("cream");
        if (variant == 4) hamster.AddToClassList("silver");
        if (fatigue >= PrototypePresentation.SleepyFaceThreshold) hamster.AddToClassList("sleepy");
        foreach (string css in new[] { "ear-left", "ear-right", "face", "cheek-left", "cheek-right", "eye-left", "eye-right" })
            hamster.Add(Box(css));
        hamster.Add(Text("ω", "mouth"));
        hamster.pickingMode = PickingMode.Ignore;
        return hamster;
    }

    private void AddTask(ScrollView parent, DevelopmentTask task)
    {
        var blockers = Game.GetBlockers(task);
        string wait = Game.ProcessBlocker(task);
        bool available = blockers.Count == 0 && wait == null;
        var employee = Game.Employees[_selected];
        var row = Box("task-card");
        row.name = "row-" + task.Id;
        if (task.Purpose == TaskPurpose.Recovery) row.AddToClassList("urgent");
        var heading = Box("task-heading");
        heading.Add(Text(task.Name, "task-title"));
        heading.Add(Text(blockers.Count > 0 ? "前提待ち" : wait != null ? "工程待ち" : PrototypePresentation.Kind(task), "badge"));
        row.Add(heading);
        if (task.Purpose == TaskPurpose.Contract)
        {
            var deal = Game.Contract;
            bool followUp = deal.UxId == task.Id && deal.ReducedWeek > 0;
            row.Add(Text(deal.Client + (followUp ? "　利用者向け・完了の翌週から離脱を防止" :
                $"　契約の公開期限 W{deal.DueWeek}"), "growth-note"));
        }
        if (Game.CurrentAi != AiPlan.Off && AiPlan.Supports(task))
            row.Add(Text($"AI {Game.CurrentAi.Name}  ×{N(Game.CurrentAi.Speed)}　／　レビューは「AI方針」で決めよう", "growth-note"));
        var technology = Game.Stack.TechnologyFor(task);
        if (technology.HasValue)
        {
            int hours = employee.TechnologyHours(technology.Value);
            row.Add(Text($"{PrototypePresentation.TechnologyName(technology.Value)}   構成 ×{N(Game.Stack.RateFor(task))}   習熟 ×{N(TechnologyPractice.Rate(hours))}", "tech-note"));
        }
        if (task.UsesFixedHours)
            row.Add(Text($"かけた時間だけ進むよ   ／   あと {Game.RemainingFixedHours(task)}h", "tech-note"));
        var change = Game.Change;
        if (change?.TaskId == task.Id) row.Add(Text(change.Name + "　" + EstimateLine(change), "growth-note"));
        if (change?.PlanningId == task.Id)
            row.Add(Text(change.NeedsSurvey ? "実装前に必須の影響調査です。" :
                change.Known ? "必要な時間はもうわかっているよ。" : "調査するかは自由だよ。終わると必要な時間がわかるよ。", "growth-note"));
        var progress = new ProgressBar { name = "progress-" + task.Id };
        row.Add(progress);
        var assigned = Game.Employees.Where(e => Game.GetAllocatedHours(e, task) > 0)
            .Select(e => $"{e.Name}　済 {Game.SpentOn(e, task)}h・予定 {Game.GetAllocatedHours(e, task) - Game.SpentOn(e, task)}h");
        row.Add(Text(assigned.Any() ? "今週の予定   " + string.Join("  /  ", assigned) : "だれに頼もう？", "small"));
        AddHourEditor(row, employee, task, available, progress);
        if (wait != null) row.Add(Text(wait, "warning"));
        row.Add(Text(blockers.Count > 0 ? "先に終わらせるおしごと　" + string.Join("、", blockers.Select(b => b.Name)) :
            PrototypePresentation.Effect(task, Game.Customers), blockers.Count > 0 ? "warning" : "small"));
        parent.Add(row);
    }

    private void ShowTaskProgress(ProgressBar bar, DevelopmentTask task, WorkForecast forecast, bool preview = false)
    {
        var change = Game.Change;
        bool estimate = change?.TaskId == task.Id && !change.Known;
        decimal goal = estimate ? change.Estimate + change.Uncertainty : task.RequiredProgressHours;
        decimal done = task.CompletedProgressHours + Game.ProgressThisWeek(task);
        decimal projected = Math.Min(goal, task.CompletedProgressHours + (forecast?.Progress ?? 0m));
        string amount = projected > done ? $"現在 {N(done)} → 週末の見込み {N(projected)}" : $"進み具合  {N(done)}";
        bar.title = $"{amount} / {N(goal)} h相当" + (estimate ? "（見積上限比）" : "");
        bar.value = (float)((preview ? projected : done) / goal * 100m);
    }

    private void AddHourEditor(VisualElement row, Employee employee, DevelopmentTask task, bool available,
        ProgressBar progress, Action<int> onConfirm = null)
    {
        int saved = Game.GetAllocatedHours(employee, task) - Game.SpentOn(employee, task);
        var original = available ? Game.Forecast(employee, task, saved) : null;
        int max = original?.MaxHours ?? 0;
        var edit = Box("task-edit");
        var slider = new SliderInt(0, max) { name = "slider-" + task.Id, value = saved, fill = true };
        slider.AddToClassList("hours-slider");
        slider.tooltip = $"0〜{max}h。ドラッグか左右キーで1hずつ変えられるよ。";
        var input = new IntegerField { name = "hours-" + task.Id, value = saved, isDelayed = false };
        input.AddToClassList("hours-input");
        input.tooltip = "これから使う時間。0hにすると残りの予定だけ外せるよ。";
        void Step(int delta)
        {
            long next = (long)input.value + delta;
            input.value = (int)Math.Max(0, Math.Min(next, max));
        }
        slider.RegisterCallback<NavigationMoveEvent>(evt =>
        {
            if (evt.direction == NavigationMoveEvent.Direction.Left) Step(-1);
            else if (evt.direction == NavigationMoveEvent.Direction.Right) Step(1);
            else return;
            slider.focusController.IgnoreEvent(evt);
            evt.StopImmediatePropagation();
        }, TrickleDown.TrickleDown);
        edit.Add(slider);
        edit.Add(Text($"{max}h", "hour-limit"));
        edit.Add(ActionButton("−", "minus-" + task.Id, () => Step(-1), "step"));
        edit.Add(input);
        edit.Add(Text("h", "unit"));
        edit.Add(ActionButton("＋", "plus-" + task.Id, () => Step(1), "step"));
        edit.SetEnabled(max > 0);
        if (max == 0) edit.style.display = DisplayStyle.None;
        row.Add(edit);

        var choices = Box("task-edit");
        int? target = original?.FinishHours;
        var finish = ActionButton(target is int needed
            ? (original.Uncertain ? $"見積上限まで {needed}h" : $"完了まで {needed}h")
            : "完了まで", "suggest-" + task.Id, () => input.value = target ?? saved, "suggest");
        finish.SetEnabled(target.HasValue);
        if (!finish.enabledSelf) finish.tooltip = "今週使える時間だけでは終わらないよ。";
        choices.Add(finish);
        choices.Add(ActionButton("残り全部", "all-" + task.Id, () => input.value = max, "suggest"));
        var remove = ActionButton("外す", "cancel-" + task.Id, () => input.value = 0, "quiet");
        remove.SetEnabled(saved > 0);
        choices.Add(remove);
        var revert = ActionButton("取消", "revert-" + task.Id, () => input.value = saved, "quiet");
        choices.Add(revert);
        var apply = ActionButton("決定", "apply-" + task.Id, () =>
        {
            if (onConfirm != null) onConfirm(input.value);
            else SetHours(employee, task, input.value);
        }, "set-hours");
        choices.Add(apply);
        choices.SetEnabled(max > 0);
        if (max == 0) choices.style.display = DisplayStyle.None;

        var forecast = Text("", "prediction");
        forecast.name = "forecast-" + task.Id;
        if (available) row.Add(forecast);
        row.Add(choices);
        if (!available)
        {
            ShowTaskProgress(progress, task, null);
            return;
        }

        void Preview(int hours)
        {
            var f = hours == saved ? original : Game.Forecast(employee, task, hours);
            ShowTaskProgress(progress, task, f, hours != saved);
            slider.SetValueWithoutNotify(Mathf.Clamp(hours, 0, max));
            revert.SetEnabled(hours != saved);
            apply.SetEnabled(hours != saved && f != null);
            forecast.text = f == null ? $"残り時間を確認して、0〜{max}hで入力してね。" :
                ForecastText(f, employee, hours, saved);
            forecast.EnableInClassList("can-finish", f != null && f.Progress >= f.High);
            forecast.EnableInClassList("invalid-hours", f == null);
        }
        slider.RegisterValueChangedCallback(evt => input.value = evt.newValue);
        input.RegisterValueChangedCallback(evt =>
        {
            PauseClock();
            Preview(evt.newValue);
        });
        if (onConfirm == null) _discardHourDrafts += () => input.value = saved;
        Preview(saved);
    }

    private bool SetHours(Employee employee, DevelopmentTask task, int hours)
    {
        RememberTaskScroll();
        bool ok = Session.TrySetHours(employee, task, hours, out var failure);
        if (ok)
            _message = hours == 0 ? $"「{task.Name}」の残りの予定を外したよ。" : $"「{task.Name}」にこれから {hours}h 使うよ。";
        else _message = FailureText(failure);
        Render();
        return ok;
    }

    private VisualElement Modal(string title)
    {
        PauseClock();
        _discardHourDrafts?.Invoke();
        Root.Q("overlay")?.RemoveFromHierarchy();
        Root.Q(className: "page").SetEnabled(false);
        var overlay = Box("overlay");
        overlay.name = "overlay";
        var card = Box("modal");
        card.Add(Text(title, "modal-title"));
        overlay.Add(card);
        Root.Add(overlay);
        overlay.schedule.Execute(() => overlay.Q<Button>()?.Focus());
        return card;
    }

    private void CloseModal()
    {
        Root.Q("overlay")?.RemoveFromHierarchy();
        Root.Q(className: "page").SetEnabled(true);
        Root.Q<Button>("advance")?.Focus();
    }

    private void ConfirmWeek()
    {
        if (Session.IsShowingReport) return;
        var card = Modal($"第{Game.CurrentWeek}週　金曜 18:00　この予定でいい？");
        var details = new ScrollView();
        details.style.flexShrink = 1;
        card.Add(details);
        details.Add(Text($"おしごと {Game.AllocatedHours}h　／　おやすみ {Game.Employees.Sum(RestHours)}h\n今週のおしごとはここまで。確定すると、成果とつかれをふりかえるよ。", "modal-copy"));
        AddScheduleSummary(details);
        if (Game.CanReview) details.Add(Text(AiSummary(Game.PreviewAi()), "modal-copy"));
        var contract = Game.Contract;
        if (contract != null && contract.ReleasedWeek == 0 && Game.CurrentWeek >= contract.DueWeek)
            details.Add(Text($"{contract.Client} の納期はW{contract.DueWeek}です。未公開のまま進めると契約先の満足度が10下がります。", "warning"));
        foreach (var candidate in Game.Candidates.Where(c => Game.HiringOwner(c.Id) != null))
            details.Add(Text($"{candidate.Name}が来週からなかまになるよ！", "growth-note"));
        card.Add(ActionButton("この予定で週を確定する", "confirm-week", () =>
        {
            try
            {
                if (!Session.TryAdvanceWeek()) return;
            }
            catch (Exception ex) when (ex is InvalidOperationException || ex is OverflowException)
            {
                _message = "週を確定できませんでした。" + ex.Message;
                Render();
                return;
            }
            _view = OfficeView.Overview;
            _scroll = Vector2.zero;
            _celebrate = true;
            _message = Session.TrySave(AutoPath, out var error)
                ? $"第{Game.CurrentWeek - 1}週のふりかえりを自動保存したよ。"
                : "週は確定しましたが自動保存に失敗しました。手動保存をお試しください。" + error;
            Render();
        }, "primary"));
        card.Add(ActionButton("予定に戻る", "close-modal", CloseModal, "quiet"));
    }

    private void ShowReport(bool continueRequired)
    {
        var report = Game.LastWeekResult;
        if (report == null) return;
        var card = Modal($"第{report.Week}週のふりかえり");
        card.AddToClassList("report");
        var scroll = new ScrollView { name = "report-content" };
        DrawHighlights(scroll, report, continueRequired && _celebrate);
        _celebrate = false;
        scroll.Add(Text($"おしごと時間 {report.WorkedHours}h    →    進んだ量 {N(report.AppliedProgress)}h相当", "report-summary"));
        AddScheduleReport(scroll, report);
        if (continueRequired) scroll.Add(Text(_message, "small"));
        DrawProcessReport(scroll, report);
        DrawAiReport(scroll, report);
        DrawSalesReport(scroll, report);
        DrawChangeReport(scroll, report);
        DrawTechnologyReport(scroll, report);
        DrawRecruitmentReport(scroll, report);
        DrawOperationsReport(scroll, report);
        var p = report.Product;
        scroll.Add(Text($"技術的負債  {N(p.TechnicalDebtBefore)} → {N(p.TechnicalDebtAfter)}    ／    品質  {N(p.QualityBefore)} → {N(p.QualityAfter)}", "report-metrics"));
        scroll.Add(Text($"今週の変化の合計：負債 {Signed(p.RequestedTechnicalDebtChange)}、品質 {Signed(p.RequestedQualityChange)}\n上下限適用後の変化：負債 {Signed(p.AppliedTechnicalDebtChange)}、品質 {Signed(p.AppliedQualityChange)}", "small"));
        scroll.Add(Text("チームの様子", "section-title"));
        if (report.Employees.Any(e => e.Growth.Count > 0))
            scroll.Add(Text("おしごと1hごとに、使ったスキルに合計1 XP。新しいレベルは来週からだよ。", "small"));
        foreach (var employee in report.Employees)
        {
            scroll.Add(Text($"{employee.Name}  ·  おしごと {employee.WorkedHours}h  ·  つかれ {N(employee.FatigueBefore)} → {N(employee.FatigueAfter)}", "report-line"));
            scroll.Add(Text(Breakdown(employee.RegularWorkedHours, employee.OvertimeHours, employee.Schedule.LeaveHours), "small"));
            foreach (var gain in employee.Growth)
            {
                scroll.Add(Text(PrototypePresentation.GrowthLine(gain), "growth-note"));
                scroll.Add(Text(PrototypePresentation.GrowthSources(gain), "small"));
            }
        }
        if (report.Tasks.Count == 0 || report.Tasks.Any(t => t.Purpose != TaskPurpose.Interview && t.Purpose != TaskPurpose.Hiring))
            scroll.Add(Text("進んだおしごと", "section-title"));
        if (report.Tasks.Count == 0) scroll.Add(Text("今週はみんなでおやすみ。おしごとの進み具合・品質・負債は変わらないよ。", "report-line"));
        foreach (var task in report.Tasks)
        {
            if (task.Purpose == TaskPurpose.Interview || task.Purpose == TaskPurpose.Hiring) continue;
            string total = report.Change?.TaskId == task.TaskId && !report.Change.Known
                ? "未確定" : task.RequiredProgress.ToString();
            scroll.Add(Text($"{(task.CompletedThisWeek ? "[完了] " : "")}{task.Name}  ·  {N(task.ProgressBefore)} → {N(task.ProgressAfter)} / {total} h相当", "report-line"));
            foreach (var c in task.Contributions)
            {
                if (task.Purpose == TaskPurpose.Migration || task.Purpose == TaskPurpose.Monitoring || task.Purpose == TaskPurpose.Process)
                {
                    scroll.Add(Text($"  {c.EmployeeName}   おしごと {c.WorkedHours}h", "small"));
                    continue;
                }
                string tech = c.Technology.HasValue
                    ? $" × 構成{N(c.StackMultiplier)} × {PrototypePresentation.TechnologyName(c.Technology.Value)}習熟{N(c.PracticeMultiplier)}"
                    : "";
                if (c.AiMultiplier != 1m) tech += $" × AI{N(c.AiMultiplier)}";
                scroll.Add(Text($"  {c.EmployeeName}   {c.WorkedHours}h × スキル{N(c.SkillMultiplier)} × つかれ{N(c.FatigueMultiplier)} × 負債{N(c.DebtMultiplier)}{tech} = {N(c.CalculatedProgress)}h相当", "small"));
            }
            if (task.DiscardedProgress > 0)
                scroll.Add(Text($"  完成に必要な量を {N(task.DiscardedProgress)}h相当超えたよ。使った時間は戻らないよ。", "small"));
            if (task.CompletedThisWeek && task.Purpose != TaskPurpose.Migration && task.Purpose != TaskPurpose.Monitoring)
                scroll.Add(Text($"  完了効果：負債 {Signed(task.TechnicalDebtChange)} ／ 品質 {Signed(task.QualityChange)}", "small"));
        }
        card.Add(scroll);
        card.Add(ActionButton(continueRequired ? $"第{Game.CurrentWeek}週の予定へ →" : "予定に戻る", "continue", () =>
        {
            if (continueRequired) Session.ContinuePlanning();
            Render();
        }, "primary"));
    }

    private static string N(decimal value) => value.ToString("0.###");
    private static string Signed(decimal value) => value.ToString("+0.###;-0.###;0");
    private static string FailureText(PlanningFailure failure)
    {
        if (failure.IsReportOpen) return PrototypeSession.ReportOpenMessage;
        switch (failure.AllocationReason)
        {
            case AllocationFailure.ExceedsTechnicalWork: return "移行・監視の残り時間を超えているよ。ほかのなかまの予定も見てみよう。";
            case AllocationFailure.ProcessBlocked: return "今はまだ始められないよ。工程と影響調査を確認しよう。";
            case AllocationFailure.ExceedsProcessWork: return "会議・工程の残り時間を超えているよ。";
            case AllocationFailure.UnmetPrerequisite: return "先に終わらせるおしごとがあるよ。";
            case AllocationFailure.InvalidHours: return "時間は0以上の整数で入力してね。";
            case AllocationFailure.InsufficientHours: return "残り時間が足りないみたい。今週のおしごとを少し減らしてみよう。";
            case AllocationFailure.CompletedTask: return "このおしごとはもう終わっているよ。";
            default: return "この組み合わせでは始められないよ。なかまとおしごとを選び直してね。";
        }
    }
}
