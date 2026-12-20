using System;
using System.Linq;

/// <summary>案件から契約後の利用状況までの読み取り専用スナップショット。週報とも共有する。</summary>
public sealed class SalesDeal
{
    public string Id { get; }
    public string Client { get; }
    public string Requirement { get; }
    public string Usability { get; }
    public int Companies { get; }
    public int Seats { get; }
    public uint DrawState { get; }
    public int SalesHours { get; }
    public int CoreHours { get; }
    public int UxHours { get; }
    public int LeadWeeks { get; }
    public int Benefit { get; }
    public Guid SalesId { get; }
    public Guid CoreId { get; private set; }
    public Guid UxId { get; private set; }
    public decimal Progress { get; private set; }
    public decimal CoreProgress { get; private set; }
    public decimal UxProgress { get; private set; }
    public bool Ready => Progress >= SalesHours;
    public bool UxDone => UxProgress >= UxHours;
    public int DeclinedWeek { get; private set; }
    public int AcceptedWeek { get; private set; }
    public int PostponedWeek { get; private set; }
    public int ReducedWeek { get; private set; }
    public int ReleasedWeek { get; private set; }
    public int DueWeek => AcceptedWeek == 0 ? 0 :
        AcceptedWeek + LeadWeeks + (PostponedWeek > 0 ? ChangeRequest.ExtensionWeeks : 0);
    public int ClientSatisfaction { get; private set; } = 75;
    public int UserSatisfaction { get; private set; } = 75;
    public int ActiveUsers { get; private set; }
    public int LostUsers { get; private set; }

    internal SalesDeal(bool large, bool business, Guid salesId, WeekRandom random)
    {
        SalesId = salesId;
        Id = large ? "partner-group" : "partner-pilot";
        Client = large ? "ひまわりグループ" : "こむぎ商店";
        Requirement = business ? (large ? "拠点別の一括請求" : "請求書の自動送信")
            : (large ? "グループ共通ポイント" : "レシート連携");
        Usability = large ? "スマホ向け明細" : "かんたん初期設定";
        Companies = large ? 3 : 1;
        Seats = (large ? 500 : 100) + 10 * (int)(random.Draw() * 5);
        SalesHours = (large ? 20 : 12) + 2 * (int)(random.Draw() * 3);
        DrawState = random.State;
        CoreHours = large ? 64 : 32;
        UxHours = large ? 24 : 16;
        LeadWeeks = large ? 3 : 2;
        Benefit = large ? 7 : 4;
    }

    private SalesDeal Copy() => (SalesDeal)MemberwiseClone();

    internal SalesDeal Decline(int week)
    {
        var next = Copy();
        next.DeclinedWeek = week;
        return next;
    }

    internal SalesDeal Accept(int week, Guid core, Guid ux)
    {
        var next = Copy();
        next.AcceptedWeek = week;
        next.CoreId = core;
        next.UxId = ux;
        return next;
    }

    internal SalesDeal Amend(ChangeDecision decision, int week)
    {
        var next = Copy();
        if (decision == ChangeDecision.Postpone)
        {
            next.PostponedWeek = week;
            next.ClientSatisfaction = Math.Max(0, ClientSatisfaction - 5);
        }
        else next.ReducedWeek = week;
        return next;
    }

    internal Feature Target() => new Feature(Id, Requirement, Benefit,
        ReducedWeek > 0 ? new[] { CoreId } : new[] { CoreId, UxId });

    public int ReleaseBenefit(int week) => Benefit - (PostponedWeek > 0 ? 1 : 0)
        - (ReducedWeek > 0 ? 1 : 0) - ((ReleasedWeek > 0 ? ReleasedWeek : week) > DueWeek ? 1 : 0);

    internal SalesDeal Publish(int week)
    {
        var next = Copy();
        next.ReleasedWeek = week;
        next.ActiveUsers = Seats;
        next.ClientSatisfaction = Math.Min(100, ClientSatisfaction + (week <= DueWeek ? 15 : 0));
        return next;
    }

    internal SalesDeal After(PreparedWeek work, int week)
    {
        decimal Updated(Guid id, decimal before) =>
            work.TaskResults.FirstOrDefault(t => t.TaskId == id)?.ProgressAfter ?? before;
        if (AcceptedWeek == 0)
        {
            var progress = Updated(SalesId, Progress);
            if (progress == Progress) return this;
            var offer = Copy();
            offer.Progress = progress;
            return offer;
        }

        var next = Copy();
        next.CoreProgress = Updated(CoreId, CoreProgress);
        next.UxProgress = Updated(UxId, UxProgress);
        if (ReleasedWeek == 0)
        {
            if (week >= DueWeek) next.ClientSatisfaction = Math.Max(0, ClientSatisfaction - 10);
            return next;
        }

        // 週初に利用可能だった画面で判定する。今週完成した改善は翌週から有効。
        next.UserSatisfaction = Math.Max(0, Math.Min(100, UserSatisfaction + (UxDone ? 5 : -15)));
        next.LostUsers = UxDone ? 0 : (int)decimal.Ceiling(ActiveUsers * 0.1m);
        next.ActiveUsers -= next.LostUsers;
        return next;
    }
}
