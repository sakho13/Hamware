using System;
using System.Linq;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private Action _recheckRelease;

    private void ShowDecision(string notice = null)
    {
        if (Game.CsvPending)
        {
            ShowCsvDiscovery(notice);
            return;
        }
        var item = Game.PendingFinding;
        int index = Game.Employees.ToList().FindIndex(e => e.Id == item.ReporterId);
        var employee = Game.Employees[index];
        var feature = Game.Features.Single(f => f.Id == item.FeatureId);
        var copy = FindingText.For(item);
        var card = Modal($"{feature.Name}　｜　{copy.Stage}での発見");
        card.name = "finding";
        card.AddToClassList("csv-window");
        var list = new ScrollView();
        list.style.flexShrink = 1;
        card.Add(list);
        var line = Box("csv-intro");
        var face = Hamster(employee.Fatigue, index);
        face.Add(Text("！", "csv-alert"));
        line.Add(face);
        var speech = Box("csv-speech");
        speech.Add(Text($"W{item.Week}　{"月火水木金"[item.Time.Day]}曜 {item.Time.Hour:00}:{item.Time.Minute:00}　／　{employee.Name} からの報告", "muted"));
        speech.Add(Text("「" + copy.Speech + "」", "section-title"));
        speech.Add(Text($"現在の公開便益 {feature.Benefit}　・　追加のおしごとの担当と時間は自分で決めてね。", "muted"));
        line.Add(speech);
        list.Add(line);
        if (item.Chart != null)
        {
            var context = Text(FindingText.Conditions(item.Chart), "chart-conditions");
            context.name = "chart-context";
            list.Add(context);
        }

        void Option(FindingChoice choice, string label, string detail)
        {
            var row = Box("csv-option");
            string key = choice == FindingChoice.Investigate ? "finding-investigate" :
                choice == FindingChoice.Fix ? "finding-fix" : "finding-limit";
            var button = ActionButton(label, key,
                () => ResolveFinding(item, choice, index), "primary");
            row.Add(button);
            var body = Box("csv-copy");
            body.Add(Text(detail, "csv-impact"));
            row.Add(body);
            list.Add(row);
        }
        Option(FindingChoice.Fix, copy.Fix, copy.FixCost);
        if (item.Chart?.CanInvestigate == true)
            Option(FindingChoice.Investigate, copy.Investigation, copy.InvestigationCost);
        Option(FindingChoice.Compromise, copy.Alternative, copy.Cost);
        list.Add(Text(copy.Timing, "tip"));
        if (Game.Booking?.FeatureIds.Contains(feature.Id) == true)
            list.Add(Text($"公開予約は {BookingTime(Game.Booking)}。必須の追加作業があれば、予約を見直してね。", "small"));
        var footer = Box("draft-footer");
        footer.Add(Text(notice ?? "時計は停止中。対応を選んでも自動では公開されません。", "muted"));
        footer.Add(ActionButton("未決定のまま保存", "finding-save", SaveManual, "quiet"));
        card.Add(footer);
    }

    private void ResolveFinding(DevelopmentFinding item, FindingChoice choice, int index)
    {
        if (!Session.TryResolveFinding(item, choice)) return;
        var recheck = _recheckRelease;
        _recheckRelease = null;
        _selected = index;
        var answer = Game.Findings.Last();
        _message = FindingText.Summary(answer);
        if (Game.BookingDue) Render();
        else if (item.Kind == FindingKind.CopiedDate && choice == FindingChoice.Compromise)
        {
            if (recheck != null) recheck();
            else SwitchView(OfficeView.Service);
        }
        else if (Game.Clock.IsWeekEnd || Game.DeadlinePending) FinishBookingAction(_message);
        else if (answer.RequiredTasks.Count > 0) FocusTask(answer.RequiredTasks[0]);
        else FocusTask(item.SourceTaskId);
    }

    private static void DrawFindingReport(ScrollView scroll, WeekResult report)
    {
        foreach (var item in report.Findings)
        {
            var name = report.Employees.First(e => e.EmployeeId == item.ReporterId).Name;
            scroll.Add(Text($"W{item.Week}　{"月火水木金"[item.Time.Day]}曜 {item.Time.Hour:00}:{item.Time.Minute:00}　{name} の報告", "section-title"));
            var copy = FindingText.For(item);
            scroll.Add(Text(FindingText.Summary(item), "report-metrics"));
            if (item.Chart != null) scroll.Add(Text(FindingText.Conditions(item.Chart), "small"));
            scroll.Add(Text(copy.Impact(item.Choice), "small"));
            if (item.RequiredTasks.Count > 0) scroll.Add(Text(FindingText.Progress(item, report), "small"));
        }
    }
}

internal sealed class FindingText
{
    public string Investigation { get; }
    public string InvestigationCost { get; }
    public string Stage { get; }
    public string Cause { get; }
    public string Speech { get; }
    public string Fix { get; }
    public string FixCost { get; }
    public string Alternative { get; }
    public string Cost { get; }
    public string Timing { get; }

    private FindingText(string stage, string cause, string speech, string fix, string fixCost,
        string alternative, string cost, string timing, string investigation = null, string investigationCost = null)
    {
        Stage = stage;
        Cause = cause;
        Speech = speech;
        Fix = fix;
        FixCost = fixCost;
        Alternative = alternative;
        Cost = cost;
        Timing = timing;
        Investigation = investigation;
        InvestigationCost = investigationCost;
    }

    public static string Conditions(ChartFinding chart)
    {
        string database = PrototypePresentation.TechnologyName(chart.Stack.Database);
        string practice = chart.CanInvestigate ? "絞り込み調査が可能" : $"絞り込み調査は{TechnologyPractice.StepHours}hから";
        string scope = chart.ExtraHours > 0 ? $"関連箇所も修正 ＋{chart.ExtraHours}h相当" : "通常の修正範囲";
        return $"{chart.Stack.Name}　｜　{database}経験 {chart.PracticeHours}h・{practice}　｜　技術的負債 {chart.Debt:0.##}・{scope}";
    }

    private static FindingText Monthly(ChartFinding chart)
    {
        bool stale = chart.StaleTotals;
        return new FindingText("実装", stale ? "月次集計が古い" : "取引のない月がAPIにない",
            stale ? "金額を直したのに、グラフが前の合計のままだよ！" : "取引のない月が返ってこないよ。グラフに穴があいちゃう！",
            stale ? "集計を更新する" : "ゼロで補う",
            $"追加{chart.FixHours}h相当。{(stale ? "修正後に合計を更新するよ。" : "毎月の金額を並べられるよ。")}公開便益8",
            stale ? "確定月だけ表示" : "その月を省く",
            "追加なし。" + (stale ? "更新中の月は表示しないよ。" : "月ごとの比較が難しくなるよ。") + "公開便益 8 → 6",
            "調査・修正を選ぶと、追加のおしごとも終わってから公開できるよ。",
            stale ? "更新履歴を調べて修正" : "集計SQLを調べて修正",
            $"調査込みで追加{chart.InvestigationHours}h相当。経験を活かして修正箇所を絞り込むよ。公開便益8");
    }

    public string Impact(FindingChoice choice) => choice switch
    {
        FindingChoice.Fix => FixCost,
        FindingChoice.Investigate => InvestigationCost,
        _ => Cost
    };

    public static FindingText For(DevelopmentFinding item) => item.Chart != null ? Monthly(item.Chart) : item.Kind switch
    {
        FindingKind.MissingMonth => new FindingText("実装", "取引のない月がAPIにない",
            "取引のない月が返ってこないよ。グラフに穴があいちゃう！",
            "ゼロで補う", "追加8h相当。毎月の金額を並べられるよ。公開便益8",
            "その月を省く", "追加なし。月ごとの比較が難しくなるよ。公開便益 8 → 6",
            "ゼロ補完を選ぶと、描画と補完の両方が終わるまで月別グラフを公開できません。"),
        FindingKind.LongFunction => new FindingText("コードレビュー", "権限チェックの関数が巨大",
            "権限チェックがひとつの長い関数に！ 変更が大変そうだよ。",
            "関数を分割する", "追加12h相当。次の開発週に分割し、再レビュー後に公開。",
            "このまま進める", "追加なし。今週末に技術的負債＋2。公開便益は3のまま。",
            "どちらを選んでもスプリントレビューと振り返りは必要です。AIレビューの残りは変わりません。"),
        FindingKind.DoubleEntry => new FindingText("受入検証", "収支の修正で二重計上",
            "金額を直すと、修正前の分も合計に残ってるよ！",
            "修正機能を直す", "修正8h。翌週以降に再検証4h。公開便益12",
            "修正機能を外す", "再検証4h。登録後に金額を変更できません。公開便益 12 → 9",
            "受入検証と追加の再検証が終わるまで承認を保留します。使った検証時間は引き継ぎます。"),
        FindingKind.CopiedDate => new FindingText("公開直前", "履歴の古い日付をコピー",
            "履歴から入力したら、日付まで前のままになったよ！",
            "直して延期する", "追加8h相当。日付を今日に更新してから公開。公開便益5",
            "日付を除外する", "追加なし。日付は自分で入力。公開便益 5 → 4",
            "公開はいったん保留です。日付を除外する場合も、変更した内容と版を確認してから公開してね。"),
        _ => throw new ArgumentOutOfRangeException(nameof(item))
    };

    public static string Summary(DevelopmentFinding item)
    {
        var text = For(item);
        string action = item.Choice switch
        {
            FindingChoice.Fix => text.Fix,
            FindingChoice.Investigate => text.Investigation,
            FindingChoice.Compromise => text.Alternative,
            _ => "未決定"
        };
        return text.Cause + "　→　" + action;
    }

    public static string Progress(DevelopmentFinding item, WeekResult report)
    {
        var work = report.Tasks.Where(t => item.RequiredTasks.Contains(t.TaskId)).ToList();
        if (work.Count == 0) return "追加作業は未着手。公開を保留中";
        return string.Join("　／　", work.Select(t => t.Name + (t.CompletedThisWeek ? " 完了" : " 継続中")));
    }
}
