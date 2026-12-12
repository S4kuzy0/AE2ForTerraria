using System;
using System.Collections.Generic;
using System.Linq;
using AE2ForTerraria.Systems;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace AE2ForTerraria.Progression;

/// <summary>Current drops plus independently verified generation, spawning and conversion routes.</summary>
internal static class ProgressionCalamitySources
{
    private static bool TryGetMod(out Mod mod) => ModLoader.TryGetMod("CalamityMod", out mod);

    private static int Boss(ProgressionGraph graph, Mod mod, params string[] names)
    {
        int[] types = names.Select(name => mod.TryFind<ModNPC>(name, out var npc) ? npc.Type : -1)
            .Where(type => type > 0).ToArray();
        return types.Length == 0 ? -1 : ProgressionSources.BossTier(graph, types);
    }

    private static int Both(int first, int second) => first < 0 || second < 0 ? -1 : Math.Max(first, second);

    internal static int RodOfHarmonyGate(ProgressionGraph graph)
    {
        if (!ModLoader.HasMod("CalamityMod")) return ProgressionSources.BossTier(graph, NPCID.MoonLordCore);
        if (!TryGetMod(out var mod) || !CalamitySourceCompatibility.Supports(mod, "rod-harmony")) return -1;
        // AdjustShimmerRequirements replaces the vanilla lock for this input.
        return Both(Boss(graph, mod, "SupremeCalamitas"), Boss(graph, mod, "AresBody", "ThanatosHead"));
    }

    // Only these material drops use the audited spawn routes. A matching NPC alone does
    // not prove that its other conditional rewards are available.
    private sealed record Habitat(string Npc, string Location, string Details, params string[] Materials);

    private static IEnumerable<Habitat> Habitats(Mod mod)
    {
        var routes = new Habitat[]
        {
            new("Burrower", ModText.Get("CalCavern", "洞穴层"),
                ModText.Get("CalBurrower", "在普通洞穴层寻找，避开灾厄群系。同一时间只会自然出现一只，钨钢诱扰器可提高出现几率。"),
                "MysteriousCircuitry", "DubiousPlating"),
            new("Laserfish", ModText.Get("CalDeepWater", "深渊第 2、3 层水中"),
                ModText.Get("CalLaserfish", "在深渊第 2、3 层水中寻找。下潜前请准备好水下呼吸和照明。"),
                "MysteriousCircuitry"),
            new("RepairUnitCritter", ModText.Get("CalLab", "嘉登实验室"),
                ModText.Get("CalRobot", "在已生成的嘉登实验室附近寻找，例如沉沦之海实验室。保留实验室背景墙和活动空间。"),
                "DraedonPowerCell"),
            new("BloomSlime", ModText.Get("CalCavern", "洞穴层"),
                ModText.Get("CalBloom", "击败亵渎天神后，在洞穴层寻找，避开深渊和沉沦之海。通过掉落取矿无需镐力。"),
                "UelibloomOre"),
            new("ShockstormShuttle", ModText.Get("CalSky", "太空"),
                ModText.Get("CalShuttle", "在困难模式的太空寻找。"),
                "ExodiumCluster")
        };
        foreach (var route in routes)
            if (CalamitySourceCompatibility.Supports(mod, "npc/" + route.Npc))
                yield return route;
    }

    internal static void RegisterHabitats(Acquisition.AcquisitionRegistry registry)
    {
        if (!TryGetMod(out var mod)) return;
        foreach (var route in Habitats(mod))
        {
            if (!mod.TryFind<ModNPC>(route.Npc, out var npc)) continue;
            string existing = registry.GetSpawnCondition(npc.Type);
            registry.RegisterSpawnCondition(npc.Type, string.IsNullOrWhiteSpace(existing)
                ? route.Details : existing + " · " + route.Details);
        }
    }

    private static void SeedMaterials(ProgressionGraph graph, Mod mod, Action<int, int, string> add)
    {
        foreach (var route in Habitats(mod))
        {
            if (!mod.TryFind<ModNPC>(route.Npc, out var npc)) continue;
            int spawn = route.Npc switch
            {
                "BloomSlime" => Boss(graph, mod, "Providence"),
                "ShockstormShuttle" => ProgressionSources.BossTier(graph, NPCID.WallofFlesh),
                "Burrower" or "Laserfish" or "RepairUnitCritter" => 0,
                _ => -1
            };
            if (spawn < 0) continue;
            foreach (var drop in GameDataIndex.GetNpcDropRecords(npc.Type))
            {
                if (drop.Probability is not (> 0 and <= 1) || drop.StackMax < 1
                    || !ContentSamples.ItemsByType.TryGetValue(drop.ItemType, out var item)
                    || item.ModItem?.Mod != mod || !route.Materials.Contains(item.ModItem.Name)) continue;
                int tier = ProgressionSources.DropTier(graph, drop, spawn);
                if (tier < 0) continue;
                string reason = route.Location + " · " + Lang.GetNPCNameValue(npc.Type);
                add(drop.ItemType, tier, reason);
                graph.AddSourceHint(drop.ItemType, reason, npc: npc.Type);
            }
        }
    }

    internal static void Seed(ProgressionGraph graph, Action<int, int, string> add)
    {
        if (!TryGetMod(out var mod)) return;

        void NpcDrops(string name, int spawnGate)
        {
            if (spawnGate < 0 || !mod.TryFind<ModNPC>(name, out var npc)
                || !CalamitySourceCompatibility.Supports(mod, "npc/" + name)) return;
            foreach (var drop in GameDataIndex.GetNpcDropRecords(npc.Type))
            {
                int gate = ProgressionSources.DropTier(graph, drop, spawnGate);
                if (gate >= 0) add(drop.ItemType, gate, ModText.Get("CalWorld", "灾厄世界 / 小怪掉落：") + Lang.GetNPCNameValue(npc.Type));
            }
        }

        // Amplifiers themselves drop cores unconditionally. Other wulfrum
        // enemies' supercharge predicates are not interpreted as generic gates.
        NpcDrops("WulfrumAmplifier", 0);
        NpcDrops("Stormlion", 0);
        NpcDrops("LuminousCorvina", 0);
        NpcDrops("DevilFish", 0);
        NpcDrops("ChaoticPuffer", 0);
        NpcDrops("AeroSlime", Boss(graph, mod, "HiveMind", "PerforatorHive"));

        SeedMaterials(graph, mod, add);

        int[] mechs = new[]
        {
            ProgressionSources.BossTier(graph, NPCID.TheDestroyer),
            ProgressionSources.BossTier(graph, NPCID.Retinazer),
            ProgressionSources.BossTier(graph, NPCID.SkeletronPrime)
        };
        int secondMech = mechs.Any(tier => tier < 0) ? -1 : mechs.OrderBy(tier => tier).ElementAt(1);
        NpcDrops("CryoSlime", Both(Boss(graph, mod, "Cryogen"), secondMech));

        // Lumenyl, Depth Cells and Scoria now follow the registered drops above.
        // The native Ice Mimic spawn route also reads its current replacement rules.
    }

    internal static List<ProgressionWorldSources.AcquisitionRoute> Routes(ProgressionGraph graph)
    {
        var result = new List<ProgressionWorldSources.AcquisitionRoute>();
        if (!TryGetMod(out var mod) || !CalamitySourceCompatibility.Supports(mod, "blood-orb")
            || !mod.TryFind<ModItem>("BloodOrb", out var orb) || !mod.TryFind<ModNPC>("HorribleHog", out var hog)) return result;
        int eye = ProgressionSources.BossTier(graph, NPCID.EyeofCthulhu);
        foreach(var drop in GameDataIndex.GetNpcDropRecords(hog.Type).Where(drop=>drop.ItemType==orb.Type))
        {
            int dropGate = ProgressionSources.DropTier(graph,drop,eye);
            if (dropGate < 0) continue;
            foreach (int powder in new[] { ItemID.VilePowder, ItemID.ViciousPowder })
                result.Add(new(orb.Type, dropGate, new[] { powder },
                    ModText.Get("CalOrb", "灾厄：克苏鲁之眼后，夜间用邪恶粉末把天然猪猪变为恐惧之猪，击杀取得血珠；不要求血月"),Drop:drop));
        }
        return result;
    }

    internal static List<ProgressionSources.MiningRoute> MiningRoutes(ProgressionGraph graph)
    {
        var result = new List<ProgressionSources.MiningRoute>();
        if (!TryGetMod(out var mod)) return result;

        void Ore(string name, int gate, string reason)
        {
            if (gate < 0 || !mod.TryFind<ModItem>(name, out var item) || item.Item.createTile < 0) return;
            var tile = TileLoader.GetTile(item.Item.createTile);
            if (tile == null) return;
            var conditions = new List<AdaptivePredicate.Formula>();
            var methods = mod.GetContent<GlobalTile>().Select(global => global.GetType().GetMethod(nameof(GlobalTile.CanKillTile),
                    new[] { typeof(int), typeof(int), typeof(int), typeof(bool).MakeByRefType() }))
                .Prepend(tile.GetType().GetMethod(nameof(ModTile.CanKillTile), new[] { typeof(int), typeof(int), typeof(bool).MakeByRefType() }));
            foreach (var method in methods)
            {
                if (!AdaptiveProgressionConditions.TryRead(method, out var condition))
                { CalamitySourceCompatibility.WarnUnsupported(mod, "mining/" + name, "CanKillTile cannot be established"); return; }
                conditions.Add(condition);
            }
            int currentGate = AdaptiveProgressionConditions.Earliest(graph, conditions, gate);
            if (currentGate >= 0) result.Add(new(item.Type, currentGate, tile.MinPick, reason,conditions.ToArray()));
            else CalamitySourceCompatibility.WarnUnsupported(mod, "mining/" + name, "the current mining predicate has an unknown gate");
        }

        // Sunken Sea mining lost its Desert Scourge lock in 2.0.2.001.
        if (CalamitySourceCompatibility.Supports(mod, "sunken-sea"))
            foreach (string name in new[] { "Navystone", "EutrophicSand", "HardenedEutrophicSand", "SeaPrism", "PrismShard" })
                Ore(name, 0, ModText.Get("CalSea", "灾厄沉沦之海天然生成（按当前挖掘条件）"));
        if (CalamitySourceCompatibility.Supports(mod, "aerialite-generation"))
        {
            if (CalamitySourceCompatibility.Supports(mod, "aerialite-hive"))
                Ore("AerialiteOre", Boss(graph, mod, "HiveMind"), ModText.Get("CalHive", "灾厄：腐巢意志后，空岛天蓝矿注魔"));
            if (CalamitySourceCompatibility.Supports(mod, "aerialite-perforator"))
                Ore("AerialiteOre", Boss(graph, mod, "PerforatorHive"), ModText.Get("CalPerforators", "灾厄：血肉宿主后，空岛天蓝矿注魔"));
        }

        // Cryogen creates the ore immediately. The two-mech requirement belongs
        // to Cryo Slime spawning, not ore generation; tools are checked separately.
        if (CalamitySourceCompatibility.Supports(mod, "cryonic-ore"))
            Ore("CryonicOre", Boss(graph, mod, "Cryogen"), ModText.Get("CalCryonic", "灾厄：极地之灵后生成寒元矿脉"));
        if (CalamitySourceCompatibility.Supports(mod, "uelibloom-ore"))
            Ore("UelibloomOre", Boss(graph, mod, "Providence"), ModText.Get("CalUelibloom", "普通流程首次击败亵渎天神后，在泥块中生成龙蒿矿"));
        // Scoria exists on world creation; only the tool limits mining it.
        if (CalamitySourceCompatibility.Supports(mod, "scoria-ore"))
            Ore("ScoriaOre", 0, ModText.Get("CalAbyss", "灾厄深渊天然熔渣矿脉"));
        return result;
    }
}
