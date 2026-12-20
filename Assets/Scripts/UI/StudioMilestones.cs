using System.Linq;
using UnityEngine.UIElements;

public sealed partial class HamwareUI
{
    private void ShowMilestones()
    {
        var album = Game.Milestones;
        var all = album.Entries.OrderByDescending(m => m.Week)
            .ThenByDescending(m => !m.Earned && m.Id == "trio" && album.ReleaseCount > 0).ToList();
        int count = all.Count(m => m.Earned);
        var card = Modal($"開発のあしあと     {count} / {all.Count}");
        card.AddToClassList("awards");
        var progress = Box("album-progress");
        foreach (var m in all)
            progress.Add(Box(m.Earned ? "earned-segment" : "locked-segment"));
        card.Add(progress);
        var list = new ScrollView { name = "album" };
        list.style.flexShrink = 1;
        VisualElement row = null;
        for (int i = 0; i < all.Count; i++)
        {
            if (i % 2 == 0)
            {
                row = Box("award-row");
                list.Add(row);
            }
            var m = all[i];
            var entry = Box("award");
            entry.name = "award-" + m.Id;
            if (m.Earned) entry.AddToClassList("earned");
            entry.Add(new StudioMedal(m));
            var copy = Box("award-body");
            var top = Box("award-header");
            top.Add(Text(m.Name, "award-title"));
            top.Add(Text(m.Earned ? $"第{m.Week}週" : "未達成", "award-date"));
            copy.Add(top);
            copy.Add(Text(m.Goal, "award-goal"));
            if (m.Earned) copy.Add(Text(PrototypePresentation.AwardEvidence(m), "award-evidence"));
            else if (m.Id == "trio")
            {
                var counter = Text($"確定済み {album.ReleaseCount} / {MilestoneAlbum.ReleaseGoal} 件", "award-progress");
                counter.name = "trio-progress";
                copy.Add(counter);
            }
            entry.Add(copy);
            row.Add(entry);
        }
        card.Add(list);
        card.Add(ActionButton("戻る", "close-modal", CloseModal, "primary"));
    }
}
