using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>実行基盤とDB・キャッシュの有効な組み合わせ。稼働中、見積もり、移行先で共有する。</summary>
public sealed class Deployment
{
    private static readonly Deployment[] Options = BuildOptions().ToArray();

    public HostingPlatform Platform { get; }
    public TechnologyStack Stack { get; }
    public bool Redis { get; }
    public int ApiCount { get; }
    public bool DatabaseBoost { get; }
    public bool Optimized { get; }
    public const int MaxApiCount = 3;

    public string Upgrades => (ApiCount > 1 ? $"・API {ApiCount}台" : "") +
        (DatabaseBoost ? "・DB増強" : "") + (Optimized ? "・クエリ改善" : "");
    internal string Id { get; }
    public string Application => Stack.Name + (Redis ? " + Redis" : "");
    public string Name => Platform.Name + (Stack == TechnologyStack.MySql ? "（MySQL）" : "") +
        (Redis ? " + Redis" : "");

    private Deployment(HostingPlatform platform, TechnologyStack stack, bool redis,
        int apiCount, bool databaseBoost, bool optimized)
    {
        Platform = platform;
        Stack = stack;
        Redis = redis;
        ApiCount = apiCount;
        DatabaseBoost = databaseBoost;
        Optimized = optimized;
        // 既定の3構成はv20以前の作業ID・名称をそのまま使う。
        Id = platform.Id + (stack == TechnologyStack.MySql ? "-mysql" : "") + (redis ? "-redis" : "") +
            (apiCount > 1 ? "-api" + apiCount : "") + (databaseBoost ? "-boost" : "") + (optimized ? "-query" : "");
    }

    private static IEnumerable<Deployment> BuildOptions()
    {
        foreach (var platform in HostingPlatform.All)
        {
            bool firebase = platform == HostingPlatform.Firebase;
            int maxApi = platform == HostingPlatform.Fargate ? MaxApiCount : 1;
            var stacks = firebase ? new[] { TechnologyStack.Firebase } : new[] { TechnologyStack.Sql, TechnologyStack.MySql };
            foreach (var stack in stacks)
            for (int count = 1; count <= maxApi; count++)
            for (int flags = 0; flags < 8; flags++)
            {
                bool redis = (flags & 1) != 0;
                bool boost = (flags & 2) != 0;
                if (firebase && (redis || boost)) continue;
                yield return new Deployment(platform, stack, redis, count, boost, (flags & 4) != 0);
            }
        }
    }

    internal static Deployment Find(string id) => Options.FirstOrDefault(d => d.Id == id);

    /// <summary>必須のDBや基盤がない場合と、専用構成に対応しない場合は理由を返す。</summary>
    public static bool TryCreate(HostingPlatform platform, TechnologyStack stack, bool redis,
        out Deployment target, out string reason)
    {
        return TryCreate(platform, stack, redis, 1, false, false, out target, out reason);
    }

    /// <summary>ECSだけがAPIを複数台にできる。Firebaseは専用基盤のため手動のDB増強はない。</summary>
    public static bool TryCreate(HostingPlatform platform, TechnologyStack stack, bool redis,
        int apiCount, bool databaseBoost, bool optimized, out Deployment target, out string reason)
    {
        target = Options.FirstOrDefault(d => d.Platform == platform && d.Stack == stack && d.Redis == redis &&
            d.ApiCount == apiCount && d.DatabaseBoost == databaseBoost && d.Optimized == optimized);
        if (target != null) reason = null;
        else if (platform == null) reason = "実行基盤を選んでね。";
        else if (stack == null) reason = "APIがデータを保存するため、DBは外せません。";
        else if (apiCount < 1 || apiCount > MaxApiCount || apiCount > 1 && platform != HostingPlatform.Fargate)
            reason = $"API増設はECSで最大{MaxApiCount}台までです。";
        else if (databaseBoost && platform == HostingPlatform.Firebase) reason = "FirebaseはDBの手動増強に対応していません。";
        else if (platform == HostingPlatform.Firebase) reason = "Firebaseは専用のAPI・DBを使います。Redisは追加できません。";
        else reason = "この基盤にはNode.jsとPostgreSQLまたはMySQLが必要です。";
        return target != null;
    }

    /// <summary>基盤だけを選ぶときは対応するDBとRedisを維持し、Firebaseとの間では専用構成に合わせる。</summary>
    public Deployment OnPlatform(HostingPlatform platform)
    {
        if (platform == null) throw new ArgumentNullException(nameof(platform));
        bool firebase = platform == HostingPlatform.Firebase;
        var stack = firebase || Platform == HostingPlatform.Firebase ? platform.Stack : Stack;
        return Configure(platform, stack, !firebase && Redis);
    }

    /// <summary>DBとキャッシュの切替時は、移行先で使える増強とアプリ側の最適化を維持する。</summary>
    internal Deployment Configure(HostingPlatform platform, TechnologyStack stack, bool redis)
    {
        TryCreate(platform, stack, redis, platform == HostingPlatform.Fargate ? ApiCount : 1,
            DatabaseBoost && platform != HostingPlatform.Firebase, Optimized, out var target, out _);
        return target;
    }

    /// <summary>基盤・DB・キャッシュの変更をまとめた実働時間の見積もり。</summary>
    public MigrationEstimate EstimateTo(Deployment target) => new MigrationEstimate(this, target);
}

/// <summary>Firebaseとの移行では既存のアプリ移行工数にDB移行も含まれる。</summary>
public sealed class MigrationEstimate
{
    public int PlatformHours { get; }
    public int DatabaseHours { get; }
    public int RedisHours { get; }
    public int ApiHours { get; }
    public int BoostHours { get; }
    public int QueryHours { get; }
    public int TotalHours => PlatformHours + DatabaseHours + RedisHours + ApiHours + BoostHours + QueryHours;

    internal MigrationEstimate(Deployment current, Deployment target)
    {
        if (target == null) throw new ArgumentNullException(nameof(target));
        PlatformHours = target.Platform.MigrationHoursFrom(current.Platform);
        if (current.Stack != target.Stack && current.Stack != TechnologyStack.Firebase && target.Stack != TechnologyStack.Firebase)
            DatabaseHours = 24;
        if (current.Redis != target.Redis) RedisHours = target.Redis ? 12 : 4;
        // ECSを離れる場合とFirebaseへの移行では、撤去は基盤移行に含む。
        int delta = target.ApiCount - current.ApiCount;
        ApiHours = delta >= 0 ? delta * 8 : target.Platform == HostingPlatform.Fargate ? -delta * 4 : 0;
        BoostHours = target.DatabaseBoost == current.DatabaseBoost ? 0 :
            target.DatabaseBoost ? 8 : target.Platform == HostingPlatform.Firebase ? 0 : 4;
        QueryHours = target.Optimized && !current.Optimized ? 24 : 0;
    }
}
