using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>1回分の公開予約。下書きを編集しても、確認対象は自動で入れ替えない。</summary>
public sealed class ReleaseBooking
{
    public int Week { get; }
    public WeekClock Time { get; }
    public Version TargetVersion { get; }
    public IReadOnlyList<string> FeatureIds { get; }
    internal int PublishedCount { get; }
    internal byte Scope { get; }

    internal ReleaseBooking(int week, WeekClock time, Version target, IEnumerable<string> ids, int count, byte scope)
    {
        Week = week;
        Time = time;
        TargetVersion = target;
        FeatureIds = ids.ToList().AsReadOnly();
        PublishedCount = count;
        Scope = scope;
    }
}

public partial class GameSimulation
{
    public ReleaseBooking Booking { get; private set; }
    public bool BookingDue => Booking?.Week == CurrentWeek && Booking.Time.Position == Clock.Position;

    // 機能IDが同じでも、範囲や必須作業が変わった予約は再確認する。
    private byte ReleaseScope(IReadOnlyList<string> ids)
    {
        int change = Change?.ReducedWeek > 0 && ids.Contains(Change.FeatureId) ? 1 : 0;
        int contract = Contract?.ReducedWeek > 0 && ids.Contains(Contract.Id) ? 2 : 0;
        int csv = CsvEvent != null && !CsvPending && ids.Contains("csv") ? 4 : 0;
        int scope = change | contract | csv;
        foreach (var f in _findings)
            if (ids.Contains(f.FeatureId) && f.Choice != FindingChoice.Pending &&
                !(f.Kind == FindingKind.CopiedDate && f.Choice == FindingChoice.Compromise))
                scope |= 1 << ((int)f.Kind + 2);
        return (byte)scope;
    }

    /// <summary>未完了の機能も予約可能。過去・現在と週外の時刻は選べない。</summary>
    public bool CanBookAt(int week, int day, int hour) =>
        week >= CurrentWeek && week <= CampaignJournal.MaxWeeks && day >= 0 && day <= 4 && hour >= 9 && hour <= 18 &&
        (week > CurrentWeek || WeekClock.At(day, hour).Position > Clock.Position);

    /// <summary>現在の下書きと版を指定した日時で予約する。再設定の失敗時には元の予約を保つ。</summary>
    public bool TryBookRelease(int week, int day, int hour, Version target, out string reason)
    {
        if (DecisionPending) reason = "先に開発中の報告を確認してください。";
        else if (!CanBookAt(week, day, hour)) reason = "これからの平日9〜18時を選んでね。";
        else if (ReleaseDraft.Count == 0) reason = "下書きに公開したい機能を追加してね。";
        else if (target == null || target != NextFeatureVersion && target != NextMajorVersion)
            reason = "本番の版が変わりました。次の版を選び直してください。";
        else
        {
            Booking = new ReleaseBooking(week, WeekClock.At(day, hour), target, ReleaseDraft,
                _releases.Count, ReleaseScope(ReleaseDraft));
            reason = null;
            return true;
        }
        return false;
    }

    /// <summary>確認・取消ボタンが参照した予約がまだ有効なときだけ取り消す。</summary>
    public bool TryCancelBooking(ReleaseBooking booking)
    {
        if (DecisionPending || booking == null || Booking != booking) return false;
        Booking = null;
        return true;
    }

    public bool CanPublishBooking(ReleaseBooking booking, out string reason)
    {
        if (DecisionPending) reason = "先に開発中の報告を確認してください。";
        else if (booking == null || booking != Booking || !BookingDue)
            reason = "現在の予約と時刻を確認してください。";
        else if (_releases.Count != booking.PublishedCount ||
            booking.TargetVersion != NextFeatureVersion && booking.TargetVersion != NextMajorVersion)
            reason = "本番の版が変わりました。次の版と対象を選び直してください。";
        else if (!ReleaseDraft.SequenceEqual(booking.FeatureIds) || booking.Scope != ReleaseScope(booking.FeatureIds))
            reason = "公開対象が変わりました。下書きを確認して予約し直してください。";
        else
        {
            foreach (string id in booking.FeatureIds)
                if (!CanRelease(id, out reason)) return false;
            reason = null;
            return true;
        }
        return false;
    }

    /// <summary>時刻・対象・版・承認を再確認した上で1回だけ公開する。保留中の予約は残す。</summary>
    public bool TryPublishBooking(ReleaseBooking booking, out string reason)
    {
        if (!CanPublishBooking(booking, out reason)) return false;
        return TryReleaseTogether(booking.FeatureIds, booking.TargetVersion, out reason);
    }

    internal bool RestoreBooking(ReleaseBooking booking)
    {
        var ids = booking.FeatureIds;
        if (booking.Week < CurrentWeek || booking.Week > CampaignJournal.MaxWeeks ||
            booking.Week == CurrentWeek && booking.Time.Position < Clock.Position ||
            ids.Count == 0 || ids.Distinct().Count() != ids.Count ||
            ids.Any(id => !_features.Any(f => f.Id == id)) || (booking.Scope & ~ReleaseScope(ids)) != 0 ||
            booking.PublishedCount < 0 || booking.PublishedCount > _releases.Count ||
            _releases.Take(booking.PublishedCount).Any(r => ids.Contains(r.FeatureId))) return false;
        var previous = _releases.Take(booking.PublishedCount).LastOrDefault()?.ProductVersion;
        if (!IsNextVersion(previous, booking.TargetVersion)) return false;
        Booking = booking;
        return true;
    }
}
