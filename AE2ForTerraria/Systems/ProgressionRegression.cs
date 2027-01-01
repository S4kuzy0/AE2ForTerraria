using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AE2ForTerraria.Core;
using AE2ForTerraria.Progression;
using Terraria;
using Terraria.ID;

namespace AE2ForTerraria.Systems;

internal static class ProgressionRegression
{
    internal static void Run(Action<bool,string> check)
    {
        CheckOldOnesArmyGates(check);
        CheckInferredCheckpointIdentity(check);
        CheckLunarOrderFixture(check);
        CheckStandaloneEventGateFixture(check);
        CheckNaturalEclipseFixture(check);
        if(Terraria.ModLoader.ModLoader.HasMod("BossChecklist"))
        {
            var stages=new List<ProgressionTier>();
            check(new BossChecklistProvider().TryBuild(stages) && stages.Count>10 && stages.Exists(t=>t.NpcIds.Contains(NPCID.MoonLordCore))
                && stages.Exists(t=>t.IsDowned!=null),"actual BossChecklist API supplies the standard vanilla and mod timeline with live defeat callbacks");
        }
        GameDataIndex.EnsureBuilt();
        AcquisitionAudit.Export(check);
        var live = StorageSystem.Progression;
        if (live != null) AdaptiveProgressionRegressionChecks.LogLoadedConditions(live);
        if(live != null)
        {
            var sourceAnchors = new Dictionary<ItemKey,int>(); ProgressionSources.Anchor(live,sourceAnchors);
            AE2ForTerraria.Instance.Logger.Info("AE2 PROGRESSION SOURCES: built=" + GameDataIndex.Built
                + "; dungeonSpirit=" + string.Join(";",GameDataIndex.GetNpcDropRecords(NPCID.DungeonSpirit).Select(d=>d.ItemType+":"+string.Join(",",d.Conditions.Select(c=>c.GetType().FullName))))
                + "; ectoplasm=" + sourceAnchors.GetValueOrDefault(ItemKey.Crafted(ItemID.Ectoplasm),-1)
                + "; plantera=" + ProgressionSources.BossTier(live,NPCID.Plantera));
            AE2ForTerraria.Instance.Logger.Info("AE2 EARLIEST SOURCE: LifeCrystal=" + live.GetTierIndex(ItemKey.Crafted(ItemID.LifeCrystal))
                + "; source=" + live.GetExplanation(ItemID.LifeCrystal));
            AE2ForTerraria.Instance.Logger.Info("AE2 EARLIEST FISHING: FrogLeg=" + live.GetTierIndex(ItemKey.Crafted(ItemID.FrogLeg))
                + "; source=" + live.GetExplanation(ItemID.FrogLeg));
            check(live.GetTierIndex(ItemKey.Crafted(ItemID.FrogLeg))==0 && live.GetExplanation(ItemID.FrogLeg).Contains(ModText.Get("FishAny", "钓鱼：任意有效水域，无 Boss 门槛")),
                "frog leg uses its direct pre-boss fishing source instead of a later Blood Moon drop or crafting route");
            check(live.Tiers.Count(t=>t.NpcIds.Contains(NPCID.TorchGod)) == 1,
                "Torch God has one canonical checkpoint rather than a translated duplicate inferred stage");
            if (live.ActiveProviderName is "inferred" or "vanilla")
            {
                check(live.Tiers.Single(t=>t.NpcIds.Contains(NPCID.TorchGod)).Id == "inf_Terraria/TorchGod",
                    "standalone Torch God preserves the stable checkpoint ID and a real NPC anchor");
                check(live.Tiers.Count(t=>t.NpcIds.Contains(NPCID.HallowBoss)) == 1
                    && live.Tiers.Any(t=>t.Id=="empress" && t.NpcIds.Contains(NPCID.HallowBoss)),
                    "standalone Empress of Light retains one canonical HallowBoss checkpoint");
                check(live.Tiers.Count(t=>t.NpcIds.Contains(NPCID.Spazmatism)) == 1
                    && live.Tiers.Any(t=>t.Id=="mech" && t.NpcIds.Contains(NPCID.Retinazer) && t.NpcIds.Contains(NPCID.Spazmatism)),
                    "standalone mechanical checkpoint owns both Twins NPCs");
                var inferred=live.DefaultOrder.Where(t=>t.Source=="inferred").ToArray();
                check(inferred.Length>0 && inferred.All(t=>t.NpcIds.Count==1)
                    && inferred.Select(t=>t.NpcIds[0]).Distinct().Count()==inferred.Length
                    && inferred.Select(t=>t.Id).Distinct().Count()==inferred.Length,
                    "standalone inferred checkpoints have unique stable IDs and complete NPC identities");
                var baseOrder=new List<ProgressionTier>();
                new VanillaCheckpointProvider().TryBuild(baseOrder);
                var baseIds=baseOrder.Select(t=>t.Id).ToHashSet();
                check(live.DefaultOrder.Where(t=>baseIds.Contains(t.Id)).Select(t=>t.Id).SequenceEqual(baseOrder.Select(t=>t.Id))
                    && live.DefaultOrder[0].NpcIds.Count==0,
                    "standalone preserves existing vanilla baseline order and legitimate NPC-free start stage");
                CheckStandaloneLunarChain(check,live);
            }
            foreach (int item in new[] { ItemID.Squirrel, ItemID.Bunny, ItemID.Bird, ItemID.Frog, ItemID.Worm, ItemID.GoldWorm, ItemID.FairyCritterPink, ItemID.TreeNymphButterfly, ItemID.PurpleEmperorButterfly })
                check(live.GetTierIndex(ItemKey.Crafted(item)) == 0, "capturable native critter has a pre-boss Bug Net route: " + item);
            check(live.GetTierIndex(ItemKey.Crafted(ItemID.TruffleWorm)) == ProgressionSources.BossTier(live,NPCID.WallofFlesh),
                "Truffle Worm capture remains hardmode instead of treating every critter as pre-boss");
            var lacewings = ProgressionWorldSources.Routes(live)
                .Where(r => r.Output == ItemID.EmpressButterfly && r.Inputs.Contains(ItemID.BugNet)).ToList();
            check(lacewings.Count > 0 && lacewings.All(r => r.Gate == ProgressionSources.BossTier(live, NPCID.Plantera)),
                "native Prismatic Lacewing capture keeps Plantera gate without overriding earlier loaded-mod sources");
            check(live.GetTierIndex(ItemKey.Crafted(ItemID.AshWood))==0 && live.GetTierIndex(ItemKey.Crafted(ItemID.SpicyPepper))==0,
                "natural ash trees and shaken peppers unlock their early ash-wood recipes");
            if(Terraria.ModLoader.ModLoader.TryGetMod("FargowiltasSouls", out var souls) && souls.TryFind<Terraria.ModLoader.ModItem>("WoodEnchant", out var wood))
                check(live.GetTierIndex(ItemKey.Crafted(wood.Type)) == 0 && live.GetExplanation(ItemID.Squirrel).Contains(ModText.Get("WorldNet", "捕虫网捕捉：")),
                    "real Wood Enchantment inherits natural Squirrel capture instead of Trojan Squirrel boss loot");
            CheckFishing(check, live, sourceAnchors);
            CheckAuditGaps(check,live);
            CheckOtherSources(check,live);
            CheckContinuedAudit(check,live);
            check(sourceAnchors.GetValueOrDefault(ItemKey.Crafted(ItemID.LifeCrystal),-1)==0,
                "natural life crystals have a world-generation source before every boss independently of crafting recipes");
            check(sourceAnchors.TryGetValue(ItemKey.Crafted(ItemID.Ectoplasm),out int ectoplasm)
                && ectoplasm == ProgressionSources.BossTier(live,NPCID.Plantera),
                "actual dungeon-spirit drop records anchor ectoplasm to the Plantera world change");
            check(sourceAnchors.GetValueOrDefault(ItemKey.Crafted(ItemID.SoulofNight),-1)==ProgressionSources.BossTier(live,NPCID.WallofFlesh)
                && sourceAnchors.GetValueOrDefault(ItemKey.Crafted(ItemID.SoulofLight),-1)==ProgressionSources.BossTier(live,NPCID.WallofFlesh),
                "actual global soul drop conditions unlock light and night souls only after the Wall of Flesh");
            var routes = ProgressionSources.MiningRoutes(live);
            check(routes.Exists(r=>r.Item==ItemID.CobaltOre && r.Gate==ProgressionSources.BossTier(live,NPCID.WallofFlesh))
                && routes.Exists(r=>r.Item==ItemID.ChlorophyteOre && r.Pick==200),
                "actual ore routes retain both world-generation and mining-power requirements");
            if(Terraria.ModLoader.ModLoader.HasMod("CalamityMod"))
                check(routes.Single(r=>r.Item==ItemID.MythrilOre).Gate>=0,
                    "loaded Calamity ore-rework configuration is readable without mutating its settings");
        }
        if(live != null)
        {
            check(live.GetTierIndex(ItemKey.Crafted(ItemID.LifeCrystal))==0 && live.GetExplanation(ItemID.LifeCrystal).Contains(ModText.Get("WorldHarvest", "世界自然生成 / 采集")),
                "real life-crystal sorting chooses natural world generation over its later crafting or boss-drop alternatives");
            check(live.GetTierIndex(ItemKey.Crafted(ItemID.MagicMirror))==0 && live.GetExplanation(ItemID.MagicMirror).Contains(ModText.Get("WorldChest", "世界生成的地表、地下或生物群系宝箱")),
                "real early chest loot is ranked by exploration instead of a later crafting route");
        }
        var recipes=Main.recipe; int count=Recipe.numRecipes;
        try
        {
            ProgressionGraph Graph(params Recipe[] values)
            {
                Main.recipe=values;Recipe.numRecipes=values.Length;
                var index=new RecipeIndex();index.Build();var graph=new ProgressionGraph(index);
                graph.Tiers.Add(new(0,"start","开局","fixture"));
                var eye=new ProgressionTier(1,"bc_fixture_eye","克苏鲁之眼","fixture");eye.NpcIds.Add(NPCID.EyeofCthulhu);graph.Tiers.Add(eye);
                var wall=new ProgressionTier(2,"bc_fixture_wall","血肉墙","fixture");wall.NpcIds.Add(NPCID.WallofFlesh);graph.Tiers.Add(wall);
                graph.AnchorItem(ItemKey.Crafted(ItemID.Wood),"start");
                graph.AnchorItem(ItemKey.Crafted(ItemID.StoneBlock),"start");
                graph.AnchorItem(ItemKey.Crafted(ItemID.Ruby),"bc_fixture_eye");
                return graph;
            }
            var graph=Graph(Recipe.Create(ItemID.Torch).AddIngredient(ItemID.Ruby).AddIngredient(ItemID.Wood));
            check(graph.GetTierIndex(ItemKey.Crafted(ItemID.Torch))==1,"crafted progression inherits a material's explicit boss unlock");
            graph=Graph(Recipe.Create(ItemID.Torch).AddIngredient(ItemID.Ruby),Recipe.Create(ItemID.Torch).AddIngredient(ItemID.StoneBlock));
            check(graph.GetTierIndex(ItemKey.Crafted(ItemID.Torch))==0,"multiple recipes choose the earliest obtainable progression route");
            graph=Graph(Recipe.Create(ItemID.Torch).AddIngredient(ItemID.FrogLeg),Recipe.Create(ItemID.Torch).AddIngredient(ItemID.Ruby));
            graph.AnchorItem(ItemKey.Crafted(ItemID.FrogLeg),"start");
            check(graph.GetTierIndex(ItemKey.Crafted(ItemID.Torch))==0,
                "an early fishing material lowers dependent recipe stages instead of being only a tooltip correction");
            graph=Graph(Recipe.Create(ItemID.Emerald).AddIngredient(ItemID.Sapphire),Recipe.Create(ItemID.Emerald).AddIngredient(ItemID.Wood),
                Recipe.Create(ItemID.Sapphire).AddIngredient(ItemID.Emerald),Recipe.Create(ItemID.Sapphire).AddIngredient(ItemID.Ruby));
            check(graph.GetTierIndex(ItemKey.Crafted(ItemID.Emerald))==0 && graph.GetTierIndex(ItemKey.Crafted(ItemID.Sapphire))==0,
                "cyclic alternative recipes converge to the earliest source independently of query order");
            graph=Graph(Recipe.Create(ItemID.Torch).AddIngredient(ItemID.Wood).AddCondition(Condition.Hardmode));
            check(graph.GetTierIndex(ItemKey.Crafted(ItemID.Torch))==2,"permanent recipe environment gates participate in boss progression");
            graph=Graph(Recipe.Create(ItemID.Torch).AddIngredient(ItemID.Wood).AddTile(TileID.MythrilAnvil));
            graph.AnchorItem(ItemKey.Crafted(ItemID.MythrilAnvil),"bc_fixture_wall");
            ((Dictionary<int,List<int>>)typeof(ProgressionGraph).GetField("_stationItems",BindingFlags.Instance|BindingFlags.NonPublic)!
                .GetValue(graph))[TileID.MythrilAnvil]=new(){ItemID.MythrilAnvil};
            check(graph.GetTierIndex(ItemKey.Crafted(ItemID.Torch))==2,"a later workstation prevents an early-material recipe from sorting before its unlock");
            graph=Graph(Recipe.Create(ItemID.Torch).AddIngredient(ItemID.Wood).AddCondition(new Condition("Mods.AE2ForTerraria.UnknownGate",()=>true)));
            check(graph.GetTierIndex(ItemKey.Crafted(ItemID.Torch))==0,"a provably constant mod condition is interpreted without executing its delegate");
            graph=Graph(Recipe.Create(ItemID.Torch).AddIngredient(ItemID.Wood).AddCondition(new Condition("Mods.AE2ForTerraria.UnknownGate",()=>Main.LocalPlayer.active)));
            check(graph.GetTierIndex(ItemKey.Crafted(ItemID.Torch))<0,"an opaque mod condition remains unknown instead of becoming a fabricated early unlock");
            graph=Graph(Recipe.Create(ItemID.MoltenPickaxe).AddIngredient(ItemID.Ruby),Recipe.Create(ItemID.ObsidianSkull).AddIngredient(ItemID.Hellstone));
            graph.AnchorItem(ItemKey.Crafted(ItemID.CopperPickaxe),"start");
            check(graph.GetTierIndex(ItemKey.Crafted(ItemID.Hellstone))==1 && graph.GetTierIndex(ItemKey.Crafted(ItemID.ObsidianSkull))==1
                && graph.GetExplanation(ItemID.Hellstone).Contains(Lang.GetItemNameValue(ItemID.MoltenPickaxe)),
                "a boss material unlocks a stronger pick, then a mineable ore, then dependent recipes with a tool explanation");
            graph=Graph(Recipe.Create(ItemID.MoltenPickaxe).AddIngredient(ItemID.Hellstone));
            graph.AnchorItem(ItemKey.Crafted(ItemID.CopperPickaxe),"start");
            check(graph.GetTierIndex(ItemKey.Crafted(ItemID.Hellstone))<0,"an ore and its only capable pick cannot bootstrap each other's acquisition stage");
            graph=Graph(); graph.AnchorItem(ItemKey.Crafted(ItemID.Ectoplasm),"bc_fixture_wall");
            var priorNpc=graph.Tiers[1]; var priorDowned=priorNpc.IsDowned;
            graph.ApplyOrder(new[]{"bc_fixture_wall","bc_fixture_eye"});
            check(graph.GetTierIndex(ItemKey.Crafted(ItemID.Ectoplasm))==1 && ReferenceEquals(graph.Tiers[2],priorNpc)
                && ReferenceEquals(graph.Tiers[2].IsDowned,priorDowned) && graph.Tiers[2].NpcIds.Contains(NPCID.EyeofCthulhu),
                "reordering remaps explicit anchors and preserves original NPC records and defeat callbacks");
            check(graph.GetIntervalName(1).Contains(ModText.Format("StageAfter", "{0} 后", "血肉墙"))
                && graph.GetIntervalName(1).Contains(ModText.Format("StageBefore", "（{0} 前）", "克苏鲁之眼"))
                && graph.GetIntervalName(-1)==ModText.Get("StageUnknown", "阶段未知"),"stage labels describe explicit after/before intervals and unknown remains distinct");
            graph=Graph(Recipe.Create(ItemID.LifeCrystal).AddIngredient(ItemID.Ruby).AddCondition(Condition.Hardmode));
            graph.AnchorItem(ItemKey.Crafted(ItemID.LifeCrystal),"start");
            graph.AnchorItem(ItemKey.Crafted(ItemID.Ruby),"start");
            check(graph.GetTierIndex(ItemKey.Crafted(ItemID.LifeCrystal))==0 && !graph.HasUnlocks(1) && graph.HasUnlocks(2),
                "a naturally available item stays early while its later newly available recipe still makes a meaningful checkpoint");
            check(graph.GetDisplayTierIndex(1)==0 && graph.GetIntervalName(0).Contains(ModText.Format("StageBefore", "（{0} 前）", "血肉墙"))
                && !graph.GetIntervalName(0).Contains(ModText.Format("StageBefore", "（{0} 前）", "克苏鲁之眼")) && graph.Tiers.Count==3,
                "empty checkpoints disappear from labels and next-checkpoint text without deleting the editable boss timeline");
            graph=Graph();graph.AnchorItem(ItemKey.Crafted(ItemID.Ruby),"start");
            graph.AnchorItem(ItemKey.Crafted(ItemID.CobaltShield),"bc_fixture_eye");
            check(graph.HasUnlocks(1) && !graph.HasUnlocks(2) && graph.GetDisplayTierIndex(1)==1,
                "a new direct drop retains its own phase even when it unlocks no crafting recipe");
            graph=Graph(Recipe.Create(ItemID.Torch).AddIngredient(ItemID.Wood));
            graph.AnchorItem(ItemKey.Crafted(ItemID.Ruby),"start");
            check(!graph.HasUnlocks(1) && !graph.HasUnlocks(2) && graph.GetIntervalName(0)==ModText.Get("StageFirst", "Boss 前"),
                "a timeline with no later unlocks omits every irrelevant boss instead of advertising an unrelated next boss");
            var queen = Graph();
            queen.Tiers[1].DisplayName = "蜂后";
            queen.AnchorItem(ItemKey.Crafted(ItemID.CobaltShield), "bc_fixture_eye");
            check(queen.GetIntervalName(0).Contains(ModText.Format("StageBefore", "（{0} 前）", "蜂后"))
                && queen.GetIntervalName(1).Contains(ModText.Format("StageAfter", "{0} 后", "蜂后")),
                "intervals keep the last character of Queen Bee and other native or modded boss names");
            var legacy = new ProgressionGraph(new RecipeIndex());
            new VanillaCheckpointProvider().TryBuild(legacy.Tiers);
            check(legacy.ResolveOrderEntry("蜂后后") == "queen_bee" && legacy.ResolveOrderEntry("After Queen Bee") == "queen_bee"
                && legacy.ResolveOrderEntry("Hardmode (after Wall of Flesh)") == "hardmode"
                && legacy.ResolveOrderEntry("困难模式(血肉墙后)") == "hardmode" && legacy.ResolveOrderEntry("eye") == "eye"
                && legacy.ResolveOrderEntry("missing mod checkpoint") == null,
                "legacy Chinese and English checkpoint names map to stable IDs without inventing missing stages");
            CheckContainers(check,Graph);
            graph=Graph();graph.AnchorItem(ItemKey.Crafted(ItemID.SiltBlock),"start");
            check(graph.GetTierIndex(ItemKey.Crafted(ItemID.AmberMosquito))<0,
                "a processing input alone cannot bootstrap extractinator rewards without a machine");
            graph=Graph(Recipe.Create(ItemID.Extractinator).AddIngredient(ItemID.Ruby),
                Recipe.Create(ItemID.Torch).AddIngredient(ItemID.AmberMosquito));
            graph.AnchorItem(ItemKey.Crafted(ItemID.SiltBlock),"start");
            check(graph.GetTierIndex(ItemKey.Crafted(ItemID.AmberMosquito))==1 && graph.GetTierIndex(ItemKey.Crafted(ItemID.Torch))==1,
                "a later machine unlock propagates through extraction into dependent recipes");
            graph=Graph(Recipe.Create(ItemID.Torch).AddIngredient(ItemID.AegisCrystal));
            graph.AnchorItem(ItemKey.Crafted(ItemID.LifeCrystal),"bc_fixture_wall");
            check(graph.GetTierIndex(ItemKey.Crafted(ItemID.AegisCrystal))==2 && graph.GetTierIndex(ItemKey.Crafted(ItemID.Torch))==2,
                "direct shimmer routes inherit the input stage and propagate into later crafting");
            var drops=(Dictionary<int,List<DropRecord>>)typeof(GameDataIndex).GetField("NpcDrops",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null);
            bool had=drops.TryGetValue(NPCID.EyeofCthulhu,out var prior);
            try
            {
                drops[NPCID.EyeofCthulhu]=new(){new DropRecord(ItemID.Torch,NPCID.EyeofCthulhu,0,1,1,1,Array.Empty<Terraria.GameContent.ItemDropRules.IItemDropRuleCondition>())};
                graph=Graph();
                typeof(ProgressionGraph).GetMethod("AnchorItemsFromBosses",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(graph,null);
                check(graph.GetTierIndex(ItemKey.Crafted(ItemID.Torch))==1,"BossChecklist bc identifiers anchor real drop records by NPC identity");
                drops[NPCID.EyeofCthulhu]=new(){new DropRecord(ItemID.Torch,NPCID.EyeofCthulhu,0,1,1,1,
                    new Terraria.GameContent.ItemDropRules.IItemDropRuleCondition[]{new Terraria.GameContent.ItemDropRules.Conditions.IsHardmode()})};
                graph=Graph();graph.Tiers[1].LootItems.Add(ItemID.Torch);
                typeof(ProgressionGraph).GetMethod("AnchorItemsFromBosses",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(graph,null);
                check(graph.GetTierIndex(ItemKey.Crafted(ItemID.Torch))==2,
                    "BossChecklist loot metadata cannot bypass the actual drop's additional Hardmode gate");
                drops[NPCID.EyeofCthulhu]=new(){new DropRecord(ItemID.Torch,NPCID.EyeofCthulhu,0,1,1,1,
                    new Terraria.GameContent.ItemDropRules.IItemDropRuleCondition[]{new OpaqueDropCondition()})};
                graph=Graph();graph.Tiers[1].LootItems.Add(ItemID.Torch);
                typeof(ProgressionGraph).GetMethod("AnchorItemsFromBosses",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(graph,null);
                check(graph.GetTierIndex(ItemKey.Crafted(ItemID.Torch))<0,
                    "unrecognised drop conditions remain unknown without executing their predicate or trusting flattened metadata");
            }
            finally {if(had)drops[NPCID.EyeofCthulhu]=prior;else drops.Remove(NPCID.EyeofCthulhu);}
        }
        finally {Main.recipe=recipes;Recipe.numRecipes=count;}
    }
    private static void CheckInferredCheckpointIdentity(Action<bool,string> check)
    {
        // Independent EN / ZH display names, not one permissive mixed-language assertion.
        foreach (var (language, torch, translatedTorch, queen, translatedQueen) in new[]
        {
            ("en-US","The Torch God","火把神","Empress of Light","光之女皇"),
            ("zh-Hans","火把神","The Torch God","光之女皇","Empress of Light")
        })
        {
            var graph=new ProgressionGraph(new RecipeIndex());
            var start=new ProgressionTier(0,"start","Start","vanilla");
            var empress=new ProgressionTier(1,"empress",queen,"vanilla");
            empress.NpcIds.Add(NPCID.HallowBoss);
            var eventWithoutNpc=new ProgressionTier(2,"event","Independent event","bosschecklist");
            graph.Tiers.AddRange(new[]{start,empress,eventWithoutNpc});
            int added=graph.AppendOrderedInferredBosses(new (int npc,string stableNpc,string name)[]
            {
                (NPCID.Deerclops,"Terraria/Deerclops","Independent rival"),
                (NPCID.TorchGod,"Terraria/TorchGod",torch),
                (NPCID.TorchGod,"Terraria/TorchGod",translatedTorch),
                (NPCID.HallowBoss,"Terraria/HallowBoss",translatedQueen),
                (NPCID.QueenSlimeBoss,"Terraria/QueenSlimeBoss","Independent rival"),
                (NPCID.MartianSaucerCore,"Terraria/MartianSaucerCore","Independent event")
            },false);
            check(added==3 && graph.Tiers.Count(t=>t.NpcIds.Contains(NPCID.TorchGod))==1
                && graph.Tiers.Any(t=>t.Id=="inf_Terraria/TorchGod" && t.DisplayName==torch && t.NpcIds.SequenceEqual(new[]{(int)NPCID.TorchGod})),
                language+" inferred Torch God retains its exact display label and one stable NPC identity");
            check(graph.Tiers.Count(t=>t.NpcIds.Contains(NPCID.HallowBoss))==1
                && graph.Tiers.Single(t=>t.NpcIds.Contains(NPCID.HallowBoss))==empress,
                language+" translated HallowBoss cannot duplicate its canonical checkpoint");
            check(graph.Tiers.Select(t=>t.Id).SequenceEqual(new[]{"start","empress","event","inf_Terraria/Deerclops","inf_Terraria/TorchGod","inf_Terraria/QueenSlimeBoss"})
                && graph.Tiers.Select(t=>t.Index).SequenceEqual(Enumerable.Range(0,6))
                && start.NpcIds.Count==0 && eventWithoutNpc.NpcIds.Count==0,
                language+" append keeps caller dependency order, distinct same-name NPCs, and legitimate NPC-free event");
            var external=new ProgressionGraph(new RecipeIndex());
            var existing=new ProgressionTier(0,"bc_Terraria_TorchGod",torch,"bosschecklist");
            existing.NpcIds.Add(NPCID.TorchGod);
            existing.SpawnItems.Add(ItemID.Torch);
            var unknown=new ProgressionTier(1,"bc_unknown","Independent event","bosschecklist");
            external.Tiers.AddRange(new[]{existing,unknown});
            check(external.AppendOrderedInferredBosses(new (int npc,string stableNpc,string name)[]
            {
                (NPCID.TorchGod,"Terraria/TorchGod",translatedTorch),
                (NPCID.MartianSaucerCore,"Terraria/MartianSaucerCore","Independent event")
            },true)==0 && external.Tiers.Count==2 && external.Tiers[0]==existing
                && existing.SpawnItems.SequenceEqual(new[]{(int)ItemID.Torch}) && unknown.NpcIds.Count==0,
                language+" BossChecklist keeps canonical identity, payload and existing incomplete-provider fallback");
        }
    }
    private static void CheckLunarOrderFixture(Action<bool,string> check)
    {
        foreach(var (language,cultistName,moonName,solarName,vortexName,nebulaName,stardustName) in new[]
        {
            ("en-US","Lunatic Cultist","Moon Lord","Solar Pillar","Vortex Pillar","Nebula Pillar","Stardust Pillar"),
            ("zh-Hans","拜月教邪教徒","月亮领主","日耀柱","星璇柱","星云柱","星尘柱")
        })
        {
            string Label(int npc)=>npc switch
            {
                NPCID.LunarTowerSolar=>solarName,NPCID.LunarTowerVortex=>vortexName,
                NPCID.LunarTowerNebula=>nebulaName,NPCID.LunarTowerStardust=>stardustName,
                _=>string.Empty
            };
            ProgressionTier Make(string id,string name,int npc=0,string source="vanilla")
            {
                var t=new ProgressionTier(0,id,name,source);
                if(npc>0)t.NpcIds.Add(npc);
                return t;
            }
            var start=Make("start","Start");
            var cultist=Make("cultist",cultistName,NPCID.CultistBoss);
            var moon=Make("moonlord",moonName,NPCID.MoonLordCore);
            var independent=Make("independent","Independent event");
            var vortex=Make("inf_Terraria/LunarTowerVortex",vortexName,NPCID.LunarTowerVortex,"inferred");
            var solar=Make("inf_Terraria/LunarTowerSolar",solarName,NPCID.LunarTowerSolar,"inferred");
            var final=Make("final","Another independent event");
            solar.LootItems.Add(ItemID.FragmentSolar);
            var tiers=new List<ProgressionTier>{start,cultist,moon,independent,vortex,final,solar};
            var legacy=new ProgressionGraph(new RecipeIndex());
            new VanillaCheckpointProvider().TryBuild(legacy.Tiers);
            check(legacy.ResolveOrderEntry("cultist")=="cultist"
                && legacy.ResolveOrderEntry("After Lunatic Cultist")=="cultist"
                && legacy.ResolveOrderEntry("拜月教邪教徒后")=="cultist",
                language+" stable Cultist checkpoint resolves both legacy interval aliases");
            var snapshot=tiers.ToArray();
            ProgressionGraph.OrderStandaloneLunarChain(tiers,"bosschecklist",Label);
            ProgressionGraph.OrderStandaloneLunarChain(tiers,"builtin",Label);
            check(tiers.SequenceEqual(snapshot) && solar.LootItems.SequenceEqual(new[]{(int)ItemID.FragmentSolar}),
                language+" native lunar ordering does not change third-party provider order or metadata");
            ProgressionGraph.OrderStandaloneLunarChain(tiers,"inferred",Label);
            check(tiers.Select(t=>t.Id).SequenceEqual(new[]{"start","cultist","inf_Terraria/LunarTowerVortex","inf_Terraria/LunarTowerSolar",
                    "inf_Terraria/LunarTowerNebula","inf_Terraria/LunarTowerStardust","moonlord","independent","final"})
                && tiers.Select(t=>t.Index).SequenceEqual(Enumerable.Range(0,9))
                && tiers[2]==vortex && tiers[3]==solar && solar.Source=="inferred"
                && solar.LootItems.SequenceEqual(new[]{(int)ItemID.FragmentSolar})
                && tiers[4].DisplayName==nebulaName && tiers[5].DisplayName==stardustName
                && independent.NpcIds.Count==0 && final.NpcIds.Count==0,
                language+" standalone lunar chain keeps exact existing pillar IDs, relative order, payload, labels and unrelated stages");
            var ordered=tiers.ToArray();
            ProgressionGraph.OrderStandaloneLunarChain(tiers,"vanilla",Label);
            check(tiers.SequenceEqual(ordered) && tiers[2].NpcIds.SequenceEqual(new[]{(int)NPCID.LunarTowerVortex}),
                language+" repeated native lunar ordering is idempotent");
        }
    }
    private static void CheckStandaloneLunarChain(Action<bool,string> check, ProgressionGraph graph)
    {
        int Tier(int item)=>graph.GetTierIndex(ItemKey.Crafted(item));
        int Boss(int npc)=>ProgressionSources.BossTier(graph,npc);
        var pairs=new (int tower,int fragment)[]
        {
            (NPCID.LunarTowerSolar,ItemID.FragmentSolar),(NPCID.LunarTowerVortex,ItemID.FragmentVortex),
            (NPCID.LunarTowerNebula,ItemID.FragmentNebula),(NPCID.LunarTowerStardust,ItemID.FragmentStardust)
        };
        int cultist=Boss(NPCID.CultistBoss), moon=Boss(NPCID.MoonLordCore);
        check(cultist>=0 && graph.Tiers.Count(t=>t.NpcIds.Contains(NPCID.CultistBoss))==1
            && graph.Tiers.Any(t=>t.Id=="cultist" && t.NpcIds.Contains(NPCID.CultistBoss))
            && pairs.All(p=>Boss(p.tower)>cultist && Boss(p.tower)<moon
                && graph.Tiers.Count(t=>t.NpcIds.Contains(p.tower))==1
                && graph.Tiers.Any(t=>t.Id=="inf_Terraria/"+NPCID.Search.GetName(p.tower) && t.NpcIds.Contains(p.tower))),
            "standalone has the real Cultist, four stable pillar identities and Moon Lord in proven native order");
        check(GameDataIndex.GetNpcDropRecords(NPCID.CultistBoss).Any(d=>d.ItemType==ItemID.LunarCraftingStation && d.Conditions.Count==0)
            && Tier(ItemID.LunarCraftingStation)==cultist,
            "standalone Ancient Manipulator uses its actual unconditional Cultist drop, not an invented recipe");
        foreach(var p in pairs)
        {
            // The real three-other-fragments recipe can supply the fourth
            // fragment before defeating its own pillar, if all inputs are known.
            int direct=Boss(p.tower);
            int alternate=pairs.Where(x=>x.tower!=p.tower).Select(x=>Boss(x.tower)).Append(cultist).Max();
            check(GameDataIndex.GetNpcDropRecords(p.tower).Any(d=>d.ItemType==p.fragment)
                && Tier(p.fragment)==Math.Min(direct,alternate),
                "standalone lunar fragment uses the earliest proven direct or conversion route: "+ItemID.Search.GetName(p.fragment));
        }
        check(Tier(ItemID.LunarOre)==moon && Tier(ItemID.LunarBar)==moon,
            "standalone Luminite ore drop and Ancient Manipulator bar recipe retain Moon Lord gate");
        foreach(int wing in new[]{ItemID.WingsSolar,ItemID.WingsVortex,ItemID.WingsNebula,ItemID.WingsStardust})
            check(Tier(wing)==moon,"standalone lunar wings preserve Moon Lord gate from actual materials: "+ItemID.Search.GetName(wing));
    }
    private static void CheckNaturalEclipseFixture(Action<bool,string> check)
    {
        var graph=new ProgressionGraph(new RecipeIndex());
        ProgressionTier Add(string id,int index,int npc=0)
        {
            var t=new ProgressionTier(index,id,id,"fixture");
            if(npc>0)t.NpcIds.Add(npc);
            graph.Tiers.Add(t);
            return t;
        }
        Add("start",0);
        var wall=Add("hardmode",6,NPCID.WallofFlesh);
        var destroyer=Add("destroyer",9,NPCID.TheDestroyer);
        var twins=Add("twins",11,NPCID.Retinazer);
        var prime=Add("prime",12,NPCID.SkeletronPrime);
        check(ProgressionSources.EventTier(graph,"Eclipse","vanilla")==9
            && ProgressionSources.EventTier(graph,"Eclipse","inferred")==9,
            "native natural eclipse availability requires Hardmode and the earliest known mechanical boss");
        wall.Index=13;
        check(ProgressionSources.EventTier(graph,"Eclipse","inferred")==13,
            "reordered native eclipse cannot bypass Hardmode even with earlier mechanical checkpoints");
        wall.Index=6; graph.Tiers.Remove(destroyer);
        check(ProgressionSources.EventTier(graph,"Eclipse","vanilla")==11,
            "native eclipse ANY gate accepts another proven mechanical boss instead of requiring all three");
        graph.Tiers.Remove(twins);graph.Tiers.Remove(prime);
        check(ProgressionSources.EventTier(graph,"Eclipse","inferred")==-1,
            "native eclipse stays unknown without any known mechanical boss");
        graph.Tiers.Add(destroyer);graph.Tiers.Remove(wall);
        check(ProgressionSources.EventTier(graph,"Eclipse","vanilla")==-1,
            "native eclipse stays unknown without the Hardmode checkpoint");
        graph.Tiers.Add(wall);
        check(ProgressionSources.EventTier(graph,"Eclipse","bosschecklist")==-1
            && ProgressionSources.EventTier(graph,"Eclipse","builtin")==-1
            && ProgressionSources.EventTier(graph,"BloodMoon","vanilla")==-1
            && ProgressionSources.ConditionTier(graph,Condition.NightOrEclipse)==0,
            "native eclipse fallback is not used in third-party providers or other events and ordinary night remains an alternative");
        var own=Add("bc_Terraria Eclipse",4);
        check(ProgressionSources.EventTier(graph,"Eclipse","vanilla")==4
            && ProgressionSources.EventTier(graph,"Eclipse","bosschecklist")==4
            && ProgressionSources.ConditionTier(graph,Condition.Eclipse)==6,
            "explicit Eclipse checkpoint keeps its own order but explicit Eclipse condition still requires Hardmode");
        own.Index=14;
        check(ProgressionSources.ConditionTier(graph,Condition.Eclipse)==14,
            "explicit Eclipse checkpoint later than Hardmode is retained");
        graph.Tiers.Remove(wall);
        check(ProgressionSources.ConditionTier(graph,Condition.Eclipse)==-1,
            "explicit Eclipse cannot discard an absent Hardmode gate");
        bool eventBefore=Main.eclipse;
        ProgressionSources.EventTier(graph,"Eclipse","vanilla");
        check(Main.eclipse==eventBefore && Condition.Eclipse.IsMet()==eventBefore,
            "planning Eclipse availability neither starts the event nor makes the actual condition true");
    }
    private static void CheckContinuedAudit(Action<bool,string> check, ProgressionGraph graph)
    {
        int Tier(int type) => graph.GetTierIndex(ItemKey.Crafted(type));
        foreach (int item in new[] { ItemID.MeteoriteBar, ItemID.Meteorite, ItemID.MeteorHelmet, ItemID.SpaceGun,
            ItemID.NaturesGift, ItemID.JungleRose, ItemID.Sunflower, ItemID.Book,
            ItemID.WaterCandle, ItemID.Sandstone, ItemID.HardenedSand, ItemID.HellfireArrow,
            ItemID.Flare, ItemID.BlueFlare, ItemID.ThrowingKnife, ItemID.Gi, ItemID.Katana, ItemID.WaterGun, ItemID.BlandWhip, ItemID.GardenGnome, ItemID.RainHat, ItemID.RainCoat, ItemID.UmbrellaHat,
            ItemID.ShadowScale, ItemID.TissueSample, ItemID.NightmarePickaxe, ItemID.DeathbringerPickaxe,
            ItemID.Hellstone, ItemID.HellstoneBar, ItemID.WaterBolt, ItemID.GoldenKey, ItemID.ShadowKey,
            ItemID.Muramasa, ItemID.DarkLance, ItemID.AlchemyTable, ItemID.WaterBucket, ItemID.ShimmerBlock })
            check(Tier(item)==0, "continued Wiki audit retains a legitimate pre-boss exploration route: " + ItemID.Search.GetName(item));
        int hardmode=ProgressionSources.BossTier(graph,NPCID.WallofFlesh);
        foreach (int item in new[] { ItemID.MechanicalEye, ItemID.MechanicalWorm, ItemID.MechanicalSkull, ItemID.Uzi, ItemID.RodofDiscord, ItemID.LightningBug })
            check(Tier(item)==hardmode, "continued Wiki audit preserves the real Hardmode requirement: " + ItemID.Search.GetName(item));
        if (Terraria.ModLoader.ModLoader.TryGetMod("FargowiltasSouls", out var souls)
            && souls.TryFind<Terraria.ModLoader.ModItem>("NinjaEnchant", out var ninja))
            check(Tier(ninja.Type)==ProgressionSources.BossTier(graph,NPCID.KingSlime),
                "natural throwing knives and the traveling merchant Gi stop delaying Ninja Enchantment until Blood Moon");
        if (Terraria.ModLoader.ModLoader.TryGetMod("CalamityMod",out var mod) && mod.Version==new Version(2,2,4))
        {
            foreach(string name in new[]{"WulfrumMetalScrap","EnergyCore","StormlionMandible","Navystone","SeaPrism","PrismShard","Voidstone"})
            {
                bool found=mod.TryFind<Terraria.ModLoader.ModItem>(name,out var item);
                check(found && Tier(item.Type)==0,"audited Calamity exploration source is pre-boss: "+name);
            }
            int Boss(params string[] names)=>ProgressionSources.BossTier(graph,names.Select(n=>mod.Find<Terraria.ModLoader.ModNPC>(n).Type).ToArray());
            foreach(string name in new[]{"Lumenyl","DepthCells"})
                check(Tier(mod.Find<Terraria.ModLoader.ModItem>(name).Type)==Boss("Leviathan","Anahita"),
                    "Calamity abyss conditional resources retain the installed Leviathan gate: "+name);
            check(Tier(mod.Find<Terraria.ModLoader.ModItem>("AerialiteOre").Type)==Boss("HiveMind","PerforatorHive"),
                "Aerialite's infused ore and slime sources beat the later cobalt shimmer alternative");
            foreach(int item in new[]{ItemID.Frostbrand,ItemID.IceBow,ItemID.FlowerofFrost})
                check(Tier(item)==hardmode,"Calamity ordinary-world ice mimic reward retains its real Hardmode source: "+item);
            check(Tier(mod.Find<Terraria.ModLoader.ModItem>("BloodOrb").Type)==ProgressionSources.BossTier(graph,NPCID.EyeofCthulhu),
                "powder transformation provides blood orbs after the Eye without requiring the Blood Moon event");
            var mining=ProgressionCalamitySources.MiningRoutes(graph);
            int Material(string name) => mod.Find<Terraria.ModLoader.ModItem>(name).Type;
            int providence = Boss("Providence");
            int moon = ProgressionSources.BossTier(graph, NPCID.MoonLordCore);
            foreach (var (name, source, stage) in new[]
            {
                ("MysteriousCircuitry", "Burrower", 0), ("DubiousPlating", "Burrower", 0),
                ("DraedonPowerCell", "RepairUnitCritter", 0), ("UelibloomOre", "BloomSlime", providence),
                ("ExodiumCluster", "ShockstormShuttle", moon)
            })
            {
                int type = Material(name);
                int npc = mod.Find<Terraria.ModLoader.ModNPC>(source).Type;
                check(stage >= 0 && Tier(type) == stage && graph.GetSourceHints(type).Any(h => h.Npc == npc),
                    $"actual Calamity material gate from {source}: {name} expected {stage}, got {Tier(type)}");
                check(!string.IsNullOrWhiteSpace(StorageSystem.Acquisition.GetSpawnCondition(npc))
                    && UI.WikiGuidance.SourcePage(type, 1, false).Any(r => r.Link == UI.GuideLink.Npc && r.Npc == npc),
                    "material source links to the registered NPC and habitat: " + name);
            }
            check(mining.Exists(r => r.Item == Material("UelibloomOre") && r.Gate == providence && r.Pick > 0),
                "Providence ore generation is distinct from the Bloom Slime route without a pickaxe");
            var mineral = Material("UelibloomOre");
            var route = mining.First(r => r.Item == mineral);
            check(graph.GetSourceHints(mineral).Any(h => h.MiningTool > 0
                && ContentSamples.ItemsByType[h.MiningTool].pick >= route.Pick)
                && UI.WikiGuidance.SourcePage(mineral, 1, false).Any(r => r.Link == UI.GuideLink.Sources
                    && ContentSamples.ItemsByType[r.Item].pick >= route.Pick),
                "a mining-tool link remains visible beside an equally early non-mining drop");
            var cluster = UI.WikiGuidance.Sources(Material("ExodiumCluster"));
            int shuttle = mod.Find<Terraria.ModLoader.ModNPC>("ShockstormShuttle").Type;
            string moonLock = ModText.Format("DropAfterBoss", "击败{0}后", ModText.Get("Vanilla_moonlord", "月亮领主"));
            check(cluster.Count(r => r.Npc == shuttle) == 1 && cluster.Count(r => r.Text.Contains(moonLock)) == 2
                && cluster.Any(r => r.Text.Contains("8–12")) && cluster.Any(r => r.Text.Contains("11–16")),
                "Shuttle variants show one habitat and two separate Moon Lord drops with their own quantities");
            check(graph.GetSourceHints(Material("MysteriousCircuitry")).Any(h =>
                    h.Npc == mod.Find<Terraria.ModLoader.ModNPC>("Laserfish").Type),
                "Mysterious Circuitry preserves a second independently gated water route");
            check(mining.Exists(r=>r.Item==mod.Find<Terraria.ModLoader.ModItem>("CryonicOre").Type && r.Gate==Boss("Cryogen")),
                "Cryogen ore generation does not inherit the distinct Cryo Slime two-mechanical-boss spawn gate");
            check(Tier(mod.Find<Terraria.ModLoader.ModItem>("ScoriaOre").Type)<=ProgressionSources.BossTier(graph,NPCID.Golem)
                && mining.Exists(r=>r.Item==mod.Find<Terraria.ModLoader.ModItem>("ScoriaOre").Type && r.Pick==210),
                "Scoria has a Golem enemy alternative while its natural mining route still requires actual pick power");
        }
        var mostSpecific=graph.Tiers.Where(t=>t.NpcIds.Contains(NPCID.DD2Betsy)).OrderBy(t=>t.NpcIds.Count).ThenBy(t=>t.Index).FirstOrDefault();
        if(mostSpecific!=null)
            check(ProgressionSources.BossTier(graph,NPCID.DD2Betsy)==mostSpecific.Index,
                "a boss-specific checkpoint takes priority over an earlier multi-wave event containing the same NPC");
        check(ProgressionSources.ConditionTier(graph,Condition.NightOrEclipse)==0,
            "an ordinary night alternative does not inherit the Solar Eclipse stage");
        if(graph.ActiveProviderName is ("inferred" or "vanilla")
            && !graph.Tiers.Any(t=>t.Id=="bc_Terraria Eclipse"))
        {
            int anyMech=ProgressionSources.Gate(graph,"DownedMechBossAny");
            int expected=Math.Max(hardmode,anyMech);
            bool eventBefore=Main.eclipse;
            check(hardmode>=0 && anyMech>=0 && ProgressionSources.EventTier(graph,"Eclipse")==expected
                && ProgressionSources.ConditionTier(graph,Condition.Eclipse)==expected,
                "standalone actual native eclipse availability inherits both real natural unlock gates");
            check(Main.eclipse==eventBefore && Condition.Eclipse.IsMet()==eventBefore,
                "standalone planning never activates Eclipse or bypasses its actual active-event condition");
            if(Main.dedServ && !eventBefore)
                check(!Condition.Eclipse.IsMet(),
                    "standalone no-world inactive Eclipse remains unavailable to actual gameplay");
        }
        check(ProgressionSources.ConditionTier(graph,Condition.Eclipse)==Math.Max(hardmode,ProgressionSources.EventTier(graph,"Eclipse")),
            "an explicit eclipse requirement retains both event and Hardmode gates");
        var incomplete=new ProgressionGraph(new RecipeIndex());
        incomplete.Tiers.Add(new(0,"start","start","fixture"));
        var mech=new ProgressionTier(1,"mech","mech","fixture"); mech.NpcIds.Add(NPCID.TheDestroyer); incomplete.Tiers.Add(mech);
        check(ProgressionSources.ConditionTier(incomplete,Condition.DownedMechBossAll)<0,
            "an ALL condition cannot discard a missing mechanical boss checkpoint");
        var dummy=new DropRecord(ItemID.MechanicalEye,NPCID.BlueSlime,0,1,1,1,
            new Terraria.GameContent.ItemDropRules.IItemDropRuleCondition[] { new Terraria.GameContent.ItemDropRules.Conditions.MechanicalBossesDummyCondition() });
        check(ProgressionSources.DropTier(graph,dummy)==hardmode,
            "mechanical spawner report metadata preserves the Hardmode gate implemented by its parent drop rule");
    }
    private static void CheckOldOnesArmyGates(Action<bool,string> check)
    {
        ProgressionTier Add(ProgressionGraph graph, int index, string id, int npc = 0)
        {
            var tier = new ProgressionTier(index, id, id, "fixture");
            if (npc > 0) tier.NpcIds.Add(npc);
            graph.Tiers.Add(tier);
            return tier;
        }
        var earlyEvent = new ProgressionGraph(new RecipeIndex());
        Add(earlyEvent, 1, "bc_Terraria OldOnesArmy");
        Add(earlyEvent, 2, "darkMage", NPCID.DD2DarkMageT1);
        Add(earlyEvent, 3, "evilBoss", NPCID.EaterofWorldsHead);
        check(ProgressionSources.ConditionTier(earlyEvent, Condition.DownedOldOnesArmyT1) == 3,
            "moving Old One's Army before the evil boss cannot bypass the Tavernkeep unlock");

        var thirdOnly = new ProgressionGraph(new RecipeIndex());
        Add(thirdOnly, 1, "bc_Terraria OldOnesArmy");
        var evil = Add(thirdOnly, 2, "evilBoss", NPCID.BrainofCthulhu);
        var wall = Add(thirdOnly, 3, "wall", NPCID.WallofFlesh);
        Add(thirdOnly, 4, "golem", NPCID.Golem);
        Add(thirdOnly, 5, "betsy", NPCID.DD2Betsy);
        check(ProgressionSources.ConditionTier(thirdOnly, Condition.DownedOldOnesArmyT1) == 5
            && ProgressionSources.ConditionTier(thirdOnly, Condition.DownedOldOnesArmyT2) == 5,
            "completing Old One's Army tier three also unlocks tier one and two without their separate checkpoints");
        check(ProgressionSources.ConditionTier(thirdOnly, Condition.DownedOldOnesArmyAny) == 5,
            "any completed Old One's Army difficulty remains known when lower-difficulty routes are unavailable");
        wall.Index = 8;
        check(ProgressionSources.ConditionTier(thirdOnly, Condition.DownedOldOnesArmyT3) == 8,
            "moving Golem and Betsy earlier cannot bypass the Hardmode requirement of tier three");
        thirdOnly.Tiers.Remove(evil);
        check(ProgressionSources.ConditionTier(thirdOnly, Condition.DownedOldOnesArmyAny) < 0,
            "all Old One's Army completion routes remain unknown when their shared evil-boss gate is missing");
    }
    private static void CheckAuditGaps(Action<bool,string> check,ProgressionGraph graph)
    {
        int Tier(int type)=>graph.GetTierIndex(ItemKey.Crafted(type));
        int hardmode=ProgressionSources.BossTier(graph,NPCID.WallofFlesh);
        foreach(int type in new[]{ItemID.SoulofFlight,ItemID.MedusaHead,ItemID.TurtleShell,ItemID.FrozenTurtleShell,ItemID.DemonHeart})
            check(Tier(type)==hardmode,"continued acquisition audit resolves the actual Hardmode source: "+ItemID.Search.GetName(type));
        check(Tier(ItemID.FireFeather)==ProgressionSources.BossTier(graph,NPCID.Retinazer,NPCID.TheDestroyer,NPCID.SkeletronPrime),
            "Red Devil loot retains the any-mechanical-boss spawn requirement");
        int moonlord=ProgressionSources.BossTier(graph,NPCID.MoonLordCore);
        foreach(int type in new[]{ItemID.WingsSolar,ItemID.WingsVortex,ItemID.WingsNebula,ItemID.WingsStardust})
            check(Tier(type)==moonlord,"continued audit propagates proven material sources into lunar wings: "+ItemID.Search.GetName(type));
    }
    private sealed class OpaqueDropCondition : Terraria.GameContent.ItemDropRules.IItemDropRuleCondition
    {
        public bool CanDrop(Terraria.GameContent.ItemDropRules.DropAttemptInfo info) =>
            throw new InvalidOperationException("Acquisition queries must never execute a drop predicate");
        public bool CanShowItemDropInUI()=>true;
        public string GetConditionDescription()=>"Unknown regression predicate";
    }
    private static void CheckStandaloneEventGateFixture(Action<bool,string> check)
    {
        var graph=new ProgressionGraph(new RecipeIndex());
        ProgressionTier Add(string id,int index,int npc)
        {
            var tier=new ProgressionTier(index,id,id,"vanilla");
            if(npc>0)tier.NpcIds.Add(npc);
            graph.Tiers.Add(tier);
            return tier;
        }
        Add("start",0,0);
        var evil=Add("evil",2,NPCID.EaterofWorldsHead);
        var wall=Add("hardmode",4,NPCID.WallofFlesh);
        var golem=Add("golem",8,NPCID.Golem);
        var known=ProgressionSources.StandaloneEventSpawnGates(graph,"vanilla");
        int[] hardActors={NPCID.GoblinSummoner,NPCID.Clown,NPCID.BloodNautilus,NPCID.BloodSquid,NPCID.GoblinShark,
            NPCID.BloodEelHead,NPCID.BloodEelBody,NPCID.BloodEelTail};
        check(known.Count==9 && hardActors.All(n=>known.GetValueOrDefault(n,-1)==4)
            && known.GetValueOrDefault(NPCID.DD2Betsy,-1)==8,
            "standalone event actors retain exact eight Hardmode spawn gates and Betsy Golem plus earlier dependencies");
        var good=new DropRecord(ItemID.ShadowFlameKnife,NPCID.GoblinSummoner,0,1,1,1,Array.Empty<Terraria.GameContent.ItemDropRules.IItemDropRuleCondition>());
        var opaque=good with {Conditions=new Terraria.GameContent.ItemDropRules.IItemDropRuleCondition[]{new OpaqueDropCondition()}};
        check(ProgressionSources.DropTier(graph,good,known[NPCID.GoblinSummoner])==4
            && ProgressionSources.DropTier(graph,opaque,known[NPCID.GoblinSummoner])==-1,
            "standalone event minimum gate survives actual drop analysis while opaque predicates remain unknown");
        wall.Index=10;
        var reordered=ProgressionSources.StandaloneEventSpawnGates(graph,"inferred");
        check(hardActors.All(n=>reordered.GetValueOrDefault(n,-1)==10)
            && reordered.GetValueOrDefault(NPCID.DD2Betsy,-1)==10,
            "standalone event gates recompute when Hardmode is moved after Golem; no pre-Hardmode route");
        evil.Index=12;
        check(ProgressionSources.StandaloneEventSpawnGates(graph,"inferred").GetValueOrDefault(NPCID.DD2Betsy,-1)==12,
            "standalone Betsy cannot bypass the edited evil-boss Tavernkeep prerequisite");
        graph.Tiers.Remove(evil);
        check(ProgressionSources.StandaloneEventSpawnGates(graph,"inferred").GetValueOrDefault(NPCID.DD2Betsy,-1)==-1,
            "standalone Betsy does not invent a tier when the evil-boss prerequisite is absent");
        graph.Tiers.Remove(wall);
        var missing=ProgressionSources.StandaloneEventSpawnGates(graph,"inferred");
        check(missing.Values.All(x=>x<0) && ProgressionSources.DropTier(graph,good,missing[NPCID.GoblinSummoner])==-1,
            "standalone Hardmode event drops remain unknown when the Hardmode gate is absent");
        graph.Tiers.Add(evil);graph.Tiers.Add(wall);
        var declared=Add("bc_Terraria GoblinArmy",1,0);
        var explicitNpc=Add("declared_blood",3,NPCID.BloodNautilus);
        var declaredMap=ProgressionSources.StandaloneEventSpawnGates(graph,"inferred");
        check(!declaredMap.ContainsKey(NPCID.GoblinSummoner) && !declaredMap.ContainsKey(NPCID.BloodNautilus)
            && ProgressionSources.StandaloneEventSpawnGates(graph,"bosschecklist").Count==0
            && ProgressionSources.StandaloneEventSpawnGates(graph,"builtin").Count==0
            && declared.NpcIds.Count==0 && explicitNpc.NpcIds.SequenceEqual(new[]{(int)NPCID.BloodNautilus}),
            "standalone fallback never bypasses a declared event, explicit NPC stage or third-party provider");
    }
    private static void CheckStandaloneEventDrops(Action<bool,string> check,ProgressionGraph graph)
    {
        if(graph.ActiveProviderName is not ("vanilla" or "inferred")) return;
        var gates=ProgressionSources.StandaloneEventSpawnGates(graph,graph.ActiveProviderName);
        var actual=new (int npc,int item)[]
        {
            (NPCID.GoblinSummoner,ItemID.ShadowFlameKnife),(NPCID.GoblinSummoner,ItemID.ShadowFlameBow),
            (NPCID.GoblinSummoner,ItemID.ShadowFlameHexDoll),(NPCID.BloodNautilus,ItemID.SanguineStaff),
            (NPCID.Clown,ItemID.Bananarang),(NPCID.BloodEelHead,ItemID.DripplerFlail),(NPCID.DD2Betsy,ItemID.DD2BetsyBow)
        };
        foreach(var p in actual)
        {
            if(!gates.TryGetValue(p.npc,out int gate)) continue; // an actual declared stage keeps its authority
            check(gate>=0 && GameDataIndex.GetNpcDropRecords(p.npc).Any(d=>d.ItemType==p.item
                    && ProgressionSources.DropTier(graph,d,gate)==gate)
                && graph.GetTierIndex(ItemKey.Crafted(p.item))==gate,
                "standalone event registered drop preserves its exact spawn and difficulty gate: "+ItemID.Search.GetName(p.item));
        }
    }
    private static void CheckOtherSources(Action<bool,string> check,ProgressionGraph graph)
    {
        int Tier(int type)=>graph.GetTierIndex(ItemKey.Crafted(type));
        check(GameDataIndex.GetNpcDropRecords(NPCID.Pinky).Any(d=>d.ItemType==ItemID.PinkGel),
            "negative-net-ID Pinky loot is indexed independently of regular blue-slime drops");
        foreach(int type in new[]{ItemID.SharkFin,ItemID.PinkGel,ItemID.VileMushroom,ItemID.ViciousMushroom,
            ItemID.JungleGrassSeeds,ItemID.AmberMosquito,ItemID.AegisCrystal,ItemID.ArcaneCrystal,
            ItemID.Ambrosia,ItemID.GummyWorm,ItemID.GalaxyPearl})
            check(Tier(type)==0,"verified non-fishing acquisition remains pre-boss in the actual pack: "+ItemID.Search.GetName(type));
        int hardmode=ProgressionSources.BossTier(graph,NPCID.WallofFlesh);
        foreach(int type in new[]{ItemID.JungleKey,ItemID.CorruptionKey,ItemID.CrimsonKey,ItemID.FrozenKey,ItemID.HallowedKey,ItemID.DungeonDesertKey})
            check(Tier(type)==hardmode,"biome key drops require Hardmode without inheriting the later chest-opening gate: "+ItemID.Search.GetName(type));
        int mech=ProgressionSources.BossTier(graph,NPCID.TheDestroyer,NPCID.Retinazer,NPCID.SkeletronPrime);
        check(Tier(ItemID.LifeFruit)==mech && Tier(ItemID.AegisFruit)==mech,
            "life fruit natural growth after any mechanical boss also unlocks its direct shimmer output");
        int goblins=ProgressionSources.EventTier(graph,"GoblinArmy");
        check(Tier(ItemID.TinkerersWorkshop)==goblins && Tier(ItemID.RocketBoots)==goblins,
            "Goblin Tinkerer stock follows the editable Goblin Army event checkpoint");
        check(ProgressionSources.MiningRoutes(graph).Exists(r=>r.Item==ItemID.Meteorite && r.Gate==ProgressionSources.BossTier(graph,NPCID.EaterofWorldsHead,NPCID.BrainofCthulhu)),
            "meteorite falling retains its evil-boss gate even when chest bars provide a separate early route");
        CheckStandaloneEventDrops(check,graph);
        check(Tier(ItemID.ShadowFlameKnife)>=hardmode,
            "Hardmode Goblin Summoner drops cannot inherit the pre-Hardmode invasion checkpoint");
        check(Tier(ItemID.SanguineStaff)>=hardmode && Tier(ItemID.DD2BetsyBow)>=ProgressionSources.BossTier(graph,NPCID.Golem),
            "event member NPCs keep their own boss and spawn gates instead of inheriting the first event tier");
        int moonlord=ProgressionSources.BossTier(graph,NPCID.MoonLordCore);
        check(Tier(ItemID.RodOfHarmony)==ProgressionCalamitySources.RodOfHarmonyGate(graph) && Tier(ItemID.Clentaminator2)==moonlord
            && Tier(ItemID.BottomlessShimmerBucket)==moonlord,
            "special shimmer upgrades retain vanilla locks and Calamity's two endgame boss requirements");
        var routes=ProgressionWorldSources.Routes(graph);
        check(routes.Exists(r=>r.Output==ItemID.AmberMosquito && r.Inputs.Contains(ItemID.Extractinator) && r.Inputs.Contains(ItemID.SiltBlock)),
            "extractinator progression requires both the processing material and a machine");
    }
    private static void CheckFishing(Action<bool,string> check, ProgressionGraph graph, Dictionary<ItemKey,int> anchors)
    {
        foreach (int type in new[] { ItemID.BalloonPufferfish, ItemID.ZephyrFish, ItemID.ReaverShark,
            ItemID.ArmoredCavefish, ItemID.Honeyfin, ItemID.Obsidifish, ItemID.LavaCrate,
            ItemID.FloatingIslandFishingCrate, ItemID.GoldenFishingRod, ItemID.GoldenBugNet,
            ItemID.BottomlessBucket, ItemID.SuperAbsorbantSponge, ItemID.BottomlessHoneyBucket })
            check(anchors.GetValueOrDefault(ItemKey.Crafted(type),-1)==0 && graph.GetTierIndex(ItemKey.Crafted(type))==0,
                "verified pre-boss fishing or Angler route remains early in the loaded pack: " + ItemID.Search.GetName(type));
        int hardmode=ProgressionSources.BossTier(graph,NPCID.WallofFlesh);
        foreach (int type in new[] { ItemID.CrystalSerpent, ItemID.Toxikarp, ItemID.Bladetongue,
            ItemID.ScalyTruffle, ItemID.ObsidianSwordfish, ItemID.GreenJellyfish,
            ItemID.HotlineFishingHook, ItemID.FinWings, ItemID.GoldenCrateHard })
            check(anchors.GetValueOrDefault(ItemKey.Crafted(type),-1)==hardmode,
                "verified fishing source keeps its explicit Hardmode gate: " + ItemID.Search.GetName(type));
        int skeletron=ProgressionSources.BossTier(graph,NPCID.SkeletronHead);
        check(anchors.GetValueOrDefault(ItemKey.Crafted(ItemID.DungeonFishingCrate),-1)==skeletron
            && anchors.GetValueOrDefault(ItemKey.Crafted(ItemID.DungeonFishingCrateHard),-1)==Math.Max(hardmode,skeletron),
            "Dungeon crates respect Skeletron and Hardmode together rather than treating every biome crate as pre-boss");
        check(graph.GetTierIndex(ItemKey.Crafted(ItemID.LuckyHorseshoe))==0
            && graph.GetTierIndex(ItemKey.Crafted(ItemID.SailfishBoots))==0,
            "new fishing-crate sources feed the real container index and preserve early exploration alternatives");
        var fishing = new HashSet<int>();
        ProgressionFishingSources.Seed(graph, (type, tier, reason) => fishing.Add(type));
        check(fishing.Contains(ItemID.FishingSeaweed) && !fishing.Contains(ItemID.Seaweed),
            "fishing trash uses the actual catch identity rather than the similarly named turtle pet");
        if (Terraria.ModLoader.ModLoader.TryGetMod("CalamityMod",out var calamity) && calamity.Version==new Version(2,2,4))
            check(anchors.GetValueOrDefault(ItemKey.Crafted(ItemID.Sundial),-1)==0
                && graph.GetTierIndex(ItemKey.Crafted(ItemID.Sundial))==0,
                "installed Calamity 2.2.4 makes Enchanted Sundial an early guaranteed Angler reward without importing obsolete Hotline gates");
        bool hard=Main.hardMode, downed=NPC.downedBoss3;
        ProgressionSources.Anchor(graph,new Dictionary<ItemKey,int>());
        check(Main.hardMode==hard && NPC.downedBoss3==downed,
            "fishing acquisition lookup does not run catches, quests or mutate world progression");
    }
    private static void CheckContainers(Action<bool,string> check,Func<Recipe[],ProgressionGraph> graphFactory)
    {
        var records=(Dictionary<int,List<DropRecord>>)typeof(GameDataIndex).GetField("ContainerDrops",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null);
        bool had=records.TryGetValue(ItemID.LockBox,out var original);
        try
        {
            records[ItemID.LockBox]=new(){new DropRecord(ItemID.IronBar,0,ItemID.LockBox,1,1,1,
                Array.Empty<Terraria.GameContent.ItemDropRules.IItemDropRuleCondition>())};
            var graph=graphFactory(new[]{Recipe.Create(ItemID.CobaltPickaxe).AddIngredient(ItemID.IronBar)});
            graph.AnchorItem(ItemKey.Crafted(ItemID.LockBox),"start");
            check(graph.GetTierIndex(ItemKey.Crafted(ItemID.IronBar))<0,
                "a locked container cannot unlock its contents before its required key is obtainable");
            graph.AnchorItem(ItemKey.Crafted(ItemID.GoldenKey),"bc_fixture_wall");
            check(graph.GetTierIndex(ItemKey.Crafted(ItemID.IronBar))==2
                && graph.GetTierIndex(ItemKey.Crafted(ItemID.CobaltPickaxe))==2,
                "container, key and contents propagate their earliest combined route into recipes and tools");
            graph=graphFactory(new[]{Recipe.Create(ItemID.IronBar).AddIngredient(ItemID.Wood)});
            graph.AnchorItem(ItemKey.Crafted(ItemID.LockBox),"bc_fixture_wall");
            graph.AnchorItem(ItemKey.Crafted(ItemID.GoldenKey),"bc_fixture_wall");
            check(graph.GetTierIndex(ItemKey.Crafted(ItemID.IronBar))==0,
                "an earlier crafting route wins over a later valid chest-opening route");
        }
        finally {if(had) records[ItemID.LockBox]=original;else records.Remove(ItemID.LockBox);}
    }

}
