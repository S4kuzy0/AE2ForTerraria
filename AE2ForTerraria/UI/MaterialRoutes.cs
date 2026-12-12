using System;
using System.Collections.Generic;
using System.Linq;
using AE2ForTerraria.Core;
using AE2ForTerraria.Systems;
using Terraria;

namespace AE2ForTerraria.UI;

/// <summary>Resolve stable choices for one favorite against the current recipe array.</summary>
internal sealed class MaterialRoutes
{
    internal const int MaxChoices = 64;
    internal static readonly MaterialRoutes Automatic = new(null);
    internal readonly Dictionary<int, Recipe> Choices = new();
    internal readonly List<MaterialChoice> Unavailable = new();
    internal bool Valid => Unavailable.Count == 0;

    internal MaterialRoutes(BrowserBookmark bookmark)
    {
        if (bookmark?.Materials == null) return;
        foreach (var choice in bookmark.Materials)
        {
            if (!BrowserContent.Resolve(choice.Content, out int type, out bool npc) || npc
                || choice.Content == bookmark.Content || !WikiGuidance.Loaded(type))
            { Unavailable.Add(choice); continue; }
            var recipe = choice.Recipe.Length == 0 ? null : BrowserContent.ExactRecipe(type, choice.Recipe);
            if (choice.Recipe.Length > 0 && recipe == null || !Choices.TryAdd(type, recipe)) Unavailable.Add(choice);
        }
    }

    // The stock preview must not spend anything while comparing alternatives. Prefer
    // a route that has every direct ingredient, then the highest covered fraction.
    internal static int[] Order(IReadOnlyList<int> indices, int preferred, long missing, RecipeTreeStock stock)
    {
        if (indices.Count < 2) return indices.ToArray();
        if (stock == null || preferred >= 0) return indices.OrderBy(i => i != preferred).ToArray();
        return indices.OrderByDescending(i => stock.Coverage(Main.recipe[i], missing)).ToArray();
    }

    internal static int GroupFor(Recipe recipe, int ingredient)
    {
        foreach (int id in recipe.acceptedGroups)
            if (RecipeGroup.recipeGroups.TryGetValue(id, out var group) && group.ValidItems.Contains(ingredient)) return id;
        return -1;
    }

    internal static bool HasOptions(int type) => StorageSystem.Recipes.GetRecipesFor(ItemKey.Crafted(type)).Count > 0;
}
