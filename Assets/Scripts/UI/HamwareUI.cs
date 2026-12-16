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
        Root.Clear();
        var page = Box("page");
        Root.Add(page);
        if (_choosing)
        {
            DrawStart(page);
            return;
        }

        var header = Box("header");
        var brand = Box("brand");
        brand.Add(Text("HAMWARE", "logo"));
        brand.Add(Text($"{Game.Definition.Name}   ／   {(Game.Definition.IsBusiness ? "法人向け" : "個人向け")}   ·   シード {Game.Seed}", "muted"));
        header.Add(brand);
        header.Add(Text($"WEEK {Game.CurrentWeek:00}", "week"));
        header.Add(ActionButton("技術構成", "technology", OpenTechnology, "recruit-button"));
        header.Add(ActionButton("手動保存", "save", SaveManual));
        AddLoadButtons(header);
        header.Add(ActionButton("新規ゲーム", "restart", ConfirmRestart, "quiet"));
        page.Add(header);

        var metrics = Box("metrics");
        Metric(metrics, "今週の割当", $"{Game.AllocatedHours} / {Game.TotalWeeklyHours} h", $"残り {Game.AvailableHours}h は休養に");
        Metric(metrics, "技術的負債", N(Game.Product.TechnicalDebt), "低いほど、機能開発が進む");
        Metric(metrics, "品質", N(Game.Product.Quality), Game.Incidents.Active ? "本番障害が発生中" : "テストで障害の確率を下げる");
        Metric(metrics, Game.Definition.IsBusiness ? "法人顧客" : "利用者", $"{Game.Customers.Count:N0} {(Game.Definition.IsBusiness ? "社" : "人")}", $"公開した機能 {Game.Releases.Count} / {Game.Features.Count}");
        Metric(metrics, "満足度", N(Game.Customers.Satisfaction), $"未解決の問い合わせ {Game.Customers.Inquiries.Count(q => !q.Resolved)}件");
        page.Add(metrics);

        var workspace = Box("workspace");
        var team = new ScrollView { name = "team" };
        team.AddToClassList("team");
        team.Add(Text("今週のチーム", "section-title"));
        team.Add(Text("担当者を選択", "muted"));
        for (int i = 0; i < Game.Employees.Count; i++) AddEmployee(team, i);
        team.Add(Text(PrototypePresentation.RestHint(Game.Employees[_selected].WeeklyAvailableHours), "tip"));
        workspace.Add(team);
        if (_selected > 0)
        {
            var selectedCard = team.Q("employee-" + Game.Employees[_selected].Id);
            team.schedule.Execute(() => team.ScrollTo(selectedCard));
        }
        var backlog = Box("backlog");
        var title = Text($"{Game.Employees[_selected].Name}の工数を配分", "section-title");
        title.name = "allocation-title";
        backlog.Add(title);
        backlog.Add(Text("タスクごとに今週の合計時間を入力して「設定」。0hで取り消せます。", "muted"));
        var improvements = Box("actions");
        improvements.Add(ActionButton("＋ テストを追加", "add-testing", () => AddWork(TaskType.Testing)));
        improvements.Add(ActionButton("＋ 設計改善を追加", "add-architecture", () => AddWork(TaskType.Architecture)));
        improvements.Add(ActionButton($"採用  残り{Game.RemainingHireSlots}枠", "recruit", () =>
        {
            RememberTaskScroll();
            ShowRecruitment();
        }, "recruit-button"));
        backlog.Add(improvements);
        var scroll = new ScrollView { name = "tasks" };
        scroll.AddToClassList("tasks");
        var pending = Game.Tasks.Where(t => !t.IsCompleted)
            .OrderBy(t => t.Purpose == TaskPurpose.Recovery ? 0 : t.Purpose == TaskPurpose.Answer ? 1 :
                t.Id == Game.Change?.TaskId || t.Id == Game.Change?.PlanningId ? 2 : 3).ToList();
        foreach (var task in pending) AddTask(scroll, task);
        if (pending.Count == 0) scroll.Add(Text("今ある作業はすべて完了。機能を公開するか、新しい改善を追加しましょう。", "tip"));
        int done = Game.Tasks.Count - pending.Count;
        if (done > 0)
        {
            var completed = new Foldout { text = $"完了した仕事（{done}件）", value = false };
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
        workspace.Add(backlog);
        workspace.Add(Operations());
        page.Add(workspace);
        var footer = Box("footer");
        var status = Text(_message, "status");
        status.name = "status";
        footer.Add(status);
        var history = ActionButton("前週の結果", "history", () => ShowReport(false), "quiet");
        history.SetEnabled(Game.LastWeekResult != null);
        footer.Add(history);
        footer.Add(ActionButton("1週間進める →", "advance", ConfirmWeek, "primary"));
        page.Add(footer);
        if (Session.IsShowingReport) ShowReport(true);
    }

    private static void Metric(VisualElement parent, string title, string value, string hint)
    {
        var metric = Box("metric");
        metric.Add(Text(title, "muted"));
        metric.Add(Text(value, "metric-value"));
        metric.Add(Text(hint, "small"));
        parent.Add(metric);
    }

    private void AddEmployee(VisualElement team, int index)
    {
        var employee = Game.Employees[index];
        var card = ActionButton("", "employee-" + employee.Id, () => { RememberTaskScroll(); _selected = index; Render(); }, "employee-card");
        if (index == _selected) card.AddToClassList("selected");
        var top = Box("employee-top");
        int candidateIndex = Game.Candidates.ToList().FindIndex(c => c.EmployeeId == employee.Id);
        top.Add(Hamster(employee.Fatigue, candidateIndex < 0 ? index : candidateIndex + 2));
        var info = Box("employee-info");
        info.Add(Text(employee.Name, "employee-name"));
        info.Add(Text($"残り {employee.AvailableHours} / {employee.WeeklyAvailableHours} h", "employee-hours"));
        info.Add(Text(PrototypePresentation.FatigueMessage(employee.Fatigue), "muted"));
        top.Add(info);
        card.Add(top);
        card.Add(Text($"疲労  {N(employee.Fatigue)} / 100", "small"));
        card.Add(new ProgressBar { value = (float)employee.Fatigue, title = "" });
        card.Add(Text(PrototypePresentation.SkillSummary(employee), "skills"));
        string practice = PrototypePresentation.PracticeSummary(employee);
        if (practice.Length > 0) card.Add(Text("技術習熟\n" + practice, "practice"));
        var last = Game.LastWeekResult?.Employees.FirstOrDefault(e => e.EmployeeId == employee.Id);
        if (last != null && last.Growth.Count > 0)
        {
            var highlight = last.Growth.OrderByDescending(g => g.LeveledUp).ThenByDescending(g => g.Earned).First();
            card.Add(Text("前週  " + PrototypePresentation.GrowthLine(highlight), "growth-note"));
            card.Add(Text(PrototypePresentation.GrowthSources(highlight), "small"));
        }
        team.Add(card);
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
        var employee = Game.Employees[_selected];
        var row = Box("task-card");
        row.name = "row-" + task.Id;
        if (task.Purpose == TaskPurpose.Recovery) row.AddToClassList("urgent");
        var heading = Box("task-heading");
        heading.Add(Text(task.Name, "task-title"));
        heading.Add(Text(blockers.Count > 0 ? "前提待ち" : PrototypePresentation.Kind(task), "badge"));
        row.Add(heading);
        var technology = Game.Stack.TechnologyFor(task);
        if (technology.HasValue)
        {
            int hours = employee.TechnologyHours(technology.Value);
            row.Add(Text($"{PrototypePresentation.TechnologyName(technology.Value)}   構成 ×{N(Game.Stack.RateFor(task))}   習熟 ×{N(TechnologyPractice.Rate(hours))}", "tech-note"));
        }
        if (task.IsTechnicalWork)
            row.Add(Text($"実勤務で進行   ／   追加できる時間はあと {Game.RemainingTechnicalHours(task)}h", "tech-note"));
        var change = Game.Change;
        bool estimate = change?.TaskId == task.Id && !change.Known;
        if (change?.TaskId == task.Id) row.Add(Text(change.Name + "　" + EstimateLine(change), "growth-note"));
        if (change?.PlanningId == task.Id)
            row.Add(Text("任意の調査です。完了すると必要量が確定します。", "growth-note"));
        row.Add(new ProgressBar
        {
            value = (float)(task.CompletedProgressHours / (estimate ? change.Estimate + change.Uncertainty : task.RequiredProgressHours) * 100m),
            title = estimate ? $"進捗 {N(task.CompletedProgressHours)} h相当（見積上限比）" :
                $"進捗 {N(task.CompletedProgressHours)} / {task.RequiredProgressHours} h相当"
        });
        var edit = Box("task-edit");
        edit.Add(Text(string.Join("  /  ", Game.Employees.Select(e => $"{e.Name} {Game.GetAllocatedHours(e, task)}h")), "assignments"));
        var input = new IntegerField { name = "hours-" + task.Id, value = Game.GetAllocatedHours(employee, task), isDelayed = false };
        input.AddToClassList("hours-input");
        input.tooltip = "選択した社員から割り当てる合計時間（0で取消）";
        edit.Add(input);
        edit.Add(Text("h", "unit"));
        edit.Add(ActionButton("設定", "apply-" + task.Id, () => SetHours(task, input.value), "set-hours"));
        edit.Add(ActionButton("取消", "cancel-" + task.Id, () => SetHours(task, 0), "quiet"));
        edit.SetEnabled(blockers.Count == 0);
        row.Add(edit);
        row.Add(Text(blockers.Count > 0 ? "先に完了する仕事　" + string.Join("、", blockers.Select(b => b.Name)) :
            PrototypePresentation.Effect(task, Game.Customers), blockers.Count > 0 ? "warning" : "small"));
        parent.Add(row);
    }

    private void SetHours(DevelopmentTask task, int hours)
    {
        RememberTaskScroll();
        if (Session.TrySetHours(Game.Employees[_selected], task, hours, out var failure))
            _message = hours == 0 ? $"「{task.Name}」の割当を取り消しました。" : $"「{task.Name}」へ {hours}h を設定しました。週送り前は変更できます。";
        else _message = FailureText(failure);
        Render();
    }

    private VisualElement Modal(string title)
    {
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
        var card = Modal($"Week {Game.CurrentWeek} を確定しますか？");
        card.Add(Text($"割当 {Game.AllocatedHours}h ／ 未割当 {Game.AvailableHours}h\n未割当の時間は休養になります。確定後、この週の割当は変更できません。", "modal-copy"));
        foreach (var candidate in Game.Candidates.Where(c => Game.HiringOwner(c.Id) != null))
            card.Add(Text($"{candidate.Name} が翌週から加入します。", "growth-note"));
        card.Add(ActionButton("この計画で1週間進める", "confirm-week", () =>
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
            _scroll = Vector2.zero;
            _message = Session.TrySave(AutoPath, out var error)
                ? $"Week {Game.CurrentWeek - 1} の週報を自動保存しました。"
                : "週は確定しましたが自動保存に失敗しました。手動保存をお試しください。" + error;
            Render();
        }, "primary"));
        card.Add(ActionButton("計画に戻る", "close-modal", CloseModal, "quiet"));
    }

    private void ShowReport(bool continueRequired)
    {
        var report = Game.LastWeekResult;
        if (report == null) return;
        var card = Modal($"Week {report.Week} のふりかえり");
        card.AddToClassList("report");
        var scroll = new ScrollView { name = "report-content" };
        scroll.Add(Text($"実勤務 {report.WorkedHours}h    →    反映した進捗 {N(report.AppliedProgress)}h相当", "report-summary"));
        if (continueRequired) scroll.Add(Text(_message, "small"));
        DrawChangeReport(scroll, report);
        DrawTechnologyReport(scroll, report);
        DrawRecruitmentReport(scroll, report);
        DrawOperationsReport(scroll, report);
        var p = report.Product;
        scroll.Add(Text($"技術的負債  {N(p.TechnicalDebtBefore)} → {N(p.TechnicalDebtAfter)}    ／    品質  {N(p.QualityBefore)} → {N(p.QualityAfter)}", "report-metrics"));
        scroll.Add(Text($"完了効果の合計：負債 {Signed(p.RequestedTechnicalDebtChange)}、品質 {Signed(p.RequestedQualityChange)}\n上下限適用後の変化：負債 {Signed(p.AppliedTechnicalDebtChange)}、品質 {Signed(p.AppliedQualityChange)}", "small"));
        scroll.Add(Text("チームの様子", "section-title"));
        if (report.Employees.Any(e => e.Growth.Count > 0))
            scroll.Add(Text("実勤務1hで関連スキルに合計1 XP。新しいレベルは翌週から有効です。", "small"));
        foreach (var employee in report.Employees)
        {
            scroll.Add(Text($"{employee.Name}  ·  実勤務 {employee.WorkedHours}h  ·  疲労 {N(employee.FatigueBefore)} → {N(employee.FatigueAfter)}", "report-line"));
            foreach (var gain in employee.Growth)
            {
                scroll.Add(Text(PrototypePresentation.GrowthLine(gain), "growth-note"));
                scroll.Add(Text(PrototypePresentation.GrowthSources(gain), "small"));
            }
        }
        if (report.Tasks.Count == 0 || report.Tasks.Any(t => t.Purpose != TaskPurpose.Interview && t.Purpose != TaskPurpose.Hiring))
            scroll.Add(Text("進んだ仕事", "section-title"));
        if (report.Tasks.Count == 0) scroll.Add(Text("今週は休養。仕事の進捗・品質・負債は変わりません。", "report-line"));
        foreach (var task in report.Tasks)
        {
            if (task.Purpose == TaskPurpose.Interview || task.Purpose == TaskPurpose.Hiring) continue;
            string total = report.Change?.TaskId == task.TaskId && !report.Change.Known
                ? "未確定" : task.RequiredProgress.ToString();
            scroll.Add(Text($"{(task.CompletedThisWeek ? "[完了] " : "")}{task.Name}  ·  {N(task.ProgressBefore)} → {N(task.ProgressAfter)} / {total} h相当", "report-line"));
            foreach (var c in task.Contributions)
            {
                if (task.Purpose == TaskPurpose.Migration || task.Purpose == TaskPurpose.Monitoring)
                {
                    scroll.Add(Text($"  {c.EmployeeName}   実勤務 {c.WorkedHours}h", "small"));
                    continue;
                }
                string tech = c.Technology.HasValue
                    ? $" × 構成{N(c.StackMultiplier)} × {PrototypePresentation.TechnologyName(c.Technology.Value)}習熟{N(c.PracticeMultiplier)}"
                    : "";
                scroll.Add(Text($"  {c.EmployeeName}   {c.WorkedHours}h × スキル{N(c.SkillMultiplier)} × 疲労{N(c.FatigueMultiplier)} × 負債{N(c.DebtMultiplier)}{tech} = {N(c.CalculatedProgress)}h相当", "small"));
            }
            if (task.DiscardedProgress > 0)
                scroll.Add(Text($"  完了上限による余り {N(task.DiscardedProgress)}h相当（勤務時間は返却されません）", "small"));
            if (task.CompletedThisWeek && task.Purpose != TaskPurpose.Migration && task.Purpose != TaskPurpose.Monitoring)
                scroll.Add(Text($"  完了効果：負債 {Signed(task.TechnicalDebtChange)} ／ 品質 {Signed(task.QualityChange)}", "small"));
        }
        card.Add(scroll);
        card.Add(ActionButton(continueRequired ? $"Week {Game.CurrentWeek} の計画へ →" : "計画に戻る", "continue", () =>
        {
            if (continueRequired) Session.ContinuePlanning();
            Render();
        }, "primary"));
    }

    private static string N(decimal value) => value.ToString("0.###");
    private static string Signed(decimal value) => value.ToString("+0.###;-0.###;0");
    private static string FailureText(PlanningFailure failure)
    {
        if (failure.IsReportOpen) return "週報を確認し、次週の計画へ進んでください。";
        switch (failure.AllocationReason)
        {
            case AllocationFailure.ExceedsTechnicalWork: return "移行・監視の残り時間を超えています。他の担当者の割当も確認してください。";
            case AllocationFailure.UnmetPrerequisite: return "前提となる仕事を先に完了してください。";
            case AllocationFailure.InvalidHours: return "時間は0以上の整数で入力してください。";
            case AllocationFailure.InsufficientHours: return "残り時間を超えています。他の割当を減らすか、入力時間を減らしてください。";
            case AllocationFailure.CompletedTask: return "完了済みのタスクには割り当てできません。";
            default: return "この社員またはタスクには割り当てできません。計画を確認してください。";
        }
    }
}
