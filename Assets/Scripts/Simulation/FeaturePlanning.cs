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
    /// <summary>実際に公開した時刻。v14以前に公開済みの記録は不明。</summary>
    public WeekClock? PublishedAt { get; }

    /// <summary>同じ公開操作では全機能が同じ版。v11以前に公開した機能だけは版不明。</summary>
    public Version ProductVersion { get; }
    public IReadOnlyList<Guid> TaskIds { get; }
    public IReadOnlyList<string> TaskNames { get; }

    internal Release(Feature feature, int week, int benefit, Version version, IEnumerable<string> taskNames, WeekClock? publishedAt)
    {
        FeatureId = feature.Id;
        Name = feature.Name;
        Benefit = benefit;
        Week = week;
        PublishedAt = publishedAt;
        ProductVersion = version;
        TaskIds = feature.TaskIds;
        TaskNames = taskNames.ToList().AsReadOnly();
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

    /// <summary>最後に確定した本番版。未公開・旧履歴のみの場合は null。</summary>
    public Version ProductionVersion => _releases.LastOrDefault()?.ProductVersion;

    /// <summary>採番開始は1.0.0。現在の公開対象はすべて機能追加で、修正だけの公開はない。</summary>
    public Version NextFeatureVersion => FeatureVersionAfter(ProductionVersion);

    private static Version FeatureVersionAfter(Version current) => current == null ? new Version(1, 0, 0) :
        new Version(current.Major, current.Minor + 1, 0);
    private static Version MajorVersionAfter(Version current) => current == null ? null : new Version(current.Major + 1, 0, 0);
    private static bool IsNextVersion(Version current, Version target) =>
        target != null && (target == FeatureVersionAfter(current) || target == MajorVersionAfter(current));

    /// <summary>初回以降は大きな変更として次のメジャー版を選べる。</summary>
    public Version NextMajorVersion => MajorVersionAfter(ProductionVersion);

    /// <summary>次に公開したい機能IDを選択順に保持する。週をまたいでも公開は確定しない。</summary>
    public IReadOnlyList<string> ReleaseDraft { get; private set; } = Array.Empty<string>();

    /// <summary>未完了も含む未公開の機能で下書きを置き換える。不明・重複・公開済みなら変更しない。</summary>
    public bool TrySetReleaseDraft(IEnumerable<string> ids)
    {
        if (ids == null) return false;
        var next = ids.ToList();
        if (next.Count != next.Distinct().Count() ||
            next.Any(id => !_features.Any(f => f.Id == id) || _releases.Any(r => r.FeatureId == id)))
            return false;
        ReleaseDraft = next.AsReadOnly();
        return true;
    }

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

    /// <summary>今週公開した場合の便益。納期・縮小・延期を反映し、公開可否は CanRelease で別に判定する。</summary>
    public int ReleaseBenefit(Feature feature)
    {
        if (feature.Id == Change?.FeatureId) return Change.ReleaseBenefit(CurrentWeek);
        if (feature.Id == Contract?.Id) return Contract.ReleaseBenefit(CurrentWeek);
        return feature.Benefit;
    }

    /// <summary>指定した1件だけを公開する。他の下書きは残す。</summary>
    public bool TryRelease(string featureId, out string reason) =>
        TryReleaseTogether(new[] { featureId }, out reason);

    /// <summary>全件を現在の週で再検証し、すべて公開できる場合だけ選択順に確定する。</summary>
    public bool TryReleaseTogether(IEnumerable<string> ids, out string reason) =>
        TryReleaseTogether(ids, NextFeatureVersion, out reason);

    /// <summary>確認した版が現在の候補から外れていたら、機能も版も確定しない。</summary>
    public bool TryReleaseTogether(IEnumerable<string> ids, Version version, out string reason)
    {
        if (DecisionPending)
        {
            reason = "先に開発中の報告を確認してください。";
            return false;
        }
        if (!IsNextVersion(ProductionVersion, version))
        {
            reason = "本番の版が変わりました。公開内容をもう一度確認してください。";
            return false;
        }
        return PublishFeatures(ids, version, Clock, out reason);
    }

    // 旧版には公開の区切りがない。採番が始まってから旧履歴を挿入することも許さない。
    internal bool ReplayUnversionedFeature(string id) =>
        ProductionVersion == null && PublishFeatures(new[] { id }, null, null, out _);

    internal bool ReplayRelease(IEnumerable<string> ids, Version version, WeekClock? time) =>
        IsNextVersion(ProductionVersion, version) && PublishFeatures(ids, version, time, out _);

    private bool PublishFeatures(IEnumerable<string> ids, Version version, WeekClock? time, out string reason)
    {
        var targets = ids?.ToList();
        if (targets == null || targets.Count == 0 || targets.Distinct().Count() != targets.Count)
        {
            reason = "公開する機能を重複しないように選んでください。";
            return false;
        }

        if (NeedsDateCheck(targets))
        {
            reason = "入力補助の公開前に、日付の扱いを確認してください。";
            return false;
        }

        var failures = new List<string>();
        var ready = new List<Release>();
        foreach (string id in targets)
        {
            var feature = _features.Find(f => f.Id == id);
            if (!CanRelease(id, out var why))
            {
                failures.Add(feature == null ? why : $"{feature.Name}　{why}");
                continue;
            }
            ready.Add(new Release(feature, CurrentWeek, ReleaseBenefit(feature), version,
                feature.TaskIds.Select(taskId => _tasks.Single(t => t.Id == taskId).Name), time));
        }
        if (failures.Count > 0)
        {
            reason = string.Join("\n", failures);
            return false;
        }

        // ここからは失敗する操作を挟まず、品質・負債の完了効果は再適用しない。
        if (Contract != null && targets.Contains(Contract.Id)) ReplaceDeal(Contract.Publish(CurrentWeek));
        if (Change != null && targets.Contains(Change.FeatureId)) Change = Change.Publish(CurrentWeek);
        _releases.AddRange(ready);
        if (Booking != null && Booking.FeatureIds.All(targets.Contains)) Booking = null;
        ReleaseDraft = ReleaseDraft.Where(id => !targets.Contains(id)).ToList().AsReadOnly();
        reason = string.Empty;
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
