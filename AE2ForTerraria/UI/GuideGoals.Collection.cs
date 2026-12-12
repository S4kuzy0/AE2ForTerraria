using System.Collections.Generic;
using System.Linq;
using AE2ForTerraria.Core;
using AE2ForTerraria.Systems;
using Terraria;
using Terraria.DataStructures;

namespace AE2ForTerraria.UI;

internal sealed partial class GuideGoals
{
    private Point16? _terminal;
    // A one-task preference, never a global edit to the game's recipe groups.
    private readonly Dictionary<int, int> _members = new();
    private static Point16? ManagedTerminal => PinnedInventory.HasOpenTerminal && UISystem.TerminalReadable
        && UISystem.TerminalPolicyReady && UISystem.TerminalCanManage && UISystem.ActiveNetworkContents != null
            ? UISystem.ActiveTerminalPos : null;

    internal static bool TryNeeds(IEnumerable<BookmarkTree> trees, out MaterialNeed[] needs)
    {
        needs = null;
        var lines = new List<MaterialNeed>();
        foreach (var tree in trees)
        {
            if (!tree.Complete || tree.MissingContent != null || tree.Ambiguous) return false;
            foreach (var node in tree.Nodes)
                if (node.Leaf && node.Missing > 0 && node.Npc == 0)
                    lines.Add(new(node.Item, node.GroupId, node.Missing));
        }
        return MaterialNeed.TryMerge(lines, out needs);
    }

    internal List<GuideRow> CollectionRows()
    {
        var rows = new List<GuideRow>();
        Point16? terminal = ManagedTerminal;
        CollectionStatus? status = terminal.HasValue ? MENet.CollectionAt(terminal.Value) : null;
        if (status is { Active: true } order)
        {
            rows.Add(new(order.Remaining == 0
                ? ModText.Get("CollectionDone", "已收齐 · 收集器待命")
                : ModText.Format("CollectionProgress", "已收 {0} · 还缺 {1} · {2} 台开启", UIFormat.Count(order.Stored),
                    UIFormat.Count(order.Remaining), order.Devices), Heading: true));
            rows.Add(new(ModText.Get("CollectionStop", "结束任务 · 恢复原过滤"), Link: GuideLink.StopCollect,
                Quantity: order.Id, Terminal: terminal));
            if (order.Full && order.Remaining > 0)
                rows.Add(new(ModText.Get("CollectionFull", "有掉落无法入库，请检查容量和存储过滤。"), Satisfied: false));
            if (order.Excluded > 0)
                rows.Add(new(ModText.Format("CollectionExcluded", "{0} 种缺料被黑名单或开关拦住。", order.Excluded), Satisfied: false));
            _members.Clear();
            if (order.Outstanding is { Length: > 0 })
            {
                rows.Add(new(ModText.Get("CollectionPending", "任务剩余 · 点材料查来源"), Heading: true));
                AddLines(rows, order.Outstanding);
            }
            return rows;
        }
        if (Pending)
        {
            rows.Add(new(ModText.Get("CollectionLoading", "正在合并缺料…")));
            return rows;
        }
        if (!TryNeeds(Trees, out var needs))
        {
            rows.Add(new(ModText.Get("CollectionInvalid", "请先检查目标的配方、加载状态和数量。"), Link: GuideLink.Goals, Satisfied: false));
            return rows;
        }
        if (needs.Length == 0)
        {
            rows.Add(new(ModText.Get("CollectionEmpty", "当前没有需要收集的材料。"), Satisfied: true));
            return rows;
        }
        if (needs.Length > MaterialNeed.MaxEntries)
            rows.Add(new(ModText.Format("CollectionTooMany", "一次最多收 {0} 种，请减少目标。", MaterialNeed.MaxEntries), Satisfied: false));
        else if (!terminal.HasValue || terminal != _terminal)
            rows.Add(new(ModText.Get("CollectionDenied", "请打开有管理权限的终端。")));
        else if (!status.HasValue)
            rows.Add(new(ModText.Get("CollectionSync", "正在读取收集器…")));
        else if (status.Value.Devices == 0)
            rows.Add(new(ModText.Get("CollectionNone", "请连接并开启掉落收集器。")));
        else
        {
            rows.Add(new(ModText.Format("CollectionStart", "只收这 {0} 种缺料 · {1} 台收集器", needs.Length, status.Value.Devices),
                Link: GuideLink.Collect, Terminal: terminal));
            rows.Add(new(ModText.Get("CollectionInfo", "保留黑名单，暂用清单代替白名单。收齐后待命，可随时恢复。")));
        }
        rows.Add(new(ModText.Format("CollectionList", "当前缺口 · {0} · 点材料查来源", StockLabel), Heading: true));
        AddLines(rows, needs);
        return rows;
    }

    private void AddLines(List<GuideRow> rows, MaterialNeed[] needs)
    {
        foreach (var need in needs)
        {
            var actual = Selected(need);
            string name = actual.Group < 0 ? Lang.GetItemNameValue(actual.Item) : RecipeGroup.recipeGroups[actual.Group].GetText();
            string hint = need.Group < 0 ? "" : ModText.Get("CollectionPick", " · 替代材料");
            rows.Add(new(name + " ×" + UIFormat.Count(need.Count) + hint, actual.Item,
                Link: need.Group < 0 ? GuideLink.Sources : GuideLink.Alternatives, Quantity: need.Count, Group: need.Group));
        }
    }

    private MaterialNeed Selected(MaterialNeed need) => need.Group >= 0 && _members.TryGetValue(need.Group, out int item)
        && RecipeGroup.recipeGroups[need.Group].ValidItems.Contains(item) && WikiGuidance.Loaded(item)
        ? new(item, -1, need.Count) : need;

    internal List<GuideRow> Alternatives(int groupId)
    {
        CollectionStatus? status = ManagedTerminal is { } point ? MENet.CollectionAt(point) : null;
        bool running = status is { Active: true };
        if (!running && Pending) return new() { new(ModText.Get("CollectionLoading", "正在合并缺料…")) };
        var needs = status?.Outstanding;
        if (groupId < 0 || !running && !TryNeeds(Trees, out needs) || needs == null
            || needs.FirstOrDefault(n => n.Group == groupId) is not { Count: > 0 } need)
            return new() { new(ModText.Get("CollectionStale", "库存或清单已变化，请刷新后再收集。")) };
        var group = RecipeGroup.recipeGroups[groupId];
        var rows = new List<GuideRow> { new(group.GetText() + " ×" + UIFormat.Count(need.Count), Heading: true) };
        int selected = Selected(need).Group < 0 ? _members[groupId] : 0;
        if (!running)
        {
            rows.Add(new(ModText.Get("CollectionAny", "任意一种 · 合计收够就停"), Link: GuideLink.ChooseAlternative,
                Satisfied: selected == 0 ? true : null, Group: groupId));
            rows.Add(new(ModText.Get("CollectionSelectTip", "点一种指定本次收集，再点已选材料查来源。")));
        }
        foreach (int item in group.ValidItems.Where(WikiGuidance.Loaded).OrderBy(t => t != selected).ThenBy(t => t))
        {
            bool source = running || selected == item;
            string name = Lang.GetItemNameValue(item) + (source ? ModText.Get("CollectionViewSource", " · 查来源") : "");
            rows.Add(new(name, item, Link: source ? GuideLink.Sources : GuideLink.ChooseAlternative, Group: groupId,
                Quantity: need.Count, Satisfied: selected == item ? true : null));
        }
        return rows;
    }

    internal void ChooseAlternative(GuideRow row)
    {
        if (row.Link != GuideLink.ChooseAlternative || row.Group < 0
            || !RecipeGroup.recipeGroups.TryGetValue(row.Group, out var group)
            || !TryNeeds(Trees, out var needs) || !needs.Any(n => n.Group == row.Group)) return;
        if (row.Item == 0) _members.Remove(row.Group);
        else if (WikiGuidance.Loaded(row.Item) && group.ValidItems.Contains(row.Item)) _members[row.Group] = row.Item;
    }

    internal bool OrderLines(out MaterialNeed[] needs)
    {
        needs = null;
        return TryNeeds(Trees, out var lines) && MaterialNeed.TryMerge(lines.Select(Selected), out needs);
    }

    internal void Collect(GuideRow row)
    {
        var terminal = ManagedTerminal;
        if (terminal == null || terminal != row.Terminal || terminal != _terminal)
        {
            UIStatus.Toast(ModText.Get("CollectionDenied", "请打开有管理权限的终端。"));
            return;
        }
        if (row.Link == GuideLink.StopCollect && row.Quantity is > 0 and <= int.MaxValue)
        {
            MENet.EndCollection(terminal.Value, (int)row.Quantity);
            return;
        }
        if (row.Link != GuideLink.Collect || Pending || _favoritesRevision != BrowserFavorites.Revision
            || !ReferenceEquals(_index, StorageSystem.Recipes) || _recipeRevision != StorageSystem.Recipes.Revision
            || !OrderLines(out var needs) || needs.Length is 0 or > MaterialNeed.MaxEntries)
        {
            UIStatus.Toast(ModText.Get("CollectionStale", "库存或清单已变化，请刷新后再收集。"));
            return;
        }
        MENet.BeginCollection(terminal.Value, needs, MaterialNeed.Fingerprint(_stock));
        UISystem.RefreshNetwork();
    }
}
