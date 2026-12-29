using System;
using System.Collections.Generic;
using System.Linq;

public enum ChangeDecision : byte { Postpone = 1, Reduce = 2 }

/// <summary>公開済み機能への追加要望。週報と計画は不変の値を共有し、決定時・週末に差し替える。</summary>
public sealed class ChangeRequest
{
    public const int PlanningHours = 8;
    public const int OptionalHours = 24;
    public const int ExtensionWeeks = 2;
    public ProcessPhase ArrivalPhase { get; }
    public int ReworkHours => ArrivalPhase switch
    {
        ProcessPhase.Development => 4,
        ProcessPhase.Implementation => 16,
        ProcessPhase.Verification => 24,
        _ => 0
    };
    public bool NeedsSurvey => (ArrivalPhase == ProcessPhase.Implementation || ArrivalPhase == ProcessPhase.Verification)
        && Planned < PlanningHours;
    public int OfferedWeek { get; }
    public int DueWeek => OfferedWeek + 2 + (PostponedWeek > 0 ? ExtensionWeeks : 0);
    public int PostponedWeek { get; }
    public int ReducedWeek { get; }
    public int ReleasedWeek { get; }
    public string OriginId { get; }
    public string FeatureId => OriginId + "-update";
    public string CoreName => OriginId == "entry" ? "定期入力" : "重複チェック";
    public string ExtraName => OriginId == "entry" ? "祝日の振替" : "重複行の自動統合";
    public string Name => ReducedWeek > 0 ? CoreName : CoreName + "＋" + ExtraName;
    public int Benefit => ReducedWeek > 0 ? 2 : 4;
    public int ReleaseBenefit(int week) =>
        Benefit - (PostponedWeek > 0 || (ReleasedWeek > 0 ? ReleasedWeek : week) > DueWeek ? 1 : 0);
    public Guid TaskId { get; }
    public Guid PlanningId { get; }
    public decimal Progress { get; }
    public decimal Planned { get; }
    public uint DrawState { get; }
    public int ActualHours { get; }
    public bool Known => ArrivalPhase == ProcessPhase.Design || Planned >= PlanningHours || Progress >= ActualHours;
    public int Estimate => Known ? ActualHours : 60 + ReworkHours - (ReducedWeek > 0 ? OptionalHours : 0);
    public int Uncertainty => Known ? 0 : 12;
    public decimal RemainingLow => Math.Max(0m, Estimate - Uncertainty - Progress);
    public decimal RemainingHigh => Math.Max(0m, Estimate + Uncertainty - Progress);

    internal ChangeRequest(string origin, int week, Guid task, Guid planning, uint seed, ProcessPhase arrival = ProcessPhase.Free)
    {
        ArrivalPhase = arrival;
        OriginId = origin;
        OfferedWeek = week;
        TaskId = task;
        PlanningId = planning;
        // 独立した乱数列。見積調査で障害や問い合わせの抽選順を変えない。
        var random = new WeekRandom(seed ^ 0x43484745u);
        ActualHours = 48 + ReworkHours + 12 * (int)(random.Draw() * 3m);
        DrawState = random.State;
    }

    private ChangeRequest(ChangeRequest old, decimal progress, decimal planned, int released,
        int postponed, int reduced)
    {
        ArrivalPhase = old.ArrivalPhase;
        OriginId = old.OriginId;
        OfferedWeek = old.OfferedWeek;
        TaskId = old.TaskId;
        PlanningId = old.PlanningId;
        DrawState = old.DrawState;
        ActualHours = old.ActualHours - (old.ReducedWeek == 0 && reduced != 0 ? OptionalHours : 0);
        Progress = progress;
        Planned = planned;
        ReleasedWeek = released;
        PostponedWeek = postponed;
        ReducedWeek = reduced;
    }

    internal ChangeRequest Decide(ChangeDecision decision, int week) =>
        new ChangeRequest(this, Progress, Planned, ReleasedWeek,
            decision == ChangeDecision.Postpone ? week : PostponedWeek,
            decision == ChangeDecision.Reduce ? week : ReducedWeek);

    internal ChangeRequest Publish(int week) =>
        new ChangeRequest(this, Progress, Planned, week, PostponedWeek, ReducedWeek);

    internal ChangeRequest After(PreparedWeek work)
    {
        decimal progress = work.TaskResults.FirstOrDefault(t => t.TaskId == TaskId)?.ProgressAfter ?? Progress;
        decimal planned = work.TaskResults.FirstOrDefault(t => t.TaskId == PlanningId)?.ProgressAfter ?? Planned;
        if (progress == Progress && planned == Planned) return this;
        return new ChangeRequest(this, progress, planned, ReleasedWeek, PostponedWeek, ReducedWeek);
    }

    internal Feature Target() => new Feature(FeatureId, Name, Benefit, new[] { TaskId });
}

public partial class GameSimulation
{
    public ChangeRequest Change { get; private set; }
    internal int ChangeStartWeek { get; private set; } = 1;

    internal void SetChangeStartForReplay(int week)
    {
        if (CurrentWeek != 1 || week < TechnologyStartWeek) throw new InvalidOperationException("変更開始週が不正です。");
        ChangeStartWeek = week;
    }

    private ChangeRequest PrepareChange(PreparedWeek prepared, List<DevelopmentTask> additions, ProcessPhase arrival)
    {
        if (Change != null) return Change.After(prepared);
        if (Definition == null || CurrentWeek < ChangeStartWeek) return null;
        string origin = Definition.IsBusiness ? "csv" : "entry";
        if (!_releases.Any(r => r.FeatureId == origin && r.Week + Process.FeedbackDelay <= CurrentWeek)) return null;
        var request = new ChangeRequest(origin, checked(CurrentWeek + 1), NextId(additions.Count),
            NextId(additions.Count + 1), Seed, arrival);
        if (_features.Any(f => f.Id == request.FeatureId))
            throw new InvalidOperationException("追加要望の機能IDが重複しています。");
        additions.Add(new DevelopmentTask(request.TaskId, request.CoreName + "の実装", request.ActualHours,
            TaskType.BackendImplementation, TaskPurpose.Standard, request.FeatureId));
        additions.Add(new DevelopmentTask(request.PlanningId, request.CoreName +
            (request.NeedsSurvey ? "の影響調査" : "の要件調査・仕様書作成"),
            ChangeRequest.PlanningHours, TaskType.Planning, TaskPurpose.Standard, request.FeatureId));
        return request;
    }

    public bool CanDecideChange(ChangeDecision decision, out string reason)
    {
        if (Change == null) reason = "追加要望はまだありません。";
        else if (Change.ReleasedWeek != 0) reason = "公開済みの要望は変更できません。";
        else if (decision == ChangeDecision.Postpone)
        {
            if (Change.PostponedWeek != 0) reason = "延期は1回までです。";
            else if (CurrentWeek > Change.DueWeek) reason = "過ぎた期限は延期できません。";
            else reason = null;
        }
        else if (decision == ChangeDecision.Reduce)
        {
            if (Change.ReducedWeek != 0) reason = "すでに縮小済みです。";
            else if (Change.Progress + ProgressThisWeek(_tasks.Single(t => t.Id == Change.TaskId)) >= ChangeRequest.OptionalHours) reason = "実装が24h相当以上進んだため縮小できません。";
            else if (!Process.CanReduce) reason = Process.Method == DevelopmentProcess.Waterfall
                ? "工程待ち　縮小は設計工程で判断します。" : "工程待ち　次のスプリント計画で縮小できます。";
            else reason = null;
        }
        else reason = "不明な変更操作です。";
        return reason == null;
    }

    public bool TryDecideChange(ChangeDecision decision, out string reason)
    {
        if (!CanDecideChange(decision, out reason)) return false;
        var next = Change.Decide(decision, CurrentWeek);
        if (decision == ChangeDecision.Reduce)
        {
            int index = _features.FindIndex(f => f.Id == next.FeatureId);
            var target = next.Target();
            var work = _tasks.Single(t => t.Id == next.TaskId);
            if (index < 0 || !work.TryReduceScope(next.ActualHours))
            {
                reason = "変更対象の機能か残作業を確認してください。";
                return false;
            }
            _features[index] = target;
        }
        Change = next;
        return true;
    }
}
