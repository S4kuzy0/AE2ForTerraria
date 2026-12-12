using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using AE2ForTerraria.Core;
using AE2ForTerraria.Systems;
using Terraria;

namespace AE2ForTerraria.UI;

/// <summary>Incremental view of the same ordered, shared-stock trees used by the pinned HUD.</summary>
internal sealed partial class GuideGoals
{
    internal readonly List<BookmarkTree> Trees = new();
    internal string StockLabel { get; private set; }
    private Dictionary<int, long> _stock = new();
    private object _index;
    private string _expandedContent;
    private int _recipeRevision = -1, _favoritesRevision = -1, _cursor;
    private ulong _checkedAt;
    internal bool Pending => _cursor < Trees.Count;

    internal bool Update(bool force = false)
    {
        bool changed = false;
        if (force || _checkedAt == 0 || Main.GameUpdateCount - _checkedAt >= 30
            || _favoritesRevision != BrowserFavorites.Revision || !ReferenceEquals(_index, StorageSystem.Recipes)
            || _recipeRevision != StorageSystem.Recipes.Revision)
        {
            _checkedAt = Main.GameUpdateCount;
            var stock = WikiGuidance.Stock(out string label);
            var terminal = ManagedTerminal;
            bool reset = force || _terminal != terminal || _favoritesRevision != BrowserFavorites.Revision || !ReferenceEquals(_index, StorageSystem.Recipes)
                || _recipeRevision != StorageSystem.Recipes.Revision || StockLabel != label
                || stock.Count != _stock.Count || stock.Any(p => _stock.GetValueOrDefault(p.Key) != p.Value);
            if (reset)
            {
                if (_terminal != terminal || _favoritesRevision != BrowserFavorites.Revision || !ReferenceEquals(_index, StorageSystem.Recipes)
                    || _recipeRevision != StorageSystem.Recipes.Revision) _members.Clear();
                _stock = stock; StockLabel = label; _terminal = terminal; _index = StorageSystem.Recipes;
                _recipeRevision = StorageSystem.Recipes.Revision; _favoritesRevision = BrowserFavorites.Revision;
                Trees.Clear(); var pool = new RecipeTreeStock(stock);
                foreach (var bookmark in BrowserFavorites.Entries) Trees.Add(new(bookmark, pool));
                _cursor = 0; changed = true;
            }
        }
        long started = Stopwatch.GetTimestamp();
        while (Pending && Stopwatch.GetElapsedTime(started).TotalMilliseconds < 2)
        {
            var tree = Trees[_cursor]; tree.Advance(32); changed = true;
            if (tree.Complete) _cursor++; else break;
        }
        return changed;
    }

    internal static IEnumerable<GuideRow> NextSteps(BookmarkTree tree)
    {
        if (tree.MissingContent != null) { yield return new(ModText.Format("GoalUnavailable", "内容未加载：{0}，收藏仍保留。", tree.MissingContent)); yield break; }
        if (!tree.Complete) { yield return new(ModText.Get("GoalWorking", "正在计算下一步…")); yield break; }
        if (tree.PreferredRecipeMissing) yield return new(ModText.Get("GoalRecipeChanged", "收藏配方已变更，当前为替代预览，请重新选择。"), Satisfied: false);
        if (!tree.Routes.Valid || tree.Nodes.Any(n => n.Cycle))
            yield return new(ModText.Get("RouteUnavailable", "所选路线失效或出现循环，请检查材料路线。"), Satisfied: false);
        if (tree.Nodes.Count == 0) yield break;
        var root = tree.Nodes[0];
        if (root.Npc > 0) { yield return new(ModText.Get("GoalNpcLink", "查看 NPC 的出没与掉落"), Npc: root.Npc, Link: GuideLink.Npc); yield break; }
        if (root.Missing == 0) { yield return new(ModText.Get("GoalStockReady", "目标数量已在当前库存中。"), Satisfied: true); yield break; }
        var parents = tree.Nodes.Where(n => n.Parent >= 0).Select(n => n.Parent).ToHashSet();
        for (int i = 0; i < tree.Nodes.Count; i++)
        {
            var node = tree.Nodes[i];
            if (node.Overflow) { yield return new(ModText.Get("GoalTooLarge", "数量超出范围，请减少目标数量。"), Satisfied: false); continue; }
            if (node.RecipeIndex >= 0 && node.Missing > 0 && !parents.Contains(i)
                && node.RecipeIndex < Recipe.numRecipes)
                yield return new(ModText.Format("GoalPrepareCraft", "材料已齐 · 制作 {0} ×{1} · 检查工作站与条件",
                    Lang.GetItemNameValue(node.Item), UIFormat.Count(node.Missing)),
                    node.Item, Link: GuideLink.Recipe, Quantity: node.Missing, Recipe: BrowserContent.RecipeKey(Main.recipe[node.RecipeIndex]));
        }
        foreach (var node in tree.Nodes.Where(n => n.Leaf && n.Missing > 0 && !n.Overflow))
            yield return new(ModText.Format("GoalGetFirst", "先获取 {0} ×{1}", node.Group ?? Lang.GetItemNameValue(node.Item), UIFormat.Count(node.Missing))
                + (node.GroupId >= 0 ? ModText.Get("WikiChoose", " · 查看替代") : ""), node.Item,
                Link: node.GroupId >= 0 ? GuideLink.Substitutes : GuideLink.Sources, Quantity: node.Missing, Group: node.GroupId);
    }

    internal void ToggleSteps(BrowserBookmark bookmark)
    {
        _expandedContent = _expandedContent == bookmark.Content ? null : bookmark.Content;
    }

    internal List<GuideRow> Rows()
    {
        var rows = new List<GuideRow>
        {
            new(ModText.Format("GoalStock", "{0} · 按收藏顺序分配库存", StockLabel), Heading: true)
        };
        if (Trees.Count > 0 || PinnedInventory.HasOpenTerminal)
            rows.Add(new(ModText.Get("GoalCollection", "合并采集清单 · 收集缺料"), Link: GuideLink.Collection));
        if (Trees.Count == 0) rows.Add(new(ModText.Get("GoalFirst", "在物品上按 Alt＋左键加入目标，随后在这里查看下一步。")));
        foreach (var tree in Trees)
        {
            if (tree.Nodes.Count > 0)
            {
                var root = tree.Nodes[0];
                rows.Add(new((root.Npc > 0 ? NpcIndex.GetName(root.Npc) : Lang.GetItemNameValue(root.Item)) + " ×" + UIFormat.Count(root.Amount),
                    root.Item, root.Npc, root.Npc > 0 ? GuideLink.Npc : GuideLink.Sources, Heading: true,
                    Quantity: root.Missing > 0 ? root.Missing : root.Amount));
                if (tree.Complete && MaterialGuide.CanEdit(tree))
                    rows.Add(new(ModText.Get("RouteEdit", "材料路线 · 换配方或直接采集"), Link: GuideLink.Materials, Favorite: tree.Bookmark));
                if (tree.Complete && !tree.Ambiguous && root.Missing > 0 && tree.SelectedRecipe >= 0)
                {
                    string signature = BrowserContent.RecipeKey(Main.recipe[tree.SelectedRecipe]);
                    var action = GuideCrafting.Action(root.Item, root.Amount, signature, tree.Bookmark);
                    if (action != null) rows.Add(action);
                }
            }
            bool expanded = _expandedContent == tree.Bookmark.Content;
            var next = (expanded ? NextSteps(tree) : NextSteps(tree).Take(4)).ToList();
            rows.AddRange(next.Take(3));
            if (next.Count > 3)
                rows.Add(new(expanded ? ModText.Get("GoalLess", "收起步骤") : ModText.Get("GoalSeeAll", "展开全部步骤"),
                    Link: GuideLink.GoalSteps, Favorite: tree.Bookmark));
            if (expanded) rows.AddRange(next.Skip(3));
        }
        return rows;
    }
}
