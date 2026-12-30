using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    // ボードを閉じるまでの表示条件。確認から戻ったときも同じ場所を表示する。
    private sealed class BoardView
    {
        public string Query = "";
        public int Owner, Feature, Kind;
        public readonly Vector2[] Scroll = new Vector2[3];
        public readonly int[] Visible = { 20, 20, 20 };
    }

    private void ShowBoard(BoardView view = null, Guid? reveal = null, string notice = null)
    {
        if (Session.IsShowingReport) return;
        view ??= new BoardView();
        var tickets = new TicketBoard(Game).Tickets;
        var board = Modal("カンバン");
        board.name = "board";
        board.AddToClassList("kanban");
        var heading = Box("board-heading");
        heading.Add(board.Q<Label>(className: "modal-title"));
        heading.Add(Text($"第 {Game.CurrentWeek} 週", "board-week"));
        heading.Add(Text(notice ?? "", "board-special"));
        heading.Add(ActionButton("営業・契約", "board-sales", () => ShowSales()));
        heading.Add(ActionButton("面談・採用", "board-recruit", () => ShowRecruitment()));
        heading.Add(ActionButton("AIレビュー", "board-ai", () => ShowAi()));
        heading.Add(ActionButton("公開・運用", "board-service", () => SwitchView(OfficeView.Service)));
        heading.Add(ActionButton($"次のリリース　{Game.ReleaseDraft.Count}", "board-draft", () =>
        {
            RememberBoardScroll(board, view);
            ShowReleaseDraft(view);
        }, "primary"));
        heading.Add(ActionButton("閉じる", "board-close", CloseModal, "quiet"));
        board.Add(heading);

        var filters = Box("board-filters");
        filters.Add(Text("検索", "board-key"));
        var search = new TextField { name = "board-search", value = view.Query };
        search.textEdition.placeholder = "件名・機能名";
        filters.Add(search);
        board.schedule.Execute(() => { if (board.enabledInHierarchy) search.Focus(); });
        DropdownField Filter(string label, string key, List<string> options, int index)
        {
            filters.Add(Text(label, "board-key"));
            var field = new DropdownField(options, index) { name = "board-" + key };
            filters.Add(field);
            return field;
        }
        var employees = Game.Employees;
        var features = Game.Features;
        var owner = Filter("担当", "owner", new[] { "全員", "未割当" }
            .Concat(employees.Select(e => e.Name)).ToList(), view.Owner);
        var feature = Filter("機能", "feature", new[] { "すべて", "機能指定なし" }
            .Concat(features.Select(f => f.Name)).ToList(), view.Feature);
        var kind = Filter("種別", "kind", new[] { "すべて" }
            .Concat(tickets.Select(t => t.Kind).Distinct()).ToList(), view.Kind);
        filters.Add(ActionButton("リセット", "board-reset", () => ShowBoard(), "quiet"));
        board.Add(filters);

        var columns = Box("board-columns");
        board.Add(columns);
        var footer = Box("board-people");
        footer.Add(Text("なかまをカードへ\nドラッグ", "board-hint"));
        for (int i = 0; i < employees.Count; i++)
        {
            int index = i;
            var e = employees[i];
            var source = Box("board-person");
            source.name = "drag-" + e.Id;
            source.Add(BoardAvatar(i));
            source.Add(Text($"{e.Name}　空き {e.AvailableHours}h", "board-person-name"));
            EnableMemberDrag(source, board, index, ticket => EditTicket(ticket, board, view, index));
            footer.Add(source);
        }
        board.Add(footer);

        void Draw()
        {
            columns.Clear();
            Guid? person = view.Owner == 0 ? null : view.Owner == 1 ? Guid.Empty : employees[view.Owner - 2].Id;
            string featureId = view.Feature == 0 ? null : view.Feature == 1 ? "" : features[view.Feature - 2].Id;
            var matches = tickets.Where(t => t.Matches(view.Query, person, featureId, view.Kind == 0 ? null : kind.value))
                .ToLookup(t => t.Column);
            void Column(TicketBoard.Lane lane, string title, string empty)
            {
                var list = matches[lane].OrderByDescending(t => t.Id == reveal)
                    .ThenByDescending(t => t.Editable && t.Purpose == TaskPurpose.Recovery)
                    .ThenByDescending(t => t.Editable).ThenBy(t => t.DueWeek ?? int.MaxValue).ToList();
                var column = Box("board-column");
                column.AddToClassList("lane-" + lane);
                var top = Box("lane-head");
                top.Add(Text(title, "lane-title"));
                top.Add(Text(list.Count.ToString(), "lane-count"));
                column.Add(top);
                var scroll = new ScrollView { name = "lane-" + lane };
                scroll.AddToClassList("board-scroll");
                column.Add(scroll);
                columns.Add(column);
                if (list.Count == 0)
                    scroll.Add(Text(view.Query != "" || view.Kind + view.Feature + view.Owner > 0
                        ? "条件に合うチケットはありません" : empty, "lane-empty"));
                int index = 0;
                void More()
                {
                    int end = Math.Min(view.Visible[(int)lane], list.Count);
                    for (; index < end; index++)
                    {
                        var ticket = list[index];
                        var card = TicketCard(ticket, board, view);
                        if (ticket.Id == reveal) card.AddToClassList("ticket-revealed");
                        scroll.Add(card);
                    }
                    if (index >= list.Count) return;
                    Button more = null;
                    more = ActionButton($"さらに表示　残り {list.Count - index}件", "more-" + lane, () =>
                    {
                        view.Visible[(int)lane] += 20;
                        more.RemoveFromHierarchy();
                        More();
                    });
                    scroll.Add(more);
                }
                More();
                var offset = view.Scroll[(int)lane];
                if (offset != Vector2.zero) scroll.schedule.Execute(() => scroll.scrollOffset = offset);
            }
            Column(TicketBoard.Lane.Todo, "未着手", "未着手のチケットはありません");
            Column(TicketBoard.Lane.Doing, "進行中", "週末に少し進んだおしごとが\nここに並ぶよ");
            Column(TicketBoard.Lane.Done, "完了", "終わったおしごとの公開状況を\nここで確認できるよ");
        }
        void Changed()
        {
            reveal = null;
            view.Query = search.value;
            view.Owner = owner.index;
            view.Feature = feature.index;
            view.Kind = kind.index;
            Array.Clear(view.Scroll, 0, view.Scroll.Length);
            Array.Fill(view.Visible, 20);
            Draw();
        }
        search.RegisterValueChangedCallback(_ => Changed());
        owner.RegisterValueChangedCallback(_ => Changed());
        feature.RegisterValueChangedCallback(_ => Changed());
        kind.RegisterValueChangedCallback(_ => Changed());
        Draw();
    }

    // 既存の顔と同じ名簿順で色を決める。カードの絞り込みや分担順には依存しない。
    private VisualElement BoardAvatar(int index)
    {
        var employee = Game.Employees[index];
        var avatar = Box("board-avatar");
        avatar.AddToClassList("member-" + index);
        avatar.tooltip = employee.Name;
        avatar.Add(Hamster(employee.Fatigue, index));
        return avatar;
    }

    private VisualElement TicketCard(TicketBoard.Ticket ticket, VisualElement board, BoardView view)
    {
        var card = Box("ticket");
        card.name = "ticket-" + ticket.Id;
        var meta = Box("ticket-head");
        meta.Add(Text(ticket.Kind, "ticket-kind"));
        var due = ticket.DueWeek;
        var deadline = Text(due.HasValue ? $"期限 W{due}" : "期限なし", "ticket-due");
        if (due <= Game.CurrentWeek && ticket.Column != TicketBoard.Lane.Done)
            deadline.AddToClassList("ticket-urgent");
        meta.Add(deadline);
        card.Add(meta);
        card.Add(Text(ticket.Title, "ticket-title"));
        string feature = ticket.FeatureName + (ticket.FeatureId == null ? "" : "　／　" + ticket.ReleaseStatus);
        if (Game.ReleaseDraft.Contains(ticket.FeatureId)) feature += "　／　公開候補";
        if (ticket.Publication == null) card.Add(Text(feature, "ticket-feature"));
        else
        {
            card.Add(ActionButton(feature + "　›", "ticket-note-" + ticket.Id, () =>
            {
                RememberBoardScroll(board, view);
                ShowReleaseNote(ticket.Publication, () => ShowBoard(view));
            }, "ticket-link"));
        }
        var finding = Game.Findings.FirstOrDefault(f => f.FeatureId == ticket.FeatureId);
        if (finding != null) card.Add(Text(FindingText.Summary(finding), "small"));
        var plan = Box("ticket-plan");
        plan.Add(Text(ticket.Remaining, "ticket-remaining"));
        foreach (var id in ticket.Owners)
        {
            for (int i = 0; i < Game.Employees.Count; i++)
            {
                if (Game.Employees[i].Id != id) continue;
                var avatar = BoardAvatar(i);
                avatar.name = "owner-" + id;
                plan.Add(avatar);
                break;
            }
        }
        plan.Add(Text(ticket.Assignment, "ticket-assignment"));
        card.Add(plan);
        foreach (var blocker in ticket.Blockers)
            card.Add(ActionButton("前提待ち　" + blocker.Name + "  ›", $"jump-{ticket.Id}-{blocker.Id}",
                () => ShowBoard(reveal: blocker.Id), "ticket-link"));
        if (ticket.ProcessWait != null || ticket.AwaitingApproval)
            card.Add(ActionButton(ticket.ProcessWait ?? "承認に必要な工程を見る  ›", "gate-" + ticket.Id, ShowProcess, "ticket-link"));
        if (ticket.Editable)
        {
            card.Add(ActionButton(ticket.Owners.Count == 0 ? "担当を選ぶ" : "担当・時間を調整",
                "assign-" + ticket.Id, () => EditTicket(ticket, board, view, null), "ticket-edit"));
            card.userData = ticket;
        }
        return card;
    }

    private static void RememberBoardScroll(VisualElement board, BoardView view)
    {
        foreach (TicketBoard.Lane lane in Enum.GetValues(typeof(TicketBoard.Lane)))
        {
            view.Scroll[(int)lane] = board.Q<ScrollView>("lane-" + lane).scrollOffset;
        }
    }

    private void EditTicket(TicketBoard.Ticket ticket, VisualElement board, BoardView view, int? draggedMember)
    {
        var task = Game.Tasks.Single(t => t.Id == ticket.Id);
        var layer = Box("overlay");
        layer.name = "board-assignment";
        var panel = Box("modal");
        panel.AddToClassList("planner");
        panel.AddToClassList("board-editor");
        panel.Add(Text(ticket.Title, "modal-title"));
        var menu = Box("board-menu");
        panel.Add(menu);
        var body = Box("board-preview");
        panel.Add(body);
        board.SetEnabled(false);
        board.parent.Add(layer);
        layer.Add(panel);

        void Select(int index)
        {
            var employee = Game.Employees[index];
            foreach (var child in menu.Children())
                child.EnableInClassList("primary", child.name == "pick-" + employee.Id);
            body.Clear();
            body.Add(Text($"{employee.Name}のおしごと　／　{ticket.Assignment}", "section-title"));
            var bar = new ProgressBar();
            body.Add(bar);
            AddHourEditor(body, employee, task, true, bar, hours =>
            {
                RememberBoardScroll(board, view);
                bool ok = SetHours(employee, task, hours);
                string notice = hours == 0 ? $"{employee.Name}の担当を外したよ" : $"{employee.Name}に {hours}h お願いしたよ";
                ShowBoard(view, notice: ok ? notice : _message);
            });
        }
        for (int i = 0; i < Game.Employees.Count; i++)
        {
            int index = i;
            var e = Game.Employees[i];
            menu.Add(ActionButton($"{e.Name}  {e.AvailableHours}h", "pick-" + e.Id, () => Select(index)));
        }
        panel.Add(ActionButton("変更せずに戻る", "board-back", () =>
        {
            layer.RemoveFromHierarchy();
            board.SetEnabled(true);
            board.Q<Button>("assign-" + ticket.Id)?.Focus();
        }, "quiet"));
        int current = _selected;
        if (ticket.Owners.Count > 0 && !ticket.Owners.Contains(Game.Employees[current].Id))
            current = Game.Employees.ToList().FindIndex(e => e.Id == ticket.Owners[0]);
        int first = draggedMember ?? (view.Owner >= 2 ? view.Owner - 2 : current);
        Select(first);
        panel.schedule.Execute(() => menu.ElementAt(first).Focus());
    }

    private void EnableMemberDrag(VisualElement source, VisualElement board, int index, Action<TicketBoard.Ticket> onDrop)
    {
        int pointer = -1;
        Vector2 start = default;
        VisualElement ghost = null, highlighted = null;
        // スクロール領域からはみ出したカードや、検索前のカードにはドロップさせない。
        VisualElement TargetAt(Vector2 pos)
        {
            var hit = board.panel?.Pick(pos);
            while (hit != null && hit != board)
            {
                if (hit.userData is TicketBoard.Ticket && board.Contains(hit)) return hit;
                hit = hit.parent;
            }
            return null;
        }
        void Clear()
        {
            pointer = -1;
            ghost?.RemoveFromHierarchy();
            ghost = null;
            highlighted?.RemoveFromClassList("drop-active");
            highlighted = null;
        }
        source.RegisterCallback<PointerDownEvent>(evt =>
        {
            if (evt.button != 0 || pointer >= 0 || !evt.isPrimary) return;
            pointer = evt.pointerId;
            start = evt.position;
            source.CapturePointer(pointer);
            evt.StopPropagation();
        });
        source.RegisterCallback<PointerMoveEvent>(evt =>
        {
            if (evt.pointerId != pointer) return;
            Vector2 pos = evt.position;
            if (ghost == null)
            {
                if (Vector2.Distance(start, pos) < 6) return;
                ghost = BoardAvatar(index);
                ghost.AddToClassList("board-drag");
                ghost.pickingMode = PickingMode.Ignore;
                ghost.Query().ForEach(child => child.pickingMode = PickingMode.Ignore);
                board.Add(ghost);
            }
            var local = board.WorldToLocal(pos);
            ghost.style.left = Mathf.Clamp(local.x - 30, 0, board.layout.width - 60);
            ghost.style.top = Mathf.Clamp(local.y - 68, 0, board.layout.height - 60);
            var hit = TargetAt(pos);
            if (hit != highlighted)
            {
                highlighted?.RemoveFromClassList("drop-active");
                highlighted = hit;
                highlighted?.AddToClassList("drop-active");
            }
            evt.StopPropagation();
        });
        source.RegisterCallback<PointerUpEvent>(evt =>
        {
            if (evt.pointerId != pointer || evt.button != 0) return;
            var ticket = ghost == null ? null : TargetAt(evt.position)?.userData as TicketBoard.Ticket;
            source.ReleasePointer(pointer);
            Clear();
            evt.StopPropagation();
            if (ticket != null) onDrop(ticket);
        });
        source.RegisterCallback<PointerCancelEvent>(evt =>
        {
            if (evt.pointerId != pointer) return;
            source.ReleasePointer(pointer);
            Clear();
        });
        source.RegisterCallback<PointerCaptureOutEvent>(evt => { if (evt.pointerId == pointer) Clear(); });
    }
}
