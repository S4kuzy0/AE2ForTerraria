using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AE2ForTerraria.Core;
using AE2ForTerraria.Progression;
using AE2ForTerraria.UI;
using Terraria;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;

namespace AE2ForTerraria.Systems;

internal static class BossLootRegression
{
    internal static void Run(Action<bool, string> check)
    {
        bool Fits(int width, bool weapons)
        {
            var layout = GearToolbar.Layout(width, 8, weapons);
            var cells = new[] { layout.Search, layout.Role, layout.Drops, layout.Previous, layout.Counter, layout.Next }
                .Where(c => c.Width > 0).ToArray();
            return layout.Search.Width >= 100 && layout.Search.Left == 8 && layout.Next.Right == width - 8
                && cells.Length == (weapons ? 6 : 5) && cells.All(c => c.Bottom <= 90 && c.Width >= 26)
                && cells.Skip(1).Select((cell, i) => cell.Left - cells[i].Right).All(gap => gap >= 4);
        }
        check(Enumerable.Range(360, 601).All(width => Fits(width, true) && Fits(width, false))
            && BossGearGuide.Capacity(204) == 6 && BossGearGuide.Capacity(144) == 4
            && Enumerable.Range(144, 600).All(height => 32 + BossGearGuide.Capacity(height) * 28 <= height),
            "weapon and accessory toolbars from 360 to 960 px keep all controls separate and complete equipment rows fit");
        int fraction = 0;
        check(BossGearGuide.WheelPages(-40, false, ref fraction) == 0
            && BossGearGuide.WheelPages(-80, false, ref fraction) == 1
            && BossGearGuide.WheelPages(240, true, ref fraction) == -10 && fraction == 0,
            "touchpad fractions and accelerated wheel notches retain their sign and page count");
        check(BossGearGuide.WheelPages(-100, false, ref fraction) == 0
            && BossGearGuide.WheelPages(60, false, ref fraction) == 0
            && BossGearGuide.WheelPages(60, false, ref fraction) == -1 && fraction == 0,
            "reversing the wheel drops a stale partial gesture");
        check(BossGearGuide.TurnPage(2, 123, 123) == 122 && BossGearGuide.TurnPage(122, 123, -123) == 0
            && BossGearGuide.TurnPage(122, 123, int.MaxValue) == 122
            && BossGearGuide.TurnPage(5, 1, 5) == 0 && BossGearGuide.TurnPage(0, 0, -1) == 0,
            "first, last and filtered gear pages clamp even for very large wheel movements");

        DropRecord Report(params IItemDropRuleCondition[] conditions) => new(ItemID.WoodenBow, NPCID.QueenBee, 0, .25f, 1, 1, conditions);
        check(BossEquipment.MatchesWorld(Report(new Conditions.NotExpert()), false, false)
            && !BossEquipment.MatchesWorld(Report(new Conditions.NotExpert()), true, false)
            && BossEquipment.MatchesWorld(Report(new Conditions.IsExpert(), new Conditions.NotMasterMode()), true, false)
            && !BossEquipment.MatchesWorld(Report(new Conditions.IsMasterMode()), true, false)
            && BossEquipment.MatchesWorld(Report(new Conditions.IsMasterMode()), true, true),
            "normal, expert and master equipment rules use the active difficulty");
        check(!BossEquipment.MatchesWorld(Report() with { Probability = null }, false, false)
            && !BossEquipment.MatchesWorld(Report() with { Probability = 0 }, false, false)
            && !BossEquipment.MatchesWorld(Report(new Conditions.IsPreHardmode()), false, false),
            "unproven conditions and unknown or zero rates cannot offer gear");
        var classicDrop = Report(new Conditions.NotExpert());
        var advanced = Report(new Conditions.IsExpert());
        var reports = new[] { advanced, classicDrop };
        check(WikiGuidance.SuggestedDrop(reports, 0, false, false) == classicDrop
            && WikiGuidance.SuggestedDrop(reports, 0, true, true) == advanced
            && WikiGuidance.SuggestedDrop(new[] { advanced }, 0, false, false) == null,
            "the compact guide only shows drop rates for a compatible difficulty");
        check(classicDrop.BriefConditions().Contains(ModText.Get("DropClassic", "普通模式"))
            && advanced.ConditionDescriptions().Single() == ModText.Get("DropExpert", "专家或大师模式"),
            "drop details use localized difficulty labels instead of internal condition names");
        var expected = Report() with { NpcType = NPCID.KingSlime };
        check(WikiGuidance.SuggestedDrop(new[] { classicDrop, expected }, expected.NpcType, false, false) == expected
            && WikiGuidance.SuggestedDrop(new[] { classicDrop, expected with { Probability = 0 } }, expected.NpcType, false, false) == classicDrop,
            "the compact guide prefers an audited NPC over an unrelated or zero-rate drop");

        GameDataIndex.EnsureBuilt();
        var originals = Main.recipe;
        int oldCount = Recipe.numRecipes;
        using var prefs = BrowserPreferences.Isolate(Path.Combine(Main.SavePath, "AE2-Validation", "loot-" + Guid.NewGuid().ToString("N")));
        try
        {
            int[] npcs = { NPCID.KingSlime, NPCID.EyeofCthulhu, NPCID.QueenBee, NPCID.SkeletronHead, NPCID.WallofFlesh, NPCID.DukeFishron };
            var entries = npcs.Select(id => new BossPreparationEntry(id.ToString(), Lang.GetNPCNameValue(id), id,
                Array.Empty<int>(), true, true, new(() => ""))).ToList();
            var bosses = new BossPreparationCatalog(entries, true);
            var index = new RecipeIndex();
            var graph = new ProgressionGraph(index);
            graph.Tiers.Add(new(0, "start", "Start", "fixture"));
            foreach (var entry in entries)
                graph.Tiers.Add(new ProgressionTier(graph.Tiers.Count, entry.Id, entry.Name, "fixture") { NpcIds = new() { entry.NpcType } });
            var target = entries[^2];
            var plan = BossEquipment.GetPlan(graph.Tiers, bosses, target);
            var normal = BossEquipment.EquipmentDrops(graph, plan, bosses, false, false);
            var expert = BossEquipment.EquipmentDrops(graph, plan, bosses, true, false);
            AE2ForTerraria.Instance.Logger.Info($"AE2 STAGE LOOT: normal={normal.Count} direct; expert={expert.Count}, bags={expert.Values.Count(e => e.Bag != 0)}");
            check(normal.Values.Any(s => s.Npc == NPCID.QueenBee) && normal.Values.All(s => s.Bag == 0)
                && expert.Values.Any(s => s.Bag > 0 && GameDataIndex.GetContainerDrops(s.Bag).Contains(s.Drop)),
                "loaded NPC loot tables expose direct equipment in normal mode and verifiable treasure bag gear in expert mode");
            check(normal.Values.Concat(expert.Values).All(s => s.Npc != target.NpcType && s.Npc != npcs[^1]
                && BossEquipment.IsEquipment(ContentSamples.ItemsByType[s.Drop.ItemType])),
                "selected and future bosses cannot contribute weapons or accessories even if their flags are set");
            var limited = new BossPreparationCatalog(entries.Select((b, i) => i switch
            {
                0 => b with { Defeated = null }, 1 => b with { Defeated = false }, 2 => b with { Available = false }, _ => b
            }).ToList(), true);
            var subset = BossEquipment.EquipmentDrops(graph, BossEquipment.GetPlan(graph.Tiers, limited, target), limited, false, false);
            check(subset.Values.All(s => s.Npc == NPCID.SkeletronHead),
                "skipped, unavailable and unknown encounters cannot donate drop-only equipment");

            var loot = Main.expertMode ? expert : normal;
            int alsoCrafted = loot.Keys.First(t => !ContentSamples.ItemsByType[t].accessory);
            Main.recipe = new[] { Recipe.Create(alsoCrafted).AddIngredient(ItemID.Wood) };
            Recipe.numRecipes = Main.recipe.Length; index.Build();
            graph.AnchorItem(ItemKey.Crafted(ItemID.Wood), "start");
            graph.GetTierIndex(ItemKey.Crafted(ItemID.Wood));
            BossEquipmentResult Read(bool accessories, bool drops) =>
                BossEquipment.Read(graph, index, bosses, target.Id, accessories, true, drops);
            var recipes = Read(false, false);
            var weapons = Read(false, true);
            var accessories = Read(true, true);
            check(recipes.Entries.Count == 1 && recipes.Entries[0].Loot == null && ReferenceEquals(recipes, Read(false, false))
                && weapons.Entries.Single(e => e.ItemType == alsoCrafted) is { Loot: not null, RecipeIndices.Count: 1 },
                "drop filter retains the recipe-only cache and merges both sources of a single weapon");
            check(weapons.Entries.Any(e => e.RecipeIndices.Count == 0) && weapons.Entries.All(e => !ContentSamples.ItemsByType[e.ItemType].accessory)
                && accessories.Entries.Count > 0 && accessories.Entries.All(e => ContentSamples.ItemsByType[e.ItemType].accessory),
                "weapons and accessories have independent drop categories");
            var guide = new BossGearGuide();
            var view = new BossGearView(target.Id, Drops: true);
            var onlyDrop = weapons.Entries.First(e => e.RecipeIndices.Count == 0);
            guide.Load(weapons, target.Name, view, onlyDrop.ItemType);
            var detail = guide.Item(onlyDrop.ItemType, false);
            check(detail.Any(r => r.Link == GuideLink.Npc && r.Npc == onlyDrop.Loot.Npc)
                && detail.Any(r => r.Link == GuideLink.TrackDrop) && detail.All(r => r.Link is not (GuideLink.CraftGoal or GuideLink.Recipe)),
                "drop details link directly to the defeated NPC and can track the item without suggesting crafting");
            guide.Load(weapons, target.Name, view, 0);
            check(guide.List(view).Count(r => r.Link == GuideLink.GearItem) <= view.PageSize
                && guide.List(view with { ReadyOnly = true }).All(r => r.Link != GuideLink.GearItem),
                "the compact gear list keeps its page limit and never labels unverified loot as craftable");
        }
        finally { Main.recipe = originals; Recipe.numRecipes = oldCount; }
    }
}
