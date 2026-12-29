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

    // 経過済みの空き・残業は予定を変更しても元に戻さない。
    internal int ElapsedRegular { get; }
    internal int Idle { get; }
    internal int PastExtraSlots { get; }
    internal int SpentExtra { get; }
    /// <summary>今週の上限から経過済みの空き時間と使えなくなった残業枠を除いた時間。</summary>
    public int UsableCapacity => RegularHours - LeaveHours - Idle +
        Math.Min(OvertimeLimit, SpentExtra + MaxOvertimeHours - PastExtraSlots);

    internal WeeklySchedule(int regularHours) : this(regularHours, 0, 0) { }

    private WeeklySchedule(int regularHours, int overtime, int leave,
        int elapsed = 0, int idle = 0, int slots = 0, int extra = 0)
    {
        ElapsedRegular = elapsed;
        Idle = idle;
        PastExtraSlots = slots;
        SpentExtra = extra;
        RegularHours = regularHours;
        OvertimeLimit = overtime;
        LeaveHours = leave;
    }

    internal WeeklySchedule At(int elapsed, int idle, int slots, int extra) =>
        new WeeklySchedule(RegularHours, OvertimeLimit, LeaveHours, elapsed, idle, slots, extra);

    public int OvertimeWorked(int worked)
    {
        if (worked < 0 || worked > Capacity) throw new ArgumentOutOfRangeException(nameof(worked));
        return Math.Min(worked, Math.Max(SpentExtra, worked - (RegularHours - Idle)));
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
        else if (overtime < SpentExtra)
            reason = $"すでに残業した{SpentExtra}hは減らせないよ。";
        else if (leave != LeaveHours && ElapsedRegular > RegularHours - Math.Max(leave, LeaveHours))
            reason = "過ぎた時間の休暇は変えられないよ。";
        else
        {
            var next = new WeeklySchedule(RegularHours, overtime, leave, ElapsedRegular, Idle, PastExtraSlots, SpentExtra);
            int capacity = next.UsableCapacity;
            if (assigned > capacity)
                reason = $"今の予定は{assigned}h。上限を{capacity}hにするには、先におしごとを{assigned - capacity}h減らしてね。";
            else
            {
                plan = overtime == OvertimeLimit && leave == LeaveHours
                    ? this : next;
                reason = null;
            }
        }
        return plan != null;
    }
}
