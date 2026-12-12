using System.Reflection;
using System.Runtime.CompilerServices;
using AE2ForTerraria.Systems;
using Terraria;
using Terraria.ModLoader;

namespace AE2ForTerraria.Core;

/// <summary>Do not silently bypass callbacks whose effects cannot be represented by a storage transaction.</summary>
public static class RecipeExecutionPolicy
{
    private static readonly PropertyInfo CraftHook=typeof(Recipe).GetProperty("OnCraftHooks",BindingFlags.Instance|BindingFlags.NonPublic);
    private static readonly PropertyInfo ConsumeHook=typeof(Recipe).GetProperty("ConsumeIngredientHooks",BindingFlags.Instance|BindingFlags.NonPublic);
    private enum Restriction { None, Unsupported, RecipeHook, ItemHook }
    private sealed record Result(Restriction Kind);
    private static readonly ConditionalWeakTable<Recipe,Result> Cache=new();
    public static string BlockReason(Recipe recipe) => Cache.GetValue(recipe, Inspect).Kind switch
    {
        Restriction.Unsupported => ModText.Get("PlanApi", "当前 tML 的合成接口无法核验"),
        Restriction.RecipeHook => ModText.Get("PlanSpecial", "此配方含特殊合成或消耗规则，请手动制作"),
        Restriction.ItemHook => ModText.Get("PlanCreation", "此物品有特殊创建规则，请手动制作"),
        _ => null
    };
    private static Result Inspect(Recipe recipe)
    {
        if (CraftHook==null || ConsumeHook==null) return new(Restriction.Unsupported);
        if (CraftHook.GetValue(recipe)!=null || ConsumeHook.GetValue(recipe)!=null)
            return new(Restriction.RecipeHook);
        if (recipe.createItem.ModItem is ModItem item
            && item.GetType().GetMethod(nameof(ModItem.OnCreated))?.DeclaringType!=typeof(ModItem))
            return new(Restriction.ItemHook);
        return new(Restriction.None);
    }
}
