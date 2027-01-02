using System;

/// <summary>稼働中の構成1週分のゲーム内仮想価格（円）。表示用に丸めたグラフから再集計しない。</summary>
public sealed class InfrastructureCost
{
    public Deployment Deployment { get; }
    public long Ec2 { get; }
    public long Balancer { get; }
    public long Containers { get; }
    public long Rds { get; }
    public long DatabaseBoost { get; }
    public long Cache { get; }
    public long Monitoring { get; }
    public long Fixed => Ec2 + Balancer + Containers + Rds + DatabaseBoost + Cache + Monitoring;
    public int YenPerMillion { get; }
    public long ApiUsage { get; }
    public long DatabaseUsage { get; }
    public long Usage => ApiUsage + DatabaseUsage;
    public long Total => Fixed + Usage;
    public long FourWeeks => Total * InfrastructureBudget.WeeksPerMonth;

    internal InfrastructureCost(Deployment deployment, bool monitoring, (decimal Api, decimal Db) units)
    {
        Deployment = deployment;
        if (deployment.Platform == HostingPlatform.Ec2) Ec2 = 1000;
        if (deployment.Platform == HostingPlatform.Fargate)
        {
            Balancer = 500;
            Containers = 750 * deployment.ApiCount;
            Rds = 1250;
        }
        DatabaseBoost = deployment.DatabaseBoost ? 1000 : 0;
        Cache = deployment.Redis ? 750 : 0;
        Monitoring = monitoring ? 250 : 0;

        // API・DBとも100万単位で100円。Firebaseは基本料なし、従量単価2倍。
        // 合計を週に一度だけ四捨五入。内訳の1円差はDB側で調整する。
        YenPerMillion = deployment.Platform == HostingPlatform.Firebase ? 200 : 100;
        decimal unitPrice = YenPerMillion / 1000000m;
        long Yen(decimal amount) => (long)decimal.Round(amount * unitPrice, 0, MidpointRounding.AwayFromZero);
        ApiUsage = Yen(units.Api);
        DatabaseUsage = Yen(units.Api + units.Db) - ApiUsage;
    }
}

/// <summary>今月の確定額に今週の見込みと、現状を維持した残りの週を足す。移行案は含めない。</summary>
public sealed class InfrastructureBudget
{
    public const int WeeksPerMonth = 4;
    public const long Limit = 20000;
    public int Month { get; }
    public int WeekInMonth { get; }
    public int FirstBilledWeek { get; }
    public long Confirmed { get; }
    public long Remaining => Limit - Confirmed;
    public InfrastructureCost Running { get; }
    public InfrastructureCost ThisWeek { get; }
    public InfrastructureCost TypicalWeek { get; }
    public long Forecast => Confirmed + ThisWeek.Total + (WeeksPerMonth - WeekInMonth) * TypicalWeek.Total;
    public static bool Warning(long amount) => amount >= Limit * 8 / 10;

    internal InfrastructureBudget(GameSimulation game)
    {
        Month = (game.CurrentWeek - 1) / WeeksPerMonth + 1;
        WeekInMonth = (game.CurrentWeek - 1) % WeeksPerMonth + 1;
        FirstBilledWeek = Math.Max(game.BillingStartWeek, game.CurrentWeek - WeekInMonth + 1);
        for (int week = FirstBilledWeek; week < game.CurrentWeek; week++)
            Confirmed += game.History[week - 1].Infrastructure.Total;
        var current = game.CurrentDeployment;
        var metrics = game.MetricsFor(current);
        int completed = (int)game.ServiceMinute / ServiceMetrics.Interval * ServiceMetrics.Interval;
        Running = new InfrastructureCost(current, game.Monitoring, metrics.BillableUnits(completed));
        ThisWeek = new InfrastructureCost(current, game.Monitoring, metrics.BillableUnits(ServiceMetrics.End));
        TypicalWeek = new InfrastructureCost(current, game.Monitoring, metrics.FullWeekUnits());
    }
}

public partial class GameSimulation
{
    internal int BillingStartWeek { get; set; } = 1;

    /// <summary>今月の運用予算。今週分は週末の確定に成功するまで参考値。</summary>
    public InfrastructureBudget PreviewBudget() => new InfrastructureBudget(this);

    /// <summary>今公開済みの機能と利用規模で月曜朝から1週間運用した場合の試算。</summary>
    public InfrastructureCost EstimateInfrastructure(Deployment target, bool? monitoring = null) =>
        new InfrastructureCost(target, monitoring ?? Monitoring, MetricsFor(target).FullWeekUnits());
}
