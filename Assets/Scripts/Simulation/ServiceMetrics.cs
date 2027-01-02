using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>ゲーム内の5分枠の指標。枠内の公開時はそこで分け、件数は実際の区間長で計算する。</summary>
public readonly struct MetricSample
{
    // 月曜0時からの分数。夜間を飛ばすオフィスの時計とは別に扱う。
    public decimal Minute { get; }
    public decimal Minutes { get; }
    public decimal ApiDemand { get; }
    public decimal DbDemand { get; }
    public decimal ApiPercent { get; }
    public decimal DbPercent { get; }
    public decimal ApiCpu { get; }
    public decimal DbCpu { get; }
    public int ApiFreeMb { get; }
    public int DbFreeMb { get; }
    public int Connections { get; }
    public int ConnectionLimit { get; }
    public bool PoolFull => Connections == ConnectionLimit;
    public decimal RequestsPerSecond { get; }
    public long Requests => (long)decimal.Round(RequestsPerSecond * Minutes * 60m);
    public int P95Ms { get; }
    public decimal ErrorPercent { get; }

    // 表示枠内に公開があれば件数と平均req/sを統合し、リソースは区間末の状態を示す。
    internal MetricSample(MetricSample start, MetricSample end)
    {
        this = end;
        Minute = start.Minute;
        Minutes = start.Minutes + end.Minutes;
        RequestsPerSecond = (start.RequestsPerSecond * start.Minutes + end.RequestsPerSecond * end.Minutes) / Minutes;
    }

    internal MetricSample(ServiceLoad basis, decimal minute, decimal minutes, decimal factor, bool incident)
    {
        Minute = minute;
        Minutes = minutes;
        ApiDemand = basis.Api.Demand * factor;
        DbDemand = basis.Database.Demand * factor;
        ApiPercent = ApiDemand * 100m / basis.Api.Capacity;
        DbPercent = DbDemand * 100m / basis.Database.Capacity;
        // 集計・監査は接続の占有時間が長い。同じ処理量でもCPUより先に接続枠を使い切る。
        ConnectionLimit = basis.Database.Capacity / 10;
        decimal connections = DbDemand * (basis.ReportingFeatures > 0 ? .14m : .08m);
        Connections = (int)Math.Min(ConnectionLimit, decimal.Floor(connections));
        ApiCpu = Math.Min(100m, ApiPercent * .92m);
        DbCpu = Math.Min(100m, DbPercent * .9m);
        ApiFreeMb = (int)Math.Max(0, basis.Api.CapacityPerNode * 2 - ApiPercent * 9);
        DbFreeMb = (int)Math.Max(0, basis.Database.Capacity * 4 - DbDemand * 2 - Connections * 12);
        RequestsPerSecond = ApiDemand / 12m;
        decimal pressure = Math.Max(ApiPercent, Math.Max(DbPercent, connections * 100m / ConnectionLimit));
        decimal queue = Math.Max(0, pressure - 80);
        P95Ms = ApiDemand == 0 ? 0 : (int)Math.Min(30000, 55 + pressure + queue * queue * .65m + (incident ? 350 : 0));
        ErrorPercent = ApiDemand == 0 ? 0 : Math.Min(100m, Math.Max(0, pressure - 100) * .3m +
            (Connections == ConnectionLimit ? 2 : 0) + (incident ? 8 : 0));
    }
}

/// <summary>週初の条件と公開ごとの負荷だけを保持し、必要な期間の指標を乱数なしで再現する。</summary>
public sealed class ServiceMetrics
{
    public const int Start = 9 * 60;
    public const int End = 4 * 1440 + 18 * 60;
    public const int Interval = 5;
    private readonly List<(decimal From, ServiceLoad Load)> _changes = new List<(decimal, ServiceLoad)>();
    private readonly bool _business;
    private readonly bool _incident;

    internal static decimal Time(WeekClock clock) =>
        clock.Day * 1440 + clock.Hour * 60 + clock.Minute +
        clock.Position % TimeSpan.TicksPerSecond / (decimal)TimeSpan.TicksPerSecond;

    internal ServiceMetrics(GameSimulation game, Deployment deployment)
    {
        _business = game.Definition?.IsBusiness == true;
        _incident = game.Incidents.Active;
        int users = game.Customers.Count * (_business ? 4 : 1);
        int contracts = 0, features = 0, reports = 0;
        ServiceLoad Basis() => new ServiceLoad(deployment, users, contracts, features, reports, null);
        _changes.Add((Start, Basis()));
        foreach (var group in game.Releases.GroupBy(r => r.Week < game.CurrentWeek || !r.PublishedAt.HasValue
            ? Start : Time(r.PublishedAt.Value)).OrderBy(g => g.Key))
        {
            foreach (var release in group)
            {
                features++;
                if (release.FeatureId == "chart" || release.FeatureId == "audit") reports++;
                contracts += game.Deals.FirstOrDefault(d => d.Id == release.FeatureId)?.ActiveUsers ?? 0;
            }
            if (group.Key == Start) _changes.Clear();
            _changes.Add((group.Key, Basis()));
        }
    }

    // 時刻ごとの相対アクセス量。昼休み・夜間もサービスは止めない。
    private static readonly int[] Household = { 32, 22, 14, 10, 10, 16, 35, 67, 88, 100, 79, 83, 112, 96, 74, 72, 86, 111, 112, 109, 103, 88, 70, 47 };
    private static readonly int[] Business = { 6, 5, 4, 4, 5, 6, 10, 20, 53, 119, 128, 105, 51, 93, 109, 104, 112, 126, 78, 47, 28, 19, 13, 9 };

    // 時間帯係数の累計。5分ごとの画面更新や長いセーブの再生で全サンプルの生成を繰り返さない。
    private static readonly decimal[] HouseholdMinutes = CumulativeMinutes(false);
    private static readonly decimal[] BusinessMinutes = CumulativeMinutes(true);

    private static decimal[] CumulativeMinutes(bool business)
    {
        var totals = new decimal[(End - Start) / Interval + 1];
        for (int i = 1; i < totals.Length; i++)
            totals[i] = totals[i - 1] + Interval * Factor(Start + (i - 1) * Interval, business);
        return totals;
    }

    private decimal WeightedMinutes(decimal minute)
    {
        int i = (int)(minute - Start) / Interval;
        return (_business ? BusinessMinutes : HouseholdMinutes)[i] + minute % Interval * Factor(minute, _business);
    }

    // 1処理量は毎秒1/12件。公開が重なった場合も各区間の開始時に有効だった条件だけを使う。
    internal (decimal Api, decimal Db) BillableUnits(int until)
    {
        if (until < Start || until > End) throw new ArgumentOutOfRangeException(nameof(until));
        decimal api = 0, db = 0;
        for (int i = 0; i < _changes.Count && _changes[i].From < until; i++)
        {
            var (from, load) = _changes[i];
            decimal to = i + 1 < _changes.Count ? Math.Min(until, _changes[i + 1].From) : until;
            decimal units = (WeightedMinutes(to) - WeightedMinutes(from)) * 60m / 12m;
            api += load.Api.Demand * units;
            db += load.Database.Demand * units;
        }
        return (api, db);
    }

    internal (decimal Api, decimal Db) FullWeekUnits()
    {
        var basis = _changes[_changes.Count - 1].Load;
        decimal units = WeightedMinutes(End) * 60m / 12m;
        return (basis.Api.Demand * units, basis.Database.Demand * units);
    }

    private static decimal Factor(decimal minute, bool business)
    {
        int index = (int)(minute / Interval);
        int hour = index / 12 % 24;
        var levels = business ? Business : Household;
        int step = index % 12;
        int level = levels[hour] * (12 - step) + levels[(hour + 1) % 24] * step;
        // 小さな波も速度や再描画に依存させない。毎正時は基準値に一致する。
        return (level + (step == 0 ? 0 : ((index * 17 + index / 288 * 2) % 9 - 4) * 6)) / 1200m;
    }

    internal ServiceLoad Current(WeekClock clock)
    {
        var basis = _changes[_changes.Count - 1].Load;
        decimal now = Time(clock);
        return new ServiceLoad(basis, new MetricSample(basis, now, 0, Factor(now, _business), _incident));
    }

    /// <summary>月曜0時起算の指定区間 [from, until) を再現する。未来の公開予約は含まない。</summary>
    public IEnumerable<MetricSample> Samples(decimal from, decimal until)
    {
        if (from < Start || from > until || until > End) throw new ArgumentOutOfRangeException();
        int i = 0;
        for (decimal at = from; at < until;)
        {
            while (i + 1 < _changes.Count && _changes[i + 1].From <= at) i++;
            decimal next = Math.Min(until, at - at % Interval + Interval);
            if (i + 1 < _changes.Count) next = Math.Min(next, _changes[i + 1].From);
            yield return new MetricSample(_changes[i].Load, at, next - at, Factor(at, _business), _incident);
            at = next;
        }
    }

    /// <summary>グラフ用の完了した5分枠。中途の公開前にリクエストを遡及しない。</summary>
    public MetricSample[] Buckets(int from, int until)
    {
        if (from < Start || until > End || from > until || from % Interval != 0 || until % Interval != 0)
            throw new ArgumentOutOfRangeException();
        var rows = new MetricSample[(until - from) / Interval];
        foreach (var sample in Samples(from, until))
        {
            int i = ((int)sample.Minute - from) / Interval;
            rows[i] = rows[i].Minutes == 0 ? sample : new MetricSample(rows[i], sample);
        }
        return rows;
    }

    internal ServiceLoad Summary(ServiceLoad previous)
    {
        var basis = _changes[_changes.Count - 1].Load;
        var api = new MetricPeak();
        var db = new MetricPeak();
        if (basis.Api.Demand > 0)
        {
            foreach (var s in Samples(Start, End))
            {
                api.Add(s.Minute, s.Minutes, s.ApiDemand, s.ApiPercent, false);
                db.Add(s.Minute, s.Minutes, s.DbDemand, s.DbPercent, s.PoolFull);
            }
        }
        return new ServiceLoad(basis, this, api, db, previous?.Metrics == null ? null : previous);
    }
}

internal sealed class MetricPeak
{
    internal decimal Demand { get; private set; }
    internal decimal Minute { get; private set; } = ServiceMetrics.Start;
    internal decimal OverloadMinutes { get; private set; }
    internal bool PoolFull { get; private set; }

    internal void Add(decimal at, decimal minutes, decimal demand, decimal percent, bool poolFull)
    {
        if (demand > Demand)
        {
            Demand = demand;
            Minute = at;
        }
        PoolFull |= poolFull;
        if (percent >= 100 || poolFull) OverloadMinutes += minutes;
    }
}

public partial class GameSimulation
{
    internal int MetricsStartWeek { get; set; } = 1;
    public decimal ServiceMinute => ServiceMetrics.Time(Clock);

    /// <summary>現在までに公開した機能を指定構成で動かす場合の計測条件。計画や時計を変更しない。</summary>
    public ServiceMetrics MetricsFor(Deployment deployment) =>
        new ServiceMetrics(this, deployment ?? throw new ArgumentNullException(nameof(deployment)));
}
