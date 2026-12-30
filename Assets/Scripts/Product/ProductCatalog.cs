using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>シナリオごとに共有する初期条件。生成済みの社員・タスク・プロダクト状態は持たない。</summary>
public sealed class ProductDefinition
{
    public string Id { get; }
    public string Name { get; }
    public bool IsBusiness { get; }
    public decimal InitialDebt { get; }
    public decimal InitialQuality { get; }
    private readonly Action<GameSimulation> _populate;

    internal ProductDefinition(string id, string name, bool isBusiness, decimal initialDebt,
        decimal initialQuality, Action<GameSimulation> populate)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("プロダクトのIDと名前を指定してください。");
        Id = id;
        Name = name;
        IsBusiness = isBusiness;
        InitialDebt = initialDebt;
        InitialQuality = initialQuality;
        _populate = populate ?? throw new ArgumentNullException(nameof(populate));
    }

    internal GameSimulation Create(uint seed)
    {
        var game = new GameSimulation(InitialDebt, InitialQuality);
        game.Initialize(this, seed);
        _populate(game);
        if (game.Employees.Count == 0 || game.Features.Count == 0)
            throw new InvalidOperationException("社員と公開対象の機能が必要です。");
        return game;
    }
}

/// <summary>セーブで使う定義IDと構築手順。各タスクは前提より後に登録する。</summary>
public static class ProductCatalog
{
    public const string InheritedId = "inherited";

    public static IReadOnlyList<ProductDefinition> All { get; } = Array.AsReadOnly(new[]
    {
        new ProductDefinition("household", "家計簿アプリ", false, 10m, 70m, BuildHousehold),
        new ProductDefinition("business", "業務サービス", true, 15m, 75m, BuildBusiness),
        new ProductDefinition(InheritedId, "引き継ぎ案件", false, 92m, 70m, BuildHousehold)
    });

    /// <summary>すべての初期化に成功したゲームだけを返す。未知のIDは代替シナリオに変換しない。</summary>
    public static GameSimulation Create(string id, uint seed = 1, DevelopmentProcess process = DevelopmentProcess.Free)
    {
        var definition = All.SingleOrDefault(d => d.Id == id);
        if (definition == null) throw new ArgumentException("未知のプロダクトです。", nameof(id));
        var game = definition.Create(seed);
        if (!game.TrySelectProcess(process, out var reason)) throw new ArgumentException(reason, nameof(process));
        return game;
    }

    private static void BuildHousehold(GameSimulation game)
    {
        AddTeam(game, new Skill(SkillType.CustomerSupport, 3));
        var api = Add(game, "収支の登録API", 40, TaskType.BackendImplementation);
        var form = Add(game, "収支の入力画面", 40, TaskType.FrontendImplementation);
        var totals = Add(game, "費目別の月次集計", 64, TaskType.Database, api);
        var chart = Add(game, "月別グラフの描画", 80, TaskType.FrontendImplementation, totals, form);
        var ux = Add(game, "入力UXを改善（履歴から再入力）", 96, TaskType.FrontendImplementation, api, form);

        game.RegisterFeature("entry", "収支入力", 12, api, form);
        game.RegisterFeature("chart", "月別グラフ", 8, totals, chart);
        game.RegisterFeature("ux", "入力補助", 5, ux);
    }

    private static void BuildBusiness(GameSimulation game)
    {
        AddTeam(game, new Skill(SkillType.Security, 4));
        var csv = Add(game, "CSV取込API", 48, TaskType.BackendImplementation);
        var preview = Add(game, "取込プレビュー", 48, TaskType.FrontendImplementation);
        var policy = Add(game, "部署別の権限設計", 80, TaskType.Security, csv);
        var roles = Add(game, "権限チェックの実装", 80, TaskType.BackendImplementation, policy);
        var audit = Add(game, "監査ログの記録", 80, TaskType.Database, roles);
        var search = Add(game, "監査ログの検索画面", 64, TaskType.FrontendImplementation, preview, audit);

        game.TrackCsv(csv);
        game.RegisterFeature("csv", "CSV取込", 2, csv, preview);
        game.RegisterFeature("roles", "権限管理", 3, policy, roles);
        game.RegisterFeature("audit", "監査ログ", 1, audit, search);
    }

    private static void AddTeam(GameSimulation game, Skill specialty)
    {
        game.AddEmployee(new Employee(game.NextEmployeeId(), "ハム田", 40, new[]
        {
            new Skill(SkillType.Backend, 4), new Skill(SkillType.Database, 3),
            new Skill(SkillType.Testing, 2), new Skill(SkillType.Architecture, 3),
            new Skill(SkillType.Infrastructure, 3)
        }));
        game.AddEmployee(new Employee(game.NextEmployeeId(), "ハム川", 40, new[]
        {
            new Skill(SkillType.Frontend, 4), new Skill(SkillType.Testing, 4),
            new Skill(SkillType.Architecture, 2), new Skill(SkillType.Backend, 1),
            specialty
        }));
    }

    private static DevelopmentTask Add(GameSimulation game, string name, int hours, TaskType type,
        params DevelopmentTask[] prerequisites)
    {
        var task = new DevelopmentTask(game.NextId(), name, hours, type);
        game.AddTask(task);
        if (!game.TrySetPrerequisites(task, prerequisites.Select(t => t.Id)))
            throw new InvalidOperationException($"タスク「{name}」の前提が不正です。");
        return task;
    }
}
