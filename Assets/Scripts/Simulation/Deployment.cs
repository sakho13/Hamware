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
    internal string Id { get; }
    public string Application => Stack.Name + (Redis ? " + Redis" : "");
    public string Name => Platform.Name + (Stack == TechnologyStack.MySql ? "（MySQL）" : "") +
        (Redis ? " + Redis" : "");

    private Deployment(HostingPlatform platform, TechnologyStack stack, bool redis)
    {
        Platform = platform;
        Stack = stack;
        Redis = redis;
        // 既定の3構成はv20以前の作業ID・名称をそのまま使う。
        Id = platform.Id + (stack == TechnologyStack.MySql ? "-mysql" : "") + (redis ? "-redis" : "");
    }

    private static IEnumerable<Deployment> BuildOptions()
    {
        foreach (var platform in HostingPlatform.All)
        {
            yield return new Deployment(platform, platform.Stack, false);
            if (platform == HostingPlatform.Firebase) continue;
            yield return new Deployment(platform, TechnologyStack.Sql, true);
            yield return new Deployment(platform, TechnologyStack.MySql, false);
            yield return new Deployment(platform, TechnologyStack.MySql, true);
        }
    }

    internal static Deployment Find(string id) => Options.FirstOrDefault(d => d.Id == id);

    /// <summary>必須のDBや基盤がない場合と、専用構成に対応しない場合は理由を返す。</summary>
    public static bool TryCreate(HostingPlatform platform, TechnologyStack stack, bool redis,
        out Deployment target, out string reason)
    {
        target = Options.FirstOrDefault(d => d.Platform == platform && d.Stack == stack && d.Redis == redis);
        if (target != null) reason = null;
        else if (platform == null) reason = "実行基盤を選んでね。";
        else if (stack == null) reason = "APIがデータを保存するため、DBは外せません。";
        else if (platform == HostingPlatform.Firebase) reason = "Firebaseは専用のAPI・DBを使います。Redisは追加できません。";
        else reason = "この基盤にはNode.jsとPostgreSQLまたはMySQLが必要です。";
        return target != null;
    }

    /// <summary>基盤だけを選ぶときは対応するDBとRedisを維持し、Firebaseとの間では専用構成に合わせる。</summary>
    public Deployment OnPlatform(HostingPlatform platform)
    {
        if (platform == null) throw new ArgumentNullException(nameof(platform));
        if (platform == HostingPlatform.Firebase || Platform == HostingPlatform.Firebase) return Find(platform.Id);
        return Options.Single(d => d.Platform == platform && d.Stack == Stack && d.Redis == Redis);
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
    public int TotalHours => PlatformHours + DatabaseHours + RedisHours;

    internal MigrationEstimate(Deployment current, Deployment target)
    {
        if (target == null) throw new ArgumentNullException(nameof(target));
        PlatformHours = target.Platform.MigrationHoursFrom(current.Platform);
        if (current.Stack != target.Stack && current.Stack != TechnologyStack.Firebase && target.Stack != TechnologyStack.Firebase)
            DatabaseHours = 24;
        if (current.Redis != target.Redis) RedisHours = target.Redis ? 12 : 4;
    }
}
