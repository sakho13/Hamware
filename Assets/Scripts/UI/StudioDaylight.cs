using System;

/// <summary>表示中の時刻だけから求める開発室の光と時計の角度。正午の休憩中も針は進む。</summary>
public readonly struct StudioDaylight
{
    public int Minutes { get; }
    public float HourDegrees => Minutes % 720 * .5f;
    public float MinuteDegrees => Minutes % 60 * 6f;
    public float Day { get; }
    public float Elevation { get; }
    public float Sunset { get; }
    public float Night { get; }

    public StudioDaylight(WeekClock clock)
    {
        Minutes = clock.Hour * 60 + clock.Minute;
        float hour = Minutes / 60f;
        Day = Math.Min(1, (hour - 9) / 9);
        Night = Blend(17, 18, hour);
        Sunset = Blend(14, 17, hour) * (1 - Night);
        // 高い昼の光は窓辺に、低くなる夕方の光は手前まで届く。
        Elevation = .48f + .42f * Blend(9, 12, hour) - .59f * Blend(12, 17, hour);
    }

    private static float Blend(float start, float end, float value)
    {
        float t = Math.Max(0, Math.Min(1, (value - start) / (end - start)));
        return t * t * (3 - 2 * t);
    }
}
