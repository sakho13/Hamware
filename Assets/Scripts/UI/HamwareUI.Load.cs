using System;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private static string LoadSymptom(ServiceLoad load)
    {
        if (load.Features == 0) return "公開前です。";
        if (load.Overloaded) return "画面が重く、応答が遅れています。";
        if (load.Warning) return "混み合っています。";
        return "スムーズに動いています。";
    }

    private static string ResourceStatus(ResourceLoad resource) =>
        resource.Overloaded ? "過負荷・遅延" : resource.Warning ? "注意" : "正常";

    private static string Utilization(ResourceLoad resource) =>
        $"{decimal.Floor(resource.Percent * 10m) / 10m:0.#}%";

    private static string LoadSummary(ServiceLoad load, bool monitored)
    {
        if (!monitored) return LoadSymptom(load);
        return $"API {Utilization(load.Api)} {ResourceStatus(load.Api)}　／　" +
            $"DB {Utilization(load.Database)} {ResourceStatus(load.Database)}";
    }

    private VisualElement LoadComparison(Deployment draft)
    {
        var current = Game.ForecastLoad(Game.CurrentDeployment);
        var target = draft == Game.CurrentDeployment ? current : Game.ForecastLoad(draft);
        var row = Box("load-comparison");
        row.name = "load-comparison";
        if (!Game.Monitoring)
        {
            string next = current == target ? "" : "　→　変更後の見込み　" + LoadSymptom(target);
            row.Add(Text(LoadSymptom(current) + next + "　API監視で内訳が分かります。", "load-message"));
            return row;
        }
        void Meter(string key, string label, ResourceLoad before, ResourceLoad after)
        {
            var card = Box("load-meter");
            card.name = "load-" + key;
            if (after.Overloaded) card.AddToClassList("load-high");
            else if (after.Warning) card.AddToClassList("load-warning");
            string values = current == target ? Utilization(after) : $"{Utilization(before)} → {Utilization(after)}";
            card.Add(Text($"{label}　{values}　{ResourceStatus(after)}", "load-heading"));
            var track = Box("load-track");
            var fill = Box("load-fill");
            fill.style.width = Length.Percent((float)Math.Min(100m, after.Percent));
            track.Add(fill);
            card.Add(track);
            string margin = after.Overloaded ? "超過" : "余力";
            card.Add(Text($"負荷 {after.Demand:0.##} ／ 能力 {after.Capacity}　{margin} {Math.Abs(after.Capacity - after.Demand):0.##}", "load-reading"));
            row.Add(card);
        }
        Meter("api", "API", current.Api, target.Api);
        Meter("db", "DB", current.Database, target.Database);
        return row;
    }

    private static string WeeklyLoad(WeekResult report)
    {
        var load = report.Load;
        string outcome = load.Recovered ? "応答の遅れが解消しました。" :
            load.Sustained ? (report.Incidents.Active ? "遅延が続いています。本番障害と重なるため追加の減点なし。" :
                $"遅延が2週以上続き、満足度 −{load.SatisfactionPenalty(false)}。") :
            load.Overloaded ? "遅延が続くと満足度が下がります。" : "";
        return $"今週の応答　{LoadSummary(load, report.Monitoring)}　{outcome}";
    }
}
