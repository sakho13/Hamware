using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>職種は初期スキルの生成と比較にだけ使用する。加入後は通常の社員。</summary>
public sealed class RecruitmentCandidate
{
    public const int InterviewHours = 8;
    public const int HiringHours = 4;
    public const int WeeklyHours = 40;

    public string Id { get; }
    public string Name { get; }
    public string Template { get; }
    public Guid EmployeeId { get; }
    public IReadOnlyList<Skill> Skills { get; }
    public int InterviewedHours => (int)Interview.CompletedProgressHours;
    public bool Interviewed => Interview.IsCompleted;
    public bool Joined => Hiring.IsCompleted;
    internal DevelopmentTask Interview { get; }
    internal DevelopmentTask Hiring { get; }

    internal RecruitmentCandidate(string id, string name, string template, Guid employeeId,
        Guid interviewId, Guid hiringId, IEnumerable<Skill> skills)
    {
        Id = id;
        Name = name;
        Template = template;
        EmployeeId = employeeId;
        Skills = skills.ToList().AsReadOnly();
        Interview = new DevelopmentTask(interviewId, name + "の面談", InterviewHours,
            TaskType.Management, TaskPurpose.Interview, id);
        Hiring = new DevelopmentTask(hiringId, name + "の採用手続き", HiringHours,
            TaskType.Management, TaskPurpose.Hiring, id);
    }

    internal Employee CreateEmployee() => new Employee(EmployeeId, Name, WeeklyHours, Skills);
}

public partial class GameSimulation
{
    public const int HiringCapacity = 2;
    public IReadOnlyList<RecruitmentCandidate> Candidates { get; private set; } = Array.Empty<RecruitmentCandidate>();
    public int RemainingHireSlots => HiringCapacity + ContractHireSlots - Candidates.Count(c => c.Joined || _allocations.ContainsKey(c.Hiring));

    // 開発バックログや既存タスクの採番には混ぜず、割当・週末確定・再生では共通の勤務として扱う。
    private readonly List<DevelopmentTask> _recruitmentWork = new List<DevelopmentTask>();
    internal IEnumerable<DevelopmentTask> AllWork
    {
        get
        {
            var work = _tasks.Concat(_recruitmentWork).Concat(_salesWork);
            return _review == null ? work : work.Append(_review);
        }
    }

    private void InitializeRecruitment()
    {
        // ゲーム開始時にだけ生成する。障害・顧客の乱数列は進めない。
        var random = new WeekRandom(Seed ^ 0x52454352u);
        var pool = new List<RecruitmentCandidate>();
        void Add(string id, string name, string template, SkillType primary, SkillType secondary, SkillType other)
        {
            int n = pool.Count + 1;
            var skills = new[]
            {
                new Skill(primary, 3 + (int)(random.Draw() * 2)),
                new Skill(secondary, 2 + (int)(random.Draw() * 2)),
                new Skill(other, 1 + (int)(random.Draw() * 2))
            };
            var candidate = new RecruitmentCandidate(id, name, template, CampaignId(3, n),
                CampaignId(4, n), CampaignId(5, n), skills);
            pool.Add(candidate);
            _recruitmentWork.Add(candidate.Interview);
            _recruitmentWork.Add(candidate.Hiring);
        }
        Add("engineer", "ハム森", "Engineer", SkillType.Frontend, SkillType.Backend, SkillType.Testing);
        Add("pm", "ハム島", "PM", SkillType.Planning, SkillType.Management, SkillType.Architecture);
        Add("cs", "ハム野", "CS", SkillType.CustomerSupport, SkillType.Testing, SkillType.Communication);
        Candidates = pool.AsReadOnly();
    }

    private RecruitmentCandidate Candidate(string id) => Candidates.FirstOrDefault(c => c.Id == id);

    public int PlannedInterviewHours(string id, Employee employee = null)
    {
        var candidate = Candidate(id);
        if (candidate == null || !_allocations.TryGetValue(candidate.Interview, out var hours)) return 0;
        return employee == null ? hours.Values.Sum() : GetAllocatedHours(employee, candidate.Interview);
    }

    public Employee HiringOwner(string id)
    {
        var candidate = Candidate(id);
        return candidate != null && _allocations.TryGetValue(candidate.Hiring, out var hours)
            ? hours.Keys.Single() : null;
    }

    private string RecruitmentBlocker(Employee employee, RecruitmentCandidate candidate)
    {
        if (candidate == null) return "候補者が見つかりません。";
        if (!_employees.Contains(employee)) return "在籍中の担当者を選んでください。";
        if (candidate.Joined) return "すでに加入しています。";
        if (_allocations.ContainsKey(candidate.Hiring)) return "すでに翌週の加入が予定されています。";
        if (RemainingHireSlots <= 0) return "採用枠が残っていません。";
        return null;
    }

    public bool TrySetInterviewHours(Employee employee, string id, int hours, out string reason)
    {
        var candidate = Candidate(id);
        reason = RecruitmentBlocker(employee, candidate);
        if (reason != null) return false;
        if (candidate.Interviewed) reason = "面談は完了しています。";
        else
        {
            int previous = PlannedInterviewHours(id, employee);
            int max = RecruitmentCandidate.InterviewHours - candidate.InterviewedHours
                - PlannedInterviewHours(id) + previous;
            if (hours < 0 || hours > max) reason = $"この担当者の面談時間は0〜{max}hで設定してください。";
            else if (hours - previous > employee.AvailableHours) reason = $"担当者の残り時間は{employee.AvailableHours}hです。";
        }
        if (reason != null) return false;
        return SetRecruitmentWork(employee, candidate.Interview, hours, out reason);
    }

    public bool CanHire(Employee employee, string id, out string reason)
    {
        var candidate = Candidate(id);
        reason = RecruitmentBlocker(employee, candidate);
        if (reason != null) return false;
        if (!candidate.Interviewed)
            reason = $"面談を合計{RecruitmentCandidate.InterviewHours}h行い、週を確定してください。";
        else if (employee.AvailableHours < RecruitmentCandidate.HiringHours)
            reason = $"採用手続きには担当者の残り時間が{RecruitmentCandidate.HiringHours}h必要です。";
        else if (RemainingHireSlots == 1 && Candidates.Any(c => _allocations.ContainsKey(c.Interview)))
            reason = "最後の枠を使う前に、今週の他の面談を取り消してください。";
        return reason == null;
    }

    public bool TryHire(Employee employee, string id, out string reason)
    {
        if (!CanHire(employee, id, out reason)) return false;
        return SetRecruitmentWork(employee, Candidate(id).Hiring, RecruitmentCandidate.HiringHours, out reason);
    }

    public bool TryCancelHire(string id, out string reason)
    {
        var owner = HiringOwner(id);
        if (owner == null) { reason = "取り消せる採用予定がありません。"; return false; }
        return SetRecruitmentWork(owner, Candidate(id).Hiring, 0, out reason);
    }

    private bool SetRecruitmentWork(Employee employee, DevelopmentTask task, int hours, out string reason)
    {
        bool ok = SetHoursCore(employee, task, hours, out _);
        reason = ok ? null : "担当者の残り時間が不足しています。";
        return ok;
    }

    // 採用の割当は通常のタスク操作では作れない。読込時にも同じ担当者・時間・枠の検証を通す。
    internal bool ReplayWork(Employee employee, DevelopmentTask task, int hours)
    {
        switch (task.Purpose)
        {
            case TaskPurpose.AiReview:
                return TrySetReviewHours(employee, hours, out _);
            case TaskPurpose.Sales:
                return TrySetSalesHours(employee, task.SourceId, hours, out _);
            case TaskPurpose.Interview:
                return TrySetInterviewHours(employee, task.SourceId, hours, out _);
            case TaskPurpose.Hiring:
                return hours == RecruitmentCandidate.HiringHours && TryHire(employee, task.SourceId, out _);
            default:
                return TryAllocateHours(employee, task, hours);
        }
    }

    private List<Employee> PrepareNewEmployees()
    {
        var joining = Candidates.Where(c => _allocations.ContainsKey(c.Hiring))
            .Select(c => c.CreateEmployee()).ToList();
        if (joining.Count == 0) return joining;
        var ids = new HashSet<Guid>(_employees.Select(e => e.Id));
        if (RemainingHireSlots < 0 || joining.Any(e => !ids.Add(e.Id)))
            throw new InvalidOperationException("採用枠か加入社員のIDが不正です。");
        return joining;
    }
}
