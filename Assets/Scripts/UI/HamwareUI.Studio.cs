using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private StudioOffice _studio;
    private bool _operations;
    private bool _celebrate;

    private void SwitchTab(bool operations)
    {
        RememberTaskScroll();
        _operations = operations;
        Render();
    }

    private static string ForecastText(WorkForecast f)
    {
        if (f == null) return "割り当てられる時間を超えています。";
        var state = f.Progress >= f.High ? "完了見込み" :
            f.Uncertain ? $"残り {N(Math.Max(0, f.Low - f.Progress))}〜{N(f.High - f.Progress)}h相当" :
            $"残り {N(f.High - f.Progress)}h相当";
        return $"予測   {state}   ／   チーム進捗 ＋{N(f.Progress)}h相当（上限適用前）   ／   翌週疲労 {N(f.Fatigue)}";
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
        panel.Add(ActionButton("今の計画を保存", "save", SaveManual, "primary"));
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
            option.tooltip = mode == StudioMotion.Short ? "席にとどまり、週報の演出を短縮します。" :
                mode == StudioMotion.Off ? "姿勢を固定し、週報の演出を省略します。" : "散歩や休憩の様子も表示します。";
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
        RememberTaskScroll();
        _selected = index;
        _operations = false;
        Render();
    }

    private VisualElement DrawStudio()
    {
        var left = Box("studio-side");
        if (_studio == null)
        {
            _studio = new GameObject("Hamware Studio").AddComponent<StudioOffice>();
            _studio.Build();
        }
        var activities = StudioActivity.From(Game);
        _studio.Bind(Game, _selected, activities);
        var scene = Box("diorama");
        var stage = Box("stage");
        scene.Add(stage);
        var image = new Image { name = "studio-view", image = _studio.Image, scaleMode = ScaleMode.ScaleToFit };
        image.StretchToParentSize();
        stage.Add(image);
        for (int i = 0; i < Game.Employees.Count; i++)
        {
            int index = i;
            var hit = ActionButton("", "desk-" + index, () => Choose(index), "desk-hit");
            var person = Game.Employees[index];
            hit.tooltip = person.Name + " を選ぶ";
            stage.Add(hit);
            var pet = ActionButton("", "hamster-" + index, () => Choose(index), "desk-hit");
            pet.tooltip = hit.tooltip;
            stage.Add(pet);
            _studio.TrackSeat(i, hit, pet);
        }
        var phone = ActionButton("", "phone", ShowProduct, "phone-hit");
        phone.tooltip = "サービスを開く";
        stage.Add(phone);
        _studio.Track(image, phone);
        var caption = Box("scene-caption");
        caption.Add(ActionButton(Game.Definition.Name + "  ›", "product", ShowProduct, "product-link"));
        var c = Game.Change;
        if (Game.Incidents.Active)
            caption.Add(ActionButton("！ 本番障害   " + Game.Incidents.Source, "alert", () => FocusTask(Game.Incidents.TaskId), "incident-link"));
        if (c != null && c.ReleasedWeek == 0)
            caption.Add(ActionButton($"追加要望   第{c.DueWeek}週まで", "deadline", () => SwitchTab(true), "product-link"));
        else if (!Game.Incidents.Active)
            caption.Add(ActionButton($"公開済み   {Game.Releases.Count} / {Game.Features.Count}", "published", () => SwitchTab(true), "product-link"));
        scene.Add(caption);
        left.Add(scene);
        var line = Box("team-heading");
        line.Add(Text("今週のチーム", "section-title"));
        line.Add(Text($"{Game.AllocatedHours} / {Game.TotalWeeklyHours} h", "metric-value"));
        var selected = activities[_selected];
        var speech = Text(Game.Employees[_selected].Name + " 「" + selected.Reaction + "」", "reaction");
        speech.name = "reaction";
        if (selected.Tired) speech.AddToClassList("resting");
        else if (selected.Repairing) speech.AddToClassList("rescue");
        line.Add(speech);
        line.Add(ActionButton("社員の詳細", "profile", ShowProfile, "quiet"));
        left.Add(line);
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
            btn.Add(Text(e.Name + "   残 " + e.AvailableHours + "h", "staff-name"));
            btn.Add(Text(activity.Label + (activity.Tired ? "  眠い" : "") + $"  疲労 {N(e.Fatigue)}", "staff-state"));
            var track = Box("capacity");
            track.style.width = Length.Percent(88);
            var fill = Box("capacity-fill");
            fill.style.width = Length.Percent(100f * e.AvailableHours / e.WeeklyAvailableHours);
            track.Add(fill);
            btn.Add(track);
            btn.tooltip = jobs.Count > 0 ? string.Join("\n", jobs.Select(a => $"{a.TaskName}  {a.Hours}h")) : "未割当の時間は休養になります";
            row.Add(btn);
        }
        left.Add(row);
        return left;
    }

    private void FocusTask(Guid id)
    {
        _operations = false;
        Render();
        var list = Root.Q<ScrollView>("tasks");
        list.schedule.Execute(() => list.ScrollTo(list.Q("row-" + id)));
    }

    private void ShowProfile()
    {
        var e = Game.Employees[_selected];
        var card = Modal(e.Name + " の社員手帳");
        var list = new ScrollView();
        list.style.flexShrink = 1;
        list.Add(Text($"疲労 {N(e.Fatigue)}   ／   " + PrototypePresentation.FatigueMessage(e.Fatigue), "section-title"));
        list.Add(Text(PrototypePresentation.RestHint(e.WeeklyAvailableHours), "tip"));
        list.Add(Text("今週の担当", "section-title"));
        foreach (var a in Game.GetAllocations().Where(a => a.EmployeeId == e.Id))
            list.Add(Text($"{a.TaskName}    {a.Hours}h"));
        list.Add(Text($"休養    {e.AvailableHours}h", "small"));
        list.Add(Text("基本スキル", "section-title"));
        list.Add(Text(PrototypePresentation.SkillSummary(e), "skills"));
        var last = Game.LastWeekResult?.Employees.FirstOrDefault(x => x.EmployeeId == e.Id);
        if (last != null)
            foreach (var g in last.Growth.OrderByDescending(g => g.LeveledUp))
            {
                list.Add(Text("前週   " + PrototypePresentation.GrowthLine(g), "growth-note"));
                list.Add(Text(PrototypePresentation.GrowthSources(g), "small"));
            }
        var skills = PrototypePresentation.PracticeSummary(e);
        if (skills.Length > 0) list.Add(Text("技術習熟\n" + skills, "practice"));
        card.Add(list);
        card.Add(ActionButton("戻る", "close-modal", CloseModal, "primary"));
    }

    private void ShowProduct()
    {
        var modal = Modal(Game.Definition.Name + " のプレビュー");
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
        modal.Add(ActionButton("公開・運用を見る", "go-service", () => SwitchTab(true), "primary"));
        modal.Add(ActionButton("戻る", "close-modal", CloseModal, "quiet"));
    }

    private void ShowMilestones()
    {
        var all = StudioMilestone.From(Game);
        int count = all.Count(m => m.Earned);
        var card = Modal($"開発のあしあと     {count} / {all.Count}");
        card.AddToClassList("awards");
        var progress = Box("album-progress");
        foreach (var m in all)
            progress.Add(Box(m.Earned ? "earned-segment" : "locked-segment"));
        card.Add(progress);
        var list = new ScrollView { name = "album" };
        list.style.flexShrink = 1;
        VisualElement row = null;
        for (int i = 0; i < all.Count; i++)
        {
            if (i % 2 == 0)
            {
                row = Box("award-row");
                list.Add(row);
            }
            var m = all[i];
            var entry = Box("award");
            entry.name = "award-" + m.Id;
            if (m.Earned) entry.AddToClassList("earned");
            entry.Add(new StudioMedal(m));
            var copy = Box("award-body");
            var top = Box("award-header");
            top.Add(Text(m.Name, "award-title"));
            top.Add(Text(m.Earned ? $"第{m.Week}週" : "未達成", "award-date"));
            copy.Add(top);
            copy.Add(Text(m.Goal, "award-goal"));
            if (m.Earned) copy.Add(Text(m.Evidence, "award-evidence"));
            entry.Add(copy);
            row.Add(entry);
        }
        card.Add(list);
        card.Add(ActionButton("戻る", "close-modal", CloseModal, "primary"));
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
        foreach (var release in report.Releases)
            tile.Add(Text("公開！   " + release.Name, "recap-copy"));
        if (complete.Count > 0) tile.Add(Text(string.Join("、", complete.Select(t => t.Name)) + " が完了！", "recap-copy"));
        foreach (var e in report.Employees)
            foreach (var growth in e.Growth.Where(g => g.LeveledUp))
                tile.Add(Text($"{e.Name}   {growth.Type} が Lv{growth.LevelAfter} に成長！", "recap-copy"));
        if (report.Incidents.Started) tile.Add(Text("本番障害   " + report.Incidents.Source + "   次週に復旧できます。", "warning"));
        if (report.Incidents.Recovered) tile.Add(Text("復旧完了！   " + report.Incidents.Source, "recap-copy"));
        var hires = StudioMilestone.Hires(report).ToList();
        if (hires.Count > 0)
        {
            var names = hires.Select(h => Game.Candidates.Single(c => c.Id == h.SourceId).Name);
            tile.Add(Text($"第{report.Week + 1}週から{string.Join("・", names)}が加入！  開発室が{report.Employees.Count + hires.Count}席に拡張", "recap-copy"));
        }
        foreach (var m in StudioMilestone.From(Game).Where(m => m.Week == report.Week))
        {
            var stamp = Box("award-stamp");
            stamp.name = (firstView ? "unlock-" : "record-") + m.Id;
            stamp.Add(new StudioMedal(m));
            stamp.Add(Text((firstView ? "実績達成！   " : "この週の実績   ") + m.Name, "stamp"));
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
