/// <summary>開始や復元は検証後に切り替える。週報確認中は計画を変更しない。</summary>
public sealed class PrototypeSession
{
    internal const string ReportOpenMessage = "ふりかえりを閉じてから、来週の予定を決めよう。";
    public GameSimulation Simulation { get; private set; }
    public bool IsShowingReport { get; private set; }

    /// <summary>停止中は0。速度は保存せず、再開時には同じ時刻で待機する。</summary>
    public int ClockSpeed { get; private set; }

    public void PauseClock() => ClockSpeed = 0;

    public bool TryPlayClock(int speed)
    {
        if (IsShowingReport || Simulation.DecisionPending || Simulation.BookingDue || Simulation.Clock.IsWeekEnd || (speed != 1 && speed != 3 && speed != 10)) return false;
        ClockSpeed = speed;
        return true;
    }

    public ClockStop TickClock(System.TimeSpan elapsed)
    {
        if (ClockSpeed == 0 || IsShowingReport) return ClockStop.None;
        var stop = Simulation.AdvanceClock(elapsed, ClockSpeed);
        if (stop != ClockStop.None) PauseClock();
        return stop;
    }

    public ClockStop SkipClock()
    {
        PauseClock();
        return IsShowingReport ? ClockStop.None : Simulation.SkipToNextStop();
    }

    public PrototypeSession() : this(PrototypeScenario.Create()) { }

    public PrototypeSession(GameSimulation simulation)
    {
        Simulation = simulation ?? throw new System.ArgumentNullException(nameof(simulation));
    }

    public bool TryStart(string productId, uint seed, out string error,
        DevelopmentProcess process = DevelopmentProcess.Free)
    {
        if (!PrototypeScenario.TryCreate(productId, seed, out var game, out error, process)) return false;
        Simulation = game;
        PauseClock();
        IsShowingReport = false;
        return true;
    }

    public bool TryLoad(string path, out string error)
    {
        if (!GameSave.TryRead(path, out var game, out var reportOpen, out error)) return false;
        Simulation = game;
        PauseClock();
        IsShowingReport = reportOpen;
        return true;
    }

    public bool TrySave(string path, out string error)
        => GameSave.TryWrite(path, Simulation, IsShowingReport, out error);

    public bool TryInspectRelease(System.Collections.Generic.IReadOnlyList<string> ids) =>
        !IsShowingReport && Simulation.TryInspectRelease(ids);

    public bool TryResolveFinding(DevelopmentFinding item, FindingChoice choice) =>
        !IsShowingReport && Simulation.TryResolveFinding(item, choice);

    public bool TryResolveCsv(CsvDiscovery report, CsvChoice choice) =>
        !IsShowingReport && Simulation.TryResolveCsv(report, choice);

    public bool TryDecideChange(ChangeDecision decision, out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        return Simulation.TryDecideChange(decision, out reason);
    }

    public bool TryRelease(string featureId, out string reason)
        => TryReleaseTogether(new[] { featureId }, out reason);

    /// <summary>週報を閉じた計画中だけ、候補を追加・除外する。</summary>
    public bool TryToggleCandidate(string featureId)
    {
        if (IsShowingReport) return false;
        var next = new System.Collections.Generic.List<string>(Simulation.ReleaseDraft);
        if (!next.Remove(featureId)) next.Add(featureId);
        return Simulation.TrySetReleaseDraft(next);
    }

    /// <summary>週報確認中は公開せず、計画中は対象全件を再検証する。</summary>
    public bool TryReleaseTogether(System.Collections.Generic.IReadOnlyList<string> ids, out string reason)
    {
        return TryReleaseTogether(ids, Simulation.NextFeatureVersion, out reason);
    }

    public bool TryReleaseTogether(System.Collections.Generic.IReadOnlyList<string> ids,
        System.Version version, out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        return Simulation.TryReleaseTogether(ids, version, out reason);
    }

    public bool TryBookRelease(int week, int day, int hour, System.Version version, out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        PauseClock();
        return Simulation.TryBookRelease(week, day, hour, version, out reason);
    }

    public bool TryCancelBooking(ReleaseBooking booking) =>
        !IsShowingReport && Simulation.TryCancelBooking(booking);

    public bool TryPublishBooking(ReleaseBooking booking, out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        return Simulation.TryPublishBooking(booking, out reason);
    }

    public bool TryAddImprovement(TaskType type, out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        return Simulation.TryAddImprovement(type, out reason);
    }

    public bool TrySetSchedule(Employee employee, int overtime, int leave, out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        return Simulation.TrySetSchedule(employee, overtime, leave, out reason);
    }

    public bool TrySetHours(Employee employee, DevelopmentTask task, int hours, out PlanningFailure failure)
    {
        if (IsShowingReport)
        {
            failure = PlanningFailure.ReportOpen;
            return false;
        }
        bool success = Simulation.TrySetPendingHours(employee, task, hours, out var allocationReason);
        failure = PlanningFailure.FromAllocation(allocationReason);
        return success;
    }

    public bool TryChooseInitialStack(string id, out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        return Simulation.TryChooseInitialStack(id, out reason);
    }

    public bool TryMigrate(string id, out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        return Simulation.TryMigrate(id, out reason);
    }

    public bool TryChoosePlatform(HostingPlatform target, out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        return Simulation.TryChooseInitialStack(target?.Stack.Id, target?.Id, out reason);
    }

    public bool TryMigrateTo(HostingPlatform target, out string reason) =>
        TryDeploy(target == null ? null : Simulation.CurrentDeployment.OnPlatform(target), out reason);

    public bool TryDeploy(Deployment target, out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        return Simulation.TryDeploy(target, out reason);
    }

    public bool TryAddMonitoring(out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        return Simulation.TryAddMonitoring(out reason);
    }

    public bool TrySetAiPlan(int id, out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        return Simulation.TrySetAiPlan(id, out reason);
    }

    public bool TrySetReviewHours(Employee employee, int hours, out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        return Simulation.TrySetReviewHours(employee, hours, out reason);
    }

    public bool TrySetSalesHours(Employee employee, string id, int hours, out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        return Simulation.TrySetSalesHours(employee, id, hours, out reason);
    }

    public bool TryAcceptDeal(string id, out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        return Simulation.TryAcceptDeal(id, out reason);
    }

    public bool TryDeclineDeal(string id, out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        return Simulation.TryDeclineDeal(id, out reason);
    }

    public bool TryAmendContract(ChangeDecision decision, out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        return Simulation.TryAmendContract(decision, out reason);
    }

    public bool TrySetInterviewHours(Employee employee, string id, int hours, out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        return Simulation.TrySetInterviewHours(employee, id, hours, out reason);
    }

    public bool TryHire(Employee employee, string id, out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        return Simulation.TryHire(employee, id, out reason);
    }

    public bool TryCancelHire(string id, out string reason)
    {
        if (IsShowingReport) { reason = ReportOpenMessage; return false; }
        return Simulation.TryCancelHire(id, out reason);
    }

    public bool TryAdvanceWeek()
    {
        if (IsShowingReport || Simulation.NextStop != ClockStop.WeekEnd) return false;
        PauseClock();
        Simulation.AdvanceWeek();
        IsShowingReport = true;
        return true;
    }

    public void ContinuePlanning() { IsShowingReport = false; }

    public void Restart()
    {
        PauseClock();
        Simulation = Simulation.Definition == null ? PrototypeScenario.Create()
            : ProductCatalog.Create(Simulation.Definition.Id, Simulation.Seed);
        IsShowingReport = false;
    }
}
