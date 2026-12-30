/// <summary>月別グラフで発見した問題。発生週の構成と報告者の経験を固定し、移行後の週報でも保持する。</summary>
public sealed class ChartFinding
{
    public const decimal DebtThreshold = 50m;
    public TechnologyStack Stack { get; }
    public int PracticeHours { get; }
    public decimal Debt { get; }
    public bool StaleTotals => Stack == TechnologyStack.Firebase;
    public bool CanInvestigate => PracticeHours >= TechnologyPractice.StepHours;
    public int ExtraHours => Debt >= DebtThreshold ? 4 : 0;
    public int FixHours => 8 + ExtraHours;
    public int InvestigationHours => 6 + ExtraHours;

    internal ChartFinding(TechnologyStack stack, int practiceHours, decimal debt)
    {
        Stack = stack;
        PracticeHours = practiceHours;
        Debt = debt;
    }

    internal string TaskName(bool investigate)
    {
        if (investigate)
            return StaleTotals ? "更新履歴を調べて月次集計を修正" : "集計SQLを調べて月の抜けを修正";
        return StaleTotals ? "月次集計の更新漏れを修正" : "取引のない月をゼロ補完";
    }
}
