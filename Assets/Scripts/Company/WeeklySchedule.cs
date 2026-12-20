using System;

/// <summary>1人分の週の時間枠。予約した残業枠と実際に使った残業時間は区別する。</summary>
public sealed class WeeklySchedule
{
    public const int MaxOvertimeHours = 8;
    public int RegularHours { get; }
    public int OvertimeLimit { get; }
    public int LeaveHours { get; }
    public int MaximumHours => RegularHours + Math.Min(MaxOvertimeHours, int.MaxValue - RegularHours);
    public int Capacity => RegularHours - LeaveHours + OvertimeLimit;
    public bool IsStandard => LeaveHours == 0 && OvertimeLimit == 0;

    internal WeeklySchedule(int regularHours) : this(regularHours, 0, 0) { }

    private WeeklySchedule(int regularHours, int overtime, int leave)
    {
        RegularHours = regularHours;
        OvertimeLimit = overtime;
        LeaveHours = leave;
    }

    public int OvertimeWorked(int worked)
    {
        if (worked < 0 || worked > Capacity) throw new ArgumentOutOfRangeException(nameof(worked));
        return Math.Max(0, worked - RegularHours);
    }

    /// <summary>予定を置き換えた後に既存の全割当が収まるかを、画面と確定操作で共通に検証する。</summary>
    internal bool TryPlan(int overtime, int leave, int assigned, out WeeklySchedule plan, out string reason)
    {
        plan = null;
        if (overtime < 0 || overtime > MaximumHours - RegularHours)
            reason = $"残業は週に0〜{MaximumHours - RegularHours}hまでだよ。";
        else if (leave < 0 || leave > RegularHours)
            reason = $"休暇は週に0〜{RegularHours}hまでだよ。";
        else if (overtime > 0 && leave > 0)
            reason = "同じ週に残業と休暇は選べないよ。";
        else
        {
            int capacity = RegularHours - leave + overtime;
            if (assigned > capacity)
                reason = $"今の予定は{assigned}h。上限を{capacity}hにするには、先におしごとを{assigned - capacity}h減らしてね。";
            else
            {
                plan = overtime == OvertimeLimit && leave == LeaveHours
                    ? this : new WeeklySchedule(RegularHours, overtime, leave);
                reason = null;
            }
        }
        return plan != null;
    }
}
