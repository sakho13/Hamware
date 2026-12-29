using System.Collections.Generic;
using System.Linq;

/// <summary>3Dと社員カードが同じ勤務計画を参照する。姿勢と復旧担当の表示は独立。</summary>
internal sealed class StudioActivity
{
    public bool Tired { get; }
    public bool Repairing { get; }
    public bool Working => Jobs.Count > 0;
    public IReadOnlyList<AllocationSnapshot> Jobs { get; }
    public string Label => Repairing ? "復旧中" : Working ? "おしごと中" : "のんびり中";
    public string Reaction { get; }

    private string Say(GameSimulation game, Employee employee)
    {
        if (employee.Schedule.Capacity == 0) return "今週はのんびりするね";
        if (Tired) return "ふぁあ…少し休みたいな";
        if (Repairing) return "本番障害！ 復旧するよ！";
        if (employee.OvertimeHours > 0) return $"今週は残業{employee.OvertimeHours}hだね";
        if (employee.Schedule.LeaveHours > 0 && !Working) return "休暇、楽しみだなあ";
        if (!Working) return "次はなにしよう？";

        // 次に進めるおしごとについて話す。同じ予定なら再描画しても同じセリフ。
        var job = Jobs[0];
        if (job.TaskId == game.Change?.TaskId) return "仕様変更、まかせて！";
        return job.Purpose switch
        {
            TaskPurpose.Interview => "どんな子かな？",
            TaskPurpose.Hiring => "新しい席、用意しなきゃ！",
            TaskPurpose.AiReview => "コードレビューするよ！",
            TaskPurpose.Sales => "提案、行ってきます！",
            TaskPurpose.Monitoring => "API監視、まかせて！",
            TaskPurpose.Migration => "移行の準備、よし！",
            TaskPurpose.Answer => "お返事を書いてくるね",
            TaskPurpose.Faq => "FAQをまとめるよ！",
            TaskPurpose.Improvement when job.Type == TaskType.Architecture => "技術的負債、減らそうね",
            TaskPurpose.Improvement => "テスト、通るかな？",
            TaskPurpose.Process => $"{job.TaskName}の時間だよ",
            _ when job.TaskName.Contains("API") => "APIの実装、まかせて！",
            _ when job.Type == TaskType.FrontendImplementation => "画面を作るよ！",
            _ => $"今週は{Jobs.Sum(j => j.PendingHours)}h、まかせて！"
        };
    }

    private StudioActivity(Employee employee, IEnumerable<AllocationSnapshot> jobs, GameSimulation game)
    {
        Tired = employee.Fatigue >= PrototypePresentation.SleepyFaceThreshold;
        Jobs = jobs.Where(a => a.PendingHours > 0).ToList();
        Repairing = game.Incidents.Active && Jobs.Any(a => a.TaskId == game.Incidents.TaskId);
        Reaction = Say(game, employee);
    }

    public static StudioActivity[] From(GameSimulation game)
    {
        var byEmployee = game.GetAllocations().ToLookup(a => a.EmployeeId);
        return game.Employees.Select(e => new StudioActivity(e, byEmployee[e.Id], game)).ToArray();
    }
}

internal enum StudioMotion { Full, Short, Off }
