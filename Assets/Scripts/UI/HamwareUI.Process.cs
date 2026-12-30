using System;
using System.Linq;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private static string MethodName(DevelopmentProcess process) =>
        process == DevelopmentProcess.Free ? "自由進行" : process.ToString();

    private static string PhaseName(ProcessPhase phase) => phase switch
    {
        ProcessPhase.Planning => "計画",
        ProcessPhase.Development => "開発",
        ProcessPhase.Review => "レビュー・振り返り",
        ProcessPhase.Design => "設計",
        ProcessPhase.Implementation => "実装",
        ProcessPhase.Verification => "検証",
        _ => "自由進行"
    };

    private static string ProcessName(ProcessState state) => state.Method == DevelopmentProcess.Scrum
        ? $"Scrum　Sprint {state.Cycle}" : $"Waterfall　第{state.Cycle}期";

    private static Func<DevelopmentProcess> ProcessSelector(VisualElement parent, DevelopmentProcess selected)
    {
        var panel = Box("method-picker");
        var row = Box("method-options");
        var detail = Text("", "method-note");
        void Choose(DevelopmentProcess value)
        {
            selected = value;
            foreach (var button in row.Children())
                button.EnableInClassList("method-selected", button.name == "method-" + selected);
            detail.text = selected switch
            {
                DevelopmentProcess.Scrum => "計画4h → 開発1週 → レビューと振り返り6h。試作の段階で声が届きます。",
                DevelopmentProcess.Waterfall => "設計12h → 機能の完成まで実装 → 検証8h。設計後の変更には手戻りが生じます。",
                _ => "会議や工程の制約なし。必要なおしごとが終わったら次に進めるよ。"
            };
        }
        foreach (DevelopmentProcess value in Enum.GetValues(typeof(DevelopmentProcess)))
            row.Add(ActionButton(MethodName(value), "method-" + value, () => Choose(value)));
        panel.Add(row);
        panel.Add(detail);
        panel.Add(Text("開発方式は開始後に変更できません。", "small"));
        Choose(selected);
        parent.Add(panel);
        return () => selected;
    }

    private VisualElement ProcessBar()
    {
        var state = Game.Process;
        var bar = ActionButton("", "process", ShowProcess, "process-bar");
        bar.Add(Text(ProcessName(state), "process-title"));
        var phases = state.Method == DevelopmentProcess.Scrum
            ? new[] { ProcessPhase.Planning, ProcessPhase.Development, ProcessPhase.Review }
            : new[] { ProcessPhase.Design, ProcessPhase.Implementation, ProcessPhase.Verification };
        foreach (var phase in phases)
        {
            var label = Text(PhaseName(phase), "phase");
            if (phase == state.Phase) label.AddToClassList("phase-current");
            bar.Add(label);
        }
        bar.Add(Text("›", "phase"));
        return bar;
    }

    private static string NextStep(ProcessPhase phase) => phase switch
    {
        ProcessPhase.Planning => "スプリント計画を完了すると、翌週は開発に集中できます。",
        ProcessPhase.Development => "開発は今週まで。未完の進捗を残したまま、次はレビューに進みます。",
        ProcessPhase.Review => "レビューと振り返りを両方終えると、完成した機能を翌週から公開できます。",
        ProcessPhase.Design => "要件定義と設計を終えると、翌週から実装できます。仕様を縮小するなら設計中に決めましょう。",
        ProcessPhase.Implementation => "未検証の機能を1件以上完成させると、翌週から検証に進めます。",
        ProcessPhase.Verification => "受入検証と必須の手戻りを終えると、完成した機能を翌週から公開できます。",
        _ => ""
    };

    private void ShowProcess()
    {
        var state = Game.Process;
        var modal = Modal($"{ProcessName(state)}　／　{PhaseName(state.Phase)}");
        var body = new ScrollView();
        body.style.flexShrink = 1;
        body.Add(Text($"W{state.SinceWeek}から　 ·　 {NextStep(state.Phase)}", "process-help"));
        foreach (var task in Game.ProcessSteps)
        {
            int planned = task.RequiredProgressHours - (int)task.CompletedProgressHours - Game.RemainingFixedHours(task);
            var button = ActionButton($"{task.Name}　{task.CompletedProgressHours}/{task.RequiredProgressHours}h　" +
                (task.IsCompleted ? "完了" : $"今週 {planned}h　›"), "focus-" + task.SourceId, () => FocusTask(task.Id));
            button.SetEnabled(!task.IsCompleted);
            body.Add(button);
        }
        body.Add(Text("機能ごとの進み具合", "section-title"));
        foreach (var feature in Game.Features)
        {
            string status = Game.Releases.Any(r => r.FeatureId == feature.Id) ? "公開済み" :
                Game.CanRelease(feature.Id, out var why) ? "公開可能" : why;
            body.Add(Text(feature.Name + "　／　" + status, "small"));
        }
        body.Add(Text("顧客の声と変更受付", "section-title"));
        body.Add(Text(state.Method == DevelopmentProcess.Scrum
            ? "レビューで試作への反応を確認。初回の問い合わせは公開週の確定時から。縮小は計画と開発で可能です。"
            : "初回の問い合わせは公開翌週の確定時から。設計時の追加要望は必要な時間がすぐにわかり、実装・検証で届くと影響調査が必要です。", "small"));
        if (Game.Change != null) body.Add(Text(ChangeImpact(Game.Change), "growth-note"));
        var last = Game.History.LastOrDefault(w => w.Feedback != null);
        if (last != null) body.Add(Text($"W{last.Week}　{last.Feedback}", "process-help"));
        modal.Add(body);
        modal.Add(ActionButton("公開・運用を見る", "process-service", () => SwitchView(OfficeView.Service), "primary"));
        modal.Add(ActionButton("戻る", "close-process", CloseModal, "quiet"));
    }

    private static string ChangeImpact(ChangeRequest change)
    {
        string survey = change.NeedsSurvey ? "　／　実装前に影響調査が必要" : "";
        return $"{PhaseName(change.ArrivalPhase)}で受付　／　手戻り ＋{change.ReworkHours}h相当{survey}";
    }

    private static void DrawProcessReport(VisualElement view, WeekResult report)
    {
        var state = report.Process;
        if (state.IsFree) return;
        var next = report.NextProcess;
        var heading = Text($"{ProcessName(state)}　／　{PhaseName(state.Phase)}　→　次週 {PhaseName(next.Phase)}", "section-title");
        heading.name = "process-result";
        view.Add(heading);
        foreach (var task in report.Tasks.Where(t => t.Purpose == TaskPurpose.Process))
            view.Add(Text($"{task.Name}　おしごと {task.WorkedHours}h　／　累計 {task.ProgressAfter}/{task.RequiredProgress}h", "report-line"));
        if (report.Feedback != null) view.Add(Text(report.Feedback, "process-help"));
        view.Add(Text(NextStep(next.Phase), "small"));
    }
}
