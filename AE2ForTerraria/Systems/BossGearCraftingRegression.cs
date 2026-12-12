using System;
using System.Collections.Generic;
using System.Linq;
using AE2ForTerraria.Content.Tiles;
using AE2ForTerraria.Core;
using AE2ForTerraria.Progression;
using AE2ForTerraria.UI;
using Terraria;
using Terraria.ID;

namespace AE2ForTerraria.Systems;

internal static class BossGearCraftingRegression
{
    internal static void Run(MECraftingTerminalEntity terminal, Action<bool, string> check)
    {
        using var prefs = BrowserPreferences.Isolate(System.IO.Path.Combine(Main.SavePath, "AE2-Validation",
            "gear-plans-" + Guid.NewGuid().ToString("N")));
        var previous = Main.recipe;
        int previousCount = Recipe.numRecipes;
        try
        {
            const int firstLink = ItemID.ConfettiGun;
            const int chainLength = 30;
            var recipes = new List<Recipe>
            {
                Recipe.Create(ItemID.WoodenSword).AddIngredient(ItemID.Wood),
                Recipe.Create(ItemID.WoodenSword).AddIngredient(ItemID.Gel),
                Recipe.Create(ItemID.WoodenBow).AddIngredient(ItemID.Gel),
                Recipe.Create(ItemID.IronBroadsword).AddIngredient(firstLink)
            };
            // Optimistically reachable, but the complete chain exceeds the planner's depth budget.
            for (int step = 0; step < chainLength; step++)
            {
                int input = step + 1 == chainLength ? ItemID.Gel : firstLink + step + 1;
                recipes.Add(Recipe.Create(firstLink + step).AddIngredient(input));
            }
            Main.recipe = recipes.ToArray();
            Recipe.numRecipes = Main.recipe.Length;
            StorageSystem.Recipes.Build();
            var stock = new Dictionary<ItemKey, long> { [ItemKey.Crafted(ItemID.Gel)] = 2 };
            var source = new TerminalCraftingAvailability();
            void Refresh(int level) => source.Refresh(terminal, terminal.Position, stock, level);
            Refresh(NetworkRegistry.LevelManage);
            var gear = new BossGearCraftability();
            BossEquipmentEntry Sword(int route) => new(ItemID.WoodenSword, "stage", new[] {route});
            var bow = new BossEquipmentEntry(ItemID.WoodenBow, "stage", new[] {2});
            void Finish(BossEquipmentEntry[] entries)
            {
                for (int pass = 0; pass < 100; pass++)
                {
                    gear.Advance(source, entries, "stage", true);
                    if (gear.PendingCount == 0) break;
                }
            }

            var many = Enumerable.Range(0, 10000).Select(i => new BossEquipmentEntry(100000 + i, "stage", Array.Empty<int>())).ToArray();
            gear.Advance(source, many, "stage", true);
            check(gear.Available && gear.PendingCount >= 9996 && gear.ReadyCount == 0,
                "gear filter reports a 10000-candidate scan as pending after at most four plans in one update");

            var reported = new DropRecord(bow.ItemType, NPCID.QueenBee, 0, .5f, 1, 1,
                Array.Empty<Terraria.GameContent.ItemDropRules.IItemDropRuleCondition>());
            var dropOnly = bow with { RecipeIndices = Array.Empty<int>(), Loot = new(NPCID.QueenBee, 0, 1, reported) };
            Finish(new[] { dropOnly });
            check(gear.PendingCount == 0 && gear.ReadyCount == 0 && gear.Get(bow.ItemType).State == GearCraftState.Blocked,
                "a proven drop with a stocked out-of-stage recipe never enters the craftable list");
            var initial = new[] {Sword(1), bow};
            Finish(initial);
            check(gear.PendingCount == 0 && gear.ReadyCount == 2 && gear.LimitedCount == 0
                && gear.ReadyPage(1, 1).SingleOrDefault()?.ItemType == ItemID.WoodenBow,
                "gear ready count and page slice contain only the two verified routes in stage order");
            var reversed = new[] {bow, Sword(1)};
            Finish(reversed);
            check(gear.ReadyPage(0, 1).SingleOrDefault()?.ItemType == ItemID.WoodenBow,
                "reordering an otherwise identical stage updates the displayed ready-page order");
            var woodOnly = new[] {Sword(0)};
            Finish(woodOnly);
            check(gear.PendingCount == 0 && gear.ReadyCount == 0 && gear.LimitedCount == 0
                && gear.Get(ItemID.WoodenSword).State == GearCraftState.Blocked,
                "completed empty gear results are distinguished from scanning and planner limits");
            var gelOnly = new[] {Sword(1)};
            Finish(gelOnly);
            check(gear.ReadyCount == 1 && gear.Get(ItemID.WoodenSword).RecipeIndex == 1,
                "replacing the recipe of the same candidate ID invalidates its previous result");
            var deep = new[] {new BossEquipmentEntry(ItemID.IronBroadsword, "stage", new[] {3})};
            Finish(deep);
            check(gear.PendingCount == 0 && gear.ReadyCount == 0 && gear.LimitedCount == 1
                && gear.Get(ItemID.IronBroadsword).State == GearCraftState.Limited,
                "a completed scan counts unresolved planning limits separately from uncraftable equipment");
            Refresh(NetworkRegistry.LevelReadOnly);
            Finish(gelOnly);
            check(!gear.Available && gear.ReadyCount == 0 && gear.Get(ItemID.WoodenSword).State == GearCraftState.NoTerminal,
                "a read-only terminal produces an unknown equipment state and clears any ready results");
        }
        finally
        {
            Main.recipe = previous;
            Recipe.numRecipes = previousCount;
            StorageSystem.Recipes.Build();
        }
    }
}
