using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    // 下書きと拡大率はこの画面の中だけで保持する。登録前の操作はゲームに書き込まない。
    private void OpenArchitecture(Deployment proposal = null)
    {
        var panel = Modal("サービスの構成図");
        panel.AddToClassList("diagram-panel");
        var current = Game.CurrentDeployment;
        var draft = Game.PlannedDeployment ?? proposal ?? current;
        bool preview = draft != current;
        bool enlarged = false;
        bool editable = Game.CurrentWeek > 1 && Game.Migration == null;
        var content = Box("diagram-content");
        panel.Add(content);

        void Display(string focusedNode = null)
        {
            content.Clear();
            var shown = preview ? draft : current;
            var tabs = Box("diagram-controls");
            tabs.Add(ActionButton("稼働中", "diagram-live", () => { preview = false; Display(); },
                preview ? "quiet" : "primary"));
            string planned = Game.Migration == null ? "変更案" : "移行先";
            if (Game.CurrentWeek > 1)
                tabs.Add(ActionButton(planned, "diagram-draft", () => { preview = true; Display(); },
                    preview ? "primary" : "quiet"));
            tabs.Add(Text(shown.Name + shown.Upgrades, "diagram-name"));
            if (Game.Monitoring)
                tabs.Add(ActionButton(preview ? "グラフ比較" : "負荷予測", "diagram-metrics",
                    () => OpenMetrics(shown, () => OpenArchitecture(draft)), "quiet"));
            tabs.Add(ActionButton(enlarged ? "全体表示" : "拡大", "diagram-zoom",
                () =>
                {
                    string selected = content.Q(className: "node-selected")?.name;
                    enlarged = !enlarged;
                    Display(selected);
                }));
            content.Add(tabs);

            var scroll = new ScrollView { name = "architecture-scroll" };
            content.Add(scroll);
            var detail = Text("図の中の項目を選ぶと、役割と関連するおしごとが分かるよ。", "diagram-detail");
            detail.name = "diagram-detail";
            scroll.Add(LoadComparison(shown));
            scroll.Add(RequestPath(shown, detail, enlarged, focusedNode));
            scroll.Add(detail);

            var note = Text("", "diagram-notice");
            note.name = "diagram-notice";
            if (editable)
            {
                void Change(HostingPlatform platform, TechnologyStack stack, bool redis,
                    int? count = null, bool? boost = null, bool? optimized = null)
                {
                    if (!Deployment.TryCreate(platform, stack, redis, count ?? draft.ApiCount,
                        boost ?? draft.DatabaseBoost, optimized ?? draft.Optimized, out var option, out var reason))
                    {
                        note.text = reason;
                        return;
                    }
                    draft = option;
                    preview = true;
                    Display();
                }

                var choices = Box("diagram-controls");
                choices.Add(Text("変更案", "diagram-key"));
                foreach (var platform in HostingPlatform.All)
                {
                    string name = platform == HostingPlatform.Ec2 ? "EC2" :
                        platform == HostingPlatform.Fargate ? "ECS" : "Firebase";
                    choices.Add(ActionButton(name, "select-" + platform.Id, () =>
                    {
                        var moved = draft.OnPlatform(platform);
                        Change(platform, moved.Stack, moved.Redis,
                            platform == current.Platform && platform != draft.Platform ? current.ApiCount : moved.ApiCount,
                            draft.Platform == HostingPlatform.Firebase && platform != HostingPlatform.Firebase
                                ? current.DatabaseBoost : moved.DatabaseBoost);
                    }, draft.Platform == platform ? "selected-option" : null));
                }
                choices.Add(Text("DB", "diagram-key"));
                foreach (var stack in new[] { TechnologyStack.Sql, TechnologyStack.MySql })
                {
                    choices.Add(ActionButton(PrototypePresentation.TechnologyName(stack.Database), "select-" + stack.Id,
                        () => Change(draft.Platform, stack, draft.Redis), draft.Stack == stack ? "selected-option" : null));
                }
                choices.Add(ActionButton("外す", "remove-database", () => Change(draft.Platform, null, draft.Redis)));
                choices.Add(ActionButton(draft.Redis ? "Redisを撤去" : "Redisを追加", "toggle-redis",
                    () => Change(draft.Platform, draft.Stack, !draft.Redis)));
                scroll.Add(choices);
                var upgrades = Box("diagram-controls");
                upgrades.Add(Text("負荷対策", "diagram-key"));
                if (draft.Platform == HostingPlatform.Fargate)
                {
                    var scale = ActionButton($"API {draft.ApiCount}台 ＋", "scale-api", () =>
                        Change(draft.Platform, draft.Stack, draft.Redis, count: draft.ApiCount + 1));
                    scale.SetEnabled(draft.ApiCount < Deployment.MaxApiCount);
                    upgrades.Add(scale);
                    var down = ActionButton("− 1台", "reduce-api", () =>
                        Change(draft.Platform, draft.Stack, draft.Redis, count: draft.ApiCount - 1));
                    down.SetEnabled(draft.ApiCount > 1);
                    upgrades.Add(down);
                }
                if (draft.Platform != HostingPlatform.Firebase)
                {
                    string boostLabel = current.DatabaseBoost
                        ? draft.DatabaseBoost ? "DB増強を解除  4h" : "解除を取り消す"
                        : draft.DatabaseBoost ? "DB増強を取り消す" : "DB増強  8h";
                    var db = ActionButton(boostLabel, "boost-db", () => Change(draft.Platform, draft.Stack, draft.Redis,
                            boost: !draft.DatabaseBoost), draft.DatabaseBoost ? "selected-option" : null);
                    upgrades.Add(db);
                }
                var query = ActionButton(current.Optimized ? "最適化済み" : draft.Optimized ? "最適化を取り消す" :
                    "クエリ最適化  24h", "optimize-query", () => Change(draft.Platform, draft.Stack, draft.Redis,
                        optimized: !draft.Optimized), draft.Optimized ? "selected-option" : null);
                query.SetEnabled(!current.Optimized);
                upgrades.Add(query);
                scroll.Add(upgrades);
                note.text = draft.Platform == HostingPlatform.Firebase
                    ? "Firebaseは専用のAPI・DBです。Redisは使えません。"
                    : "DB増強で処理能力＋50%、最適化でDB負荷−30%、Redisで読み取り負荷−40%。API増設はECSで選べます。";
            }
            else note.text = Game.Migration == null
                ? "第1週は技術構成で初期基盤を選べます。個別の変更は第2週から。"
                : "移行中は新しい変更を追加できません。完了した翌週に切り替わります。";
            scroll.Add(note);
            var estimate = current.EstimateTo(draft);
            var changes = Text(DescribeChanges(current, draft, estimate), "diagram-summary");
            changes.name = "diagram-summary";
            scroll.Add(changes);

            content.Add(CostComparison(shown));
            var actions = Box("diagram-controls");
            actions.Add(ActionButton(editable ? "取り消して戻る" : "技術構成に戻る", "close-architecture", OpenTechnology));
            var total = Text(Game.Migration != null ? "移行中　" + TechnicalProgress(Game.Migration) :
                $"合計 {estimate.TotalHours}h", "diagram-total");
            total.name = "diagram-total";
            actions.Add(total);
            if (editable)
            {
                void Apply()
                {
                    if (Session.TryDeploy(draft, out var reason)) ShowTechnicalWork(Game.Migration);
                    else { _message = reason; Render(); }
                }
                var apply = ActionButton("移行作業を追加", "apply-architecture", () =>
                    CheckBudget(Game.EstimateInfrastructure(draft), Apply, () => OpenArchitecture(draft)), "primary");
                apply.SetEnabled(preview && Game.CanDeploy(draft, out _));
                actions.Add(apply);
            }
            content.Add(actions);
        }
        Display();
    }

    private static string DescribeChanges(Deployment current, Deployment draft, MigrationEstimate estimate)
    {
        if (current == draft) return "稼働中の構成から変更はありません。";
        var changes = new List<string>();
        if (estimate.PlatformHours > 0)
            changes.Add($"{current.Platform.Name} → {draft.Platform.Name}  {estimate.PlatformHours}h");
        if (current.Stack != draft.Stack)
        {
            string cost = estimate.DatabaseHours > 0 ? $"{estimate.DatabaseHours}h" : "基盤移行に含む";
            changes.Add($"{PrototypePresentation.TechnologyName(current.Stack.Database)} → " +
                $"{PrototypePresentation.TechnologyName(draft.Stack.Database)}  {cost}");
        }
        if (estimate.RedisHours > 0)
            changes.Add($"Redis{(draft.Redis ? "追加" : "撤去")}  {estimate.RedisHours}h");
        if (current.ApiCount != draft.ApiCount)
            changes.Add($"API {current.ApiCount}→{draft.ApiCount}台  {estimate.ApiHours}h");
        if (current.DatabaseBoost != draft.DatabaseBoost)
            changes.Add(draft.DatabaseBoost ? $"DB増強  {estimate.BoostHours}h" :
                estimate.BoostHours > 0 ? $"DB増強を解除  {estimate.BoostHours}h" : "DB増強を解除（基盤移行に含む）");
        if (estimate.QueryHours > 0) changes.Add($"クエリ最適化  {estimate.QueryHours}h");
        return "変更内容　" + string.Join("　／　", changes);
    }

    private VisualElement RequestPath(Deployment shown, Label detail, bool enlarged, string focusedNode)
    {
        var view = new ScrollView(ScrollViewMode.Horizontal) { name = "request-path" };
        view.AddToClassList("request-path");
        if (enlarged) view.AddToClassList("zoomed-path");
        var route = Box("diagram-route");
        view.Add(route);
        Button selected = null;
        Button Node(string key, string title, string role, string info, TechnologyId? tech = null)
        {
            Button node = null;
            void SelectNode()
            {
                selected?.RemoveFromClassList("node-selected");
                selected = node;
                node.AddToClassList("node-selected");
                var related = Game.Tasks.Where(t => !t.IsCompleted && (tech.HasValue &&
                    shown.Stack.TechnologyFor(t) == tech || t == Game.Migration && key != "user" && key != "screen" ||
                    t == Game.MonitoringTask && (key == "api" || key == "firebase"))).ToList();
                string tasks = related.Count == 0 ? "なし" : string.Join("、", related.Take(2).Select(t => t.Name));
                if (related.Count > 2) tasks += $" ほか{related.Count - 2}件";
                detail.text = $"{title}　{info}　／　関連作業　{tasks}";
            }
            node = ActionButton("", "node-" + key, SelectNode, "diagram-node");
            if (node.name == focusedNode)
            {
                SelectNode();
                if (enlarged)
                {
                    // レイアウト確定後に選択中のノードまでスクロールする。
                    void Reveal(GeometryChangedEvent evt)
                    {
                        node.UnregisterCallback<GeometryChangedEvent>(Reveal);
                        node.schedule.Execute(() => view.ScrollTo(node));
                    }
                    node.RegisterCallback<GeometryChangedEvent>(Reveal);
                }
            }
            node.Add(tech.HasValue ? new TechnologyIcon(tech.Value) : DiagramSymbol(key));
            node.Add(Text(title, "node-title"));
            node.Add(Text(role, "node-role"));
            return node;
        }

        route.Add(Node("user", "利用者", "アクセス", "ブラウザからサービスを利用します。"));
        route.Add(Arrow());
        route.Add(Node("screen", "React", "画面配信", "画面からAPIにデータを要求します。", TechnologyId.React));
        route.Add(Arrow());
        if (shown.Platform == HostingPlatform.Firebase)
        {
            route.Add(Node("firebase", "Firebase", "API・DB", "API処理と保存を同じ基盤で行います。", TechnologyId.Firebase));
            return view;
        }

        bool ecs = shown.Platform == HostingPlatform.Fargate;
        if (ecs)
        {
            route.Add(Node("alb", "ALB", "負荷分散", "APIへのリクエストをECSに振り分けます。"));
            route.Add(Arrow());
        }
        route.Add(Node("api", "Node.js", ecs ? $"ECS · API {shown.ApiCount}台" : "EC2 · API",
            shown.Redis ? "キャッシュにないデータはDBから読みます。" : "リクエストを処理し、DBを読み書きします。",
            TechnologyId.NodeJs));
        route.Add(Arrow(shown.Redis));
        var stores = Box("diagram-stores");
        var db = shown.Stack.Database;
        stores.Add(Node("db", PrototypePresentation.TechnologyName(db), ecs ? "RDS · DB" : "EC2 · DB",
            ecs ? "RDSにデータを保存します。" : "APIと同じEC2にデータを保存します。", db));
        if (shown.Redis) stores.Add(Node("redis", "Redis", "キャッシュ", "参照するデータを一時的に保持します。DBは引き続き必要です。"));
        route.Add(stores);
        return view;
    }

    // APIからDBとキャッシュへ分岐する。キャッシュをDBへの必須の経由点にしない。
    private static VisualElement Arrow(bool branch = false)
    {
        var link = Box("diagram-link");
        link.generateVisualContent += context =>
        {
            var pen = context.painter2D;
            float width = link.contentRect.width;
            float mid = link.contentRect.height / 2;
            pen.strokeColor = new Color32(62, 114, 98, 255);
            pen.lineWidth = 2.5f;
            void Draw(float y)
            {
                pen.BeginPath();
                pen.MoveTo(new Vector2(0, mid));
                pen.LineTo(new Vector2(width * .4f, mid));
                if (branch) pen.LineTo(new Vector2(width * .4f, y));
                pen.LineTo(new Vector2(width - 2, y));
                pen.MoveTo(new Vector2(width - 9, y - 6));
                pen.LineTo(new Vector2(width - 2, y));
                pen.LineTo(new Vector2(width - 9, y + 6));
                pen.Stroke();
            }
            if (branch) { Draw(mid * .5f); Draw(mid * 1.5f); }
            else Draw(mid);
        };
        return link;
    }

    private static VisualElement DiagramSymbol(string key)
    {
        var icon = Box("tech-icon");
        icon.generateVisualContent += context =>
        {
            var pen = context.painter2D;
            float scale = icon.contentRect.width / 24f;
            Vector2 Point(float x, float y) => new Vector2(x, y) * scale;
            pen.strokeColor = key == "redis" ? new Color32(179, 65, 40, 255) : new Color32(40, 105, 89, 255);
            pen.lineWidth = 2.5f * scale;
            pen.BeginPath();
            if (key == "user")
            {
                pen.Arc(Point(12, 7), 5 * scale, Angle.Degrees(0), Angle.Degrees(360));
                pen.MoveTo(Point(3, 22));
                pen.Arc(Point(12, 22), 9 * scale, Angle.Degrees(180), Angle.Degrees(360));
            }
            else if (key == "alb")
            {
                pen.MoveTo(Point(12, 2));
                pen.LineTo(Point(12, 21));
                pen.MoveTo(Point(3, 21));
                pen.LineTo(Point(3, 11));
                pen.LineTo(Point(21, 11));
                pen.LineTo(Point(21, 21));
            }
            else
            {
                for (int y = 3; y <= 13; y += 5)
                {
                    pen.MoveTo(Point(2, y));
                    pen.LineTo(Point(12, y + 6));
                    pen.LineTo(Point(22, y));
                }
            }
            pen.Stroke();
        };
        return icon;
    }
}
