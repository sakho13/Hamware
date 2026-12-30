using System;
using System.Linq;

public enum ClockStop { None, Deadline, WeekEnd, Release, Development }

/// <summary>月曜9時から金曜18時まで。時間枠だけを表し、割当・作業進捗には触れない。</summary>
public readonly struct WeekClock
{
    // 通常速度では実時間1秒でゲーム内18分。端数をフレームごとに丸めずに保存する。
    private const long UnitsPerMinute = TimeSpan.TicksPerSecond;
    private const int DayMinutes = 9 * 60;
    private const int SlotMinutes = DayMinutes + 120; // 月〜木の残業を各日最大2時間まで表せる。
    private const long DayUnits = SlotMinutes * UnitsPerMinute;
    internal const long Friday = 4 * DayUnits;
    internal const long End = Friday + DayMinutes * UnitsPerMinute;
    internal long Position { get; }

    internal WeekClock(long position)
    {
        if (position < 0 || position > End) throw new ArgumentOutOfRangeException(nameof(position));
        Position = position;
    }

    /// <summary>月曜を0、金曜を4とする。</summary>
    public int Day => (int)(Position / DayUnits);
    private int Today => (int)(Position % DayUnits / UnitsPerMinute);
    public int Hour => 9 + Today / 60;
    public int Minute => Today % 60;
    internal int RegularSlots => RegularMinutes / 60;
    internal int ExtraSlots => Day * 2 + Math.Max(0, Hour - 18);
    public bool IsLunch => Hour == 12;
    public bool IsWeekEnd => Position == End;
    public bool IsOvertime => Hour >= 18 && !IsWeekEnd;

    /// <summary>昼休み・夜間・残業を除いた、今週の通常時間帯の経過分数。週末は2400分。</summary>
    public int RegularMinutes => Day * 480 + Math.Min(Today, 180) + Math.Min(Math.Max(Today - 240, 0), 300);

    /// <summary>通常枠の末尾を休暇にし、実際に割り当てた残業だけを月〜木に順番に置く。</summary>
    public int ElapsedCapacityMinutes(Employee employee)
    {
        if (employee == null) throw new ArgumentNullException(nameof(employee));
        int regular = Math.Min(RegularMinutes, Math.Min(40, employee.WeeklyAvailableHours - employee.Schedule.LeaveHours) * 60);
        int extra = employee.Schedule.SpentExtra * 60 +
            Math.Min((employee.OvertimeHours - employee.Schedule.SpentExtra) * 60,
                Math.Max(0, Day * 120 + Math.Max(0, Today - DayMinutes) - employee.Schedule.PastExtraSlots * 60));
        return regular + extra;
    }

    internal static WeekClock At(int day, int hour) =>
        new WeekClock(day * DayUnits + (hour - 9) * 60 * UnitsPerMinute);

    internal WeekClock Advance(long units, int overtimeHours, long limit)
    {
        long position = Position;
        while (position < limit && units > 0)
        {
            int day = (int)(position / DayUnits);
            int extra = Math.Min(Math.Max(overtimeHours - day * 2, 0), 2);
            long close = day * DayUnits + (DayMinutes + extra * 60) * UnitsPerMinute;
            // 夕方に予定を減らした場合も、通過した時刻を巻き戻さない。
            long span = Math.Max(0, Math.Min(close, limit) - position);
            if (units < span) return new WeekClock(position + units);
            units -= span;
            position = Math.Min(limit, (day + 1) * DayUnits);
        }
        return new WeekClock(position);
    }

    internal static long ToUnits(TimeSpan elapsed, int speed)
    {
        if (elapsed < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(elapsed));
        if (speed != 1 && speed != 3 && speed != 10) throw new ArgumentOutOfRangeException(nameof(speed));
        return Math.Min(elapsed.Ticks, End) * 18 * speed;
    }
}

public partial class GameSimulation
{
    public WeekClock Clock { get; private set; }
    public bool ChangeDueThisWeek => Change?.ReleasedWeek == 0 && Change.DueWeek == CurrentWeek;
    public bool ContractDueThisWeek => Contract?.ReleasedWeek == 0 && Contract.DueWeek == CurrentWeek;

    private bool _deferredDeadline;
    public bool DeadlinePending => _deferredDeadline && (ChangeDueThisWeek || ContractDueThisWeek);

    /// <summary>同時刻では開発中の報告、公開予約、未解決の期限、週末の順に確認する。</summary>
    public ClockStop NextStop => NextDecision(out _, out _, out _);

    private ClockStop ScheduledStop
    {
        get
        {
            bool deadline = DeadlinePending || Clock.Position < WeekClock.Friday &&
                (ChangeDueThisWeek || ContractDueThisWeek);
            if (Booking?.Week == CurrentWeek && (!deadline || Booking.Time.Position <= WeekClock.Friday))
                return ClockStop.Release;
            return deadline ? ClockStop.Deadline : ClockStop.WeekEnd;
        }
    }

    // 実際の消費と同じ登録順で、対象の前に残っている予定だけを差し引く。
    private long WorkStop(DevelopmentTask task, int remaining, long limit, out Employee reporter)
    {
        reporter = null;
        if (task == null || TeamHours(task, true) < remaining) return long.MaxValue;
        remaining -= TeamHours(task, false);
        var ranges = new (Employee Employee, int Start, int End)[_employees.Count];
        int count = 0;
        foreach (var e in _employees)
        {
            int hours = GetAllocatedHours(e, task) - SpentOn(e, task);
            if (hours <= 0) continue;
            int start = 0;
            foreach (var prior in _tasks)
            {
                if (prior == task) break;
                start += GetAllocatedHours(e, prior) - SpentOn(e, prior);
            }
            ranges[count++] = (e, start, start + hours);
        }

        // 同じ実働枠に複数人がいたときは名簿順で報告者を決める。
        for (int day = Clock.Day; day <= 4; day++)
        {
            for (int hour = 10; hour <= (day == 4 ? 18 : 20); hour++)
            {
                if (hour == 13) continue;
                var end = WeekClock.At(day, hour);
                if (end.Position <= Clock.Position) continue;
                if (end.Position > limit) return long.MaxValue;
                var start = WeekClock.At(day, hour - 1);
                for (int i = 0; i < count; ++i)
                {
                    var range = ranges[i];
                    int before = start.Position < Clock.Position ? 0 : AvailableSlots(range.Employee, start);
                    if (before < range.Start || before >= range.End || AvailableSlots(range.Employee, end) == before)
                        continue;
                    if (--remaining > 0) continue;
                    reporter = range.Employee;
                    return end.Position;
                }
            }
        }
        return long.MaxValue;
    }

    private ClockStop NextDecision(out long limit, out Employee reporter, out FindingKind kind)
    {
        reporter = null;
        kind = default;
        if (DecisionPending)
        {
            limit = Clock.Position;
            return ClockStop.Development;
        }
        var stop = ScheduledStop;
        limit = stop == ClockStop.Release ? Booking.Time.Position :
            stop == ClockStop.Deadline ? WeekClock.Friday : WeekClock.End;
        // CSV実装と権限のスプリントレビューは別の工程。家計簿の実装と検証も同時には走らない。
        int hours = CsvDiscovery.Threshold - _csvPastHours;
        var task = CsvPlanned ? _csvApi : Trigger(out kind, out hours);
        long discovery = WorkStop(task, hours, limit, out reporter);
        if (discovery > limit) return stop;
        limit = discovery;
        return ClockStop.Development;
    }

    /// <summary>実時間と倍率（1・3・10）から次の判断まで進む。超過分を持ち越さず、週は確定しない。</summary>
    public ClockStop AdvanceClock(TimeSpan elapsed, int speed) => MoveClock(WeekClock.ToUnits(elapsed, speed));

    /// <summary>倍速と同じ規則で次の判断または週末まで進む。</summary>
    public ClockStop SkipToNextStop() => MoveClock(WeekClock.End);

    private int RemainingOvertime
    {
        get
        {
            int hours = 0;
            foreach (var employee in _employees)
                hours = Math.Max(hours, employee.OvertimeHours - employee.Schedule.SpentExtra);
            return hours;
        }
    }

    public bool IsAfterWork => Clock.IsOvertime && (Clock.Hour == 20 || RemainingOvertime == 0);

    private ClockStop MoveClock(long units)
    {
        var stop = NextDecision(out long limit, out var reporter, out var kind);
        var next = Clock.Advance(units, Clock.ExtraSlots + RemainingOvertime, limit);
        ConsumeUntil(next);
        Clock = next;
        if (Clock.Position != limit) return ClockStop.None;
        if (reporter != null && kind != default)
        {
            var source = Trigger(out _, out _);
            Report(kind, Clock, reporter.Id, source.Id);
        }
        else if (reporter != null)
            CsvEvent = new CsvDiscovery(CurrentWeek, Clock, reporter.Id, _csvApi.Id,
                _improvements.Count(order => order.Week == CurrentWeek));
        _deferredDeadline = (stop == ClockStop.Development || stop == ClockStop.Release) && limit == WeekClock.Friday;
        if (stop == ClockStop.Release && CanPublishBooking(Booking, out _) &&
            TryInspectRelease(Booking.FeatureIds)) return ClockStop.Development;
        return stop;
    }

    internal void RestoreClock(long position, bool deferred = false)
    {
        Clock = new WeekClock(position);
        _deferredDeadline = deferred;
    }
}
