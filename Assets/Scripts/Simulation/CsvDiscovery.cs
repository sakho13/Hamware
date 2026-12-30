using System;
using System.Linq;

/// <summary>CSV取込の報告と選択の記録。追加作業の完了効果は週末だけ反映する。</summary>
public enum CsvChoice : byte { Pending, Utf8Only, Library, Detect }

public sealed class CsvDiscovery
{
    public const int Threshold = 8;
    public int Week { get; }
    public WeekClock Time { get; }
    public Guid ReporterId { get; }
    public Guid ApiId { get; }
    public CsvChoice Choice { get; }
    public Guid ExtraTaskId { get; }
    internal int OrderIndex { get; }

    internal CsvDiscovery(int week, WeekClock time, Guid reporter, Guid api, int index,
        CsvChoice choice = CsvChoice.Pending, Guid extra = default)
    {
        Week = week;
        Time = time;
        ReporterId = reporter;
        ApiId = api;
        OrderIndex = index;
        Choice = choice;
        ExtraTaskId = extra;
    }
}

/// <summary>既存の実装と同じスキル・工程で進め、通常の完了効果だけを置き換える。</summary>
public sealed class CsvSupportTask : DevelopmentTask
{
    public CsvChoice Choice { get; }
    public int DebtChange => Choice == CsvChoice.Library ? 2 : 0;
    public int QualityChange => Choice == CsvChoice.Detect ? 2 : 0;

    internal CsvSupportTask(Guid id, CsvChoice choice)
        : base(id, choice == CsvChoice.Library ? "CSV文字コード判別ライブラリの導入" : "CSV文字コード自動判別の実装",
            choice == CsvChoice.Library ? 8 : 16, TaskType.BackendImplementation, TaskPurpose.Standard, "csv")
    {
        Choice = choice;
    }
}

public partial class GameSimulation
{
    private DevelopmentTask _csvApi;
    private int _csvPastHours;
    internal bool LegacyCsv { get; set; }
    internal void TrackCsv(DevelopmentTask api) => _csvApi = api;

    public CsvDiscovery CsvEvent { get; private set; }
    public bool CsvPending => CsvEvent?.Choice == CsvChoice.Pending;

    private int CsvHours(bool planned)
    {
        int hours = _csvPastHours;
        foreach (var e in _employees)
            hours += planned ? GetAllocatedHours(e, _csvApi) : SpentOn(e, _csvApi);
        return hours;
    }

    private bool CsvPlanned => _csvApi != null && !LegacyCsv && CsvEvent == null &&
        CsvHours(true) >= CsvDiscovery.Threshold;

    /// <summary>現在の報告に対する最初の選択だけを反映する。追加チケットに時間は割り当てない。</summary>
    public bool TryResolveCsv(CsvDiscovery report, CsvChoice choice)
    {
        if (!CsvPending || report != CsvEvent || choice == CsvChoice.Pending ||
            !Enum.IsDefined(typeof(CsvChoice), choice)) return false;
        int index = _features.FindIndex(f => f.Id == "csv");
        var feature = _features[index];
        CsvSupportTask extra = choice == CsvChoice.Utf8Only ? null : new CsvSupportTask(NextId(), choice);
        var updated = new Feature(feature.Id, feature.Name, extra == null ? 1 : feature.Benefit,
            extra == null ? feature.TaskIds : feature.TaskIds.Append(extra.Id));
        if (extra != null) AddTask(extra);
        _features[index] = updated;
        CsvEvent = new CsvDiscovery(report.Week, report.Time, report.ReporterId, report.ApiId,
            report.OrderIndex, choice, extra?.Id ?? Guid.Empty);
        return true;
    }

    internal bool RestoreCsv(long position, Guid reporter, int index, CsvChoice choice)
    {
        if (LegacyCsv || CsvEvent != null || _csvApi == null || _csvApi.IsCompleted ||
            !_employees.Any(e => e.Id == reporter) || position < 0 || position > WeekClock.End) return false;
        var time = new WeekClock(position);
        if (time.Hour < 10 || time.Hour == 13 || time.Position != WeekClock.At(time.Day, time.Hour).Position)
            return false;
        CsvEvent = new CsvDiscovery(CurrentWeek, time, reporter, _csvApi.Id, index);
        return CsvPending && (choice == CsvChoice.Pending || TryResolveCsv(CsvEvent, choice));
    }

    internal bool ValidCsvRecord(bool committed)
    {
        if (_csvApi == null) return !LegacyCsv && CsvEvent == null;
        int hours = CsvHours(committed);
        if (CsvEvent == null) return LegacyCsv || hours < CsvDiscovery.Threshold;
        if (CsvEvent.Week != CurrentWeek) return true;
        var e = _employees.First(x => x.Id == CsvEvent.ReporterId);
        return _csvPastHours < CsvDiscovery.Threshold && hours >= CsvDiscovery.Threshold &&
            (committed ? !CsvPending && GetAllocatedHours(e, _csvApi) > 0 :
                SpentOn(e, _csvApi) > 0 && CsvEvent.Time.Position <= Clock.Position &&
                (!CsvPending || CsvEvent.Time.Position == Clock.Position));
    }

    internal bool ReachedLegacyCsv => _csvApi != null && CsvHours(false) >= CsvDiscovery.Threshold;
}
