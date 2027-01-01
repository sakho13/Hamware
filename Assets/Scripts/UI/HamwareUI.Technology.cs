using System.Linq;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private string TechnicalProgress(DevelopmentTask task) =>
        $"{task.CompletedProgressHours + Game.ProgressThisWeek(task):0}/{task.RequiredProgressHours}h";

    private string TechnologyStatus()
    {
        var monitor = Game.MonitoringTask;
        string status = Game.Monitoring ? "API監視あり" : monitor == null ? "API監視なし" :
            $"監視導入中  {TechnicalProgress(monitor)}";
        status = $"稼働中　{Game.Platform.Name}　／　{status}";
        return Game.Migration == null ? status :
            $"{status}\n移行先　{Game.MigrationTarget.Name}　{TechnicalProgress(Game.Migration)}";
    }

    private void OpenTechnology()
    {
        if (Session.IsShowingReport) return;
        RememberTaskScroll();
        var panel = Modal("技術構成と実行基盤");
        panel.AddToClassList("tech-panel");
        panel.AddToClassList("platform-panel");
        var scroll = new ScrollView();
        string hint = Game.CanChooseInitialStack ? "初期構成はどれも構築済み（0h）。おしごとを頼む前なら選び直せるよ。" :
            Game.CurrentWeek == 1 ? "予定が入ったので初期構成は決定。第2週から移行できるよ。" :
            Game.Migration != null ? "移行は一度に1件まで。完了した翌週にアプリと基盤が一緒に切り替わるよ。" :
            "移行には基盤の構築も含みます。完了した翌週に切り替わり、公開機能・習熟・監視は引き継ぎます。";
        scroll.Add(Text(hint, "platform-hint"));
        var row = Box("candidate-row");
        foreach (var platform in HostingPlatform.All) row.Add(PlatformCard(platform));
        scroll.Add(row);
        var ops = Box("tech-ops");
        var summary = Box("employee-info");
        var status = Text(TechnologyStatus(), "platform-status");
        status.name = "platform-status";
        summary.Add(status);
        summary.Add(Text("API監視を導入すると、障害の詳しい原因が分かるよ。", "muted"));
        ops.Add(summary);
        if (!Game.Monitoring && Game.MonitoringTask == null)
            ops.Add(ActionButton($"監視導入を追加   {Game.Stack.MonitoringHours}h", "add-monitoring", () =>
            {
                bool ok = Session.TryAddMonitoring(out _message);
                ShowTechnicalWork(ok ? Game.MonitoringTask : null);
            }));
        scroll.Add(ops);
        scroll.Add(Text($"画面はすべて React。技術ごとに{TechnologyPractice.StepHours}hで習熟＋5%（最大＋20%）。監視・習熟は完了した週の翌週から有効です。", "small"));
        scroll.Add(Text("工数・運用の手間・拡張性はゲーム内の目安です。実際のクラウドへの接続や課金はありません。", "small"));
        panel.Add(scroll);
        panel.Add(ActionButton("予定に戻る", "close-technology", CloseModal, "quiet"));
    }

    private VisualElement PlatformCard(HostingPlatform platform)
    {
        var stack = platform.Stack;
        var card = Box("stack-card");
        card.name = "platform-" + platform.Id;
        bool current = Game.Platform == platform;
        bool planned = Game.MigrationTarget == platform;
        if (current) card.AddToClassList("active-stack");
        if (planned) card.AddToClassList("planned-stack");
        var heading = Box("platform-heading");
        heading.Add(Text(platform == HostingPlatform.Firebase ? "Google" : "AWS", "platform-provider"));
        heading.Add(Text(current ? "稼働中" : planned ? "移行先" : "候補", "platform-badge"));
        card.Add(heading);
        card.Add(Text(platform.Name, "platform-title"));
        card.Add(Text(platform == HostingPlatform.Ec2 ? "APIとDBを1台にまとめる" :
            platform == HostingPlatform.Fargate ? "APIとDBを別々に増やせる" : "APIとDBで習熟を共有する", "platform-caption"));
        StackMetric(card, "アプリ", stack.Name);
        StackMetric(card, "運用の手間", platform.Operations);
        StackMetric(card, "拡張性", platform.Scalability);
        StackMetric(card, "API・DB 開発", $"×{N(stack.DevelopmentRate)}");
        StackMetric(card, "障害復旧", $"×{N(stack.RecoveryRate)}");
        StackMetric(card, "監視の導入", $"{stack.MonitoringHours}h");
        int hours = platform.MigrationHoursFrom(Game.Platform);
        StackMetric(card, Game.CurrentWeek == 1 ? "第2週以降の移行" : "構築込みの移行", current ? "不要" : $"{hours}h");
        // 既存2構成の操作名を保ち、同じ技術構成のFargateを別のボタンで選ぶ。
        string key = platform == HostingPlatform.Fargate ? platform.Id : stack.Id;
        if (current) card.Add(Text("利用中", "stack-current"));
        else if (Game.CurrentWeek == 1)
        {
            var choose = ActionButton("初期構成にする", "choose-" + key, () =>
            {
                if (Session.TryChoosePlatform(platform, out _message))
                    _message = $"実行基盤を {platform.Name} にしました。";
                Render();
            }, "primary");
            choose.SetEnabled(Game.CanChooseInitialStack);
            card.Add(choose);
        }
        else
        {
            var migrate = ActionButton(planned ? "移行中　" + TechnicalProgress(Game.Migration) : "移行作業を追加", "migrate-" + key, () =>
            {
                bool ok = Session.TryMigrateTo(platform, out _message);
                ShowTechnicalWork(ok ? Game.Migration : null);
            }, "primary");
            migrate.SetEnabled(Game.CanMigrate(stack.Id, platform.Id, out var reason));
            migrate.tooltip = reason;
            card.Add(migrate);
        }
        return card;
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
        if (added == null) { Render(); return; }
        _message = $"「{added.Name}」を追加しました。みんなで合計{added.RequiredProgressHours}hの予定を入れてね。";
        FocusTask(added.Id);
    }

    private static void DrawTechnologyReport(VisualElement scroll, WeekResult report)
    {
        if (report.Stack == null) return;
        string status = report.NextPlatform != report.Platform ?
            $"\n翌週から {report.NextStack.Name}　／　{report.NextPlatform.Name}" : "";
        string monitoring = report.Monitoring ? "監視中" : report.NextMonitoring ? "翌週から監視開始" : "監視なし";
        var line = Text($"React + {report.Stack.Name}　／　{report.Platform.Name}　／　{monitoring}{status}", "tech-note");
        line.name = "stack-result";
        scroll.Add(line);
        foreach (var t in report.Tasks.Where(t => t.Purpose == TaskPurpose.Migration || t.Purpose == TaskPurpose.Monitoring))
            scroll.Add(Text($"{t.Name}   {t.ProgressAfter:0}/{t.RequiredProgress}h" + (t.CompletedThisWeek ? "   完了" : "   作業中"), "small"));
        foreach (var employee in report.Employees)
            foreach (var p in employee.Practice)
                scroll.Add(Text($"{employee.Name}   {PrototypePresentation.TechnologyName(p.Technology)}   おしごと {p.WorkedHours}h   ／   習熟 {p.Before} → {p.After}h   翌週 ×{N(TechnologyPractice.Rate(p.After))}", "small"));
    }
}
