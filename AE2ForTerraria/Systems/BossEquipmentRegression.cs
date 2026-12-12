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
            var cold = BossEquipment.Read(graph, bosses, "target", false, true);
            check(cold.StageKnown && cold.IsPreparing && cold.Entries.Count == 0,
                "first equipment read requests the shared progression index without a synchronous full scan");
            // A legacy caller can finish the very same calculation after a guide tick.
            graph.UpdateEquipmentIndex();
            graph.GetTierIndex(ItemKey.Crafted(ItemID.Wood));
            var gear = BossEquipment.Read(graph, bosses, "target", false, true);
            var accessories = BossEquipment.Read(graph, bosses, "target", true, true);
            check(!gear.IsPreparing && gear.Entries.Count == 1 && gear.Entries[0].ItemType == ItemID.WoodenSword
                && gear.Entries[0].RecipeIndices.SequenceEqual(new[] { 0 })
                && accessories.Entries.Count == 1 && accessories.Entries[0].ItemType == ItemID.AvengerEmblem,
                "real ingredient gates keep a target's own loot and alternate route out, and tools/ammo stay outside both gear lists");
            check(ReferenceEquals(gear, BossEquipment.Read(graph, bosses, "target", false, true))
                && BossEquipment.Read(graph, bosses, "target", false, false).Entries.Count == 0,
                "unchanged refreshes reuse the result and earlier-only equipment stays outside the latest-stage filter");
            var direct = new Dictionary<int, int> { [ItemID.SoulofMight] = 4 };
            check(BossEquipment.ProvenRecipeTier(graph, Main.recipe[4], 0, direct) == -1
                && BossEquipment.ProvenRecipeTier(graph, Recipe.Create(ItemID.Excalibur).AddIngredient(ItemID.SoulofMight), 0, direct) == 4,
                "an independently proven peer drop does not hide a second material from the unbeaten or selected boss");
            check(!BossEquipment.Read(graph, bosses, "missing", false, true).StageKnown,
                "an unidentifiable selected checkpoint never invents an equipment stage");
            graph.AnchorItem(ItemKey.Crafted(ItemID.Wood), "target");
            check(BossEquipment.Read(graph, bosses, "target", false, true).IsPreparing,
                "changed anchors immediately retire the published equipment snapshot");
            graph.UpdateEquipmentIndex();
            Main.recipe[0] = Recipe.Create(ItemID.WoodenBow).AddIngredient(ItemID.Wood);
            index.Build();
            graph.AnchorItem(ItemKey.Crafted(ItemID.Wood), "start");
            graph.ApplyOrder(new[] { "peer", "target" });
            graph.GetTierIndex(ItemKey.Crafted(ItemID.Wood));
            var updated = BossEquipment.Read(graph, bosses, "target", false, true);
            check(!updated.IsPreparing && updated.Entries.Any(e => e.ItemType == ItemID.WoodenBow)
                && !updated.Entries.Any(e => e.ItemType == ItemID.WoodenSword),
                "a recipe rebuild, changed anchor and custom reordering replace both partial work and old route IDs");
        }
        finally { Main.recipe = original; Recipe.numRecipes = originalCount; }
    }
}
