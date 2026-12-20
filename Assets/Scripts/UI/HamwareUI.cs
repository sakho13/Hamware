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
        workspace.Add(DrawStudio());
        var planner = Box("planner");
        var tabs = Box("planner-tabs");
        int ready = Game.Features.Count(f => Game.CanRelease(f.Id, out _));
        tabs.Add(ActionButton("今週の仕事", "work-tab", () => SwitchTab(false), !_operations ? "primary" : "quiet"));
        tabs.Add(ActionButton(ready > 0 ? $"公開できる機能  {ready}件" : "公開・運用", "service-tab",
            () => SwitchTab(true), _operations ? "primary" : "quiet"));
        planner.Add(tabs);
        if (!Game.Process.IsFree) planner.Add(ProcessBar());
        var backlog = Box("backlog");
        var title = Text($"{Game.Employees[_selected].Name}の工数を配分", "section-title");
        title.name = "allocation-title";
        backlog.Add(title);
        if (Game.Process.IsFree) backlog.Add(Text("時間を選び、予測を見て「設定」で確定します。", "muted"));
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
            .OrderBy(t => t.Purpose == TaskPurpose.Process ? -1 : t.Purpose == TaskPurpose.Recovery ? 0 : t.Purpose == TaskPurpose.Answer ? 1 :
                t.Purpose == TaskPurpose.Contract || t.Id == Game.Change?.TaskId || t.Id == Game.Change?.PlanningId ? 2 : 3).ToList();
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
        planner.Add(backlog);
        var operations = Operations();
        planner.Add(operations);
        backlog.style.display = _operations ? DisplayStyle.None : DisplayStyle.Flex;
        operations.style.display = _operations ? DisplayStyle.Flex : DisplayStyle.None;
        workspace.Add(planner);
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
            row.Add(Text($"AI {Game.CurrentAi.Name}  ×{N(Game.CurrentAi.Speed)}　／　レビューは「AI方針」で設定", "growth-note"));
        var technology = Game.Stack.TechnologyFor(task);
        if (technology.HasValue)
        {
            int hours = employee.TechnologyHours(technology.Value);
            row.Add(Text($"{PrototypePresentation.TechnologyName(technology.Value)}   構成 ×{N(Game.Stack.RateFor(task))}   習熟 ×{N(TechnologyPractice.Rate(hours))}", "tech-note"));
        }
        if (task.UsesFixedHours)
            row.Add(Text($"実勤務で進行   ／   追加できる時間はあと {Game.RemainingFixedHours(task)}h", "tech-note"));
        var change = Game.Change;
        bool estimate = change?.TaskId == task.Id && !change.Known;
        if (change?.TaskId == task.Id) row.Add(Text(change.Name + "　" + EstimateLine(change), "growth-note"));
        if (change?.PlanningId == task.Id)
            row.Add(Text(change.NeedsSurvey ? "実装前に必須の影響調査です。" :
                change.Known ? "工数は確定済みです。" : "任意の調査です。完了すると必要量が確定します。", "growth-note"));
        row.Add(new ProgressBar
        {
            value = (float)(task.CompletedProgressHours / (estimate ? change.Estimate + change.Uncertainty : task.RequiredProgressHours) * 100m),
            title = estimate ? $"進捗 {N(task.CompletedProgressHours)} h相当（見積上限比）" :
                $"進捗 {N(task.CompletedProgressHours)} / {task.RequiredProgressHours} h相当"
        });
        var edit = Box("task-edit");
        var assigned = Game.Employees.Where(e => Game.GetAllocatedHours(e, task) > 0)
            .Select(e => $"{e.Name} {Game.GetAllocatedHours(e, task)}h");
        row.Add(Text(assigned.Any() ? "設定済み   " + string.Join("  /  ", assigned) : "担当なし", "small"));
        var input = new IntegerField { name = "hours-" + task.Id, value = Game.GetAllocatedHours(employee, task), isDelayed = false };
        input.AddToClassList("hours-input");
        input.tooltip = "選択した社員から割り当てる合計時間（0で取消）";
        edit.Add(ActionButton("−", "minus-" + task.Id, () => input.value = Math.Max(0, Math.Max(0, input.value) - 1), "step"));
        edit.Add(input);
        edit.Add(Text("h", "unit"));
        int max = employee.AvailableHours + Game.GetAllocatedHours(employee, task);
        if (task.UsesFixedHours) max = Math.Min(max, Game.RemainingFixedHours(task) + Game.GetAllocatedHours(employee, task));
        edit.Add(ActionButton("＋", "plus-" + task.Id, () => input.value = input.value >= max ? max : Math.Max(0, input.value) + 1, "step"));
        var forecast = Text("", "prediction");
        forecast.name = "forecast-" + task.Id;
        if (available)
        {
            var original = Game.Forecast(employee, task, Game.GetAllocatedHours(employee, task));
            int target = original.FinishHours ?? max;
            edit.Add(ActionButton(original.FinishHours.HasValue
                ? (original.Uncertain ? $"上限まで {target}h" : $"完了まで {target}h") : $"最大 {max}h",
                "suggest-" + task.Id, () => input.value = target, "suggest"));
            void Preview(int value)
            {
                var f = Game.Forecast(employee, task, value);
                forecast.text = ForecastText(f);
                forecast.EnableInClassList("can-finish", f != null && f.Progress >= f.High);
            }
            input.RegisterValueChangedCallback(evt => Preview(evt.newValue));
            forecast.text = ForecastText(original);
            forecast.EnableInClassList("can-finish", original.Progress >= original.High);
        }
        edit.Add(ActionButton("設定", "apply-" + task.Id, () => SetHours(task, input.value), "set-hours"));
        edit.Add(ActionButton("取消", "cancel-" + task.Id, () => SetHours(task, 0), "quiet"));
        edit.SetEnabled(available);
        row.Add(edit);
        if (available) row.Add(forecast);
        if (wait != null) row.Add(Text(wait, "warning"));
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
        if (Game.CanReview) card.Add(Text(AiSummary(Game.PreviewAi()), "modal-copy"));
        var contract = Game.Contract;
        if (contract != null && contract.ReleasedWeek == 0 && Game.CurrentWeek >= contract.DueWeek)
            card.Add(Text($"{contract.Client} の納期はW{contract.DueWeek}です。未公開のまま進めると契約先の満足度が10下がります。", "warning"));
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
            _operations = false;
            _scroll = Vector2.zero;
            _celebrate = true;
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
        DrawHighlights(scroll, report, continueRequired && _celebrate);
        _celebrate = false;
        scroll.Add(Text($"実勤務 {report.WorkedHours}h    →    反映した進捗 {N(report.AppliedProgress)}h相当", "report-summary"));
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
                if (task.Purpose == TaskPurpose.Migration || task.Purpose == TaskPurpose.Monitoring || task.Purpose == TaskPurpose.Process)
                {
                    scroll.Add(Text($"  {c.EmployeeName}   実勤務 {c.WorkedHours}h", "small"));
                    continue;
                }
                string tech = c.Technology.HasValue
                    ? $" × 構成{N(c.StackMultiplier)} × {PrototypePresentation.TechnologyName(c.Technology.Value)}習熟{N(c.PracticeMultiplier)}"
                    : "";
                if (c.AiMultiplier != 1m) tech += $" × AI{N(c.AiMultiplier)}";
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
            case AllocationFailure.ProcessBlocked: return "現在の工程では割り当てられません。工程と影響調査を確認してください。";
            case AllocationFailure.ExceedsProcessWork: return "会議・工程の残り時間を超えています。";
            case AllocationFailure.UnmetPrerequisite: return "前提となる仕事を先に完了してください。";
            case AllocationFailure.InvalidHours: return "時間は0以上の整数で入力してください。";
            case AllocationFailure.InsufficientHours: return "残り時間を超えています。他の割当を減らすか、入力時間を減らしてください。";
            case AllocationFailure.CompletedTask: return "完了済みのタスクには割り当てできません。";
            default: return "この社員またはタスクには割り当てできません。計画を確認してください。";
        }
    }
}
