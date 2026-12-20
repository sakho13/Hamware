using System.Linq;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private string TechnologyStatus()
    {
        var migration = Game.Migration;
        var monitor = Game.MonitoringTask;
        string status = Game.Monitoring ? "API監視あり" : monitor == null ? "API監視なし" :
            $"監視導入中  {monitor.CompletedProgressHours:0}/{monitor.RequiredProgressHours}h";
        return migration == null ? status :
            $"{status}\n{migration.Name}中  {migration.CompletedProgressHours:0}/{migration.RequiredProgressHours}h";
    }

    private void OpenTechnology()
    {
        if (Session.IsShowingReport) return;
        RememberTaskScroll();
        var panel = Modal("技術構成と運用");
        panel.AddToClassList("tech-panel");
        var scroll = new ScrollView();
        scroll.Add(Text("画面はどちらも React。API・データベースの開発速度と、障害発生後の復旧速度を比べて選びます。", "muted"));
        var row = Box("candidate-row");
        foreach (var stack in TechnologyStack.All)
        {
            var card = Box("stack-card");
            bool current = Game.Stack == stack;
            if (current) card.AddToClassList("active-stack");
            card.Add(Text(current ? "現在の構成" : Game.Migration?.SourceId == stack.Id ? "移行先" : "構成候補", "tech-note"));
            card.Add(Text(stack.Name, "section-title"));
            card.Add(Text(stack == TechnologyStack.Sql ? "APIとDBを別々に習得。復旧と監視導入に有利。" :
                "APIとDBで習熟を共有。初期開発を進めやすい。", "small"));
            StackMetric(card, "API・DB 開発", $"×{N(stack.DevelopmentRate)}");
            StackMetric(card, "障害復旧", $"×{N(stack.RecoveryRate)}");
            StackMetric(card, "監視の導入", $"{stack.MonitoringHours}h");
            StackMetric(card, "この構成への移行", $"{stack.MigrationHours}h");
            if (current)
                card.Add(Text("利用中", "stack-current"));
            else if (Game.CurrentWeek == 1)
            {
                var choose = ActionButton("初期構成にする", "choose-" + stack.Id, () =>
                {
                    if (Session.TryChooseInitialStack(stack.Id, out _message))
                        _message = $"初期構成を React + {stack.Name} にしました。";
                    Render();
                }, "primary");
                choose.SetEnabled(Game.CanChooseInitialStack);
                card.Add(choose);
                if (!Game.CanChooseInitialStack) card.Add(Text("おしごとか監視の予定が入っているよ。第2週から移行できるよ。", "warning"));
            }
            else
            {
                var migration = ActionButton("移行作業を追加", "migrate-" + stack.Id, () =>
                {
                    bool ok = Session.TryMigrate(stack.Id, out _message);
                    ShowTechnicalWork(ok ? Game.Migration : null);
                }, "primary");
                migration.SetEnabled(Game.CanMigrate(stack.Id, out var reason));
                card.Add(migration);
                if (reason != null) card.Add(Text(reason, "muted"));
            }
            row.Add(card);
        }
        scroll.Add(row);
        var ops = Box("tech-ops");
        var summary = Box("employee-info");
        summary.Add(Text(TechnologyStatus(), "section-title"));
        summary.Add(Text("導入後は障害の詳しい原因が分かります。構成変更後も監視と公開機能は残ります。", "muted"));
        ops.Add(summary);
        if (!Game.Monitoring && Game.MonitoringTask == null)
            ops.Add(ActionButton($"監視導入を追加   {Game.Stack.MonitoringHours}h", "add-monitoring", () =>
            {
                bool ok = Session.TryAddMonitoring(out _message);
                ShowTechnicalWork(ok ? Game.MonitoringTask : null);
            }));
        scroll.Add(ops);
        scroll.Add(Text($"習熟はおしごと{TechnologyPractice.StepHours}hごとに＋5%（最大＋20%）。習熟・移行・監視は完了した週の翌週から有効です。", "small"));
        scroll.Add(Text("倍率と所要時間はゲーム内の設定です。実製品の性能や料金を示すものではありません。", "small"));
        panel.Add(scroll);
        panel.Add(ActionButton("予定に戻る", "close-technology", CloseModal, "quiet"));
    }

    private static void StackMetric(VisualElement parent, string label, string value)
    {
        var line = Box("skill-row");
        line.Add(Text(label, "assignments"));
        line.Add(Text(value, "stack-value"));
        parent.Add(line);
    }

    private void ShowTechnicalWork(DevelopmentTask added)
    {
        if (added != null) _operations = false;
        if (added != null) _message = $"「{added.Name}」を追加しました。みんなで合計{added.RequiredProgressHours}hの予定を入れてね。";
        Render();
        if (added == null) return;
        var list = Root.Q<ScrollView>("tasks");
        list.schedule.Execute(() => list.ScrollTo(list.Q("row-" + added.Id)));
    }

    private static void DrawTechnologyReport(VisualElement scroll, WeekResult report)
    {
        if (report.Stack == null) return;
        string status = report.NextStack != report.Stack ? $"   →   翌週から {report.NextStack.Name}" : "";
        string monitoring = report.Monitoring ? "監視中" : report.NextMonitoring ? "翌週から監視開始" : "監視なし";
        var line = Text($"React + {report.Stack.Name}{status}   ／   {monitoring}", "tech-note");
        line.name = "stack-result";
        scroll.Add(line);
        foreach (var t in report.Tasks.Where(t => t.Purpose == TaskPurpose.Migration || t.Purpose == TaskPurpose.Monitoring))
            scroll.Add(Text($"{t.Name}   {t.ProgressAfter:0}/{t.RequiredProgress}h" + (t.CompletedThisWeek ? "   完了" : "   作業中"), "small"));
        foreach (var employee in report.Employees)
            foreach (var p in employee.Practice)
                scroll.Add(Text($"{employee.Name}   {PrototypePresentation.TechnologyName(p.Technology)}   おしごと {p.WorkedHours}h   ／   習熟 {p.Before} → {p.After}h   翌週 ×{N(TechnologyPractice.Rate(p.After))}", "small"));
    }
}
