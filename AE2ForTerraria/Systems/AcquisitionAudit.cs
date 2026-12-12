using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using AE2ForTerraria.Core;
using AE2ForTerraria.UI;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace AE2ForTerraria.Systems;

/// <summary>Explicit menu regression evidence; never runs during ordinary play.</summary>
internal static class AcquisitionAudit
{
    private static object Rows(System.Collections.Generic.IEnumerable<GuideRow> rows) =>
        rows.Select(r => new { r.Text, r.Item, r.Npc, link = r.Link.ToString(), r.Satisfied, r.Heading, r.Quantity }).ToArray();

    internal static void Export()
    {
        var graph=StorageSystem.Progression;
        if(graph==null) return;
        var items=ContentSamples.ItemsByType.Values.Where(item=>!item.IsAir).Select(item=>new
        {
            type=item.type, id=item.ModItem?.FullName ?? "Terraria/"+ItemID.Search.GetName(item.type),
            name=item.Name, tier=graph.GetTierIndex(ItemKey.Crafted(item.type)),
            reason=graph.GetExplanation(item.type),
            sources=StorageSystem.Acquisition.GetSources(ItemKey.Crafted(item.type)).Take(3).ToArray()
        }).ToArray();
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
        var guide = new[] { ItemID.Squirrel, ItemID.FrogLeg, ItemID.BugNet, ItemID.WoodenSword,
            ItemID.WorkBench, ItemID.Torch, ItemID.NightsEdge }.Select(type =>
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
        { version=AE2ForTerraria.Instance.Version.ToString(),items,drops,shops,tiers,recipes,containers,captures,guide }));
        AE2ForTerraria.Instance.Logger.Info("AE2 ACQUISITION AUDIT: exported "+items.Length+" item stages without world/player I/O");
    }
}
