using System;
using System.Linq;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private void ShowCsvDiscovery(string notice = null)
    {
        var report = Game.CsvEvent;
        int index = Game.Employees.ToList().FindIndex(e => e.Id == report.ReporterId);
        var reporter = Game.Employees[index];
        var api = Game.Tasks.Single(t => t.Id == report.ApiId);
        decimal remaining = api.RequiredProgressHours - api.CompletedProgressHours - Game.ProgressThisWeek(api);
        var card = Modal("CSV取込API　｜　文字コード、どうしよう？");
        card.name = "csv-discovery";
        card.AddToClassList("csv-window");
        var list = new ScrollView();
        list.style.flexShrink = 1;
        card.Add(list);
        var line = Box("csv-intro");
        var face = Hamster(reporter.Fatigue, index);
        face.Add(Text("！", "csv-alert"));
        line.Add(face);
        var speech = Box("csv-speech");
        speech.Add(Text($"W{Game.CurrentWeek}　{"月火水木金"[report.Time.Day]}曜 {report.Time.Hour:00}:00　／　{reporter.Name} からの報告", "muted"));
        speech.Add(Text("「Shift_JIS と UTF-8 が混ざってる！ どっちも読めるようにする？」", "section-title"));
        speech.Add(Text($"APIの残り {N(remaining)}h相当　・　追加分は公開に必須。担当と時間は自分で決めてね。", "muted"));
        line.Add(speech);
        list.Add(line);

        void Option(CsvChoice choice, string name, string label, string detail)
        {
            var row = Box("csv-option");
            row.Add(ActionButton(label, name, () =>
            {
                if (!Session.TryResolveCsv(report, choice)) return;
                _selected = index;
                _message = PrototypePresentation.CsvResult(choice);
                if (Game.BookingDue) Render();
                else if (Game.Clock.IsWeekEnd || Game.DeadlinePending) FinishBookingAction(_message);
                else FocusTask(Game.CsvEvent.ExtraTaskId == Guid.Empty ? report.ApiId : Game.CsvEvent.ExtraTaskId);
            }, "primary"));
            var copy = Box("csv-copy");
            copy.Add(Text(PrototypePresentation.CsvResult(choice), "csv-impact"));
            copy.Add(Text(detail, "small"));
            row.Add(copy);
            list.Add(row);
        }

        Option(CsvChoice.Utf8Only, "csv-utf8", "UTF-8 に限定", "追加の遅れなし。Shift_JIS を使うお客さんには変換が必要です。");
        Option(CsvChoice.Library, "csv-library", "ライブラリを使う", "両方に対応。早めに仕上がる分、あとで保守の手間が増えます。");
        Option(CsvChoice.Detect, "csv-detect", "自動判別を自作", "両方に対応。時間はかかるけど、読み間違いを減らせます。");
        list.Add(Text(Game.Booking?.FeatureIds.Contains("csv") == true
            ? $"CSVの公開予約は {BookingTime(Game.Booking)}。選択後に対象を確認し、予約し直してね。"
            : "CSVに固定の納期はありません。追加分が今週中に終わらないと、公開は早くても再来週です。", "tip"));
        var footer = Box("draft-footer");
        footer.Add(Text(notice ?? "時計は停止中。選ぶと予定を見直せます。", "muted"));
        footer.Add(ActionButton("未決定のまま保存", "csv-save", SaveManual, "quiet"));
        card.Add(footer);
    }

    private static void DrawCsvReport(ScrollView scroll, WeekResult report)
    {
        var item = report.CsvEvent;
        if (item == null) return;
        var name = report.Employees.Single(e => e.EmployeeId == item.ReporterId).Name;
        scroll.Add(Text($"CSV取込API　{"月火水木金"[item.Time.Day]}曜 {item.Time.Hour:00}:00　{name} が文字コードの混在を発見", "section-title"));
        scroll.Add(Text(WeeklyRecap.CsvOutcome(report), "report-metrics"));
    }
}
