using System;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private Label _timeLabel;
    private Label _period;
    private readonly VisualElement[] _dayFills = new VisualElement[5];
    private readonly Button[] _speeds = new Button[4];
    private Button _skip;
    private long _lastClockTicks;
    private int _lastShownMinute;
    private int _lastWorkHour;
    private static long FrameTicks => (long)Math.Round(Time.unscaledTimeAsDouble * TimeSpan.TicksPerSecond);

    private void AddClock(VisualElement footer)
    {
        _lastWorkHour = Game.Clock.Day * 24 + Game.Clock.Hour;
        var display = Box("week-clock");
        var line = Box("clock-line");
        _timeLabel = Text("", "clock-time");
        _timeLabel.name = "clock-time";
        _period = Text("", "clock-period");
        _period.name = "clock-period";
        line.Add(_timeLabel);
        line.Add(_period);
        display.Add(line);
        var days = Box("clock-days");
        for (int i = 0; i < _dayFills.Length; i++)
        {
            var track = Box("clock-day");
            _dayFills[i] = Box("clock-fill");
            track.Add(_dayFills[i]);
            days.Add(track);
        }
        display.Add(days);
        display.tooltip = "月〜金 9〜18時　昼休み 12〜13時。おしごとの結果は週末に反映するよ。";
        footer.Add(display);

        var controls = Box("clock-controls");
        int index = 0;
        foreach (int speed in new[] { 0, 1, 3, 10 })
        {
            var option = ActionButton(speed == 0 ? "停止" : $"{speed}倍", "clock-" + speed, () =>
            {
                if (speed == 0) PauseClock();
                else
                {
                    _discardHourDrafts?.Invoke();
                    if (!Session.TryPlayClock(speed)) return;
                    _lastClockTicks = FrameTicks;
                    RefreshClock();
                }
            });
            option.userData = speed;
            _speeds[index++] = option;
            controls.Add(option);
        }
        _skip = ActionButton("", "advance", () => HandleStop(Session.SkipClock()), "clock-skip");
        controls.Add(_skip);
        footer.Add(controls);
        RefreshClock();
    }

    private void RefreshClock()
    {
        var clock = Game.Clock;
        _studio.ClockSpeed = Session.ClockSpeed;
        _studio.ShowTime(clock);
        int hour = clock.Day * 24 + clock.Hour;
        if (_lastWorkHour != hour)
        {
            _lastWorkHour = hour;
            RefreshWork();
        }
        int minute = clock.Hour * 60 + clock.Minute + clock.Day * 1440;
        if (_lastShownMinute / ServiceMetrics.Interval != minute / ServiceMetrics.Interval &&
            Root.Q<Label>("service-load") is Label response)
        {
            RefreshServiceLoad(response);
            if (Root.Q<Button>("service-budget") is Button budget) RefreshBudget(budget);
        }
        _lastShownMinute = minute;
        _timeLabel.text = $"{"月火水木金"[clock.Day]}曜 {clock.Hour:00}:{clock.Minute:00}";
        _period.text = clock.IsWeekEnd ? "週末" : Game.IsAfterWork ? "終業" : clock.IsOvertime ? "残業" :
            clock.IsLunch ? "昼休み" : clock.Hour < 12 ? "午前" : "午後";
        _period.EnableInClassList("break-time", clock.IsLunch);
        for (int i = 0; i < _dayFills.Length; i++)
        {
            float percent = Mathf.Clamp01((clock.RegularMinutes - i * 480) / 480f) * 100;
            _dayFills[i].style.width = Length.Percent(percent);
        }
        foreach (var option in _speeds)
        {
            int speed = (int)option.userData;
            option.SetEnabled(speed == 0 || !clock.IsWeekEnd && !Game.BookingDue && !Game.DecisionPending);
            option.EnableInClassList("clock-active", speed == Session.ClockSpeed);
        }
        var next = Game.NextStop;
        _skip.text = next == ClockStop.Development ? "次の判断へ" :
            next == ClockStop.Release ? "公開予約の確認へ" :
            clock.IsWeekEnd ? "週を確定へ" :
            next == ClockStop.Deadline ? "期限の確認へ" : "週末まで進む";
    }

    private void PauseClock()
    {
        if (Session == null || Session.ClockSpeed == 0) return;
        Session.PauseClock();
        RefreshClock();
    }

    private void OnApplicationFocus(bool focused)
    {
        if (!focused) PauseClock();
    }

    private void Update()
    {
        if (_choosing || Session == null || Session.ClockSpeed == 0) return;
        long now = FrameTicks;
        var elapsed = TimeSpan.FromTicks(Math.Max(0, now - _lastClockTicks));
        _lastClockTicks = now;
        var stop = Session.TickClock(elapsed);
        var clock = Game.Clock;
        if (stop != ClockStop.None) HandleStop(stop);
        else if (_lastShownMinute != clock.Hour * 60 + clock.Minute + clock.Day * 1440) RefreshClock();
    }

    private void HandleStop(ClockStop stop)
    {
        RefreshClock();
        if (stop == ClockStop.Development) { Render(); return; }
        if (stop == ClockStop.Release) ShowBookingDue();
        if (stop == ClockStop.WeekEnd) ConfirmWeek();
        if (stop != ClockStop.Deadline) return;
        var card = Modal("金曜 09:00　今週が公開期限だよ");
        card.name = "deadline-stop";
        if (Game.ChangeDueThisWeek)
        {
            card.Add(Text($"追加要望「{Game.Change.Name}」は未公開です。公開期限と便益を確認しよう。", "modal-copy"));
            card.Add(ActionButton("追加要望を確認", "clock-change", ShowChange, "primary"));
        }
        if (Game.ContractDueThisWeek)
        {
            card.Add(Text($"{Game.Contract.Client} の契約は未公開です。このまま週を終えると契約先の満足度が10下がります。", "modal-copy"));
            card.Add(ActionButton("契約を確認", "clock-sales", () => ShowSales(), "primary"));
        }
        card.Add(ActionButton("停止したまま戻る", "close-modal", CloseModal, "quiet"));
        card.Add(ActionButton(Game.NextStop == ClockStop.Release ? "公開予約の確認へ" : "週末まで進む", "clock-weekend", () => HandleStop(Session.SkipClock())));
    }
}
