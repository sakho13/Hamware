using System;
using System.Collections.Generic;

/// <summary>
/// 社員を表すドメインモデル。
/// 名前と1週間あたりの利用可能工数を持ち、
/// 週内の残り利用可能工数を自身で管理する。
/// また、基本スキル(種類とレベル)の集合と疲労を自身で管理する。
/// 職種はEmployeeの固定属性としては持たない
/// (採用時のスキル分布テンプレートと表示ラベルは候補者側で扱う)。
/// </summary>
public class Employee
{
    /// <summary>名前と独立した、生存期間中変わらない識別子。</summary>
    public Guid Id { get; }
    private Dictionary<SkillType, Skill> _skills = new Dictionary<SkillType, Skill>();
    private Dictionary<SkillType, decimal> _experience = new Dictionary<SkillType, decimal>();
    private long _skillRevision;
    private Dictionary<TechnologyId, int> _practice = new Dictionary<TechnologyId, int>();
    public int TechnologyHours(TechnologyId id) => _practice.TryGetValue(id, out var hours) ? hours : 0;

    /// <summary>次のレベルに向けて蓄積した経験値。未習得でも保持する。</summary>
    public decimal GetExperience(SkillType type)
        => _experience.TryGetValue(type, out var points) ? points : 0m;

    /// <summary>
    /// 社員名
    /// </summary>
    public string Name { get; }

    /// <summary>通常の週の時間。今週の割当上限は Schedule.Capacity。</summary>
    public int WeeklyAvailableHours => _standard.RegularHours;
    private readonly WeeklySchedule _standard;
    public WeeklySchedule Schedule { get; private set; }
    public int AssignedHours { get; private set; }
    public int AvailableHours => Schedule.UsableCapacity - AssignedHours;
    /// <summary>当週に実際に使った時間。休憩・休暇・空き時間を含まない。</summary>
    public int SpentHours => Math.Min(Schedule.ElapsedRegular, WeeklyAvailableHours - Schedule.LeaveHours)
        - Schedule.Idle + Schedule.SpentExtra;
    public int PendingHours => AssignedHours - SpentHours;

    internal void RecordElapsed(int regular, int extraSlots, int spent, int extra)
    {
        int idle = Math.Min(regular, WeeklyAvailableHours - Schedule.LeaveHours) - (spent - extra);
        Schedule = Schedule.At(regular, idle, extraSlots, extra);
    }
    public int OvertimeHours => Schedule.OvertimeWorked(AssignedHours);
    public int RegularWorkedHours => AssignedHours - OvertimeHours;

    public bool TryPreviewSchedule(int overtime, int leave, out WeeklySchedule plan, out string reason)
        => Schedule.TryPlan(overtime, leave, AssignedHours, out plan, out reason);

    internal bool TrySetSchedule(int overtime, int leave, out string reason)
    {
        if (!TryPreviewSchedule(overtime, leave, out var plan, out reason)) return false;
        Schedule = plan;
        return true;
    }

    /// <summary>
    /// 疲労値(0〜100)。週末に実勤務工数から更新され、翌週の生産性へ影響する。
    /// </summary>
    public decimal Fatigue { get; private set; }

    /// <summary>
    /// 保有している基本スキル一覧。
    /// スキルを持たない場合は空のコレクションになる。
    /// </summary>
    public IReadOnlyCollection<Skill> Skills => _skills.Values;

    /// <summary>
    /// 社員を生成する。
    /// </summary>
    /// <param name="name">社員名</param>
    /// <param name="weeklyAvailableHours">1週間あたりの利用可能工数(時間)</param>
    /// <param name="initialSkills">
    /// 初期スキル分布。省略した場合(null)はスキルなしの状態で生成される。
    /// 同一SkillTypeが複数含まれる場合は後勝ち(upsert)で反映される。
    /// </param>
    /// <param name="initialFatigue">初期疲労値(0〜100)。省略時は0。</param>
    /// <exception cref="ArgumentOutOfRangeException">weeklyAvailableHoursが0以下、またはinitialFatigueが範囲外の場合</exception>
    public Employee(string name, int weeklyAvailableHours, IEnumerable<Skill> initialSkills = null, decimal initialFatigue = 0m)
        : this(Guid.NewGuid(), name, weeklyAvailableHours, initialSkills, initialFatigue) { }

    internal Employee(Guid id, string name, int weeklyAvailableHours,
        IEnumerable<Skill> initialSkills = null, decimal initialFatigue = 0m)
    {
        if (id == Guid.Empty) throw new ArgumentException("社員IDが空です。", nameof(id));
        Id = id;
        if (weeklyAvailableHours <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(weeklyAvailableHours),
                "WeeklyAvailableHoursは1以上である必要があります。");
        }

        if (initialFatigue < FatigueCalculator.MinFatigue || initialFatigue > FatigueCalculator.MaxFatigue)
        {
            throw new ArgumentOutOfRangeException(nameof(initialFatigue), "初期疲労は0以上100以下である必要があります。");
        }

        Name = name;
        _standard = new WeeklySchedule(weeklyAvailableHours);
        Schedule = _standard;
        Fatigue = initialFatigue;

        if (initialSkills != null)
        {
            foreach (var skill in initialSkills)
            {
                AddSkill(skill);
            }
        }
    }

    /// <summary>
    /// 残り利用可能工数からhours分を消費する。
    /// 0以下の工数、または残り利用可能工数を超える消費は拒否しfalseを返す。
    /// 成功した場合のみAvailableHoursを減少させる。
    /// </summary>
    internal bool TryConsumeHours(int hours)
    {
        if (hours <= 0 || hours > AvailableHours)
        {
            return false;
        }

        AssignedHours += hours;
        return true;
    }

    /// <summary>
    /// 当週の割当を減らした分だけ返却する。進捗や疲労は変更しない。
    /// </summary>
    internal void ReturnAllocatedHours(int hours)
    {
        if (hours < 0 || hours > AssignedHours)
            throw new ArgumentOutOfRangeException(nameof(hours));
        AssignedHours -= hours;
    }

    /// <summary>社員自身の週末処理の確定時だけ週の工数を復元する。</summary>
    private void ResetWeeklyHours()
    {
        AssignedHours = 0;
        Schedule = _standard;
    }

    /// <summary>
    /// 今週の消費勤務時間から疲労を更新した後、翌週の利用可能工数を復元する。
    /// 変更結果を返す。GameSimulationは同じ準備処理を使い、全対象を検証後に一度だけ確定する。
    /// </summary>
    internal EmployeeWeekResult CompleteWeek()
    {
        return PrepareWeekCompletion().Commit();
    }

    /// <summary>社員自身が疲労と勤務時間の変更を計算し、確定に使う結果を用意する。</summary>
    internal PreparedChange<EmployeeWeekResult> PrepareWeekCompletion(
        IReadOnlyList<TaskWeekResult> work = null)
    {
        var schedule = Schedule;
        decimal fatigueBefore = Fatigue;
        int workedHours = AssignedHours;
        decimal fatigueAfter = FatigueCalculator.CalculateNextFatigue(fatigueBefore, workedHours, schedule);
        long revision = _skillRevision;
        var growth = work == null ? Array.Empty<SkillGrowth>() : SkillGrowth.Calculate(this, work);
        var practice = work == null ? Array.Empty<TechnologyPractice>() : TechnologyPractice.Calculate(this, work);
        var nextPractice = _practice;
        if (practice.Count > 0)
        {
            nextPractice = new Dictionary<TechnologyId, int>(_practice);
            foreach (var gain in practice) nextPractice[gain.Technology] = gain.After;
        }
        var skills = _skills;
        var experience = _experience;
        if (growth.Count > 0)
        {
            skills = new Dictionary<SkillType, Skill>(_skills);
            experience = new Dictionary<SkillType, decimal>(_experience);
            foreach (var gain in growth)
            {
                if (gain.LeveledUp) skills[gain.Type] = new Skill(gain.Type, gain.LevelAfter.Value);
                if (gain.ExperienceAfter > 0m) experience[gain.Type] = gain.ExperienceAfter;
                else experience.Remove(gain.Type);
            }
        }
        var result = new EmployeeWeekResult(Id, Name, schedule, workedHours, fatigueBefore, fatigueAfter, growth, practice);
        return new PreparedChange<EmployeeWeekResult>(result,
            () => Schedule == schedule && AssignedHours == workedHours && Fatigue == fatigueBefore && _skillRevision == revision,
            () =>
            {
                _skills = skills;
                _experience = experience;
                _practice = nextPractice;
                if (growth.Count > 0 || practice.Count > 0) _skillRevision++;
                Fatigue = result.FatigueAfter;
                ResetWeeklyHours();
            });
    }

    /// <summary>
    /// 基本スキルを追加する。
    /// 同一SkillTypeのスキルが既に存在する場合はレベルを上書き更新する(upsert)。
    /// 明示的なレベル変更では、その種類の経験値をリセットする。同じレベルの再登録では維持する。
    /// skillがnullの場合は何もしない。
    /// </summary>
    public void AddSkill(Skill skill)
    {
        if (skill == null)
        {
            return;
        }

        if (!_skills.TryGetValue(skill.Type, out var previous) || previous.Level != skill.Level)
            _experience.Remove(skill.Type);
        _skills[skill.Type] = skill;
        _skillRevision++;
    }

    /// <summary>
    /// 指定した基本スキルを取得する。未習得・未定義種別の場合はfalseを返し、skillはnullになる。
    /// </summary>
    public bool TryGetSkill(SkillType type, out Skill skill)
    {
        return _skills.TryGetValue(type, out skill);
    }
}
