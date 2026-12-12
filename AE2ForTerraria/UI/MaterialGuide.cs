using System;
using System.Collections.Generic;
using System.Linq;
using AE2ForTerraria.Core;
using AE2ForTerraria.Systems;
using Terraria;

namespace AE2ForTerraria.UI;

/// <summary>One choice per intermediate item per favorite. A change never alters another favorite.</summary>
internal static class MaterialGuide
{
    internal static bool CanEdit(BookmarkTree tree) => tree.Bookmark.Materials?.Length > 0
        || tree.Nodes.Any(node => node.Parent >= 0 && node.GroupId < 0 && MaterialRoutes.HasOptions(node.Item));

    internal static List<GuideRow> Rows(BookmarkTree tree, string material = null)
    {
        var rows = new List<GuideRow>();
        if (tree == null || tree.Nodes.Count == 0 || tree.Nodes[0].Item <= 0)
            return new() { new(ModText.Get("RouteMissingGoal", "目标已移除或未加载。")) };
        if (!tree.Complete) return new() { new(ModText.Get("GoalWorking", "正在核对清单…")) };
        if (material != null) return Choices(tree, material);

        var bookmark = tree.Bookmark;
        int root = tree.Nodes[0].Item;
        rows.Add(new(Lang.GetItemNameValue(root), root, Heading: true));
        foreach (var invalid in tree.Routes.Unavailable)
            rows.Add(new(ModText.Format("RouteResetMissing", "原路线已失效 · 点此恢复自动选择 · {0}", invalid.Content),
                Link: GuideLink.ChooseMaterial, Recipe: null, Satisfied: false, Favorite: bookmark, Material: invalid.Content));
        var invalidKeys = tree.Routes.Unavailable.Select(choice => choice.Content).ToHashSet();
        var types = tree.Nodes.Where(node => node.Parent >= 0 && node.GroupId < 0 && !node.Overflow
                && MaterialRoutes.HasOptions(node.Item)).Select(n => n.Item)
            .Concat(tree.Routes.Choices.Keys).Distinct();
        foreach (int type in types)
        {
            string id = BrowserContent.Name(type);
            if (invalidKeys.Contains(id)) continue;
            var node = tree.Nodes.FirstOrDefault(n => n.Item == type && n.GroupId < 0);
            bool custom = tree.Routes.Choices.TryGetValue(type, out var chosen);
            string mode = !custom ? ModText.Get("RouteAuto", "自动")
                : chosen == null ? ModText.Get("RouteGather", "直接采集") : ModText.Get("RouteFixed", "指定配方");
            var active = chosen ?? (node?.RecipeIndex >= 0 ? Main.recipe[node.RecipeIndex] : null);
            string preview = active == null ? "" : " · " + Ingredients(active);
            rows.Add(new($"{Lang.GetItemNameValue(type)} · {mode}{preview}", type, Link: GuideLink.MaterialChoice,
                Favorite: bookmark, Material: id));
        }
        if (rows.Count == 1) rows.Add(new(ModText.Get("RouteNoOptions", "没有需要更换路线的中间材料。")));
        return rows;
    }

    private static List<GuideRow> Choices(BookmarkTree tree, string material)
    {
        if (!BrowserContent.Resolve(material, out int type, out bool npc) || npc || !WikiGuidance.Loaded(type))
            return new() { new(ModText.Get("RouteMissingGoal", "目标已移除或未加载。")) };
        var favorite = tree.Bookmark;
        var current = favorite.Materials?.FirstOrDefault(m => m.Content == material)?.Recipe;
        var rows = new List<GuideRow> { new(Lang.GetItemNameValue(type), type, Heading: true) };
        GuideRow Option(string label, string key) => new(label, Link: GuideLink.ChooseMaterial, Recipe: key,
            Satisfied: key == current ? true : null, Favorite: favorite, Material: material);
        rows.Add(Option(ModText.Get("RouteSmart", "自动 · 优先使用已有材料"), null));
        rows.Add(Option(ModText.Get("RouteGatherOnly", "直接采集 · 不合成这件材料"), ""));
        var indices = StorageSystem.Recipes.GetRecipesFor(ItemKey.Crafted(type));
        var routes = indices.Select(i => Main.recipe[i]).Where(r => !r.Disabled).GroupBy(BrowserContent.RecipeKey);
        foreach (var route in routes)
        {
            var recipe = route.First();
            string description = Ingredients(recipe, 4);
            if (recipe.createItem.stack > 1) description += ModText.Format("RouteBatch", " · 产出 {0}", recipe.createItem.stack);
            var stations = RecipeStation.GetRequiredStations(recipe).Where(tile => tile >= 0)
                .Select(RecipeStation.DescribeStation);
            string station = string.Join(" + ", stations);
            if (station.Length > 0) description += " · " + station;
            if (route.Skip(1).Any())
                rows.Add(new(description + ModText.Get("RouteUnclear", " · 无法区分同名路线"), Satisfied: false));
            else rows.Add(Option(description, route.Key));
        }
        return rows;
    }

    internal static string Ingredients(Recipe recipe, int limit = 2)
    {
        var items = recipe.requiredItem.Where(i => !i.IsAir).Take(limit + 1).ToArray();
        string Part(Item item)
        {
            int group = MaterialRoutes.GroupFor(recipe, item.type);
            return (group >= 0 ? RecipeGroup.recipeGroups[group].GetText() : item.Name) + " ×" + item.stack;
        }
        return items.Length == 0 ? ModText.Get("GearRecipe", "查看配方")
            : string.Join(" + ", items.Take(limit).Select(Part)) + (items.Length > limit ? " …" : "");
    }
}
