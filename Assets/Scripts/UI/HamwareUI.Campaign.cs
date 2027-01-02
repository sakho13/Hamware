using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

/// <summary>ゲームの選択・復元と、プロダクト公開後の運用画面。</summary>
public sealed partial class HamwareUI
{
    private bool _choosing;
    public string SaveDirectory { get; set; }
    private string ManualPath => Path.Combine(SaveDirectory, "hamware-manual.sav");
    private string AutoPath => Path.Combine(SaveDirectory, "hamware-auto.sav");

    private void DrawStart(VisualElement page)
    {
        page.AddToClassList("launch");
        var content = Box("launch-content");
        page.Add(content);
        var header = Box("header");
        header.Add(Text("HAMWARE", "logo"));
        content.Add(header);
        content.Add(Text("どんなサービスを育てますか？", "launch-title"));
        content.Add(Text("まずは2人で、今週のおしごとを決めよう。機能を公開したら、利用者の声や本番障害にも対応しよう！", "modal-copy"));
        var choices = Box("choices");
        var seed = SeedInput(1);
        var selected = ProcessSelector(content, DevelopmentProcess.Free);
        foreach (var definition in ProductCatalog.All)
        {
            bool business = definition.IsBusiness;
            bool inherited = definition.Id == ProductCatalog.InheritedId;
            var card = Box("choice-card");
            if (inherited) card.AddToClassList("inherited");
            var heading = Box("choice-heading");
            heading.Add(Hamster(0, inherited ? 2 : business ? 1 : 0));
            var name = Box("employee-info");
            name.Add(Text(inherited ? "挑戦   ／   負債 " + definition.InitialDebt : business ? "ToB   ／   法人向け" : "ToC   ／   個人向け", "muted"));
            name.Add(Text(definition.Name, "employee-name"));
            heading.Add(name);
            card.Add(heading);
            card.Add(Text(inherited
                ? "負債の多い家計簿アプリ。設計を直すか、機能を先に作るかを選びます。"
                : business
                ? "CSV取込、権限管理、監査ログを整備。各社からの具体的な要望に応えます。"
                : "日々の入力を手軽にして、家計の変化をグラフで表示。利用者が増えると質問も増えます。", "choice-copy"));
            card.Add(ActionButton("このサービスで始める →", "start-" + definition.Id,
                () => Begin(definition.Id, seed, selected()), "primary"));
            choices.Add(card);
        }
        content.Add(choices);
        var controls = Box("actions");
        controls.Add(seed);
        controls.Add(Text("同じシードと同じ操作で出来事を再現できます。", "muted"));
        content.Add(controls);
        var resume = Box("actions");
        resume.Add(Text("続きから", "section-title"));
        AddLoadButtons(resume);
        content.Add(resume);
        var status = Text(_message, "status");
        status.name = "status";
        content.Add(status);
    }

    private static TextField SeedInput(uint value)
    {
        var field = new TextField("シード") { name = "seed", value = value.ToString(), maxLength = 10 };
        field.AddToClassList("seed");
        return field;
    }

    private void ConfirmRestart()
    {
        var card = Modal("新しいゲームを始めますか？");
        card.Add(Text("保存していない変更は失われます。自動保存は次の週の確定時に上書きされます。", "modal-copy"));
        var selected = ProcessSelector(card, Game.Process.Method);
        var seed = SeedInput(Game.Seed);
        card.Add(seed);
        foreach (var definition in ProductCatalog.All)
        {
            bool current = definition.Id == Game.Definition.Id;
            card.Add(ActionButton(current ? definition.Name + " でやり直す" : definition.Name + " に切り替える",
                current ? "confirm-restart" : "switch-" + definition.Id, () => Begin(definition.Id, seed, selected()),
                current ? "primary" : null));
        }
        card.Add(ActionButton("今のゲームを続ける", "close-modal", CloseModal, "quiet"));
    }

    private void Begin(string productId, TextField seed, DevelopmentProcess method)
    {
        if (!uint.TryParse(seed.value, out var value) || value == 0)
        {
            _message = "シードは 1 ～ 4294967295 の整数で指定してください。";
            Render();
            return;
        }
        if (!Session.TryStart(productId, value, out _message, method))
        {
            Render();
            return;
        }
        EnterGame(Game.Process.IsFree ? "なかまを選んで、今週のおしごとを決めよう！ あいた時間はゆっくりおやすみ。" : NextStep(Game.Process.Phase));
    }

    private void EnterGame(string message)
    {
        _choosing = false;
        _selected = 0;
        _view = OfficeView.Overview;
        _celebrate = false;
        _afterBooking = null;
        _recheckRelease = null;
        _scroll = Vector2.zero;
        _message = message;
        Render();
    }

    private void AddLoadButtons(VisualElement parent)
    {
        parent.Add(ActionButton("手動保存から", "load", () => LoadSlot(false), "quiet"));
        parent.Add(ActionButton("自動保存から", "load-auto", () => LoadSlot(true), "quiet"));
    }

    private void LoadSlot(bool automatic)
    {
        string slot = automatic ? "自動保存" : "手動保存";
        void Load()
        {
            if (Session.TryLoad(automatic ? AutoPath : ManualPath, out var error))
                EnterGame(slot + "から再開しました。");
            else
            {
                _message = slot + "から" + error;
                Render();
            }
        }
        if (_choosing) { Load(); return; }
        var card = Modal(slot + "から再開しますか？");
        card.Add(Text("現在の未保存の変更は失われます。", "modal-copy"));
        card.Add(ActionButton("読み込む", "confirm-load", Load, "primary"));
        card.Add(ActionButton("予定に戻る", "close-modal", CloseModal, "quiet"));
    }

    private void SaveManual()
    {
        void Save()
        {
            RememberTaskScroll();
            _message = Session.TrySave(ManualPath, out var error)
                ? $"第{Game.CurrentWeek}週の予定を手動保存したよ。"
                : error;
            if (Game.DecisionPending) ShowDecision(_message);
            else Render();
        }
        if (!File.Exists(ManualPath)) { Save(); return; }
        var card = Modal("前回の手動保存を上書きしますか？");
        card.Add(ActionButton("上書きする", "confirm-save", Save, "primary"));
        card.Add(ActionButton("戻る", "close-modal", () =>
        {
            if (Game.DecisionPending) ShowDecision();
            else CloseModal();
        }, "quiet"));
    }

    private void RememberTaskScroll()
    {
        if (_view == OfficeView.Work) _scroll = Root.Q<ScrollView>("tasks").scrollOffset;
    }

    private void AddWork(TaskType type)
    {
        if (Session.TryAddImprovement(type, out _message))
        {
            var added = Game.Tasks.Last(t => t.Purpose == TaskPurpose.Improvement && t.Type == type);
            _message = "「" + added.Name + "」を追加しました。";
            Render();
            var list = Root.Q<ScrollView>("tasks");
            list.schedule.Execute(() => list.ScrollTo(list.Q("row-" + added.Id)));
        }
        else Render();
    }

    private ScrollView Operations()
    {
        var view = new ScrollView { name = "operations" };
        view.AddToClassList("operations");
        view.Add(Text($"サービスの状況　{ProductionLabel}", "section-title"));
        var budget = ActionButton("", "service-budget", OpenBudget, "cost-launch");
        RefreshBudget(budget);
        view.Add(budget);
        view.Add(ActionButton("リリース履歴", "service-history", () => ShowReleaseHistory(CloseModal), "quiet"));
        view.Add(Text(PrototypePresentation.Incident(Game.Incidents, Game.Releases.Count != 0, Game.Monitoring),
            Game.Incidents.Active ? "warning" : "muted"));
        view.Add(StackRoles(Game.Stack));
        view.Add(PlatformStatus("service-platform-status"));
        var response = Text("");
        response.name = "service-load";
        RefreshServiceLoad(response);
        view.Add(response);
        if (Game.Monitoring)
            view.Add(ActionButton("メトリクスを見る", "service-metrics", () => OpenMetrics(), "quiet"));
        DrawChange(view);
        view.Add(Text("機能の公開", "section-title"));
        foreach (var feature in Game.Features)
        {
            var published = Game.Releases.FirstOrDefault(r => r.FeatureId == feature.Id);
            var card = Box("feature");
            card.Add(Text(feature.Name, "feature-title"));
            if (published != null)
                card.Add(Text($"第{published.Week}週に公開済み　{PrototypePresentation.VersionLabel(published)}", "small"));
            else
            {
                bool ready = Game.CanRelease(feature.Id, out var reason);
                card.Add(Text(ready ? "必要な作業が完了しました。" : reason, "small"));
                var button = ActionButton("公開内容を確認", "release-" + feature.Id, () =>
                {
                    RememberTaskScroll();
                    ConfirmRelease(new[] { feature.Id }, CloseModal, Render);
                }, "primary");
                button.SetEnabled(ready);
                card.Add(button);
            }
            view.Add(card);
        }
        view.Add(Text("顧客からの声", "section-title"));
        DrawCustomers(view, Game.Customers);
        return view;
    }

    private static void DrawCustomers(VisualElement view, CustomerState customers)
    {
        view.Add(Text(customers.Summary, "muted"));
        foreach (var inquiry in customers.Inquiries)
            view.Add(Text(PrototypePresentation.InquiryLine(inquiry), "small"));
    }

    private void DrawOperationsReport(ScrollView view, WeekResult report)
    {
        view.Add(Text("今週の公開と次週の運用", "section-title"));
        view.Add(Text(report.Releases.Count == 0 ? "新たな公開はありません。" :
            "公開した機能　" + string.Join("、", report.Releases.Select(r => r.Name)), "report-line"));
        var releases = Game.Releases.Where(r => r.Week <= report.Week).ToList();
        if (releases.Count > 0)
            view.Add(Text("公開履歴　" + string.Join("　／　", releases.Select(r => $"W{r.Week} {r.Name}")), "small"));
        view.Add(Text(PrototypePresentation.Incident(report.Incidents, releases.Count > 0, report.Monitoring),
            report.Incidents.Active ? "warning" : "report-line"));
        var state = report.Customers;
        view.Add(Text($"{(Game.Definition.IsBusiness ? "法人顧客" : "利用者")} {state.Count:N0}  ／  満足度 {N(state.Satisfaction)}", "report-line"));
        DrawCustomers(view, state);
        view.Add(Text("次週の公開候補と前提作業", "section-title"));
        // 前週の再表示では今週すでに公開した機能も当時の公開候補として扱う。
        foreach (var feature in Game.Features.Where(f => releases.All(r => r.FeatureId != f.Id)))
        {
            if (feature.Id == Game.Contract?.Id)
            {
                var deal = report.Deals.SingleOrDefault(d => d.AcceptedWeek > 0);
                if (deal != null)
                {
                    bool complete = deal.CoreProgress >= deal.CoreHours && (deal.ReducedWeek > 0 || deal.UxDone);
                    bool approved = report.NextProcess.IsFree || report.NextProcess.Approved.Contains(feature.Id);
                    view.Add(Text(deal.Requirement + "　／　" + (!complete ? "開発中" : approved ? "公開可能" : "工程待ち"), "small"));
                }
                continue;
            }
            bool publishedLater = Game.Releases.Any(r => r.FeatureId == feature.Id);
            var ready = Game.CanRelease(feature.Id, out var reason);
            string name = report.Change?.FeatureId == feature.Id ? report.Change.Name : feature.Name;
            view.Add(Text(name + "　／　" + (publishedLater || ready ? "公開可能" : reason), "small"));
        }
        if (releases.Count == Game.Features.Count) view.Add(Text("全機能を公開済みです。", "small"));
        foreach (var task in Game.Tasks.Where(t => !t.IsCompleted && t.Purpose == TaskPurpose.Standard))
        {
            var blockers = Game.GetBlockers(task);
            if (blockers.Count > 0)
                view.Add(Text($"「{task.Name}」の前に、これを終わらせよう" + string.Join("、", blockers.Select(b => b.Name)), "small"));
        }
        view.Add(Text("プロダクトの変化", "section-title"));
    }
}
