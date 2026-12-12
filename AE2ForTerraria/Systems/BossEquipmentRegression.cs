using System;
using System.Collections.Generic;
using System.Linq;
using AE2ForTerraria.Core;
using AE2ForTerraria.Progression;
using Terraria;
using Terraria.ID;

namespace AE2ForTerraria.Systems;

internal static class BossEquipmentRegression
{
    internal static void Run(Action<bool, string> check)
    {
        BossPreparationEntry Boss(string id, bool? downed) =>
            new(id, id, 0, Array.Empty<int>(), downed, null, new(() => ""));
        var bosses = new BossPreparationCatalog(new()
        {
            Boss("skipped", false), Boss("opaque", null), Boss("target", true), Boss("peer", true), Boss("future", true)
        }, true);
        var tiers = new[] { "start", "skipped", "opaque", "target", "peer", "future" }
            .Select((id, i) => new ProgressionTier(i, id, id, "fixture") { ChecklistRank = i == 4 ? 3 : i }).ToArray();
        var plan = BossEquipment.GetPlan(tiers, bosses, bosses.Entries[2]);
        check(plan.Prefix == 0 && plan.Partial && plan.Current == 4
            && plan.Allowed.SequenceEqual(new[] {true, false, false, false, true, false}),
            "a skipped boss, unknown flag, selected boss and later boss stay closed; an already defeated equal-rank peer qualifies");
        (tiers[1].Index, tiers[4].Index) = (tiers[4].Index, tiers[1].Index);
        plan = BossEquipment.GetPlan(tiers, bosses, bosses.Entries[2]);
        check(plan.Prefix == 1 && plan.Allowed[1] && !plan.Allowed[3] && !plan.Allowed[4],
            "custom display order maps each real defeat flag to the same milestone and cannot unlock the chosen target");
        (tiers[1].Index, tiers[4].Index) = (tiers[4].Index, tiers[1].Index);

        check(new[] { ItemID.CopperCoin, ItemID.SilverCoin, ItemID.GoldCoin, ItemID.PlatinumCoin }
                .All(type => !BossEquipment.IsEquipment(ContentSamples.ItemsByType[type]))
            && BossEquipment.IsEquipment(ContentSamples.ItemsByType[ItemID.WoodenBow]),
            "registered coins are excluded from stage weapons while a real ranged weapon is retained");

        var original = Main.recipe;
        int originalCount = Recipe.numRecipes;
        try
        {
            Main.recipe = new[]
            {
                Recipe.Create(ItemID.WoodenSword).AddIngredient(ItemID.Wood),
                Recipe.Create(ItemID.WoodenSword).AddIngredient(ItemID.SoulofFright),
                Recipe.Create(ItemID.AvengerEmblem).AddIngredient(ItemID.Wood),
                Recipe.Create(ItemID.Excalibur).AddIngredient(ItemID.SoulofFright),
                Recipe.Create(ItemID.NightsEdge).AddIngredient(ItemID.SoulofFright).AddIngredient(ItemID.SoulofMight),
                Recipe.Create(ItemID.CopperPickaxe).AddIngredient(ItemID.Wood),
                Recipe.Create(ItemID.WoodenArrow).AddIngredient(ItemID.Wood)
            };
            Recipe.numRecipes = Main.recipe.Length;
            var index = new RecipeIndex();
            index.Build();
            var graph = new ProgressionGraph(index);
            graph.Tiers.AddRange(tiers);
            graph.AnchorItem(ItemKey.Crafted(ItemID.Wood), "start");
            graph.AnchorItem(ItemKey.Crafted(ItemID.SoulofFright), "target");
            graph.AnchorItem(ItemKey.Crafted(ItemID.SoulofMight), "peer");
            var cold = BossEquipment.Read(graph, index, bosses, "target", false, true);
            check(cold.StageKnown && cold.IsPreparing && cold.Entries.Count == 0,
                "first equipment read requests the shared progression index without a synchronous full scan");
            // A legacy caller can finish the very same calculation after a guide tick.
            graph.UpdateEquipmentIndex();
            graph.GetTierIndex(ItemKey.Crafted(ItemID.Wood));
            var gear = BossEquipment.Read(graph, index, bosses, "target", false, true);
            var accessories = BossEquipment.Read(graph, index, bosses, "target", true, true);
            check(!gear.IsPreparing && gear.Entries.Count == 1 && gear.Entries[0].ItemType == ItemID.WoodenSword
                && gear.Entries[0].RecipeIndices.SequenceEqual(new[] { 0 })
                && accessories.Entries.Count == 1 && accessories.Entries[0].ItemType == ItemID.AvengerEmblem,
                "real ingredient gates keep a target's own loot and alternate route out, and tools/ammo stay outside both gear lists");
            check(ReferenceEquals(gear, BossEquipment.Read(graph, index, bosses, "target", false, true))
                && BossEquipment.Read(graph, index, bosses, "target", false, false).Entries.Count == 0,
                "unchanged refreshes reuse the result and earlier-only equipment stays outside the latest-stage filter");
            var direct = new Dictionary<int, int> { [ItemID.SoulofMight] = 4 };
            check(BossEquipment.ProvenRecipeTier(graph, Main.recipe[4], 0, direct) == -1
                && BossEquipment.ProvenRecipeTier(graph, Recipe.Create(ItemID.Excalibur).AddIngredient(ItemID.SoulofMight), 0, direct) == 4,
                "an independently proven peer drop does not hide a second material from the unbeaten or selected boss");
            check(!BossEquipment.Read(graph, index, bosses, "missing", false, true).StageKnown,
                "an unidentifiable selected checkpoint never invents an equipment stage");
            graph.AnchorItem(ItemKey.Crafted(ItemID.Wood), "target");
            check(BossEquipment.Read(graph, index, bosses, "target", false, true).IsPreparing,
                "changed anchors immediately retire the published equipment snapshot");
            graph.UpdateEquipmentIndex();
            Main.recipe[0] = Recipe.Create(ItemID.WoodenBow).AddIngredient(ItemID.Wood);
            index.Build();
            graph.AnchorItem(ItemKey.Crafted(ItemID.Wood), "start");
            graph.ApplyOrder(new[] { "peer", "target" });
            graph.GetTierIndex(ItemKey.Crafted(ItemID.Wood));
            var updated = BossEquipment.Read(graph, index, bosses, "target", false, true);
            check(!updated.IsPreparing && updated.Entries.Any(e => e.ItemType == ItemID.WoodenBow)
                && !updated.Entries.Any(e => e.ItemType == ItemID.WoodenSword),
                "a recipe rebuild, changed anchor and custom reordering replace both partial work and old route IDs");
            CheckIntermediateRoutes(bosses, check);
        }
        finally { Main.recipe = original; Recipe.numRecipes = originalCount; }
    }

    private static void CheckIntermediateRoutes(BossPreparationCatalog bosses, Action<bool, string> check)
    {
        Main.recipe = new[]
        {
            Recipe.Create(ItemID.IronBroadsword).AddIngredient(ItemID.IronBar).AddIngredient(ItemID.Wood),
            Recipe.Create(ItemID.IronBar).AddIngredient(ItemID.SoulofMight),
            Recipe.Create(ItemID.SoulofMight).AddIngredient(ItemID.IronBar),
            Recipe.Create(ItemID.GoldBar).AddIngredient(ItemID.IronBar).AddIngredient(ItemID.SoulofFright),
            Recipe.Create(ItemID.SilverBar).AddIngredient(ItemID.IronBar).AddCondition(Condition.Hardmode),
            Recipe.Create(ItemID.CopperBar).AddIngredient(ItemID.IronBar).AddTile(TileID.MythrilAnvil),
            Recipe.Create(ItemID.LeadBar).AddIngredient(ItemID.IronBar),
            Recipe.Create(ItemID.TinBar).AddIngredient(ItemID.IronBar).AddIngredient(ItemID.TungstenBar),
            Recipe.Create(ItemID.TungstenBar).AddIngredient(ItemID.TinBar)
        };
        Recipe.numRecipes = Main.recipe.Length;
        var index = new RecipeIndex();
        index.Build();
        var graph = new ProgressionGraph(index);
        graph.Tiers.Add(new ProgressionTier(0, "start", "start", "fixture"));
        foreach (var boss in bosses.Entries)
            graph.Tiers.Add(new ProgressionTier(graph.Tiers.Count, boss.Id, boss.Id, "fixture")
                { ChecklistRank = boss.Id == "peer" ? 3 : graph.Tiers.Count });
        var plan = BossEquipment.GetPlan(graph.Tiers, bosses, bosses.Entries[2]);
        graph.AnchorItem(ItemKey.Crafted(ItemID.Wood), "start");
        graph.AnchorItem(ItemKey.Crafted(ItemID.SoulofMight), "peer");
        graph.AnchorItem(ItemKey.Crafted(ItemID.SoulofFright), "target");
        graph.AnchorItem(ItemKey.Crafted(ItemID.LeadBar), "skipped");
        graph.GetTierIndex(ItemKey.Crafted(ItemID.Wood));
        var materials = new Dictionary<int, int> { [ItemID.SoulofMight] = 4 };
        using var work = BossEquipment.ExtendMaterials(graph, index, plan, materials).GetEnumerator();
        check(work.MoveNext() && materials.Count == 1,
            "material propagation can yield before traversing even the first downstream recipe");
        int steps = 1;
        while (steps < 32 && work.MoveNext()) steps++;
        check(steps < 32 && materials.GetValueOrDefault(ItemID.IronBar) == 4
            && materials.GetValueOrDefault(ItemID.IronBroadsword) == 4
            && BossEquipment.ProvenRecipeTier(graph, Main.recipe[0], plan.Prefix, materials) == 4,
            "a proven peer drop unlocks intermediate bars and equipment across a gap without looping on the reverse recipe");
        check(materials.Count == 3,
            "a target ingredient, condition, late station, skipped explicit gate and unseeded cycle all stay closed");
    }
}
