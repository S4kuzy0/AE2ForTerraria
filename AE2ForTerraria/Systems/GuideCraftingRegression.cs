using System;
using System.IO;
using AE2ForTerraria.Content.Tiles;
using AE2ForTerraria.Core;
using AE2ForTerraria.UI;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace AE2ForTerraria.Systems;

internal static class GuideCraftingRegression
{
    internal static void Run(Action<bool, string> check)
    {
        var original = Main.recipe;
        int originalCount = Recipe.numRecipes;
        var wood = ItemKey.Crafted(ItemID.Wood);
        var gel = ItemKey.Crafted(ItemID.Gel);
        var torch = ItemKey.Crafted(ItemID.Torch);
        using var world = new RegressionWorld();
        try
        {
            var woodRecipe = Recipe.Create(ItemID.Torch, 3).AddIngredient(ItemID.Wood);
            var gelRecipe = Recipe.Create(ItemID.Torch, 3).AddIngredient(ItemID.Gel);
            Main.recipe = new[] {woodRecipe, gelRecipe};
            Recipe.numRecipes = Main.recipe.Length;
            StorageSystem.Recipes.Build();
            var terminal = world.Place(new MECraftingTerminalEntity(), ModContent.TileType<MECraftingTerminalTile>(), 30, 30);
            var unit = world.Place(new MEStorageUnitEntity(), ModContent.TileType<MEStorageUnitTile>(), 31, 30);
            unit.Ledger.MaxBytes = long.MaxValue;
            unit.Ledger.MaxTypes = long.MaxValue;
            const string owner = "Goal regression";
            var anchor = MENetwork.CanonicalAnchor(MENetwork.Collect(30, 30));
            NetworkRegistry.TryClaim(anchor, owner);
            unit.Ledger.Insert(wood, 20); unit.Ledger.Insert(gel, 2); unit.Ledger.Insert(torch, 1);
            bool Submit(long target, string player, out long ordered) => TerminalCraftingExecutor.SubmitGoal(
                terminal.Position, new CraftingGoal(gelRecipe, target), player, out _, out ordered);

            check(Submit(3, owner, out long placed) && placed == 2 && unit.Ledger.GetAmount(torch) == 4
                && unit.Ledger.GetAmount(gel) == 1 && unit.Ledger.GetAmount(wood) == 20 && terminal.Jobs.Count == 0,
                "guide goal uses the selected second recipe, subtracts existing stock and keeps batch surplus");
            int version = unit.Ledger.Version;
            check(Submit(3, owner, out placed) && placed == 0 && version == unit.Ledger.Version,
                "repeating an already covered goal does not craft another batch");
            check(!Submit(12, owner, out placed) && placed == 0 && version == unit.Ledger.Version && terminal.Jobs.Count == 0,
                "an unsatisfied selected recipe neither substitutes a cheaper route nor executes a partial batch or leaves a job");
            terminal.Enqueue(torch, 8, owner);
            check(CraftingGoal.MissingAfterOrders(torch.Type, 1, new[] { terminal }) == 0,
                "a pending network order covers a single equipment target independently of remaining materials");
            check(Submit(12, owner, out placed) && placed == 0 && terminal.Jobs.Count == 1 && version == unit.Ledger.Version,
                "an existing inbound order covers the outstanding goal quantity without duplication");
            terminal.OutputToInventory = true;
            check(CraftingGoal.MissingAfterOrders(torch.Type, 1, new[] { terminal }) == 1,
                "personal deliveries do not claim a network equipment target");
            check(Submit(5, owner, out placed) && placed == 1 && unit.Ledger.GetAmount(torch) == 7
                && unit.Ledger.GetAmount(gel) == 0 && terminal.Jobs.Count == 1,
                "a goal tops up network stock even when ordinary named jobs deliver to the player");
            terminal.ClearQueue(); unit.Ledger.Insert(gel, 5);
            NetworkRegistry.SetLevel(anchor, "Reader", NetworkRegistry.LevelReadOnly);
            version = unit.Ledger.Version;
            check(!Submit(8, "Reader", out _) && version == unit.Ledger.Version && terminal.Jobs.Count == 0,
                "read-only access cannot consume materials through a guide goal");
            var secondSignature = BrowserContent.RecipeKey(gelRecipe);
            check(ReferenceEquals(BrowserContent.ExactRecipe(torch.Type, secondSignature), gelRecipe)
                && BrowserContent.ExactRecipe(torch.Type, new string('0', 64)) == null,
                "missing or changed recipe signatures cannot select a replacement recipe");

            var stock = new System.Collections.Generic.Dictionary<ItemKey, long> { [wood] = 10 };
            var shared = new CraftabilityCache();
            var gear = new CraftabilityCache(shared, (_, r) => ReferenceEquals(r, gelRecipe));
            bool condition = true;
            void GearContext()
            {
                shared.SetContext(StorageSystem.Planner, stock, owner, _ => condition);
                gear.SetContext(StorageSystem.Planner, stock, owner, _ => condition);
                gear.Preload(new[] {torch.Type});
            }
            GearContext();
            check(gear.Checked(torch.Type, out _, out _) == null, "unchecked gear is not marked ready by optimistic reachability");
            gear.Advance(4, 1000);
            check(gear.Checked(torch.Type, out _, out _) == false,
                "gear ignores a fully stocked but out-of-stage recipe for the same output");
            stock[gel] = 1; GearContext(); gear.Advance(4, 1000);
            check(gear.Checked(torch.Type, out int matched, out _) == true && matched == 1,
                "gear returns the exact available in-stage recipe index, even when another recipe appears first");
            condition = false; gear.Advance(4, 1000);
            check(gear.Checked(torch.Type, out _, out _) == false,
                "a changed required condition removes gear from the craftable-only results");
            BossGearCraftingRegression.Run(terminal, check);

            // Exercise the request decoder in the isolated world, using the same
            // unmodified payload for both deliveries, as the normal order regression does.
            int who = Main.myPlayer;
            var previous = Main.player[who];
            try
            {
                Main.player[who] = new Player {name = owner, active = true, whoAmI = who};
                using var payload = new MemoryStream();
                using var writer = new BinaryWriter(payload, System.Text.Encoding.UTF8, true);
                writer.Write(torch.Type); writer.Write(10L); writer.Write(Convert.FromHexString(secondSignature));
                using var reader = new BinaryReader(payload);
                for (int i = 0; i < 2; i++)
                {
                    payload.Position = 0;
                    MENet.ReceiveGoal(terminal.Position, reader, who);
                    check(payload.Position == payload.Length, "goal request consumes its fixed-length recipe signature");
                }
                check(unit.Ledger.GetAmount(torch) == 10 && unit.Ledger.GetAmount(gel) == 4 && terminal.Jobs.Count == 0,
                    "two identical decoded requests use the authoritative goal once");
            }
            finally { Main.player[who] = previous; }
        }
        finally
        {
            Main.recipe = original; Recipe.numRecipes = originalCount; StorageSystem.Recipes.Build();
        }
    }
}
