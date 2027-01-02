using System;
using System.Linq;

/// <summary>サービス内の相対的な処理量。実製品の性能値ではない。</summary>
public sealed class ResourceLoad
{
    public decimal Demand { get; }
    public int Capacity { get; }
    public decimal Percent => Demand * 100m / Capacity;
    public bool PoolFull { get; }
    public bool Overloaded => Demand >= Capacity || PoolFull;
    public decimal PeakMinute { get; }
    public decimal OverloadMinutes { get; }
    internal int CapacityPerNode { get; }
    public bool Warning => !Overloaded && Demand >= Capacity * .8m;
    public int OverloadWeeks { get; }

    internal ResourceLoad(decimal demand, int capacity, int? previousWeeks, int nodes = 1, bool poolFull = false, MetricPeak peak = null)
    {
        Demand = demand;
        Capacity = capacity;
        CapacityPerNode = capacity / nodes;
        PoolFull = peak?.PoolFull ?? poolFull;
        PeakMinute = peak?.Minute ?? 0;
        OverloadMinutes = peak?.OverloadMinutes ?? 0;
        bool qualifies = peak == null ? Overloaded : OverloadMinutes >= 60;
        OverloadWeeks = qualifies && previousWeeks.HasValue ? previousWeeks.Value + 1 : 0;
    }
}

/// <summary>週内の現在値・変更案・週報に共通の負荷。利用規模を固定して構成の差だけを比較する。</summary>
public sealed class ServiceLoad
{
    public ResourceLoad Api { get; }
    public ResourceLoad Database { get; }
    public int Users { get; }
    public int ContractUsers { get; }
    public int Features { get; }
    public ServiceMetrics Metrics { get; }
    internal int ReportingFeatures { get; }
    public bool Overloaded => Api.Overloaded || Database.Overloaded;
    public bool Warning => !Overloaded && (Api.Warning || Database.Warning);
    public bool Sustained => Api.OverloadWeeks >= 2 || Database.OverloadWeeks >= 2;
    public bool Recovered { get; }

    /// <summary>同じ箇所で週に計60分以上の過負荷が2週続くと満足度を2下げる。本番障害の減点を優先する。</summary>
    public int SatisfactionPenalty(bool incidentActive) => Sustained && !incidentActive ? 2 : 0;

    private ServiceLoad(ServiceLoad basis)
    {
        Users = basis.Users;
        ContractUsers = basis.ContractUsers;
        Features = basis.Features;
        ReportingFeatures = basis.ReportingFeatures;
    }

    internal ServiceLoad(ServiceLoad basis, MetricSample now) : this(basis)
    {
        Api = new ResourceLoad(now.ApiDemand, basis.Api.Capacity, null);
        Database = new ResourceLoad(now.DbDemand, basis.Database.Capacity, null, poolFull: now.PoolFull);
    }

    internal ServiceLoad(ServiceLoad basis, ServiceMetrics metrics, MetricPeak api, MetricPeak db,
        ServiceLoad previous) : this(basis)
    {
        Metrics = metrics;
        Api = new ResourceLoad(api.Demand, basis.Api.Capacity, previous?.Api.OverloadWeeks ?? 0, peak: api);
        Database = new ResourceLoad(db.Demand, basis.Database.Capacity, previous?.Database.OverloadWeeks ?? 0, peak: db);
        Recovered = previous?.Overloaded == true && !Overloaded;
    }

    internal ServiceLoad(Deployment deployment, int users, int contractUsers, int features,
        int reportingFeatures, ServiceLoad previous)
    {
        Users = users;
        ContractUsers = contractUsers;
        Features = features;
        ReportingFeatures = reportingFeatures;
        int traffic = features == 0 ? 0 : users + contractUsers;
        int extra = Math.Max(0, features - 1);
        bool ec2 = deployment.Platform == HostingPlatform.Ec2;
        bool ecs = deployment.Platform == HostingPlatform.Fargate;
        int apiCapacity = (ec2 ? 600 : ecs ? 800 : 700) * deployment.ApiCount;
        int dbCapacity = ec2 ? 480 : ecs ? 800 : 650;
        if (deployment.DatabaseBoost) dbCapacity = dbCapacity * 3 / 2;

        // 追加機能はAPIと読み取りを増やす。集計・監査ログは読み取りの比率が高い。
        decimal reads = traffic * (.6m + extra * .1m + reportingFeatures * .35m);
        decimal writes = traffic * .4m;
        if (deployment.Redis) reads *= .6m;
        decimal database = (reads + writes) * (deployment.Optimized ? .7m : 1m);
        Api = new ResourceLoad(traffic * (1m + extra * .1m), apiCapacity, previous?.Api.OverloadWeeks ?? 0, deployment.ApiCount);
        Database = new ResourceLoad(database, dbCapacity, previous?.Database.OverloadWeeks ?? 0);
        Recovered = previous?.Overloaded == true && !Overloaded;
    }
}

public partial class GameSimulation
{
    // 旧セーブの確定済みの週に新しい顧客減点を遡及しない。
    internal int LoadStartWeek { get; set; } = 1;

    /// <summary>現在時刻の瞬間負荷。週の累計とは区別する。</summary>
    public ServiceLoad ForecastLoad(Deployment deployment) => MetricsFor(deployment).Current(Clock);

    internal ServiceLoad WeeklyServiceLoad()
    {
        if (Definition == null || CurrentWeek < LoadStartWeek) return null;
        if (CurrentWeek >= MetricsStartWeek) return MetricsFor(CurrentDeployment).Summary(LastWeekResult?.Load);
        // v22確定週のみ、週末の一時点で算出していた旧判定を再現。
        var deployment = CurrentDeployment;
        int users = Customers.Count * (Definition?.IsBusiness == true ? 4 : 1);
        int contractUsers = Deals.Sum(d => d.ActiveUsers);
        int reports = Releases.Count(r => r.FeatureId == "chart" || r.FeatureId == "audit");
        return new ServiceLoad(deployment, users, contractUsers, Releases.Count, reports, LastWeekResult?.Load);
    }
}
