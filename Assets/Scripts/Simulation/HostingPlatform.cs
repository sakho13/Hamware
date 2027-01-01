using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>ゲーム内の実行基盤。技術の習熟・倍率は対応するアプリ構成が持つ。</summary>
public sealed class HostingPlatform
{
    public static readonly HostingPlatform Ec2 = new HostingPlatform(
        "aws-ec2", "EC2 同居", TechnologyStack.Sql, "高", "小");
    public static readonly HostingPlatform Fargate = new HostingPlatform(
        "aws-fargate", "ALB + ECS Fargate + RDS", TechnologyStack.Sql, "中", "大");
    public static readonly HostingPlatform Firebase = new HostingPlatform(
        "firebase-managed", "Firebase", TechnologyStack.Firebase, "低", "中");
    public static IReadOnlyList<HostingPlatform> All { get; } = Array.AsReadOnly(new[] { Ec2, Fargate, Firebase });

    public string Id { get; }
    public string Name { get; }
    public TechnologyStack Stack { get; }
    public string Operations { get; }
    public string Scalability { get; }

    private HostingPlatform(string id, string name, TechnologyStack stack, string operations, string scalability)
    {
        Id = id;
        Name = name;
        Stack = stack;
        Operations = operations;
        Scalability = scalability;
    }

    public static HostingPlatform Find(string id) => All.FirstOrDefault(p => p.Id == id);

    /// <summary>v19以前の技術IDから、当時の移行工数を維持する基盤を選ぶ。</summary>
    internal static HostingPlatform DefaultFor(string stackId) =>
        stackId == TechnologyStack.Sql.Id ? Ec2 : stackId == TechnologyStack.Firebase.Id ? Firebase : null;

    /// <summary>移行先の構築を含む合計実働時間。初期構成はすべて準備済み。</summary>
    public int MigrationHoursFrom(HostingPlatform current)
    {
        if (current == null) throw new ArgumentNullException(nameof(current));
        if (current == this) return 0;
        if (this == Firebase) return Stack.MigrationHours;
        if (current == Fargate) return 16;
        int appHours = current == Firebase ? Stack.MigrationHours : 0;
        return appHours + (this == Fargate ? 24 : 0);
    }
}
