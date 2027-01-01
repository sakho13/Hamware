using System.Collections.Generic;
using System.Linq;

/// <summary>ドメインの公開値を文言・表情へ変換する。数値ルールはドメインから参照する。</summary>
public static class PrototypePresentation
{
    public static string VersionLabel(Release release) => release.ProductVersion == null
        ? "旧履歴・版不明" : $"v{release.ProductVersion}";

    // 同じ週に別々の公開がある。旧履歴は同じ版とみなさず、機能単位で表示する。
    public static IEnumerable<Release> NoteHeads(IEnumerable<Release> releases)
    {
        System.Version previous = null;
        foreach (var release in releases)
        {
            if (release.ProductVersion == null || release.ProductVersion != previous) yield return release;
            previous = release.ProductVersion;
        }
    }

    // 表情の切替は表示上の設定。疲労の計算式とは独立している。
    public const decimal RestMessageThreshold = 30m;
    public const decimal SleepyFaceThreshold = 60m;

    // 保存時の照合に使う作業名と実績の根拠はそのままに、画面でだけ言い換える。
    public static string WorkName(string name) =>
        name.Replace("の面談", "とおはなし").Replace("の採用手続き", "のお迎え準備");

    public static string AwardEvidence(StudioMilestone award) => award.Id switch
    {
        "welcome" => WorkName(award.Evidence),
        "nap" => award.Evidence.Replace("社員", "なかま").Replace("実勤務", "おしごと時間"),
        _ => award.Evidence
    };

    public static string FatigueMessage(decimal fatigue)
        => fatigue >= SleepyFaceThreshold ? "少し休みたい…" :
            fatigue >= RestMessageThreshold ? "ひと息つこう" : "今日も、こつこつ。";

    public static string RestHint(int weeklyHours)
        => $"おやすみも大切だよ。\n週{weeklyHours}hのうち、おしごとが{weeklyHours * FatigueCalculator.NeutralUtilization:0.###}hならつかれはそのまま。\nそれより短いと、つかれが取れるよ。";

    public static string Kind(TaskType type)
    {
        var profile = TaskProductProfiles.Get(type);
        if (profile.TechnicalDebtChangePerProgressHour < 0m) return "負債改善";
        if (profile.QualityChangePerProgressHour > 0m) return "品質改善";
        if (profile.TechnicalDebtChangePerProgressHour > 0m || profile.QualityChangePerProgressHour < 0m) return "機能開発";
        return "開発・運用";
    }

    public static string Effect(TaskType type)
    {
        var profile = TaskProductProfiles.Get(type);
        var effects = new List<string>();
        if (profile.TechnicalDebtChangePerProgressHour < 0m) effects.Add("負債が減ります");
        if (profile.TechnicalDebtChangePerProgressHour > 0m) effects.Add("負債が増えます");
        if (profile.QualityChangePerProgressHour < 0m) effects.Add("品質が下がります");
        if (profile.QualityChangePerProgressHour > 0m) effects.Add("品質が上がります");
        return effects.Count == 0 ? "完了による負債・品質の変化はありません。" : "完了すると" + string.Join("・", effects) + "。";
    }

    public static string SkillSummary(Employee employee)
    {
        var lines = new List<string>();
        foreach (SkillType type in System.Enum.GetValues(typeof(SkillType)))
        {
            employee.TryGetSkill(type, out var skill);
            decimal xp = employee.GetExperience(type);
            if (skill == null && xp == 0m) continue;
            string status = skill == null ? "習得中" : $"Lv{skill.Level}";
            string progress = skill?.Level == Skill.MaxLevel ? "MAX" :
                $"{xp:0.##}/{SkillGrowth.Threshold(skill?.Level)} XP";
            lines.Add($"{type}  {status}  {progress}");
        }
        return string.Join("\n", lines);
    }

    public static string GrowthLine(SkillGrowth gain)
    {
        string change = gain.LevelBefore == null ? "未習得" : $"Lv{gain.LevelBefore}";
        if (gain.LeveledUp) change += $" → Lv{gain.LevelAfter}";
        string next = gain.LevelAfter == Skill.MaxLevel ? "MAX" :
            $"{gain.ExperienceAfter:0.##}/{SkillGrowth.Threshold(gain.LevelAfter)} XP";
        return $"{gain.Type}  +{gain.Earned:0.##} XP  ·  {change}  ({next})";
    }

    public static string GrowthSources(SkillGrowth gain)
    {
        var parts = gain.Sources.Select(s => $"{WorkName(s.TaskName)} {s.Hours}h × {s.Weight:0.##}");
        var capped = gain.Sources.Sum(s => s.Points) - gain.Earned;
        return string.Join(" ＋ ", parts) + (capped > 0m ? $"（上限超過 {capped:0.##} XP）" : "");
    }

    public static string CsvResult(CsvChoice choice)
    {
        switch (choice)
        {
            case CsvChoice.Utf8Only: return "CSVはUTF-8限定　追加なし・公開便益 2 → 1";
            case CsvChoice.Library: return "CSVライブラリ導入　追加8h相当・完了時に技術的負債＋2・公開便益2";
            case CsvChoice.Detect: return "CSV自動判別を自作　追加16h相当・完了時に品質＋2・公開便益2";
            default: return "";
        }
    }

    public static string Kind(DevelopmentTask task)
    {
        if (task is CsvSupportTask) return "CSV追加作業";
        switch (task.Purpose)
        {
            case TaskPurpose.Finding: return task.Type == TaskType.Testing ? "再検証" : "追加対応";
            case TaskPurpose.Process: return "工程作業";
            case TaskPurpose.Migration: return "構成移行";
            case TaskPurpose.Monitoring: return "監視導入";
            case TaskPurpose.Recovery: return "本番障害";
            case TaskPurpose.Answer: return "個別回答";
            case TaskPurpose.Faq: return "FAQ整備";
            default: return Kind(task.Type);
        }
    }

    public static string Effect(DevelopmentTask task, CustomerState customers)
    {
        if (task is CsvSupportTask csv) return CsvResult(csv.Choice);
        if (task.Purpose == TaskPurpose.Finding) return "報告から追加された必須のおしごと。終わるまで公開を保留します。";
        switch (task.Purpose)
        {
            case TaskPurpose.Process:
                return "みんなで分けられるよ。週を進めると工程に反映されるよ。";
            case TaskPurpose.Migration:
                return "完了した翌週から新しい構成で稼働します。公開機能は引き継ぎます。";
            case TaskPurpose.Monitoring:
                return "完了した翌週から障害の原因を表示します。";
            case TaskPurpose.Recovery:
                return "完了するとサービスが復旧します。復旧まで翌週に持ち越します。";
            case TaskPurpose.Answer:
                var inquiry = customers.Inquiries.Single(q => q.TaskId == task.Id);
                return $"{inquiry.Source}  ·  滞留 {inquiry.Age}週  ／  この問い合わせを解決します。";
            case TaskPurpose.Faq:
                return "「" + task.SourceId + "」の問い合わせを今後減らします。届いている分には個別回答が必要です。";
            default:
                return Effect(task.Type);
        }
    }

    public static string InquiryLine(Inquiry inquiry)
    {
        string state = inquiry.Resolved ? "個別回答で解決" : inquiry.Age == 0 ? "新着" : $"滞留 {inquiry.Age}週";
        return $"{inquiry.Source}  ·  {inquiry.Topic}  ／  {state}";
    }

    public static string TechnologyName(TechnologyId technology)
    {
        switch (technology)
        {
            case TechnologyId.NodeJs: return "Node.js";
            case TechnologyId.PostgreSql: return "PostgreSQL";
            case TechnologyId.MySql: return "MySQL";
            case TechnologyId.React:
            case TechnologyId.Firebase: return technology.ToString();
            default: return System.Enum.IsDefined(typeof(TechnologyId), technology)
                ? technology.ToString() : $"未登録の技術 ({(int)technology})";
        }
    }

    /// <summary>画面・API・DBの順で、同じ技術を使う役割は1行にまとめる。</summary>
    public static IEnumerable<(TechnologyId Technology, string Role)> StackRoles(TechnologyStack stack)
    {
        yield return (TechnologyId.React, "画面");
        if (stack.Backend == stack.Database)
            yield return (stack.Backend, "API・DB");
        else
        {
            yield return (stack.Backend, "API");
            yield return (stack.Database, "DB");
        }
    }

    /// <summary>今週の計算に使う確定済みの習熟時間と倍率。</summary>
    public static string PracticeValue(Employee employee, TechnologyId technology)
    {
        int hours = employee.TechnologyHours(technology);
        return $"{hours}h   ×{TechnologyPractice.Rate(hours):0.##}";
    }

    public static string PracticeSummary(Employee employee)
    {
        var lines = new List<string>();
        foreach (TechnologyId id in System.Enum.GetValues(typeof(TechnologyId)))
        {
            int h = employee.TechnologyHours(id);
            if (h > 0) lines.Add($"{TechnologyName(id)}   {PracticeValue(employee, id)}");
        }
        return string.Join("\n", lines);
    }

    public static string Incident(IncidentState state, bool published, bool monitoring = false)
    {
        if (!published) return "未公開。機能を公開すると利用が始まります。";
        if (state.Recovered || state.Active)
        {
            var status = state.Recovered ? "復旧済み" : state.Started ? "新規障害" : "未復旧";
            return $"{status}　{state.Source}（第{state.StartedWeek}週に発生）／ 直近の復旧作業 {state.WorkedHours}h\n{state.Diagnosis(monitoring)}";
        }
        return state.Risk == 0 ? "公開済み。週末に障害の発生を判定します。" :
            $"稼働中　／　前回の障害発生確率 {state.Risk:0.##%}";
    }
}
