using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>機能の公開条件と、公開後の顧客計算に使う便益。</summary>
public sealed class Feature
{
    public string Id { get; }
    public string Name { get; }
    public int Benefit { get; }
    public IReadOnlyList<Guid> TaskIds { get; }

    internal Feature(string id, string name, int benefit, IEnumerable<Guid> taskIds)
    {
        Id = id;
        Name = name;
        Benefit = benefit;
        TaskIds = taskIds.ToList().AsReadOnly();
    }
}

/// <summary>公開操作の記録。公開後の機能の追加や週送りで内容は変わらない。</summary>
public sealed class Release
{
    public string FeatureId { get; }
    public string Name { get; }
    public int Benefit { get; }
    public int Week { get; }

    internal Release(Feature feature, int week, int penalty = 0)
    {
        FeatureId = feature.Id;
        Name = feature.Name;
        Benefit = feature.Benefit - penalty;
        Week = week;
    }
}

public partial class GameSimulation
{
    private readonly List<Feature> _features = new List<Feature>();
    private readonly List<Release> _releases = new List<Release>();
    private readonly Dictionary<Guid, IReadOnlyList<Guid>> _prerequisites =
        new Dictionary<Guid, IReadOnlyList<Guid>>();

    public IReadOnlyList<Feature> Features => _features.AsReadOnly();
    public IReadOnlyList<Release> Releases => _releases.AsReadOnly();

    /// <summary>前提なしの場合は空リスト。前提の達成後も定義上のIDを保持する。</summary>
    public IReadOnlyList<Guid> GetPrerequisites(DevelopmentTask task) =>
        task != null && _prerequisites.TryGetValue(task.Id, out var ids) ? ids : Array.Empty<Guid>();

    /// <summary>直接の前提のうち、まだ完了していないタスクだけを返す。</summary>
    public IReadOnlyList<DevelopmentTask> GetBlockers(DevelopmentTask task)
    {
        var ids = GetPrerequisites(task);
        if (ids.Count == 0) return Array.Empty<DevelopmentTask>();
        return _tasks.Where(t => !t.IsCompleted && ids.Contains(t.Id)).ToList().AsReadOnly();
    }

    /// <summary>未着手・未割当のタスクのみ前提を変更できる。全辺の検証後に一括で置き換える。</summary>
    public bool TrySetPrerequisites(DevelopmentTask task, IEnumerable<Guid> prerequisiteIds)
    {
        if (task == null || prerequisiteIds == null || !_tasks.Contains(task) ||
            task.CompletedProgressHours != 0m || _allocations.ContainsKey(task)) return false;
        var ids = prerequisiteIds.ToList();
        if (ids.Distinct().Count() != ids.Count || ids.Any(id => !_tasks.Any(t => t.Id == id))) return false;

        // 既存グラフは非循環。候補から対象へ戻る経路がある場合だけ、新しい辺で閉路ができる。
        var pending = new Stack<Guid>(ids);
        var visited = new HashSet<Guid>();
        while (pending.Count > 0)
        {
            var id = pending.Pop();
            if (id == task.Id) return false;
            if (visited.Add(id) && _prerequisites.TryGetValue(id, out var parents))
                foreach (var parent in parents) pending.Push(parent);
        }

        if (ids.Count == 0) _prerequisites.Remove(task.Id);
        else _prerequisites[task.Id] = ids.AsReadOnly();
        return true;
    }

    internal void RegisterFeature(string id, string name, int benefit, params DevelopmentTask[] tasks)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name) || benefit <= 0 ||
            _features.Any(f => f.Id == id) || tasks == null || tasks.Length == 0 ||
            tasks.Any(t => t == null || !_tasks.Contains(t)) || tasks.Select(t => t.Id).Distinct().Count() != tasks.Length)
            throw new ArgumentException("公開対象の機能ID・名前・便益・必要タスクを確認してください。");
        _features.Add(new Feature(id, name, benefit, tasks.Select(t => t.Id)));
    }

    /// <summary>表示と操作で同じ条件を使う。今週の割当だけでは完了扱いにしない。</summary>
    public bool CanRelease(string featureId, out string reason)
    {
        var feature = _features.Find(f => f.Id == featureId);
        if (feature == null)
        {
            reason = "対象の機能が見つかりません。";
            return false;
        }
        if (_releases.Any(r => r.FeatureId == featureId))
        {
            reason = "すでに公開済みです。";
            return false;
        }
        var pending = _tasks.Where(t => !t.IsCompleted && feature.TaskIds.Contains(t.Id)).Select(t => t.Name).ToList();
        if (pending.Count > 0)
        {
            reason = "未完了の作業 " + string.Join("、", pending);
            return false;
        }
        if (!Process.IsFree && !Process.Approved.Contains(featureId))
        {
            reason = Process.Method == DevelopmentProcess.Scrum
                ? "工程待ち　レビューと振り返りを終えてください。"
                : "工程待ち　実装工程を終えて受入検証を完了してください。";
            return false;
        }
        reason = string.Empty;
        return true;
    }

    /// <summary>計画中に即時公開。負債・品質へのタスク完了効果は週末処理だけが扱う。</summary>
    public bool TryRelease(string featureId, out string reason)
    {
        if (!CanRelease(featureId, out reason)) return false;
        bool update = Change?.FeatureId == featureId;
        int penalty = update ? Change.Benefit - Change.ReleaseBenefit(CurrentWeek) : 0;
        var contract = Contract;
        if (contract?.Id == featureId)
        {
            penalty = contract.Benefit - contract.ReleaseBenefit(CurrentWeek);
            ReplaceDeal(contract.Publish(CurrentWeek));
        }
        _releases.Add(new Release(_features.Find(f => f.Id == featureId), CurrentWeek, penalty));
        if (update) Change = Change.Publish(CurrentWeek);
        return true;
    }

    /// <summary>同種の改善を完了するまで次の一件は登録できない。追加だけでは効果はない。</summary>
    public bool TryAddImprovement(TaskType type, out string reason)
    {
        if (type != TaskType.Testing && type != TaskType.Architecture)
        {
            reason = "テストか設計改善を選択してください。";
            return false;
        }
        if (_tasks.Any(t => t.Purpose == TaskPurpose.Improvement && t.Type == type && !t.IsCompleted))
        {
            reason = "同じ種類の改善が進行中です。";
            return false;
        }
        var name = type == TaskType.Testing ? "自動テストを拡充" : "設計を整理";
        AddTask(new DevelopmentTask(NextId(), name, 40, type, TaskPurpose.Improvement, type.ToString()));
        reason = string.Empty;
        return true;
    }
}
