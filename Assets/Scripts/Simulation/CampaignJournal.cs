using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;

/// <summary>
/// v1〜v24の保存形式。順序付きの操作記録を別のゲーム上で再生し、末尾の照合用データと一致した場合だけ採用する。
/// ルール・シナリオ・データ配置の変更で再生結果が変わる場合はバージョンを更新する。
/// </summary>
internal static class CampaignJournal
{
    private const int Magic = 0x534D5748; // HWMS
    private const int Version = 24;
    internal const int MaxWeeks = 10000;
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    // 同じゲームの連続した自動保存では、前回までの確定週を再実行しない。
    // ゲーム側の履歴は追記専用。検証用の複製を呼び出し元に渡すことはない。
    private sealed class Prefix
    {
        public readonly GameSimulation Game;
        public long Offset;
        public Prefix(GameSimulation game) { Game = game; }
    }

    private static readonly ConditionalWeakTable<GameSimulation, Prefix> Verified =
        new ConditionalWeakTable<GameSimulation, Prefix>();

    internal static byte[] ValidateForSave(GameSimulation game, bool reportOpen)
    {
        if (game?.Definition == null)
            throw new InvalidDataException("プロダクト選択から開始したゲームを保存してください。");

        byte[] payload = Encode(game, reportOpen);
        Verified.TryGetValue(game, out var prefix);
        Verified.Remove(game);
        var verified = Replay(payload, prefix, out _);
        if (verified.Game.Booking == null && NoPlanningActions(verified.Game)) Verified.Add(game, verified);
        return payload;
    }

    internal static GameSimulation Restore(byte[] data, out bool reportOpen)
        => Replay(data, null, out reportOpen).Game;

    private static bool NoPlanningActions(GameSimulation game) =>
        game.Clock.Position == 0 && game.Employees.All(e => e.Schedule.IsStandard) &&
        game.CurrentAi == AiPlan.Off && game.AllocatedHours == 0 && SalesChoices(game, game.CurrentWeek) == 0 &&
        game.Change?.PostponedWeek != game.CurrentWeek &&
        game.Change?.ReducedWeek != game.CurrentWeek &&
        !game.Releases.Any(r => r.Week == game.CurrentWeek) &&
        !game.WorkOrders.Any(i => i.Week == game.CurrentWeek) &&
        !game.Findings.Any(f => f.Week == game.CurrentWeek);

    private static Prefix Replay(byte[] data, Prefix prefix, out bool reportOpen)
    {
        using var stream = new MemoryStream(data, false);
        using var input = new BinaryReader(stream, Utf8);
        Require(input.ReadInt32() == Magic);
        int version = input.ReadInt32();
        if (version < 1 || version > Version) throw new InvalidDataException("未対応の保存バージョンです。");
        string id = ReadId(input);
        Require(ProductCatalog.All.Any(p => p.Id == id));
        Require(version >= 9 || id != ProductCatalog.InheritedId);
        uint seed = input.ReadUInt32();
        reportOpen = input.ReadBoolean();
        int currentWeek = ReadCount(input, MaxWeeks);
        Require(currentWeek >= 1 && (!reportOpen || currentWeek > 1));
        int growthStart = version == 1 ? currentWeek : ReadCount(input, currentWeek);
        Require(growthStart >= 1);
        int technologyStart = version >= 4 ? ReadCount(input, currentWeek) : currentWeek;
        var stackId = version >= 4 ? ReadId(input) : TechnologyStack.Sql.Id;
        var initial = version >= 20 ? HostingPlatform.Find(ReadId(input)) : HostingPlatform.DefaultFor(stackId);
        Require(technologyStart >= growthStart && initial != null && initial.Stack.Id == stackId);
        int changeStart = version >= 5 ? ReadCount(input, currentWeek) : currentWeek;
        Require(changeStart >= technologyStart);
        var method = version >= 8 ? (DevelopmentProcess)input.ReadByte() : DevelopmentProcess.Free;
        Require(Enum.IsDefined(typeof(DevelopmentProcess), method));
        bool legacyCsv = version < 16 || input.ReadBoolean();
        byte passed = version >= 17 ? input.ReadByte() : (byte)0;
        Require((passed & ~30) == 0);
        int loadStart = version >= 22 ? ReadCount(input, currentWeek) : currentWeek;
        Require(loadStart >= technologyStart);
        int metricsStart = version >= 23 ? ReadCount(input, currentWeek) : currentWeek;
        Require(metricsStart >= loadStart);
        int billingStart = version >= 24 ? ReadCount(input, currentWeek) : currentWeek;
        Require(billingStart >= metricsStart);
        // 第1週の未割当状態は、手動保存後にも初期構成を選び直せる。
        if (prefix != null && prefix.Game.InitialPlatform != initial) prefix = null;
        if (prefix == null)
        {
            prefix = new Prefix(ProductCatalog.Create(id, seed, method));
            prefix.Game.LoadStartWeek = loadStart;
            prefix.Game.MetricsStartWeek = metricsStart;
            prefix.Game.BillingStartWeek = billingStart;
            prefix.Game.LegacyCsv = legacyCsv;
            prefix.Game.ReadingLegacy = version < 17;
            prefix.Game.LegacyPassed = passed;
            prefix.Game.SetGrowthStartForReplay(growthStart);
            prefix.Game.SetTechnologyForReplay(technologyStart, initial);
            prefix.Game.SetChangeStartForReplay(changeStart);
        }
        else
        {
            Require(prefix.Game.GrowthStartWeek == growthStart && prefix.Game.TechnologyStartWeek == technologyStart);
            Require(prefix.Game.ChangeStartWeek == changeStart && prefix.Game.Process.Method == method);
            Require(prefix.Game.LegacyCsv == legacyCsv && prefix.Game.LegacyPassed == passed);
            Require(prefix.Game.LoadStartWeek == loadStart && prefix.Game.MetricsStartWeek == metricsStart);
            Require(prefix.Game.BillingStartWeek == billingStart);
            stream.Position = prefix.Offset;
        }

        var game = prefix.Game;
        while (game.CurrentWeek < currentWeek)
        {
            ReadPlan(input, game, version);
            if (version >= 14)
            {
                var end = new WeekClock(WeekClock.End);
                foreach (var employee in game.Employees)
                    Require(game.RestoreElapsed(employee, end, employee.AssignedHours, input.ReadByte()));
            }
            if (version >= 16) Require(game.ValidCsvRecord(true));
            if (version >= 17) Require(game.ValidFindings(true));
            else game.MigrateFindings(true);
            game.AdvanceWeek();
        }
        prefix.Offset = stream.Position;
        ReadPlan(input, game, version);
        // 下書きは週次計算に影響しない現在の選択。キャッシュ再利用時も空の選択を含めて置き換える。
        if (version >= 11)
        {
            int count = ReadCount(input, game.Features.Count);
            var ids = new string[count];
            for (int i = 0; i < count; i++) ids[i] = ReadId(input);
            Require(game.TrySetReleaseDraft(ids));
        }
        // 時刻は現在の週だけ。旧版の計画と週報の次週は月曜9時から始める。
        if (version >= 13)
        {
            long position = input.ReadInt64();
            Require(position >= 0 && position <= WeekClock.End);
            if (version == 13) game.ApplyLegacyClock(position);
            else
            {
                bool deferred = version >= 15 && input.ReadBoolean();
                Require(!deferred || position == WeekClock.Friday && (game.ContractDueThisWeek || game.ChangeDueThisWeek));
                game.RestoreClock(position, deferred);
                foreach (var task in game.AllWork)
                    foreach (var employee in game.Employees)
                        if (game.GetAllocatedHours(employee, task) > 0)
                            Require(game.RestoreSpent(employee, task, input.ReadByte()));
                foreach (var employee in game.Employees)
                {
                    int spent = game.AllWork.Sum(t => game.SpentOn(employee, t));
                    Require(game.RestoreElapsed(employee, game.Clock, spent, input.ReadByte()));
                }
            }
        }
        if (game.Clock.IsLunch && version >= 14)
            Require(game.RestoreMorningSales(version >= 18 ? input.ReadByte() : (byte?)null));
        if (version >= 15)
        {
            Require(game.Releases.All(r => r.Week < game.CurrentWeek || !r.PublishedAt.HasValue ||
                r.PublishedAt.Value.Position <= game.Clock.Position));
            if (input.ReadBoolean()) ReadBooking(input, game);
        }
        // 旧版ですでに8人時以上進んだAPIに、新しい公開条件を遡って課さない。
        if (version < 16) game.LegacyCsv = game.ReachedLegacyCsv;
        else Require(game.ValidCsvRecord(false) && (!legacyCsv || game.ReachedLegacyCsv));
        game.ReadingLegacy = false;
        if (version < 17) game.MigrateFindings(false);
        else Require(game.ValidFindings(false));
        Require(!reportOpen || NoPlanningActions(game));
        // 操作列も再生成するので、重複・余剰データ・非正規表現も拒否する。
        if (!data.SequenceEqual(Encode(game, reportOpen, version)))
            throw new InvalidDataException("保存内容と週次計算の結果が一致しません。");
        return prefix;
    }

    // 下位2bitは契約変更、bit2〜3は提示順に各案件の辞退。
    private static byte SalesChoices(GameSimulation game, int week)
    {
        int choices = 0;
        for (int i = 0; i < game.Deals.Count; ++i)
        {
            var deal = game.Deals[i];
            if (deal.DeclinedWeek == week) choices |= 4 << i;
            if (deal.PostponedWeek == week) choices |= (int)ChangeDecision.Postpone;
            if (deal.ReducedWeek == week) choices |= (int)ChangeDecision.Reduce;
        }
        return (byte)choices;
    }

    private static void ApplyAmendments(GameSimulation game, int choices)
    {
        if ((choices & 1) != 0) Require(game.TryAmendContract(ChangeDecision.Postpone, out _));
        if ((choices & 2) != 0) Require(game.TryAmendContract(ChangeDecision.Reduce, out _));
    }

    private static void ReadPlan(BinaryReader input, GameSimulation game, int version)
    {
        if (version >= 5)
        {
            int decisions = input.ReadByte();
            Require(decisions <= 3);
            foreach (var decision in new[] { ChangeDecision.Postpone, ChangeDecision.Reduce })
                if ((decisions & (int)decision) != 0) Require(game.TryDecideChange(decision, out _));
        }
        int sales = version >= 6 ? input.ReadByte() : 0;
        if (version >= 7) Require(game.TrySetAiPlan(input.ReadByte(), out _));
        Require(sales <= 15);
        for (int i = 0; i < game.Deals.Count; ++i)
            if ((sales & (4 << i)) != 0) Require(game.TryDeclineDeal(game.Deals[i].Id, out _));
        // 既存契約は公開判定より先に、新規契約は受注後に変更を適用する。
        bool hadContract = game.Contract != null;
        if (hadContract) ApplyAmendments(game, sales);
        if (version < 17) ReadReleases(input, game, version);
        int orders = ReadCount(input, version >= 6 ? 5 : version >= 4 ? 4 : 2);
        // 追加作業のIDは他の起票との前後関係で決まる。発生時の順序で差し込む。
        int discovery = version >= 16 && input.ReadBoolean() ? ReadCount(input, orders) : -1;
        for (int i = 0; i <= orders; ++i)
        {
            if (i == discovery)
                Require(game.RestoreCsv(input.ReadInt64(), new Guid(input.ReadBytes(16)), i, (CsvChoice)input.ReadByte()));
            // 同じ週の起票順を再現してから、変更後の便益で公開を再生する。
            int count = version >= 17 ? input.ReadByte() : 0;
            Require(count <= 4);
            for (int j = 0; j < count; j++)
            {
                var kind = (FindingKind)input.ReadByte();
                long position = input.ReadInt64();
                var reporter = new Guid(input.ReadBytes(16));
                var choice = (FindingChoice)input.ReadByte();
                // 旧版の判断を構成変更や負債で再解釈しない。新規の報告は週初の状態から再計算する。
                bool legacyChart = kind == FindingKind.MissingMonth && (version < 19 || input.ReadBoolean());
                Require(game.RestoreFinding(kind, position, reporter, choice, legacyChart));
            }
            if (i == orders) break;
            var purpose = version >= 4 ? (TaskPurpose)input.ReadByte() : TaskPurpose.Improvement;
            switch (purpose)
            {
                case TaskPurpose.Contract when version >= 6:
                    Require(game.TryAcceptDeal(ReadId(input), out _));
                    break;
                case TaskPurpose.Improvement:
                    Require(game.TryAddImprovement((TaskType)input.ReadInt32(), out _));
                    break;
                case TaskPurpose.Migration:
                    var stack = ReadId(input);
                    if (version >= 21)
                    {
                        var platform = HostingPlatform.Find(ReadId(input));
                        byte redis = input.ReadByte();
                        Require(redis <= 1);
                        int apiCount = version >= 22 ? input.ReadByte() : 1;
                        int flags = version >= 22 ? input.ReadByte() : 0;
                        Require(flags <= 3 && (game.CurrentWeek >= game.LoadStartWeek || apiCount == 1 && flags == 0));
                        Require(Deployment.TryCreate(platform, TechnologyStack.Find(stack), redis == 1,
                            apiCount, (flags & 1) != 0, (flags & 2) != 0, out var target, out _));
                        Require(game.TryDeploy(target, out _));
                    }
                    else
                    {
                        Require(stack != TechnologyStack.MySql.Id);
                        if (version == 20) Require(game.TryMigrate(stack, ReadId(input), out _));
                        else Require(game.TryMigrate(stack, out _));
                    }
                    break;
                case TaskPurpose.Monitoring:
                    Require(ReadId(input) == game.Stack.Id && game.TryAddMonitoring(out _));
                    break;
                default:
                    throw new InvalidDataException("不明な作業種別です。");
            }
        }

        if (version >= 17) ReadReleases(input, game, version);
        if (!hadContract) ApplyAmendments(game, sales);
        // その週の在籍順に復元する。加入予定の社員は翌週から読み込む。
        if (version >= 10)
            foreach (var employee in game.Employees)
                Require(game.TrySetSchedule(employee, input.ReadByte(), input.ReadByte(), out _));
        var work = version >= 3 ? game.AllWork : game.Tasks;
        int assignments = ReadCount(input, game.TotalWeeklyHours);
        for (int i = 0; i < assignments; ++i)
        {
            Guid employeeId = new Guid(input.ReadBytes(16));
            Guid taskId = new Guid(input.ReadBytes(16));
            int hours = input.ReadInt32();
            var employee = game.Employees.SingleOrDefault(e => e.Id == employeeId);
            var task = work.SingleOrDefault(t => t.Id == taskId);
            Require(employee != null && task != null && hours > 0 &&
                (version >= 6 || task.Purpose != TaskPurpose.Sales) &&
                (version >= 7 || task.Purpose != TaskPurpose.AiReview) &&
                game.GetAllocatedHours(employee, task) == 0 && game.ReplayWork(employee, task, hours));
        }
    }

    private static void ReadBooking(BinaryReader input, GameSimulation game)
    {
        int week = ReadCount(input, MaxWeeks);
        int day = input.ReadByte();
        int hour = input.ReadByte();
        Require(day <= 4 && hour >= 9 && hour <= 18);
        Require(System.Version.TryParse(ReadId(input), out var target));
        int published = ReadCount(input, game.Releases.Count);
        byte scope = input.ReadByte();
        int count = ReadCount(input, game.Features.Count);
        var ids = new string[count];
        for (int i = 0; i < count; i++) ids[i] = ReadId(input);
        Require(game.RestoreBooking(new ReleaseBooking(week, WeekClock.At(day, hour), target, ids, published, scope)));
    }

    private static void WriteBooking(BinaryWriter output, ReleaseBooking booking)
    {
        output.Write(booking != null);
        if (booking == null) return;
        output.Write(booking.Week);
        output.Write((byte)booking.Time.Day);
        output.Write((byte)booking.Time.Hour);
        WriteId(output, booking.TargetVersion.ToString());
        output.Write(booking.PublishedCount);
        output.Write(booking.Scope);
        output.Write(booking.FeatureIds.Count);
        foreach (string id in booking.FeatureIds) WriteId(output, id);
    }

    private static void ReadReleases(BinaryReader input, GameSimulation game, int version)
    {
        int remaining = ReadCount(input, game.Features.Count);
        long previous = -1;
        while (remaining > 0)
        {
            // 空の版は移行前の機能1件。旧データから同週の公開単位を推測しない。
            string number = version >= 12 ? ReadId(input) : "";
            if (number.Length == 0)
            {
                Require(game.ReplayUnversionedFeature(ReadId(input)));
                remaining--;
                continue;
            }
            int count = ReadCount(input, remaining);
            Require(count > 0);
            var ids = new string[count];
            for (int i = 0; i < count; ++i) ids[i] = ReadId(input);
            long position = version >= 15 ? input.ReadInt64() : -1;
            Require(position >= previous && position <= WeekClock.End);
            previous = position;
            WeekClock? time = position < 0 ? (WeekClock?)null : new WeekClock(position);
            Require(System.Version.TryParse(number, out var target) && game.ReplayRelease(ids, target, time));
            remaining -= count;
        }
    }

    private static void WriteReleases(BinaryWriter output, IEnumerable<Release> releases, int version)
    {
        var rows = releases.ToList();
        output.Write(rows.Count);
        for (int i = 0; i < rows.Count; )
        {
            var number = rows[i].ProductVersion;
            int end = i + 1;
            if (version >= 12)
            {
                WriteId(output, number?.ToString() ?? "");
                if (number != null)
                {
                    while (end < rows.Count && rows[end].ProductVersion == number) end++;
                    output.Write(end - i);
                }
            }
            while (i < end) WriteId(output, rows[i++].FeatureId);
            if (version >= 15 && number != null) output.Write(rows[end - 1].PublishedAt?.Position ?? -1L);
        }
    }

    private static byte[] Encode(GameSimulation game, bool reportOpen, int version = Version)
    {
        using var stream = new MemoryStream();
        using var output = new BinaryWriter(stream, Utf8);
        output.Write(Magic);
        output.Write(version);
        WriteId(output, game.Definition.Id);
        output.Write(game.Seed);
        output.Write(reportOpen);
        output.Write(game.CurrentWeek);
        if (version >= 2) output.Write(game.GrowthStartWeek);
        if (version >= 4)
        {
            output.Write(game.TechnologyStartWeek);
            WriteId(output, game.InitialPlatform.Stack.Id);
            if (version >= 20) WriteId(output, game.InitialPlatform.Id);
        }

        if (version >= 5) output.Write(game.ChangeStartWeek);
        if (version >= 8) output.Write((byte)game.Process.Method);
        if (version >= 16) output.Write(game.LegacyCsv);
        if (version >= 17) output.Write(game.LegacyPassed);
        if (version >= 22) output.Write(game.LoadStartWeek);
        if (version >= 23) output.Write(game.MetricsStartWeek);
        if (version >= 24) output.Write(game.BillingStartWeek);
        var findings = game.Findings.ToLookup(f => (f.Week, f.OrderIndex));
        var releases = game.Releases.ToLookup(r => r.Week);
        var improvements = game.WorkOrders.ToLookup(i => i.Week);
        for (int week = 1; week <= game.CurrentWeek; ++week)
        {
            if (version >= 5)
            {
                int choices = game.Change?.PostponedWeek == week ? (int)ChangeDecision.Postpone : 0;
                if (game.Change?.ReducedWeek == week) choices |= (int)ChangeDecision.Reduce;
                output.Write((byte)choices);
            }
            if (version >= 6) output.Write(SalesChoices(game, week));
            if (version >= 7)
                output.Write((week == game.CurrentWeek ? game.CurrentAi : game.History[week - 1].Ai.Plan).Id);
            if (version < 17) WriteReleases(output, releases[week], version);
            var orders = improvements[week].ToList();
            output.Write(orders.Count);
            var discovery = version >= 16 && game.CsvEvent?.Week == week ? game.CsvEvent : null;
            if (version >= 16) output.Write(discovery != null);
            if (discovery != null) output.Write(discovery.OrderIndex);
            for (int i = 0; i <= orders.Count; ++i)
            {
                if (discovery?.OrderIndex == i)
                {
                    output.Write(discovery.Time.Position);
                    output.Write(discovery.ReporterId.ToByteArray());
                    output.Write((byte)discovery.Choice);
                }
                if (version >= 17)
                {
                    var reports = findings[(week, i)];
                    output.Write((byte)reports.Count());
                    foreach (var report in reports)
                    {
                        output.Write((byte)report.Kind);
                        output.Write(report.Time.Position);
                        output.Write(report.ReporterId.ToByteArray());
                        output.Write((byte)report.Choice);
                        if (version >= 19 && report.Kind == FindingKind.MissingMonth)
                            output.Write(report.Chart == null);
                    }
                }
                if (i == orders.Count) break;
                var order = orders[i];
                if (version >= 4) output.Write((byte)order.Purpose);
                if (order.Purpose == TaskPurpose.Improvement) output.Write((int)order.Type);
                else if (order.Purpose == TaskPurpose.Migration)
                {
                    var target = Deployment.Find(order.SourceId);
                    WriteId(output, target.Stack.Id);
                    if (version >= 20) WriteId(output, target.Platform.Id);
                    if (version >= 21) output.Write(target.Redis);
                    if (version >= 22)
                    {
                        output.Write((byte)target.ApiCount);
                        output.Write((byte)((target.DatabaseBoost ? 1 : 0) | (target.Optimized ? 2 : 0)));
                    }
                }
                else WriteId(output, order.SourceId);
            }

            if (version >= 17) WriteReleases(output, releases[week], version);
            if (week == game.CurrentWeek)
            {
                if (version >= 10)
                    foreach (var employee in game.Employees) WriteSchedule(output, employee.Schedule);
                var plan = game.GetAllocations();
                output.Write(plan.Count);
                foreach (var a in plan) WriteAllocation(output, a.EmployeeId, a.TaskId, a.Hours);
            }
            else
            {
                var report = game.History[week - 1];
                if (version >= 10)
                    foreach (var employee in report.Employees) WriteSchedule(output, employee.Schedule);
                var tasks = report.Tasks;
                output.Write(tasks.Sum(t => t.Contributions.Count));
                foreach (var task in tasks)
                    foreach (var c in task.Contributions)
                        WriteAllocation(output, c.EmployeeId, task.TaskId, c.WorkedHours);
                if (version >= 14)
                    foreach (var employee in report.Employees) output.Write(checked((byte)employee.OvertimeHours));
            }
        }

        if (version >= 11)
        {
            output.Write(game.ReleaseDraft.Count);
            foreach (string id in game.ReleaseDraft) WriteId(output, id);
        }
        if (version >= 13) output.Write(game.Clock.Position);
        if (version >= 15) output.Write(game.DeadlinePending);
        if (version >= 14)
        {
            foreach (var item in game.GetAllocations()) output.Write(checked((byte)item.SpentHours));
            foreach (var employee in game.Employees) output.Write(checked((byte)employee.Schedule.SpentExtra));
        }
        if (version >= 18 && game.Clock.IsLunch) output.Write(game.MorningSales);
        if (version >= 15) WriteBooking(output, game.Booking);
        WriteCheckpoint(output, game, version);
        output.Flush();
        return stream.ToArray();
    }

    private static void WriteSchedule(BinaryWriter output, WeeklySchedule schedule)
    {
        output.Write(checked((byte)schedule.OvertimeLimit));
        output.Write(checked((byte)schedule.LeaveHours));
    }

    private static void WriteAllocation(BinaryWriter output, Guid employee, Guid task, int hours)
    {
        output.Write(employee.ToByteArray());
        output.Write(task.ToByteArray());
        output.Write(hours);
    }

    // チェックポイントは照合専用。ファイル由来の値をドメインのフィールドへ直接代入しない。
    private static void WriteCheckpoint(BinaryWriter output, GameSimulation game, int version)
    {
        output.Write(game.RandomState);
        if (version >= 12)
        {
            output.Write(game.Releases.Count);
            foreach (var release in game.Releases)
            {
                output.Write(release.Week);
                if (version >= 15) output.Write(release.PublishedAt?.Position ?? -1L);
                WriteId(output, release.ProductVersion?.ToString() ?? "");
                WriteId(output, release.FeatureId);
                output.Write(release.Name);
                output.Write(release.Benefit);
                output.Write(release.TaskIds.Count);
                for (int i = 0; i < release.TaskIds.Count; ++i)
                {
                    output.Write(release.TaskIds[i].ToByteArray());
                    output.Write(release.TaskNames[i]);
                }
            }
        }
        output.Write(game.Product.TechnicalDebt);
        output.Write(game.Product.Quality);
        output.Write(game.Employees.Count);
        foreach (var e in game.Employees)
        {
            output.Write(e.Id.ToByteArray());
            output.Write(e.Name);
            output.Write(e.WeeklyAvailableHours);
            if (version >= 10) WriteSchedule(output, e.Schedule);
            output.Write(version >= 14 ? e.AvailableHours : e.Schedule.Capacity - e.AssignedHours);
            output.Write(e.Fatigue);
            output.Write(e.Skills.Count);
            foreach (var s in e.Skills.OrderBy(s => s.Type))
            {
                output.Write((int)s.Type);
                output.Write(s.Level);
            }
            if (version >= 2)
            {
                // 未習得で経験だけを持つものも含め、列挙値の順で照合する。
                foreach (SkillType type in Enum.GetValues(typeof(SkillType)))
                    output.Write(e.GetExperience(type));
            }
        }
        if (version >= 4)
        {
            WriteId(output, game.Stack.Id);
            if (version >= 20) WriteId(output, game.Platform.Id);
            if (version >= 21) output.Write(game.CurrentDeployment.Redis);
            if (version >= 22)
            {
                WriteId(output, game.CurrentDeployment.Id);
                output.Write(game.LastWeekResult?.Load?.Api.OverloadWeeks ?? 0);
                output.Write(game.LastWeekResult?.Load?.Database.OverloadWeeks ?? 0);
            }
            if (version >= 24) output.Write(game.LastWeekResult?.Infrastructure?.Total ?? 0L);
            output.Write(game.Monitoring);
            foreach (var employee in game.Employees)
                foreach (TechnologyId technology in Enum.GetValues(typeof(TechnologyId)))
                {
                    // 旧版の照合では当時の4技術だけを、当時の順序で書き出す。
                    if (version < 21 && technology == TechnologyId.MySql) continue;
                    WriteId(output, technology.ToString());
                    output.Write(employee.TechnologyHours(technology));
                }
        }
        if (version >= 5)
        {
            var change = game.Change;
            output.Write(change != null);
            if (change != null)
            {
                WriteId(output, change.FeatureId);
                output.Write(change.DrawState);
                output.Write(change.OfferedWeek);
                output.Write(change.DueWeek);
                output.Write(change.PostponedWeek);
                output.Write(change.ReducedWeek);
                output.Write(change.ReleasedWeek);
                output.Write(change.Estimate);
                output.Write(change.Uncertainty);
                output.Write(change.Progress);
                output.Write(change.Planned);
                output.Write(change.TaskId.ToByteArray());
                output.Write(change.PlanningId.ToByteArray());
            }
        }
        if (version >= 6)
        {
            output.Write(game.Deals.Count);
            foreach (var deal in game.Deals)
            {
                WriteId(output, deal.Id);
                output.Write(deal.DrawState);
                output.Write(deal.SalesId.ToByteArray());
                output.Write(deal.CoreId.ToByteArray());
                output.Write(deal.UxId.ToByteArray());
                output.Write(deal.SalesHours);
                output.Write(deal.Progress);
                output.Write(deal.DeclinedWeek);
                output.Write(deal.AcceptedWeek);
                output.Write(deal.PostponedWeek);
                output.Write(deal.ReducedWeek);
                output.Write(deal.DueWeek);
                output.Write(deal.ReleasedWeek);
                output.Write(deal.Companies);
                output.Write(deal.Seats);
                output.Write(deal.ActiveUsers);
                output.Write(deal.LostUsers);
                output.Write(deal.ClientSatisfaction);
                output.Write(deal.UserSatisfaction);
            }
        }
        if (version >= 8)
        {
            var process = game.Process;
            output.Write((byte)process.Phase);
            output.Write(process.Cycle);
            output.Write(process.SinceWeek);
            output.Write(process.StepIds.Count);
            foreach (var id in process.StepIds) output.Write(id.ToByteArray());
            output.Write(process.Approved.Count);
            foreach (var id in process.Approved) WriteId(output, id);
            output.Write((byte)(game.Change?.ArrivalPhase ?? ProcessPhase.Free));
            output.Write(game.Change?.ReworkHours ?? 0);
        }
        output.Write(game.Tasks.Count);
        foreach (var t in game.Tasks)
        {
            output.Write(t.Id.ToByteArray());
            // v19までは移行先のアプリ名と技術IDが照合対象だった。
            var legacy = version < 20 && t.Purpose == TaskPurpose.Migration
                ? HostingPlatform.Find(t.SourceId).Stack : null;
            output.Write(legacy == null ? t.Name : legacy.Name + " へ移行");
            output.Write((int)t.Type);
            output.Write((int)t.Purpose);
            output.Write(legacy?.Id ?? t.SourceId ?? "");
            output.Write(t.RequiredProgressHours);
            output.Write(t.CompletedProgressHours);
            var prerequisites = game.GetPrerequisites(t);
            output.Write(prerequisites.Count);
            foreach (var id in prerequisites) output.Write(id.ToByteArray());
        }
        output.Write(game.Features.Count);
        foreach (var feature in game.Features)
        {
            output.Write(feature.Id);
            output.Write(feature.Benefit);
            output.Write(feature.TaskIds.Count);
            foreach (var id in feature.TaskIds) output.Write(id.ToByteArray());
        }

        var incident = game.Incidents;
        output.Write(incident.Id ?? "");
        output.Write(incident.FeatureId ?? "");
        output.Write(incident.TaskId.ToByteArray());
        output.Write(incident.StartedWeek);
        output.Write(incident.Recovered);
        output.Write(incident.Started);
        output.Write(incident.WorkedHours);
        output.Write(incident.Risk);
        if (version >= 7)
        {
            output.Write(game.AiCredits);
            output.Write(game.PendingReview);
            output.Write(game.ReviewHours());
            output.Write(incident.AiRelated);
        }
        output.Write(game.Customers.Count);
        output.Write(game.Customers.Satisfaction);
        output.Write(game.Customers.Inquiries.Count);
        foreach (var inquiry in game.Customers.Inquiries)
        {
            output.Write(inquiry.Id);
            output.Write(inquiry.TaskId.ToByteArray());
            output.Write(inquiry.Source);
            output.Write(inquiry.Topic);
            output.Write(inquiry.Age);
            output.Write(inquiry.Resolved);
        }
        if (version >= 9)
        {
            var album = game.Milestones;
            output.Write(album.ReleaseCount);
            output.Write(album.LastNotificationWeek);
            output.Write(album.Entries.Count);
            foreach (var award in album.Entries)
            {
                WriteId(output, award.Id);
                output.Write(award.Week);
                output.Write(award.Evidence);
            }
        }
        if (version >= 3)
        {
            output.Write(game.RemainingHireSlots);
            output.Write(game.Candidates.Count);
            foreach (var c in game.Candidates)
            {
                WriteId(output, c.Id);
                output.Write(c.Template);
                output.Write(c.Name);
                output.Write(c.EmployeeId.ToByteArray());
                output.Write(c.Interview.Id.ToByteArray());
                output.Write(c.Hiring.Id.ToByteArray());
                output.Write(c.Skills.Count);
                foreach (var skill in c.Skills)
                {
                    output.Write((int)skill.Type);
                    output.Write(skill.Level);
                }
                output.Write(c.InterviewedHours);
                output.Write(game.PlannedInterviewHours(c.Id));
                output.Write((game.HiringOwner(c.Id)?.Id ?? Guid.Empty).ToByteArray());
                output.Write(c.Joined);
            }
        }
    }

    // 入力側が指定する文字列長は1バイトに限定。週数・行数も上限を先に検証する。
    private static void WriteId(BinaryWriter output, string id)
    {
        byte[] bytes = Utf8.GetBytes(id);
        output.Write(checked((byte)bytes.Length));
        output.Write(bytes);
    }

    private static string ReadId(BinaryReader input) => Utf8.GetString(input.ReadBytes(input.ReadByte()));

    private static int ReadCount(BinaryReader input, int max)
    {
        int count = input.ReadInt32();
        Require(count >= 0 && count <= max);
        return count;
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidDataException("セーブデータの参照か操作記録が不正です。");
    }
}
