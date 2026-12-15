using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private static string DeliveryHeading(DeliverySnapshot plan)
    {
        string status = plan.Status switch
        {
            DeliveryStatus.OnTime => "期限内に公開",
            DeliveryStatus.Late => "期限後に公開",
            DeliveryStatus.Overdue => "期限超過",
            _ => "進行中"
        };
        return $"W{plan.DueWeek} までに公開   ／   {status}\n{plan.Targets}";
    }

    private static string DeliveryDetail(DeliverySnapshot plan)
    {
        string estimate = $"調査 {plan.ResearchHours}h   ／   追加見積 {plan.EstimateLow}〜{plan.EstimateHigh}h相当";
        string change = plan.ActualHours.HasValue
            ? $"W{plan.ChangeWeek}  {plan.ChangeName}（確定 {plan.ActualHours}h相当）"
            : $"W{plan.ChangeWeek} に仕様確定。追加見積は残作業に含みません。";
        string decision = plan.Decision switch
        {
            DeliveryAction.Defer => $"\nW{plan.DecisionWeek} に納期を{GameSimulation.ExtensionWeeks}週間延期",
            DeliveryAction.Reduce => $"\nW{plan.DecisionWeek} に対象を縮小。外した機能も後で公開できます。",
            _ => ""
        };
        return $"{estimate}\n{change}\n対象機能の残作業  {N(plan.Remaining)}h相当{decision}";
    }

    private void DrawDelivery(ScrollView view)
    {
        var plan = Game.Delivery;
        var card = Box("feature");
        if (plan != null)
        {
            card.Add(Text(DeliveryHeading(plan), plan.Status == DeliveryStatus.Overdue ? "warning" : "feature-title"));
            card.Add(Text(plan.Decision == DeliveryAction.Reduce
                ? $"対象を縮小   ／   残り {N(plan.Remaining)}h相当"
                : plan.ActualHours.HasValue
                ? $"追加仕様 {plan.ActualHours}h相当   ／   残り {N(plan.Remaining)}h相当"
                : $"追加見積 {plan.EstimateLow}〜{plan.EstimateHigh}h相当   ／   W{plan.ChangeWeek} 確定", "small"));
        }
        card.Add(ActionButton(plan == null ? "見積と納期を設定" : "公開計画を確認", "delivery", () => OpenDelivery(), "primary"));
        view.Add(card);
    }

    private void OpenDelivery(string feedback = null)
    {
        if (Session.IsShowingReport) return;
        RememberTaskScroll();
        var panel = Modal("公開計画");
        panel.AddToClassList("tech-panel");
        var scroll = new ScrollView();
        panel.Add(scroll);
        var plan = Game.Delivery;
        if (plan == null)
        {
            scroll.Add(Text($"{Game.Features[0].Name} と {Game.Features[1].Name} を今週から{GameSimulation.DeliveryWeeks}週間で公開", "section-title"));
            scroll.Add(Text($"今週だけ仕様調査に最大{GameSimulation.ResearchLimit}h使えます。翌週に見積を更新し、3週目に {Game.Features[1].Name} の追加作業が確定します。それまではこの機能を公開できません。", "modal-copy"));
            scroll.Add(Text("設定は任意です。開始後は取り消せません。仕様確定後に一度だけ延期か対象の縮小ができます。", "muted"));
            var start = ActionButton("公開計画を始める", "delivery-start", () => PlanDelivery(DeliveryAction.Start), "primary");
            start.SetEnabled(Game.CanPlanDelivery(DeliveryAction.Start, out var reason));
            scroll.Add(start);
            if (reason != null) scroll.Add(Text(reason, "warning"));
        }
        else
        {
            scroll.Add(Text(DeliveryHeading(plan), "section-title"));
            scroll.Add(Text(DeliveryDetail(plan), "modal-copy"));
            if (plan.StartWeek == Game.CurrentWeek)
            {
                scroll.Add(Text($"今週の仕様調査   {Game.ResearchAllocated} / {GameSimulation.ResearchLimit}h", "section-title"));
                scroll.Add(Text("Planning の実勤務を合計4h・8h確保すると、翌週の見積幅が段階的に狭まります。0で取消。", "muted"));
                foreach (var employee in Game.Employees)
                {
                    var row = Box("actions");
                    row.Add(Text($"{employee.Name}   残り {employee.AvailableHours}h", "feature-title"));
                    var field = new IntegerField { name = "research-" + employee.Id, value = Game.ResearchAssigned(employee) };
                    field.AddToClassList("hours-input");
                    row.Add(field);
                    row.Add(ActionButton("調査時間を設定", "set-research-" + employee.Id, () =>
                    {
                        if (!Session.TrySetResearch(employee, field.value, out var error)) { OpenDelivery(error); return; }
                        Render();
                        OpenDelivery();
                    }));
                    scroll.Add(row);
                }
            }
            if (Game.CanPlanDelivery(DeliveryAction.Defer, out var reason))
            {
                scroll.Add(Text("変更は一度だけです。変更せず現行の計画を続けることもできます。", "muted"));
                scroll.Add(ActionButton($"納期を W{plan.DueWeek + GameSimulation.ExtensionWeeks} へ延期", "delivery-defer",
                    () => PlanDelivery(DeliveryAction.Defer)));
                scroll.Add(ActionButton($"対象を縮小  ·  {Game.Features[1].Name} を次回に回す", "delivery-reduce",
                    () => PlanDelivery(DeliveryAction.Reduce)));
            }
            else scroll.Add(Text(reason, "small"));
        }
        if (feedback != null)
        {
            var error = Text(feedback, "warning");
            error.name = "delivery-error";
            scroll.Add(error);
        }
        panel.Add(ActionButton("計画に戻る", "close-delivery", CloseModal, "quiet"));
    }

    private void PlanDelivery(DeliveryAction action)
    {
        if (!Session.TryPlanDelivery(action, out var error)) { OpenDelivery(error); return; }
        Render();
        OpenDelivery();
    }

    private static void DrawDeliveryReport(ScrollView view, DeliverySnapshot plan)
    {
        if (plan == null) return;
        var line = Text("次週の公開計画   ／   " + DeliveryHeading(plan) + "\n" + DeliveryDetail(plan),
            plan.Status == DeliveryStatus.Overdue ? "warning" : "report-line");
        line.name = "delivery-report";
        view.Add(line);
    }
}
