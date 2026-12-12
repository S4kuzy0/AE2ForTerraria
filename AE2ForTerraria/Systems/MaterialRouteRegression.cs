using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AE2ForTerraria.Content.Tiles;
using AE2ForTerraria.Core;
using AE2ForTerraria.UI;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace AE2ForTerraria.Systems;

internal static class MaterialRouteRegression
{
    internal static void Run(Action<bool, string> check)
    {
        using var world = new RegressionWorld();
        var original = Main.recipe;
        int count = Recipe.numRecipes;
        var root = Recipe.Create(ItemID.WoodenBow).AddIngredient(ItemID.Torch, 2);
        var wood = Recipe.Create(ItemID.Torch, 3).AddIngredient(ItemID.Wood, 2);
        var gel = Recipe.Create(ItemID.Torch, 3).AddIngredient(ItemID.Gel, 2);
        var material = BrowserContent.Name(ItemID.Torch);
        var folder = Path.Combine(Main.SavePath, "AE2-Validation", "routes-" + Guid.NewGuid().ToString("N"));
        using var preferences = BrowserPreferences.Isolate(folder);
        void Set(params Recipe[] recipes)
        {
            Main.recipe = recipes; Recipe.numRecipes = recipes.Length; StorageSystem.Recipes.Build();
        }
        BookmarkTree Tree(BrowserBookmark entry, RecipeTreeStock stock = null)
        {
            var tree = new BookmarkTree(entry, stock ?? new(new Dictionary<int, long>()));
            for (int i = 0; i < 1000 && !tree.Complete; i++) tree.Advance(16);
            if (!tree.Complete) throw new InvalidOperationException("Material tree did not finish");
            return tree;
        }
        try
        {
            Set(root, wood, gel);
            check(BrowserFavorites.Toggle(ItemID.WoodenBow, recipeIndex: 0) && BrowserFavorites.Toggle(ItemID.Torch, recipeIndex: 1),
                "two independent legacy goals are saved in an isolated preference directory");
            BrowserFavorites.Reset();
            var favorite = BrowserFavorites.Entries[0];
            var pool = new RecipeTreeStock(new Dictionary<int, long> { [ItemID.Gel] = 2 });
            var auto = Tree(favorite, pool);
            var surplus = Tree(BrowserFavorites.Entries[1], pool);
            check(auto.Nodes.Count == 2 && auto.Nodes[1].RecipeIndex == 2 && auto.MaterialsReady
                && surplus.Nodes.Single().Missing == 0,
                "stock-aware preview chooses the supplied second route and shares its one surplus torch only once");
            check(Tree(BrowserFavorites.Entries[1], pool).Nodes[0].Missing == 1,
                "the same surplus cannot cover a third goal");
            var label = MaterialGuide.Rows(auto).Single(r => r.Link == GuideLink.MaterialChoice);
            var options = MaterialGuide.Rows(auto, label.Material);
            check(label.Material == material && options.Count(r => r.Link == GuideLink.ChooseMaterial) == 4
                && options.Count(r => r.Satisfied == true) == 1,
                "the material editor offers automatic, collect-only and both actual alternate recipes");
            string woodKey = BrowserContent.RecipeKey(wood);
            check(BrowserFavorites.ChangeMaterial(favorite, material, woodKey)
                && !BrowserFavorites.ChangeMaterial(favorite, material, ""),
                "changing one intermediate invalidates stale clicks from the old view");
            BrowserFavorites.Reset(); Set(root, gel, wood);
            favorite = BrowserFavorites.Entries[0];
            var selected = Tree(favorite, new(new Dictionary<int, long> { [ItemID.Gel] = 100 }));
            check(selected.Nodes[1].RecipeIndex == 2 && BrowserFavorites.Entries[1].Materials == null
                && GuideGoals.TryNeeds(new[] { selected }, out var lines)
                && lines.SequenceEqual(new MaterialNeed[] { new(ItemID.Wood, -1, 2) }),
                "recipe identities survive reordering, override stocked alternatives and change exactly one checklist");
            ExerciseCraft(check, world, selected, root, wood);

            check(BrowserFavorites.ChangeMaterial(favorite, material, ""), "direct pickup can replace a forced route");
            BrowserFavorites.Reset();
            favorite = BrowserFavorites.Entries[0];
            var direct = Tree(favorite);
            check(GuideGoals.TryNeeds(new[] { direct }, out var missing)
                && missing.SequenceEqual(new MaterialNeed[] { new(ItemID.Torch, -1, 2) })
                && direct.Routes.Choices[ItemID.Torch] == null && direct.Nodes.Last().Leaf,
                "direct choice persists and collects the intermediate itself without expanding a recipe");
            check(BrowserFavorites.ChangeMaterial(favorite, material, null) && BrowserFavorites.Entries[0].Materials == null,
                "automatic selection removes an override without deleting a goal");
            check(BrowserFavorites.ChangeMaterial(BrowserFavorites.Entries[0], material, woodKey),
                "the original route can be selected again");
            Set(root, gel);
            var removed = Tree(BrowserFavorites.Entries[0]);
            check(!removed.Routes.Valid && !GuideGoals.TryNeeds(new[] { removed }, out _)
                && MaterialGuide.Rows(removed).Any(r => r.Link == GuideLink.ChooseMaterial && r.Material == material && r.Recipe == null),
                "a removed override cannot collect substitute ingredients and has a one-click recovery");
            Set(root, wood, Recipe.Create(ItemID.Torch, 3).AddIngredient(ItemID.Wood, 2));
            check(!Tree(BrowserFavorites.Entries[0]).Routes.Valid, "two indistinguishable signatures cannot resolve a manual recipe");
            var cyclic = Recipe.Create(ItemID.Torch).AddIngredient(ItemID.WoodenBow);
            Set(root, cyclic, gel);
            var normal = favorite with { Materials = null };
            var recovered = Tree(normal);
            check(recovered.Nodes[1].RecipeIndex == 2 && recovered.Nodes.Last().Item == ItemID.Gel && !recovered.Ambiguous,
                "a fixed root can recover from an inner conversion cycle through a different intermediate recipe");
            var cycle = Tree(normal with { Materials = new[] { new MaterialChoice(material, BrowserContent.RecipeKey(cyclic)) } });
            check(cycle.Ambiguous && cycle.Nodes.Any(n => n.Cycle) && !GuideGoals.TryNeeds(new[] { cycle }, out _),
                "two forced cyclic routes cannot be silently changed into an active collection request");
            check(BrowserFavorites.Remove(favorite.Content) && BrowserFavorites.TrackDrop(ItemID.WoodenBow)
                && !BrowserFavorites.TrackDrop(ItemID.WoodenBow), "tracking a drop twice cannot toggle it off");
            BrowserFavorites.Reset();
            var drop = Tree(BrowserFavorites.Entries.Single(e => e.Content == favorite.Content));
            check(drop.SelectedRecipe == -1 && drop.Nodes.Single().Leaf && GuideGoals.TryNeeds(new[] { drop }, out var drops)
                && drops.Single().Item == ItemID.WoodenBow,
                "a drop-only favorite survives reload and never expands a later crafting recipe");

            var group = RecipeGroup.recipeGroups.First(pair => pair.Value.ValidItems.Contains(ItemID.Wood) && pair.Value.ValidItems.Count > 1);
            var grouped = Recipe.Create(ItemID.WoodenBow).AddIngredient(ItemID.Wood, 5);
            grouped.acceptedGroups.Add(group.Key); Set(grouped);
            int alternative = group.Value.ValidItems.First(t => t != ItemID.Wood);
            var split = new RecipeTreeStock(new Dictionary<int, long> { [ItemID.Wood] = 1, [alternative] = 2 });
            var groupedGoal = new BrowserBookmark(favorite.Content);
            var a = Tree(groupedGoal, split); var b = Tree(groupedGoal, split);
            check(GuideGoals.TryNeeds(new[] {a, b}, out var needs) && needs.Single() == new MaterialNeed(ItemID.Wood, group.Key, 7),
                "two group recipes share inventory and submit one alternative-aware quantity");
            var goals = new GuideGoals();
            goals.Trees.AddRange(new[] {a, b});
            var member = new GuideRow("", alternative, Link: GuideLink.ChooseAlternative, Group: group.Key);
            goals.ChooseAlternative(member);
            check(goals.OrderLines(out var chosen) && chosen.Single() == new MaterialNeed(alternative, -1, 7),
                "a selected group member narrows only the pickup order to its concrete type");
            goals.ChooseAlternative(member with { Item = 0 });
            check(goals.OrderLines(out var reset) && reset.Single() == needs.Single(),
                "returning to any member preserves the original shared quantity");
        }
        finally
        {
            Main.recipe = original; Recipe.numRecipes = count; StorageSystem.Recipes.Build();
        }
    }

    private static void ExerciseCraft(Action<bool, string> check, RegressionWorld world,
        BookmarkTree tree, Recipe root, Recipe wood)
    {
        var terminal = world.Place(new MECraftingTerminalEntity(), ModContent.TileType<MECraftingTerminalTile>(), 40, 40);
        var unit = world.Place(new MEStorageUnitEntity(), ModContent.TileType<MEStorageUnitTile>(), 41, 40);
        const string owner = "Material regression";
        NetworkRegistry.TryClaim(MENetwork.CanonicalAnchor(MENetwork.Collect(40, 40)), owner);
        var logs = ItemKey.Crafted(ItemID.Wood);
        var slime = ItemKey.Crafted(ItemID.Gel);
        var torch = ItemKey.Crafted(ItemID.Torch);
        var bow = ItemKey.Crafted(ItemID.WoodenBow);
        unit.Ledger.Insert(slime, 10);
        bool Submit(long target, Dictionary<int, Recipe> routes) => TerminalCraftingExecutor.SubmitGoal(terminal.Position,
            new CraftingGoal(root, target, routes), owner, out _, out _);
        var source = new TerminalCraftingAvailability();
        var filter = new BossGearCraftability();
        var candidates = new[] { new Progression.BossEquipmentEntry(bow.Type, "fixture", new[] { 0 }) };
        bool CanMake()
        {
            source.Refresh(terminal, terminal.Position, unit.Ledger.Entries, NetworkRegistry.LevelManage);
            for (int i = 0; i < 30; i++)
            {
                filter.Advance(source, candidates, "saved", true);
                if (filter.PendingCount == 0) break;
            }
            return filter.ReadyCount == 1;
        }
        check(!CanMake(), "craftable-only gear honors an unstocked manual route even when another route has stock");
        int version = unit.Ledger.Version;
        check(!Submit(1, tree.Routes.Choices) && unit.Ledger.Version == version && terminal.Jobs.Count == 0,
            "missing manual-route ingredients cannot spend a different stocked route or leave a fallback job");
        unit.Ledger.Insert(logs, 5);
        check(CanMake(), "the saved recipe returns to the ready list once its own materials arrive");
        var direct = new Dictionary<int, Recipe> { [ItemID.Torch] = null };
        check(!Submit(1, direct) && unit.Ledger.GetAmount(logs) == 5 && unit.Ledger.GetAmount(slime) == 10,
            "collect-only instructions block recursive synthesis even when every recipe is stocked");
        check(Submit(1, tree.Routes.Choices) && unit.Ledger.GetAmount(bow) == 1 && unit.Ledger.GetAmount(torch) == 1
            && unit.Ledger.GetAmount(logs) == 3 && unit.Ledger.GetAmount(slime) == 10,
            "committed work spends the forced second recipe with its exact inputs and output surplus");
        unit.Ledger.Insert(torch, 1);
        check(Submit(2, direct) && unit.Ledger.GetAmount(bow) == 2 && unit.Ledger.GetAmount(torch) == 0
            && unit.Ledger.GetAmount(logs) == 3 && unit.Ledger.GetAmount(slime) == 10,
            "stocked collect-only intermediates remain usable as ingredients");
        using var packet = new MemoryStream();
        using var writer = new BinaryWriter(packet, System.Text.Encoding.UTF8, true);
        using var reader = new BinaryReader(packet, System.Text.Encoding.UTF8, true);
        var choices = new Dictionary<int, Recipe> { [ItemID.Torch] = wood, [ItemID.StoneBlock] = null };
        MENet.WriteRoutes(writer, choices);
        packet.Position = 0;
        check(MENet.TryReadRoutes(reader, bow.Type, out var decoded) && packet.Position == packet.Length
            && ReferenceEquals(decoded[ItemID.Torch], wood) && decoded[ItemID.StoneBlock] == null,
            "routed goal wire format distinguishes exact recipes from a direct requirement");
        packet.Position = 0;
        check(!MENet.TryReadRoutes(reader, torch.Type, out _), "an intermediate instruction cannot replace the chosen root");
        packet.Position = 0; writer.Write((byte)(MaterialRoutes.MaxChoices + 1)); packet.Position = 0;
        check(!MENet.TryReadRoutes(reader, bow.Type, out _), "routed packets have a strict choice count bound");
    }
}
