using AE2ForTerraria.Systems;
using Terraria;

namespace AE2ForTerraria.UI;

/// <summary>Shared collection action for a summon item or a stage-eligible equipment recipe.</summary>
internal static class BossGearGoals
{
    internal static GuideRow Row(int type, string signature) => BrowserFavorites.Contains(type)
        ? new(ModText.Get("BossPrepOpenGoal", "已加入目标 · 查看采集清单"), type, Link: GuideLink.Goals)
        : new(ModText.Get("BossPrepAddGoal", "加入采集目标"), type, Link: GuideLink.AddBossGoal, Recipe: signature);

    internal static void Add(GuideRow row)
    {
        // A stale click must never toggle an existing goal off or replace its quantity.
        if (row.Link != GuideLink.AddBossGoal || !WikiGuidance.Loaded(row.Item)
            || BrowserFavorites.Contains(row.Item) || string.IsNullOrEmpty(row.Recipe)) return;

        int index = BrowserContent.ResolveRecipe(row.Item, row.Recipe);
        if (index < 0 || index >= Recipe.numRecipes) return;
        var recipe = Main.recipe[index];
        // ResolveRecipe can fall back to the first route if the displayed recipe disappeared.
        if (recipe is { Disabled: false } && recipe.createItem.type == row.Item && BrowserContent.RecipeKey(recipe) == row.Recipe)
            BrowserFavorites.Toggle(row.Item, recipeIndex: index);
    }
}
