using System;
using System.Collections.Generic;
using System.Linq;

public partial class GameSimulation
{
    private readonly List<DevelopmentTask> _salesWork = new List<DevelopmentTask>();
    public IReadOnlyList<SalesDeal> Deals { get; private set; } = Array.Empty<SalesDeal>();
    public SalesDeal Contract => Deals.FirstOrDefault(d => d.AcceptedWeek > 0);
    public int ContractHireSlots => Contract?.ReleasedWeek > 0 && Contract.ReleasedWeek < CurrentWeek ? 1 : 0;

    private void InitializeSales()
    {
        var random = new WeekRandom(Seed ^ 0x53414C45u);
        var offers = new List<SalesDeal>();
        for (int i = 1; i <= 2; i++)
        {
            var deal = new SalesDeal(i == 2, Definition.IsBusiness, CampaignId(6, i), random);
            offers.Add(deal);
            _salesWork.Add(new DevelopmentTask(deal.SalesId, deal.Client + "への提案", deal.SalesHours,
                TaskType.Sales, TaskPurpose.Sales, deal.Id));
        }
        Deals = offers.AsReadOnly();
    }

    private void ReplaceDeal(SalesDeal next) =>
        Deals = Deals.Select(d => d.Id == next.Id ? next : d).ToList().AsReadOnly();

    public decimal SalesProgressThisWeek(string id) =>
        ProgressThisWeek(_salesWork.Find(t => t.SourceId == id));

    public int PlannedSalesHours(string id, Employee employee = null)
    {
        var task = _salesWork.Find(t => t.SourceId == id);
        if (task == null || !_allocations.TryGetValue(task, out var hours)) return 0;
        return employee == null ? hours.Values.Sum() : GetAllocatedHours(employee, task);
    }

    private string OfferBlocker(SalesDeal deal)
    {
        if (deal == null) return "案件が見つかりません。";
        if (Contract != null) return "受注できる契約は1件です。";
        if (deal.DeclinedWeek != 0) return "辞退済みの案件です。";
        return null;
    }

    public bool TrySetSalesHours(Employee employee, string id, int hours, out string reason)
    {
        var deal = Deals.FirstOrDefault(d => d.Id == id);
        reason = OfferBlocker(deal);
        if (reason != null) return false;
        if (!_employees.Contains(employee)) reason = "担当するなかまを選んでね。";
        else if (deal.Ready) reason = "提案が完了しています。受注か辞退を選んでください。";
        else if (hours < 0) reason = "営業時間は0以上で指定してください。";
        else if (!SetPendingCore(employee, _salesWork.Single(t => t.Id == deal.SalesId), hours, out _))
            reason = $"{employee.Name}の残り時間は{employee.AvailableHours}hだよ。";
        return reason == null;
    }

    public bool TryDeclineDeal(string id, out string reason)
    {
        var deal = Deals.FirstOrDefault(d => d.Id == id);
        reason = OfferBlocker(deal);
        if (reason != null) return false;
        if (PlannedSalesHours(id) > 0)
        {
            reason = _spent.Keys.Any(k => k.Task.Purpose == TaskPurpose.Sales && k.Task.SourceId == id)
                ? "今週はすでに営業したので、辞退は来週選べます。" : "この案件の営業予定を0hに戻してください。";
            return false;
        }
        ReplaceDeal(deal.Decline(CurrentWeek));
        return true;
    }

    public bool CanAcceptDeal(string id, out string reason)
    {
        var deal = Deals.FirstOrDefault(d => d.Id == id);
        reason = OfferBlocker(deal);
        if (reason != null) return false;
        if (!deal.Ready) reason = "提案を完了して週を確定してください。";
        else if (_spent.Keys.Any(k => k.Task.Purpose == TaskPurpose.Sales))
            reason = "今週はすでに営業したので、受注は来週選べます。";
        else if (Deals.Any(d => PlannedSalesHours(d.Id) > 0)) reason = "他の案件の営業予定を0hに戻してください。";
        else if (_features.Any(f => f.Id == id)) reason = "同じ機能が登録済みです。";
        return reason == null;
    }

    public bool TryAcceptDeal(string id, out string reason)
    {
        if (!CanAcceptDeal(id, out reason)) return false;
        var deal = Deals.Single(d => d.Id == id).Accept(CurrentWeek, NextId(), NextId(1));
        var core = new DevelopmentTask(deal.CoreId, deal.Requirement, deal.CoreHours,
            TaskType.BackendImplementation, TaskPurpose.Contract, id);
        var ux = new DevelopmentTask(deal.UxId, deal.Usability, deal.UxHours,
            TaskType.FrontendImplementation, TaskPurpose.Contract, id);
        var additions = new List<DevelopmentTask> { core, ux };
        ValidateNewTasks(additions);
        _tasks.AddRange(additions);
        _features.Add(deal.Target());
        // 2作業を1注文として記録し、同週の改善・移行との採番順を保存する。
        _improvements.Add(new ImprovementOrder(CurrentWeek, core));
        ReplaceDeal(deal);
        return true;
    }

    public bool TryAmendContract(ChangeDecision decision, out string reason)
    {
        var deal = Contract;
        reason = null;
        if (deal == null) reason = "受注済みの案件がありません。";
        else if (deal.ReleasedWeek > 0) reason = "公開済みの契約は変更できません。";
        else if (decision == ChangeDecision.Postpone)
        {
            if (deal.PostponedWeek > 0) reason = "延期は1回までです。";
            else if (CurrentWeek > deal.DueWeek) reason = "過ぎた納期は延期できません。";
        }
        else if (decision == ChangeDecision.Reduce)
        {
            if (deal.ReducedWeek > 0 || deal.UxDone) reason = "後回しにできる利用者向け作業がありません。";
        }
        else reason = "不明な契約変更です。";
        if (reason != null) return false;
        var next = deal.Amend(decision, CurrentWeek);
        _features[_features.FindIndex(f => f.Id == deal.Id)] = next.Target();
        ReplaceDeal(next);
        return true;
    }
}
