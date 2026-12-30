using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private string ProductionLabel => Game.Releases.Count == 0 ? "未公開" :
        Game.ProductionVersion == null ? "本番  版不明" : $"本番 v{Game.ProductionVersion}";

    private void ShowReleaseHistory(Action back)
    {
        var panel = Modal("リリース履歴");
        panel.AddToClassList("publish-window");
        panel.Add(Text($"{ProductionLabel}　／　公開した機能 {Game.Releases.Count}件", "draft-total"));
        var list = new ScrollView();
        panel.Add(list);
        if (Game.Releases.Count == 0) list.Add(Text("まだ公開した機能はありません。", "draft-empty"));
        foreach (var head in PrototypePresentation.NoteHeads(Game.Releases).Reverse())
        {
            string names = string.Join("、", NoteEntries(head).Select(r => r.Name));
            list.Add(ActionButton($"{PublishedTime(head)}　{PrototypePresentation.VersionLabel(head)}　　{names}　›",
                "note-" + head.FeatureId, () => ShowReleaseNote(head, () => ShowReleaseHistory(back)), "draft-task"));
        }
        panel.Add(ActionButton("戻る", "history-back", back, "quiet"));
    }

    private System.Collections.Generic.IEnumerable<Release> NoteEntries(Release item) =>
        Game.Releases.Where(r => r == item || (item.ProductVersion != null && item.ProductVersion == r.ProductVersion));

    private void ShowReleaseNote(Release item, Action back, bool readOnly = false)
    {
        var panel = Modal($"リリースノート　{PrototypePresentation.VersionLabel(item)}");
        panel.name = "release-note";
        panel.AddToClassList("publish-window");
        var entries = NoteEntries(item).ToList();
        string summary = "旧履歴のため、同時に公開した機能と版は分かりません。";
        if (item.ProductVersion != null)
        {
            var previous = Game.Releases.TakeWhile(r => r != entries[0]).LastOrDefault();
            string change = previous?.ProductVersion == null ? "採番開始" :
                previous.ProductVersion.Major < item.ProductVersion.Major ? "大きな変更" : "機能追加";
            string from = previous == null ? "未公開" : PrototypePresentation.VersionLabel(previous);
            summary = $"{from} → v{item.ProductVersion}　／　{change}　＋{entries.Count}件";
        }
        panel.Add(Text($"{PublishedTime(item)}　{summary}", "draft-total"));
        var list = new ScrollView();
        panel.Add(list);
        foreach (var entry in entries)
        {
            var card = Box("draft-summary");
            card.Add(Text($"＋ {entry.Name}　　公開便益 ＋{entry.Benefit}", "draft-name"));
            card.Add(Text("公開に必要だったチケット", "muted"));
            for (int i = 0; i < entry.TaskIds.Count; i++)
            {
                var id = entry.TaskIds[i];
                string name = entry.TaskNames[i];
                if (readOnly || Session.IsShowingReport) card.Add(Text(name, "report-line"));
                else card.Add(ActionButton(name + "　›", "note-task-" + id, () => ShowBoard(reveal: id), "draft-task"));
            }
            list.Add(card);
        }
        panel.Add(ActionButton("戻る", "note-back", back, "quiet"));
    }

    private void ShowReleaseDraft(BoardView boardView, Vector2 scroll = default)
    {
        if (Session.IsShowingReport) return;
        var panel = Modal($"次のリリース　　{ProductionLabel} → v{Game.NextFeatureVersion}");
        panel.name = "draft";
        panel.AddToClassList("draft-window");
        var body = Box("draft-body");
        panel.Add(body);
        var choices = Box("draft-choices");
        body.Add(choices);
        choices.Add(Text("機能を選ぶ", "section-title"));
        var options = new ScrollView();
        choices.Add(options);
        var draft = Game.ReleaseDraft;
        foreach (var feature in Game.Features)
        {
            var published = Game.Releases.FirstOrDefault(r => r.FeatureId == feature.Id);
            bool selected = draft.Contains(feature.Id);
            var row = Box("draft-option");
            row.EnableInClassList("in-draft", selected);
            var info = Box("draft-info");
            info.Add(Text(feature.Name, "draft-name"));
            row.Add(info);
            if (published != null)
            {
                info.Add(Text($"W{published.Week} 公開済み　{PrototypePresentation.VersionLabel(published)}", "muted"));
            }
            else
            {
                int done = Game.Tasks.Count(t => feature.TaskIds.Contains(t.Id) && t.IsCompleted);
                string state = Game.CanRelease(feature.Id, out _) ? "公開可能" :
                    done == feature.TaskIds.Count ? "作業完了・承認待ち" : "未完了";
                info.Add(Text($"{state}　{done}/{feature.TaskIds.Count} 件", "muted"));
                row.Add(ActionButton(selected ? "外す" : "追加", "draft-toggle-" + feature.Id, () =>
                {
                    if (Session.TryToggleCandidate(feature.Id)) ShowReleaseDraft(boardView, options.scrollOffset);
                }, selected ? "quiet" : "draft-add"));
            }
            options.Add(row);
        }
        if (scroll != Vector2.zero) options.schedule.Execute(() => options.scrollOffset = scroll);

        var details = Box("draft-details");
        body.Add(details);
        int ready = draft.Count(id => Game.CanRelease(id, out _));
        details.Add(Text($"下書き　{draft.Count}件　／　公開可能　{ready}件", "section-title"));
        var list = new ScrollView();
        details.Add(list);
        if (draft.Count == 0)
        {
            list.Add(Text("左の「追加」で、次に公開する機能を選ぼう。\nまだ作業中の機能も入れておけるよ。", "draft-empty"));
        }
        foreach (string id in draft)
        {
            var feature = Game.Features.Single(f => f.Id == id);
            var entry = ReleaseSummary(feature);
            var tasks = Game.Tasks.Where(t => feature.TaskIds.Contains(t.Id)).ToList();
            foreach (var task in tasks)
            {
                string label = task.IsCompleted ? "完了" : "未完了";
                entry.Add(ActionButton($"{label}　{task.Name}　›", "draft-task-" + task.Id,
                    () => ShowBoard(reveal: task.Id), "draft-task"));
            }
            if (tasks.All(t => t.IsCompleted) && !Game.CanRelease(id, out _))
            {
                string step = Game.Process.Method == DevelopmentProcess.Scrum ? "レビュー・振り返り" : "受入検証";
                entry.Add(ActionButton(step + "を見る　›", "draft-gate-" + id, ShowProcess, "draft-task"));
            }
            list.Add(entry);
        }
        var footer = Box("draft-footer");
        panel.Add(footer);
        footer.Add(ActionButton("カンバンに戻る", "draft-back", () => ShowBoard(boardView), "quiet"));
        footer.Add(ActionButton("リリース履歴", "draft-history",
            () => ShowReleaseHistory(() => ShowReleaseDraft(boardView, options.scrollOffset)), "quiet"));
        var calendar = ActionButton(Game.Booking == null ? "リリースカレンダー" : "予約を変更・取消",
            "draft-calendar", () => ShowReleaseCalendar(() => ShowReleaseDraft(boardView, options.scrollOffset)), "calendar-open");
        calendar.SetEnabled(draft.Count > 0 || Game.Booking != null);
        footer.Add(calendar);
        var check = ActionButton("公開内容を確認", "draft-check", () =>
        {
            var position = options.scrollOffset;
            ConfirmRelease(draft.ToArray(), () => ShowReleaseDraft(boardView, position), () =>
            {
                Render();
                ShowBoard(boardView, notice: _message);
            });
        }, "primary");
        check.SetEnabled(draft.Count > 0);
        footer.Add(check);
    }

    private VisualElement ReleaseSummary(Feature feature)
    {
        var card = Box("draft-summary");
        card.name = "summary-" + feature.Id;
        bool ready = Game.CanRelease(feature.Id, out var reason);
        card.Add(Text(feature.Name, "draft-name"));
        if (Game.Contract?.Id == feature.Id)
        {
            card.Add(Text(ContractLine(Game.Contract, Game.CurrentWeek), "muted"));
            card.Add(Text("契約を履行すると、公開の翌週から採用枠が1人増えます。", "small"));
            if (Game.Contract.ReducedWeek > 0 && !Game.Contract.UxDone)
            {
                card.Add(Text("利用者向け作業が未完了のまま公開すると、満足度低下と離脱が続きます。", "warning"));
            }
        }
        else
        {
            string deadline = Game.Change?.FeatureId == feature.Id ? DeadlineLine(Game.Change, Game.CurrentWeek) : "納期なし";
            card.Add(Text($"{deadline}　／　公開便益 ＋{Game.ReleaseBenefit(feature)}", "muted"));
        }
        var finding = Game.Findings.FirstOrDefault(f => f.FeatureId == feature.Id);
        if (finding != null) card.Add(Text(FindingText.Summary(finding), "small"));
        card.Add(Text(ready ? "必須作業完了・公開可能" : reason, ready ? "draft-ready" : "warning"));
        return card;
    }

    // 単独公開も下書きからの一括公開も、確認画面に出したIDだけを再検証する。
    private void ConfirmRelease(string[] ids, Action cancel, Action published)
    {
        if (Session.IsShowingReport) return;
        if (Session.TryInspectRelease(ids))
        {
            _recheckRelease = () => ConfirmRelease(ids, cancel, published);
            ShowDecision();
            return;
        }
        var panel = Modal($"第{Game.CurrentWeek}週　公開内容の確認");
        panel.name = "publish-confirm";
        panel.AddToClassList("publish-window");
        var target = Game.NextFeatureVersion;
        var major = Game.NextMajorVersion;
        var preview = Text("", "draft-total");
        preview.name = "version-preview";
        panel.Add(preview);
        var choices = Box("version-options");
        if (major != null) panel.Add(choices);
        void SelectVersion(Version version)
        {
            target = version;
            preview.text = $"{ProductionLabel} → v{target}　　機能 {Game.Releases.Count}件 → {Game.Releases.Count + ids.Length}件";
            foreach (var option in choices.Children()) option.EnableInClassList("primary", version.Equals(option.userData));
        }
        void Option(string title, string key, Version version)
        {
            var button = ActionButton($"{title}　v{version}", key, () => SelectVersion(version));
            button.userData = version;
            choices.Add(button);
        }
        if (major != null)
        {
            Option("機能追加", "version-feature", target);
            Option("大きな変更", "version-major", major);
        }
        SelectVersion(target);
        var list = new ScrollView();
        panel.Add(list);
        foreach (string id in ids)
        {
            list.Add(ReleaseSummary(Game.Features.Single(f => f.Id == id)));
        }
        bool ready = ids.Length > 0 && ids.All(id => Game.CanRelease(id, out _));
        AddReleaseReview(panel, false);
        var status = Text(ready ? "公開すると取り消せません。顧客の反応はふりかえりで確認できます。" :
            "条件を満たしていない機能があります。全件の公開を保留します。", ready ? "small" : "warning");
        panel.Add(status);
        var footer = Box("draft-footer");
        panel.Add(footer);
        footer.Add(ActionButton("戻る", "publish-back", cancel, "quiet"));
        if (Game.PendingReview > 0)
            footer.Add(ActionButton("AIレビューへ", "publish-review", () => ShowAi(), "quiet"));
        var publish = ActionButton($"今すぐ公開　{ids.Length}件", "publish-now", () =>
        {
            if (!Session.TryReleaseTogether(ids, target, out var reason))
            {
                status.text = reason;
                status.AddToClassList("warning");
                return;
            }
            _message = $"v{target} で{ids.Length}件を公開しました。";
            published();
        }, "primary");
        publish.SetEnabled(ready);
        footer.Add(publish);
    }
}
