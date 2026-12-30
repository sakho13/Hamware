using System;
using System.Linq;

public enum OfficeStatus { AtDesk, Sales, Lunch, Leave, Finished }

/// <summary>本人の現在の時間枠。営業の場合だけ、当日の帰社時刻または直帰する時刻を返す。</summary>
public readonly struct OfficePresence
{
    public OfficeStatus Status { get; }
    public int ReturnHour { get; }
    public bool DirectHome { get; }

    internal OfficePresence(OfficeStatus status, int hour = 0, bool direct = false)
    {
        Status = status;
        ReturnHour = hour;
        DirectHome = direct;
    }
}

public partial class GameSimulation
{
    // 11〜12時の実績。午後の予定を変更しても、午前の最終枠は変わらない。
    internal byte MorningSales { get; private set; }

    internal bool RestoreMorningSales(byte? mask)
    {
        int possible = 0;
        for (int i = 0; i < _employees.Count; i++)
        {
            var e = _employees[i];
            if (e.Schedule.RegularHours - e.Schedule.LeaveHours >= Clock.RegularSlots &&
                _salesWork.Any(t => SpentOn(e, t) > 0)) possible |= 1 << i;
        }
        byte value = mask ?? (byte)possible;
        if ((value & ~possible) != 0) return false;
        MorningSales = value;
        return true;
    }

    /// <summary>消費処理と同じ登録順と時間枠から現在地を求める。時計や割当、乱数は変更しない。</summary>
    public OfficePresence PresenceOf(Employee employee)
    {
        int index = _employees.IndexOf(employee);
        if (index < 0) throw new ArgumentException("在籍中のなかまを指定してください。", nameof(employee));
        var plan = employee.Schedule;
        if (Clock.RegularSlots >= plan.RegularHours - plan.LeaveHours && plan.LeaveHours > 0)
            return new OfficePresence(OfficeStatus.Leave);

        int today = AvailableSlots(employee, WeekClock.At(Clock.Day, Clock.Day == 4 ? 18 : 20));
        if (today <= 0) return new OfficePresence(OfficeStatus.Finished);
        bool lunch = Clock.IsLunch;
        if (lunch && (MorningSales & (1 << index)) == 0) return new OfficePresence(OfficeStatus.Lunch);

        int sales = 0;
        foreach (var task in AllWork)
        {
            int left = GetAllocatedHours(employee, task) - SpentOn(employee, task);
            if (left <= 0) continue;
            if (task.Purpose != TaskPurpose.Sales) break;
            sales += left;
        }
        if (sales == 0) return new OfficePresence(lunch ? OfficeStatus.Lunch : OfficeStatus.AtDesk);

        int end = Clock.Hour + Math.Min(sales, today);
        if (Clock.Hour <= 12 && end > 12) end++;
        return new OfficePresence(OfficeStatus.Sales, end, sales >= today);
    }
}
