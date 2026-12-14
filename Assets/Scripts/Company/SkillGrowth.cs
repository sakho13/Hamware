using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>スキルごとの経験値の根拠。進捗倍率を掛ける前の勤務時間を使う。</summary>
public sealed class Practice
{
    public Guid TaskId { get; }
    public string TaskName { get; }
    public int Hours { get; }
    public decimal Weight { get; }
    public decimal Points => Hours * Weight;

    internal Practice(TaskWeekResult task, int hours, decimal weight)
    {
        TaskId = task.TaskId;
        TaskName = task.Name;
        Hours = hours;
        Weight = weight;
    }
}

/// <summary>一人・一週間・一種類の実務経験。未習得はレベルを持たない。</summary>
public sealed class SkillGrowth
{
    public SkillType Type { get; }
    public int? LevelBefore { get; }
    public int? LevelAfter { get; }
    public decimal ExperienceBefore { get; }
    public decimal ExperienceAfter { get; }
    public decimal Earned { get; }
    public IReadOnlyList<Practice> Sources { get; }
    public bool LeveledUp => LevelBefore != LevelAfter;

    /// <summary>次のレベルまでの合計必要量。上限では0。</summary>
    public static int Threshold(int? level)
    {
        if (level.HasValue && (level < Skill.MinLevel || level > Skill.MaxLevel))
            throw new ArgumentOutOfRangeException(nameof(level));
        return level == Skill.MaxLevel ? 0 : 40 * (level.GetValueOrDefault() + 1);
    }

    private SkillGrowth(SkillType type, int? level, decimal experience, List<Practice> sources)
    {
        Type = type;
        LevelBefore = level;
        ExperienceBefore = experience;
        Sources = sources.AsReadOnly();
        decimal total = sources.Sum(s => s.Points);
        decimal remaining = experience + total;
        while (level != Skill.MaxLevel && remaining >= Threshold(level))
        {
            remaining -= Threshold(level);
            level = level.GetValueOrDefault() + 1;
        }
        // 上限を超えた経験は他のスキルにも振り替えない。
        Earned = total - (level == Skill.MaxLevel ? remaining : 0m);
        ExperienceAfter = level == Skill.MaxLevel ? 0m : remaining;
        LevelAfter = level;
    }

    internal static IReadOnlyList<SkillGrowth> Calculate(Employee employee, IReadOnlyList<TaskWeekResult> tasks)
    {
        var bySkill = new Dictionary<SkillType, List<Practice>>();
        long total = 0;
        foreach (var task in tasks)
        {
            foreach (var work in task.Contributions)
            {
                if (work.EmployeeId != employee.Id || work.WorkedHours == 0) continue;
                total += work.WorkedHours;
                foreach (var weight in TaskSkillProfiles.Get(task.Type).Weights)
                {
                    if (employee.TryGetSkill(weight.Key, out var skill) && skill.Level == Skill.MaxLevel) continue;
                    if (!bySkill.TryGetValue(weight.Key, out var sources))
                        bySkill.Add(weight.Key, sources = new List<Practice>());
                    sources.Add(new Practice(task, work.WorkedHours, weight.Value));
                }
            }
        }
        if (total != employee.WeeklyAvailableHours - employee.AvailableHours)
            throw new InvalidOperationException("社員の勤務時間と実務経験の元になる工数が一致しません。");
        return bySkill.OrderBy(pair => pair.Key).Select(pair =>
        {
            employee.TryGetSkill(pair.Key, out var skill);
            return new SkillGrowth(pair.Key, skill?.Level, employee.GetExperience(pair.Key), pair.Value);
        }).ToList().AsReadOnly();
    }
}
