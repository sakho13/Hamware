using System.Collections.Generic;
using System.Linq;

/// <summary>3Dと社員カードが同じ勤務計画を参照する。姿勢と復旧担当の表示は独立。</summary>
internal sealed class StudioActivity
{
    public bool Tired { get; }
    public bool Repairing { get; }
    public OfficePresence Presence { get; }
    public bool Away => Presence.Status == OfficeStatus.Sales;
    public bool Absent => Away || Presence.Status == OfficeStatus.Leave || Presence.Status == OfficeStatus.Finished;
    public bool Lunch => Presence.Status == OfficeStatus.Lunch;
    public bool Snack { get; }
    public bool Working => Presence.Status == OfficeStatus.AtDesk && Jobs.Count > 0;
    public int SalesHours { get; }
    public string ReturnTime => $"{Presence.ReturnHour:00}:00 " + (Presence.DirectHome ? "直帰" : "帰社予定");
    public IReadOnlyList<AllocationSnapshot> Jobs { get; }
    public string Label { get; }
    public string Reaction { get; }

    private string Say(GameSimulation game, Employee employee)
    {
        if (Away) return game.Clock.IsLunch ? "外でひと休み。午後も提案に行ってくるね" : "提案に行ってきます！";
        if (Presence.Status == OfficeStatus.Leave) return "のんびり休んでくるね";
        if (Presence.Status == OfficeStatus.Finished) return "今日もおつかれさま！";
        if (Lunch) return Snack ? "ひまわりの種、いただきます！" : "すやすや…";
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

    private StudioActivity(Employee employee, IEnumerable<AllocationSnapshot> jobs, GameSimulation game, int lunchIndex)
    {
        Presence = game.PresenceOf(employee);
        Snack = Lunch && lunchIndex % 2 == 0;
        SalesHours = jobs.Where(a => a.Purpose == TaskPurpose.Sales).Sum(a => a.SpentHours);
        Tired = employee.Fatigue >= PrototypePresentation.SleepyFaceThreshold;
        Jobs = jobs.Where(a => a.PendingHours > 0).ToList();
        Repairing = game.Incidents.Active && Jobs.Any(a => a.TaskId == game.Incidents.TaskId);
        Label = Presence.Status switch
        {
            OfficeStatus.Sales => game.Clock.IsLunch ? "おでかけ中・昼休み" :
                game.Clock.IsOvertime ? "おでかけ中・残業" : "おでかけ中",
            OfficeStatus.Leave => "休暇中",
            OfficeStatus.Finished => "退社済み",
            OfficeStatus.Lunch => Snack ? "昼休み・もぐもぐ" : "昼休み・お昼寝",
            _ when game.Clock.IsOvertime => "残業中",
            _ when Repairing => "復旧中",
            _ => Working ? "おしごと中" : "のんびり中"
        };
        Reaction = Say(game, employee);
    }

    public static StudioActivity[] From(GameSimulation game)
    {
        var byEmployee = game.GetAllocations().ToLookup(a => a.EmployeeId);
        var result = new StudioActivity[game.Employees.Count];
        int lunchIndex = 0;
        for (int i = 0; i < result.Length; i++)
        {
            var e = game.Employees[i];
            result[i] = new StudioActivity(e, byEmployee[e.Id], game, lunchIndex);
            if (result[i].Lunch) lunchIndex++;
        }
        return result;
    }
}

internal enum StudioMotion { Full, Short, Off }
