using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using AE2ForTerraria.Core;
using AE2ForTerraria.UI;
using AE2ForTerraria.Progression;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace AE2ForTerraria.Systems;

/// <summary>Explicit menu regression evidence; never runs during ordinary play.</summary>
internal static class AcquisitionAudit
{
    private static object Rows(System.Collections.Generic.IEnumerable<GuideRow> rows) =>
        rows.Select(r => new { r.Text, r.Item, r.Npc, link = r.Link.ToString(), r.Satisfied, r.Heading, r.Quantity }).ToArray();

    // Exercise the actual equipment screen's data source with a synthetic, contiguous
    // sequence of victories. No NPC flags are read or altered on the player's behalf.
    private static object[] GearExamples(ProgressionGraph graph, Action<bool, string> check)
    {
        var result = new System.Collections.Generic.List<object>();
        if (!ModLoader.TryGetMod("CalamityMod", out var mod) || !ModLoader.HasMod("BossChecklist"))
            return result.ToArray();
        var order = graph.DefaultOrder;
        if (order.Count == 0 || order.Where((tier, index) => tier.Index != index).Any()) return result.ToArray();

        int Boss(string name) => mod.TryFind<ModNPC>(name, out var npc)
            ? ProgressionSources.BossTier(graph, npc.Type) : -1;
        int Item(string name) => mod.TryFind<ModItem>(name, out var item) ? item.Type : 0;
        int moon = ProgressionSources.BossTier(graph, NPCID.MoonLordCore);
        int providence = Boss("Providence"), yharon = Boss("Yharon");
        foreach (int stage in new[] { 0, moon, providence, yharon }.Distinct())
        {
            if (stage < 0 || stage + 1 >= order.Count) continue;
            var target = order[stage + 1];
            var catalog = new BossPreparationCatalog(order.Skip(1).Select(t =>
                new BossPreparationEntry(t.Id, t.DisplayName, t.NpcIds.FirstOrDefault(), Array.Empty<int>(),
                    t.Index <= stage, true, new(() => ""))).ToList(), true);
            int[] Read(bool accessory, bool earlier)
            {
                var screen = BossEquipment.Read(graph, StorageSystem.Recipes, catalog, target.Id, accessory, earlier);
                check(screen.StageKnown && !screen.IsPreparing && screen.Entries.All(e => e.RecipeIndices.Count > 0
                    && e.RecipeIndices.All(index => Main.recipe[index]?.createItem.type == e.ItemType)),
                    $"equipment picker lists loaded recipes at {stage}, accessories={accessory}, earlier={earlier}");
                return screen.Entries.Select(e => e.ItemType).ToArray();
            }
            var weapons = Read(false, false);
            var accessories = Read(true, false);
            var allWeapons = Read(false, true);
            var allAccessories = Read(true, true);
            check(!weapons.Except(allWeapons).Any() && !accessories.Except(allAccessories).Any(),
                "new gear is a subset of all available equipment for simulated stage " + stage);
            result.Add(new { stage, target = target.Index, weapons, accessories, allWeapons, allAccessories });
            if (mod.Version != new Version(2, 2, 4)) continue;
            if (stage == moon)
                check(accessories.Contains(Item("DaawnlightSpiritOrigin"))
                    && !allAccessories.Contains(Item("BadgeofBravery")) && !allWeapons.Contains(Item("Biofusillade")),
                    "Moon Lord allows the first Exodium accessory without leaking Providence gear");
            if (stage == providence)
                check(weapons.Contains(Item("Biofusillade")) && accessories.Contains(Item("BadgeofBravery"))
                    && !allWeapons.Contains(ItemID.Zenith),
                    "defeating Providence adds both Uelibloom gear classes while Zenith still needs Auric Bars");
            if (stage == yharon)
                check(weapons.Contains(ItemID.Zenith), "the loaded Zenith recipe appears in the post-Yharon picker");
        }
        return result.ToArray();
    }

    internal static void Export(Action<bool, string> check)
    {
        var graph=StorageSystem.Progression;
        if(graph==null) return;
        var items=ContentSamples.ItemsByType.Values.Where(item=>!item.IsAir).Select(item=>new
        {
            type=item.type, id=item.ModItem?.FullName ?? "Terraria/"+ItemID.Search.GetName(item.type),
            name=item.Name, tier=graph.GetTierIndex(ItemKey.Crafted(item.type)),
            equipment=BossEquipment.IsEquipment(item) ? (item.accessory ? "accessory" : "weapon") : "",
            reason=graph.GetExplanation(item.type),
            sources=StorageSystem.Acquisition.GetSources(ItemKey.Crafted(item.type)).Take(3).ToArray()
        }).ToArray();
        var equipmentRoutes = graph.RequestEquipmentRoutes()?.Select(r => new { item=r.ItemType, tier=r.Tier,
            accessory=r.Accessory, recipe=r.RecipeIndex }).ToArray();
        var gear = GearExamples(graph, check);
        var captures=ContentSamples.NpcsByNetId.Values.Where(n=>n.catchItem>0).Select(n=>new
        { npc=n.type,name=NPCID.Search.GetName(n.type),item=n.catchItem,critter=NPCID.Sets.CountsAsCritter[n.type] }).ToArray();
        var drops=Enumerable.Range(1,NPCLoader.NPCCount-1).Concat(ContentSamples.NpcsByNetId.Keys.Where(id=>id<0))
            .SelectMany(npc=>GameDataIndex.GetNpcDropRecords(npc).Select(drop=>new
        { npc, item=drop.ItemType, conditions=drop.Conditions.Select(c=>c.GetType().FullName).ToArray() })).ToArray();
        var shops=NPCShopDatabase.AllShops.OfType<NPCShop>().Select(shop=>new
        { npc=shop.NpcType, entries=shop.Entries.Where(entry=>!entry.Disabled).Select(entry=>new
            { item=entry.Item.type, conditions=entry.Conditions.Select(c=>c.Description.Key).ToArray() }).ToArray() }).ToArray();
        var tiers=graph.Tiers.Select(t=>new { index=t.Index,id=t.Id,name=t.DisplayName,npcs=t.NpcIds }).ToArray();
        var recipes=Main.recipe.Take(Recipe.numRecipes).Where(r=>r!=null && !r.Disabled && !r.createItem.IsAir).Select(r=>new
        { output=r.createItem.type, ingredients=r.requiredItem.Where(i=>!i.IsAir).Select(i=>i.type).ToArray(),
            tiles=r.requiredTile.Where(t=>t>=0).ToArray(), conditions=r.Conditions.Select(c=>c.Description.Key).ToArray(),
            decraftDisabled=r.DecraftDisabled, decraftConditions=r.DecraftConditions.Select(c=>c.Description.Key).ToArray(),
            customShimmer=r.customShimmerResults?.Select(i=>i.type).ToArray() }).ToArray();
        var containers=ContentSamples.ItemsByType.Keys.SelectMany(type=>GameDataIndex.GetContainerDrops(type).Select(drop=>new
        { input=type,output=drop.ItemType,conditions=drop.Conditions.Select(c=>c.GetType().FullName).ToArray() })).ToArray();
        // Compare actionable rows across languages and window sizes without opening a character.
        // Keep favourites, personal inventory, recipe signatures and other player data out of this file.
        var samples = new System.Collections.Generic.List<int> { ItemID.Squirrel, ItemID.FrogLeg,
            ItemID.BugNet, ItemID.WoodenSword, ItemID.WorkBench, ItemID.Torch, ItemID.NightsEdge };
        if (ModLoader.TryGetMod("CalamityMod", out var calamity))
            foreach (string name in new[] { "MysteriousCircuitry", "DubiousPlating", "DraedonPowerCell", "UelibloomOre", "ExodiumCluster" })
                if (calamity.TryFind<ModItem>(name, out var material)) samples.Add(material.Type);
        var guide = samples.Select(type =>
        {
            long amount = type == ItemID.Torch ? 20 : 1;
            var summary = WikiGuidance.SourcePage(type, amount, false);
            var full = WikiGuidance.SourcePage(type, amount, true);
            var first = summary.FirstOrDefault(r => r.Link == GuideLink.Recipe);
            var check = first == null ? Array.Empty<GuideRow>()
                : WikiGuidance.RecipeHelp(type, first.Recipe, first.Quantity).ToArray();
            var alternates = check.FirstOrDefault(row => row.Link == GuideLink.Substitutes);
            var members = alternates == null ? Array.Empty<GuideRow>()
                : WikiGuidance.Substitutes(alternates.Group, alternates.Item, alternates.Quantity).ToArray();
            return new { type, name = ItemID.Search.GetName(type), summary = Rows(summary), full = Rows(full),
                check = Rows(check), members = Rows(members) };
        }).ToArray();
        string directory=Path.Combine(Main.SavePath,"AE2-Validation"); Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory,"acquisition-audit.json"),JsonSerializer.Serialize(new
        { version=AE2ForTerraria.Instance.Version.ToString(),items,drops,shops,tiers,recipes,containers,captures,guide,equipmentRoutes,gear }));
        AE2ForTerraria.Instance.Logger.Info("AE2 ACQUISITION AUDIT: exported "+items.Length+" item stages without world/player I/O");
    }
}
