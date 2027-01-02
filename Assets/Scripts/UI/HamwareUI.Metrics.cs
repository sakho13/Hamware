using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private static string SampleTime(decimal minute)
    {
        int m = (int)minute;
        return $"{"月火水木金"[m / 1440]}曜 {m / 60 % 24:00}:{m % 60:00}";
    }

    private void RefreshServiceLoad(Label label)
    {
        var load = Game.ForecastLoad(Game.CurrentDeployment);
        label.text = LoadSummary(load, Game.Monitoring);
        label.EnableInClassList("warning", load.Overloaded);
        label.EnableInClassList("growth-note", !load.Overloaded);
    }

    // 構成図から開くときは同じ時間帯・同じ公開履歴を使って変更案を重ねる。
    private void OpenMetrics(Deployment proposal = null, Action back = null, WeekResult report = null)
    {
        bool comparison = proposal != null && proposal != Game.CurrentDeployment;
        bool forecast = proposal != null;
        var last = Game.LastWeekResult;
        bool previous = report != null;
        bool day = !forecast && !previous;
        bool canLookBack = last?.Monitoring == true && last.Load?.Metrics != null;
        var panel = Modal("サービスのメトリクス");
        panel.AddToClassList("metrics-panel");
        var body = Box("metrics-body");
        panel.Add(body);

        void Display()
        {
            body.Clear();
            var tabs = Box("metric-tabs");
            body.Add(tabs);
            if (report == null && !forecast)
            {
                void Tab(string title, string key, bool today, bool past)
                {
                    tabs.Add(ActionButton(title, key, () => { day = today; previous = past; Display(); },
                        day == today && previous == past ? "primary" : "quiet"));
                }
                Tab("今日", "metrics-day", true, false);
                Tab("今週", "metrics-week", false, false);
                if (canLookBack) Tab("先週", "metrics-previous", false, true);
            }
            var week = previous ? report ?? last : null;
            var metrics = week?.Load.Metrics ?? Game.MetricsFor(Game.CurrentDeployment);
            int from = day ? Math.Max(ServiceMetrics.Start, Game.Clock.Day * 1440) : ServiceMetrics.Start;
            int until = previous || forecast ? ServiceMetrics.End :
                (int)Game.ServiceMinute / ServiceMetrics.Interval * ServiceMetrics.Interval;
            string period = $"第{week?.Week ?? Game.CurrentWeek}週　{SampleTime(from)} 〜 {SampleTime(until)}";
            tabs.Add(Text(period + "　／　5分ごと", "metric-period"));
            tabs.Add(ActionButton(back == null ? "閉じる" : report == null ? "構成図に戻る" : "週報に戻る", "close-metrics", back ?? CloseModal, "quiet"));
            if (until <= from)
            {
                body.Add(Text("まだ5分間の記録がありません。時間を進めてから見に来てね。", "load-message"));
                return;
            }

            var series = metrics.Buckets(from, until);
            var plan = comparison ? Game.MetricsFor(proposal).Buckets(from, until) : null;
            var legend = Box("metric-tabs");
            legend.Add(Text(comparison ? "● 稼働中の構成" : forecast ? "● 稼働中の構成で試算" : "● 計測値", "metric-legend"));
            if (comparison) legend.Add(Text("破線　変更案", "metric-plan"));
            legend.Add(Text(forecast ? "公開済みの機能と現在の利用規模で金曜まで試算" :
                "グラフにカーソルを合わせて、同じ時刻の値を比較できます。", "metric-period"));
            var time = Text("", "metric-time");
            time.name = "metrics-time";
            legend.Add(time);
            body.Add(legend);

            int index = series.Length - 1;
            var slider = new SliderInt(0, index) { name = "metrics-cursor", value = index };
            slider.SetEnabled(index > 0);
            Action update = () => time.text = SampleTime(series[index].Minute) + " からの5分間";
            var grid = Box("metric-grid");
            body.Add(grid);
            void Plot(string key, string title, Func<MetricSample, decimal> read, string unit,
                decimal scale = 0, bool minimum = false)
            {
                var card = Box("metric-card");
                card.name = "metric-" + key;
                var heading = Box("metric-head");
                heading.Add(Text(title, "metric-key"));
                var range = Text("", "metric-range");
                heading.Add(range);
                card.Add(heading);
                var value = Text("", "metric-reading");
                card.Add(value);
                var chart = Box("metric-chart");
                card.Add(chart);
                grid.Add(card);
                decimal[] live = series.Select(read).ToArray();
                decimal[] target = plan?.Select(read).ToArray();
                decimal top = Math.Max(1, Math.Max(scale, Math.Max(live.Max(), target?.Max() ?? 0)));
                string Format(decimal x) => x.ToString("#,0.##");
                range.text = (comparison ? "現 " : "") + (minimum ? "最小 " : "最大 ") + Format(minimum ? live.Min() : live.Max());
                update += () =>
                {
                    value.text = Format(live[index]) + (target == null ? "" : " → " + Format(target[index])) + unit;
                    chart.MarkDirtyRepaint();
                };
                chart.RegisterCallback<PointerMoveEvent>(e =>
                {
                    float x = Mathf.Clamp01(e.localPosition.x / Math.Max(1, chart.contentRect.width));
                    slider.value = Mathf.RoundToInt(x * (series.Length - 1));
                });
                chart.generateVisualContent += context =>
                {
                    var pen = context.painter2D;
                    float w = chart.contentRect.width, h = chart.contentRect.height;
                    float X(int i) => 2 + (w - 4) * i / Math.Max(1, series.Length - 1);
                    void Line(float x, float y, float x2, float y2)
                    {
                        pen.BeginPath();
                        pen.MoveTo(new Vector2(x, y));
                        pen.LineTo(new Vector2(x2, y2));
                        pen.Stroke();
                    }
                    pen.lineWidth = 1;
                    pen.strokeColor = new Color32(207, 222, 213, 255);
                    Line(0, h / 2, w, h / 2);
                    Line(0, h - 2, w, h - 2);
                    for (int i = 1; i < series.Length; i++)
                        if (series[i].Minute % (day ? 180 : 1440) == 0) Line(X(i), 0, X(i), h);
                    void Curve(decimal[] points, Color color, bool dashed)
                    {
                        float Y(int i) => h - 3 - (h - 6) * (float)(points[i] / top);
                        pen.strokeColor = color;
                        pen.lineWidth = 2.4f;
                        if (points.Length == 1)
                        {
                            Line(X(0), Y(0), X(0) + 4, Y(0));
                            return;
                        }
                        pen.BeginPath();
                        pen.MoveTo(new Vector2(X(0), Y(0)));
                        for (int i = 1; i < points.Length; i++)
                        {
                            var p = new Vector2(X(i), Y(i));
                            if (dashed && (int)X(i) % 12 >= 8) pen.MoveTo(p);
                            else pen.LineTo(p);
                        }
                        pen.Stroke();
                        pen.lineWidth = 5;
                        Line(X(index), Y(index) - 2, X(index), Y(index) + 2);
                    }
                    pen.strokeColor = new Color32(81, 108, 97, 190);
                    Line(X(index), 0, X(index), h);
                    Curve(live, new Color32(29, 122, 94, 255), false);
                    if (target != null) Curve(target, new Color32(198, 94, 23, 255), true);
                };
            }
            Plot("requests", "リクエスト数", s => s.Requests, " 件 / 5分");
            Plot("rps", "スループット", s => s.RequestsPerSecond, " req/s");
            Plot("p95", "応答時間  p95", s => s.P95Ms, " ms");
            Plot("api-cpu", "API   CPU / 台", s => s.ApiCpu, " %", 100);
            Plot("api-memory", "API   空きメモリ / 台", s => s.ApiFreeMb, " MB", minimum: true);
            Plot("errors", "エラー率", s => s.ErrorPercent, " %");
            Plot("db-cpu", "DB   CPU", s => s.DbCpu, " %", 100);
            Plot("db-memory", "DB   空きメモリ", s => s.DbFreeMb, " MB", minimum: true);
            string limit = series[0].ConnectionLimit.ToString();
            if (comparison && plan[0].ConnectionLimit != series[0].ConnectionLimit) limit += $"→{plan[0].ConnectionLimit}";
            Plot("connections", $"DB接続数  上限 {limit}", s => s.Connections, " 本",
                Math.Max(series[0].ConnectionLimit, plan?[0].ConnectionLimit ?? 0));
            var axis = Box("metric-tabs");
            axis.Add(Text(SampleTime(from), "muted"));
            slider.style.flexGrow = 1;
            axis.Add(slider);
            axis.Add(Text(SampleTime(until), "muted"));
            body.Add(axis);
            slider.RegisterValueChangedCallback(e => { index = e.newValue; update(); });
            update();
        }
        Display();
    }
}
