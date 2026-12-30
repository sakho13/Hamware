using System;
using System.Collections.Generic;
using System.Linq;

public enum TaskPurpose { Standard, Improvement, Recovery, Answer, Faq, Interview, Hiring, Migration, Monitoring, Sales, Contract, AiReview, Process, Finding }

/// <summary>今週の計画に加えた改善。保存時に追加順も維持する。</summary>
public sealed class ImprovementOrder
{
    public int Week { get; }
    public TaskType Type { get; }

    public TaskPurpose Purpose { get; }
    public string SourceId { get; }
    internal ImprovementOrder(int week, DevelopmentTask task)
    {
        Week = week;
        Type = task.Type;
        Purpose = task.Purpose;
        SourceId = task.SourceId;
    }
}

public partial class GameSimulation
{
    private readonly List<ImprovementOrder> _improvements = new List<ImprovementOrder>();
    internal IReadOnlyList<ImprovementOrder> WorkOrders => _improvements.AsReadOnly();
    public IReadOnlyList<ImprovementOrder> Improvements => _improvements
        .Where(i => i.Purpose == TaskPurpose.Improvement).ToList().AsReadOnly();
    public ProductDefinition Definition { get; private set; }
    public uint Seed { get; private set; }
    public uint RandomState { get; private set; }
    public IncidentState Incidents { get; private set; } = IncidentState.Empty;
    public CustomerState Customers { get; private set; } = CustomerState.Empty;
    internal Func<decimal> DrawOverride { get; set; }

    internal void Initialize(ProductDefinition definition, uint seed)
    {
        if (Definition != null || _employees.Count != 0 || _tasks.Count != 0 || CurrentWeek != 1)
            throw new InvalidOperationException("開始済みのゲームは再初期化できません。");
        Definition = definition ?? throw new ArgumentNullException(nameof(definition));
        Seed = RandomState = seed;
        InitializeRecruitment();
        InitializeSales();
        _review = NewReview(CurrentWeek);
    }

    // IDはセーブ内で一意。追加順で再構成でき、名前の変更・重複や抽選順に左右されない。
    internal Guid NextId(int offset = 0) => CampaignId(1, checked(_tasks.Count + offset + 1));
    internal Guid NextEmployeeId() => CampaignId(2, checked(_employees.Count + 1));

    private Guid CampaignId(short kind, int index)
    {
        return new Guid(index, kind, 0, (byte)(Seed >> 24), (byte)(Seed >> 16), (byte)(Seed >> 8),
            (byte)Seed, 0, 0, 0, 1);
    }

    private void ValidateNewTasks(List<DevelopmentTask> additions)
    {
        if (additions.Count == 0) return;
        var ids = new HashSet<Guid>(AllWork.Select(t => t.Id));
        foreach (var task in additions)
            if (!ids.Add(task.Id)) throw new InvalidOperationException("次週のタスクIDが重複しています。");
    }
}

/// <summary>セーブ形式v1の抽選順と遷移式。ゲームの試行再現用で、週を確定するまで本体に反映しない。</summary>
internal sealed class WeekRandom
{
    private readonly Func<decimal> _override;
    internal uint State { get; private set; }

    internal WeekRandom(uint state, Func<decimal> drawOverride = null)
    {
        State = state;
        _override = drawOverride;
    }

    internal decimal Draw()
    {
        uint next = unchecked(State * 1664525u + 1013904223u);
        decimal value = _override == null ? next / 4294967296m : _override();
        if (value < 0m || value >= 1m)
            throw new ArgumentOutOfRangeException(nameof(value), "抽選値は0以上1未満です。");
        State = next;
        return value;
    }
}
