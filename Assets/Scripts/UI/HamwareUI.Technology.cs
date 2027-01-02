using System.Linq;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private string TechnicalProgress(DevelopmentTask task) =>
        $"{task.CompletedProgressHours + Game.ProgressThisWeek(task):0}/{task.RequiredProgressHours}h";

    private string TechnologyStatus()
    {
        var monitor = Game.MonitoringTask;
        string status = Game.Monitoring ? "API監視中" : monitor == null ? "API監視は未導入" :
            $"API監視を導入中  {TechnicalProgress(monitor)}";
        status = $"稼働中　{Game.CurrentDeployment.Name}{Game.CurrentDeployment.Upgrades}　／　{status}";
        return Game.Migration == null ? status :
            $"{status}\n移行先　{Game.PlannedDeployment.Name}{Game.PlannedDeployment.Upgrades}　{TechnicalProgress(Game.Migration)}";
    }

    private static VisualElement TechnologyLabel(TechnologyId technology)
    {
        var label = Box("tech-label");
        label.name = "tech-" + technology;
        label.Add(new TechnologyIcon(technology));
        label.Add(Text(PrototypePresentation.TechnologyName(technology), "tech-name"));
        return label;
    }

    private static VisualElement StackRoles(TechnologyStack stack)
    {
        var roles = Box("tech-roles");
        foreach (var (technology, role) in PrototypePresentation.StackRoles(stack))
        {
            var line = TechnologyLabel(technology);
            line.Add(Text(role, "tech-role"));
            roles.Add(line);
        }
        return roles;
    }

    private VisualElement PlatformStatus(string statusName)
    {
        var line = Box("tech-label");
        line.Add(TechnologyIcon.Monitoring());
        var status = Text(TechnologyStatus(), "platform-status");
        status.name = statusName;
        line.Add(status);
        return line;
    }

    private VisualElement PracticeTable()
    {
        var table = Box("practice-table");
        table.name = "practice-table";
        table.Add(Text("なかまの習熟", "practice-title"));
        var header = Box("practice-row");
        header.AddToClassList("practice-heading");
        header.Add(Text("なかま", "practice-person"));
        var technologies = (TechnologyId[])System.Enum.GetValues(typeof(TechnologyId));
        foreach (var technology in technologies)
        {
            var cell = TechnologyLabel(technology);
            cell.AddToClassList("practice-cell");
            header.Add(cell);
        }
        table.Add(header);
        foreach (var employee in Game.Employees)
        {
            var row = Box("practice-row");
            row.Add(Text(employee.Name, "practice-person"));
            foreach (var technology in technologies)
            {
                var cell = Text(PrototypePresentation.PracticeValue(employee, technology), "practice-cell");
                if (employee.TechnologyHours(technology) > 0) cell.AddToClassList("practiced");
                row.Add(cell);
            }
            table.Add(row);
        }
        table.Add(Text($"今週の習熟時間と倍率。技術ごとに{TechnologyPractice.StepHours}hで＋5%（最大＋20%）。今週のおしごとは翌週から反映されます。", "practice-help"));
        return table;
    }

    private void OpenTechnology()
    {
        if (Session.IsShowingReport) return;
        RememberTaskScroll();
        var panel = Modal("技術構成と実行基盤");
        panel.AddToClassList("tech-panel");
        panel.AddToClassList("platform-panel");
        panel.Add(ActionButton("構成図を開く", "open-architecture", () => OpenArchitecture(), "diagram-launch"));
        var scroll = new ScrollView { name = "technology-scroll" };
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
        summary.Add(PlatformStatus("platform-status"));
        summary.Add(Text("API監視は導入完了の翌週から、障害の詳しい原因が分かるよ。", "muted"));
        ops.Add(summary);
        if (!Game.Monitoring && Game.MonitoringTask == null)
            ops.Add(ActionButton($"監視導入を追加   {Game.Stack.MonitoringHours}h", "add-monitoring", () =>
            {
                CheckBudget(Game.EstimateInfrastructure(Game.CurrentDeployment, true), () =>
                {
                    bool ok = Session.TryAddMonitoring(out _message);
                    ShowTechnicalWork(ok ? Game.MonitoringTask : null);
                }, OpenTechnology);
            }));
        scroll.Add(ops);
        scroll.Add(PracticeTable());
        scroll.Add(Text("工数・運用の手間・拡張性はゲーム内の目安です。実際のクラウドへの接続や課金はありません。", "small"));
        panel.Add(scroll);
        panel.Add(ActionButton("予定に戻る", "close-technology", CloseModal, "quiet"));
    }

    private VisualElement PlatformCard(HostingPlatform platform)
    {
        var option = Game.MigrationTarget == platform && Game.Platform != platform
            ? Game.PlannedDeployment : Game.CurrentDeployment.OnPlatform(platform);
        var stack = option.Stack;
        var card = Box("stack-card");
        card.name = "platform-" + platform.Id;
        bool current = Game.Platform == platform;
        bool planned = Game.MigrationTarget == platform;
        if (current) card.AddToClassList("active-stack");
        if (planned && !current) card.AddToClassList("planned-stack");
        string badge = current ? (planned ? "稼働中・変更予定" : "稼働中") : planned ? "移行先" : "候補";
        var heading = Box("platform-heading");
        heading.Add(Text(platform == HostingPlatform.Firebase ? "Google" : "AWS", "platform-provider"));
        heading.Add(Text(badge, "platform-badge"));
        card.Add(heading);
        card.Add(Text(platform.Name, "platform-title"));
        card.Add(Text(platform == HostingPlatform.Ec2 ? "APIとDBを1台にまとめる" :
            platform == HostingPlatform.Fargate ? "APIとDBを別々に増やせる" : "APIとDBで習熟を共有する", "platform-caption"));
        card.Add(StackRoles(stack));
        if (option.Redis) card.Add(Text("Redis  ／  キャッシュ", "growth-note"));
        var monthly = Game.EstimateInfrastructure(planned ? Game.PlannedDeployment : option).FourWeeks;
        StackMetric(card, "月額試算（仮想）", Yen(monthly));
        StackMetric(card, "運用の手間", platform.Operations);
        StackMetric(card, "拡張性", platform.Scalability);
        StackMetric(card, "API・DB 開発", $"×{N(stack.DevelopmentRate)}");
        StackMetric(card, "障害復旧", $"×{N(stack.RecoveryRate)}");
        StackMetric(card, "API監視の導入", $"{stack.MonitoringHours}h", TechnologyIcon.Monitoring());
        int hours = Game.CurrentDeployment.EstimateTo(planned ? Game.PlannedDeployment : option).TotalHours;
        StackMetric(card, Game.CurrentWeek == 1 ? "第2週以降の移行" : "構築込みの移行", current && !planned ? "不要" : $"{hours}h");
        // 既存2構成の操作名を保ち、同じ技術構成のFargateを別のボタンで選ぶ。
        string key = platform == HostingPlatform.Fargate ? platform.Id : platform.Stack.Id;
        if (current) card.Add(Text(planned ? "変更中　" + TechnicalProgress(Game.Migration) : "利用中", "stack-current"));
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
            bool needsReview = Game.CurrentDeployment.Redis && !option.Redis ||
                Game.CurrentDeployment.ApiCount > option.ApiCount ||
                Game.CurrentDeployment.DatabaseBoost && !option.DatabaseBoost;
            string action = planned ? "移行中　" + TechnicalProgress(Game.Migration)
                : needsReview ? "変更内容を確認" : "移行作業を追加";
            var migrate = ActionButton(action, "migrate-" + key, () =>
            {
                if (needsReview)
                {
                    OpenArchitecture(option);
                    return;
                }
                CheckBudget(Game.EstimateInfrastructure(option), () =>
                {
                    bool ok = Session.TryMigrateTo(platform, out _message);
                    ShowTechnicalWork(ok ? Game.Migration : null);
                }, OpenTechnology);
            }, "primary");
            migrate.SetEnabled(Game.CanDeploy(option, out var reason));
            migrate.tooltip = reason;
            card.Add(migrate);
        }
        return card;
    }

    private static void StackMetric(VisualElement parent, string label, string value, TechnologyIcon icon = null)
    {
        var line = Box("skill-row");
        if (icon != null) line.Add(icon);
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

    private void DrawTechnologyReport(VisualElement scroll, WeekResult report)
    {
        if (report.Stack == null) return;
        string status = report.NextDeployment != report.CurrentDeployment ?
            $"\n翌週から {report.NextDeployment.Application}　／　{report.NextPlatform.Name}{report.NextDeployment.Upgrades}" : "";
        string monitoring = report.Monitoring ? "監視中" : report.NextMonitoring ? "翌週から監視開始" : "監視なし";
        var line = Text($"React + {report.CurrentDeployment.Application}　／　{report.Platform.Name}{report.CurrentDeployment.Upgrades}　／　{monitoring}{status}", "tech-note");
        if (report.Load != null)
        {
            var response = Text(WeeklyLoad(report), report.Load.Overloaded ? "warning" : "tech-note");
            response.name = "load-result";
            scroll.Add(response);
            if (report.Monitoring && report.Load.Metrics != null)
                scroll.Add(ActionButton("週のメトリクスを見る", "report-metrics",
                    () => OpenMetrics(null, () => ShowReport(Session.IsShowingReport, true), report), "quiet"));
        }
        line.name = "stack-result";
        scroll.Add(line);
        AddCostReport(scroll, report);
        foreach (var t in report.Tasks.Where(t => t.Purpose == TaskPurpose.Migration || t.Purpose == TaskPurpose.Monitoring))
            scroll.Add(Text($"{t.Name}   {t.ProgressAfter:0}/{t.RequiredProgress}h" + (t.CompletedThisWeek ? "   完了" : "   作業中"), "small"));
        foreach (var employee in report.Employees)
            foreach (var p in employee.Practice)
                scroll.Add(Text($"{employee.Name}   {PrototypePresentation.TechnologyName(p.Technology)}   おしごと {p.WorkedHours}h   ／   習熟 {p.Before} → {p.After}h   翌週 ×{N(TechnologyPractice.Rate(p.After))}", "small"));
    }
}
