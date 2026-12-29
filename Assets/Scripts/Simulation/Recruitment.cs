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
        if (!_employees.Contains(employee)) return "チームのなかまを選んでね。";
        if (candidate.Joined) return "もうなかまになっているよ。";
        if (_allocations.ContainsKey(candidate.Hiring)) return "来週からなかまになるよ。";
        if (RemainingHireSlots <= 0) return "今はもう満員だよ。";
        return null;
    }

    public bool TrySetInterviewHours(Employee employee, string id, int hours, out string reason)
    {
        var candidate = Candidate(id);
        reason = RecruitmentBlocker(employee, candidate);
        if (reason != null) return false;
        if (candidate.Interviewed) reason = "おはなしはもう終わっているよ。";
        else
        {
            int previous = PlannedInterviewHours(id, employee) - SpentOn(employee, candidate.Interview);
            int max = RecruitmentCandidate.InterviewHours - candidate.InterviewedHours
                - PlannedInterviewHours(id) + previous;
            if (hours < 0 || hours > max) reason = $"おはなしの時間は0〜{max}hで決めてね。";
            else if (hours - previous > employee.AvailableHours) reason = $"{employee.Name}の残り時間は{employee.AvailableHours}hだよ。";
        }
        if (reason != null) return false;
        return SetRecruitmentWork(employee, candidate.Interview, hours + SpentOn(employee, candidate.Interview), out reason);
    }

    public bool CanHire(Employee employee, string id, out string reason)
    {
        var candidate = Candidate(id);
        reason = RecruitmentBlocker(employee, candidate);
        if (reason != null) return false;
        if (!candidate.Interviewed)
            reason = $"合計{RecruitmentCandidate.InterviewHours}hおはなしして、週を進めてね。";
        else if (employee.AvailableHours < RecruitmentCandidate.HiringHours)
            reason = $"お迎えの準備には{RecruitmentCandidate.HiringHours}h必要だよ。";
        else if (RemainingHireSlots == 1 && Candidates.Any(c => _allocations.ContainsKey(c.Interview)))
            reason = _spent.Keys.Any(k => k.Task.Purpose == TaskPurpose.Interview)
                ? "今週はほかの子とおはなししたので、最後のお誘いは来週だよ。"
                : "あと1人だけ誘えるよ。先にほかのおはなしの予定を取り消してね。";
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
        if (owner == null) { reason = "取り消せるお誘いがないよ。"; return false; }
        if (SpentOn(owner, Candidate(id).Hiring) > 0)
        {
            reason = "お迎えの準備が始まったので、取り消せないよ。";
            return false;
        }
        return SetRecruitmentWork(owner, Candidate(id).Hiring, 0, out reason);
    }

    private bool SetRecruitmentWork(Employee employee, DevelopmentTask task, int hours, out string reason)
    {
        bool ok = SetHoursCore(employee, task, hours, out _);
        reason = ok ? null : "残り時間が足りないよ。";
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
