using System;
using System.Collections.Generic;
using System.Linq;
using AE2ForTerraria.Core;
using AE2ForTerraria.Systems;
using Terraria;
using Terraria.GameContent.Events;
using Terraria.ID;
using Terraria.Localization;

namespace AE2ForTerraria.Progression;

internal sealed record BossPreparationEntry(string Id, string Name, int NpcType, IReadOnlyList<int> SummonItems,
    bool? Defeated, bool? Available, Lazy<string> Description)
{
    public string SpawnInfo => Description.Value;
}

internal sealed class BossPreparationCatalog
{
    public IReadOnlyList<BossPreparationEntry> Entries { get; }
    public bool UsesChecklist { get; }
    public int RecommendedIndex { get; }
    public int NextInOrderIndex { get; }
    public bool HasUnknown { get; }

    internal BossPreparationCatalog(List<BossPreparationEntry> entries, bool usesChecklist)
    {
        Entries = entries.AsReadOnly();
        UsesChecklist = usesChecklist;
        RecommendedIndex = entries.FindIndex(boss => boss.Defeated == false && boss.Available == true);
        NextInOrderIndex = entries.FindIndex(boss => boss.Defeated == false && boss.Available != false);
        HasUnknown = entries.Exists(boss => boss.Defeated == null || boss.Defeated == false && boss.Available == null);
    }

    public int IndexOf(string id)
    {
        for (int i = 0; i < Entries.Count; i++)
            if (Entries[i].Id == id) return i;
        return -1;
    }
}

internal static class BossPreparation
{
    internal sealed record ChecklistFields(string ModSource, Func<string> Name, Func<string> SpawnInfo, Func<bool> Available);
    private sealed record VanillaBoss(int Npc, Func<bool> Downed, Func<bool> WorldGate, string Route, params int[] Items);

    // World gates describe ordinary in-world progression. Biome, time, items and encounter conditions
    // are explained separately; the guide never attempts to spawn an NPC or write a downed flag.
    private static bool Hardmode() => Main.hardMode;
    private static bool AllMechs() => NPC.downedMechBoss1 && NPC.downedMechBoss2 && NPC.downedMechBoss3;
    private static readonly VanillaBoss[] Vanilla =
    {
        new(NPCID.KingSlime, () => NPC.downedSlimeKing, () => true, "BossPrepCrown", ItemID.SlimeCrown),
        new(NPCID.EyeofCthulhu, () => NPC.downedBoss1, () => true, "BossPrepNight", ItemID.SuspiciousLookingEye),
        new(NPCID.EaterofWorldsHead, () => NPC.downedBoss2, () => !WorldGen.crimson || Main.drunkWorld || Hardmode(), "BossPrepWorm", ItemID.WormFood),
        new(NPCID.BrainofCthulhu, () => NPC.downedBoss2, () => WorldGen.crimson || Main.drunkWorld || Hardmode(), "BossPrepBrain", ItemID.BloodySpine),
        new(NPCID.QueenBee, () => NPC.downedQueenBee, () => true, "BossPrepBee", ItemID.Abeemination),
        new(NPCID.SkeletronHead, () => NPC.downedBoss3, () => true, "BossPrepSkeleton", ItemID.ClothierVoodooDoll),
        new(NPCID.Deerclops, () => NPC.downedDeerclops, () => true, "BossPrepDeer", ItemID.DeerThing),
        new(NPCID.WallofFlesh, Hardmode, () => true, "BossPrepWall", ItemID.GuideVoodooDoll),
        new(NPCID.QueenSlimeBoss, () => NPC.downedQueenSlime, Hardmode, "BossPrepQueen", ItemID.QueenSlimeCrystal),
        new(NPCID.Retinazer, () => NPC.downedMechBoss2, Hardmode, "BossPrepNight", ItemID.MechanicalEye),
        new(NPCID.TheDestroyer, () => NPC.downedMechBoss1, Hardmode, "BossPrepNight", ItemID.MechanicalWorm),
        new(NPCID.SkeletronPrime, () => NPC.downedMechBoss3, Hardmode, "BossPrepNight", ItemID.MechanicalSkull),
        new(NPCID.Plantera, () => NPC.downedPlantBoss, AllMechs, "BossPrepPlant"),
        new(NPCID.Golem, () => NPC.downedGolemBoss, () => NPC.downedPlantBoss, "BossPrepGolem", ItemID.LihzahrdAltar, ItemID.LihzahrdPowerCell),
        new(NPCID.DukeFishron, () => NPC.downedFishron, Hardmode, "BossPrepFishron", ItemID.TruffleWorm),
        new(NPCID.HallowBoss, () => NPC.downedEmpressOfLight, () => NPC.downedPlantBoss, "BossPrepEmpress", ItemID.EmpressButterfly),
        new(NPCID.DD2Betsy, () => DD2Event.DownedInvasionT3, () => NPC.downedGolemBoss, "BossPrepBetsy", ItemID.DD2ElderCrystal, ItemID.DD2ElderCrystalStand),
        new(NPCID.CultistBoss, () => NPC.downedAncientCultist, () => NPC.downedBoss3 && NPC.downedGolemBoss, "BossPrepCultist"),
        new(NPCID.MoonLordCore, () => NPC.downedMoonlord, () => NPC.downedGolemBoss, "BossPrepMoon", ItemID.CelestialSigil)
    };

    internal static ChecklistFields ReadChecklistFields(IReadOnlyDictionary<string, object> info)
    {
        if (info.GetValueOrDefault("isBoss") is not true) return null;
        Func<string> Text(object value) => value switch
        {
            LocalizedText label => () => label.Value,
            Func<LocalizedText> get => () => get()?.Value,
            string literal => () => literal,
            _ => null
        };
        // The current official dictionary omits availability. Only accept an explicitly supplied
        // predicate/value if an API version includes it; a modded entry may otherwise stay unknown.
        object available = info.GetValueOrDefault("availability") ?? info.GetValueOrDefault("available");
        Func<bool> gate = available switch { Func<bool> callback => callback, bool value => () => value, _ => null };
        return new(info.GetValueOrDefault("modSource") as string, Text(info.GetValueOrDefault("displayName")),
            Text(info.GetValueOrDefault("spawnInfo")), gate);
    }

    public static BossPreparationCatalog Read()
        => Build(StorageSystem.Progression?.DefaultOrder ?? Array.Empty<ProgressionTier>(), !Main.gameMenu);

    internal static BossPreparationCatalog Build(IEnumerable<ProgressionTier> tiers, bool inWorld)
    {
        var entries = new List<BossPreparationEntry>();
        foreach (var tier in tiers)
        {
            if (tier.Preparation is not { } fields) continue;
            VanillaBoss rule = fields.ModSource == "Terraria"
                ? Array.Find(Vanilla, boss => tier.NpcIds.Contains(boss.Npc)) : null;
            var items = tier.SpawnItems.Where(SavedItemGuard.IsSelectableFilterType).Distinct().ToArray();
            entries.Add(new(tier.Id, SafeText(fields.Name) ?? tier.DisplayName, rule?.Npc ?? tier.NpcIds.FirstOrDefault(),
                items, ReadFlag(tier.IsDowned, inWorld), ReadFlag(fields.Available ?? rule?.WorldGate, inWorld),
                new(() => (inWorld ? SafeText(fields.SpawnInfo) : null) ?? tier.SpawnInfo ?? Route(rule?.Route))));
        }
        if (entries.Count > 0) return new(entries, true);
        foreach (var boss in Vanilla)
        {
            string name = boss.Npc switch
            {
                NPCID.Retinazer => Language.GetTextValue("Enemies.TheTwins"),
                NPCID.MoonLordCore => Language.GetTextValue("Enemies.MoonLord"),
                _ => Lang.GetNPCNameValue(boss.Npc)
            };
            entries.Add(new("Terraria/" + NPCID.Search.GetName(boss.Npc), name, boss.Npc,
                boss.Items.Where(SavedItemGuard.IsSelectableFilterType).ToArray(), ReadFlag(boss.Downed, inWorld),
                ReadFlag(boss.WorldGate, inWorld), new(() => Route(boss.Route))));
        }
        return new(entries, false);
    }

    internal static bool? ReadFlag(Func<bool> get, bool inWorld)
    {
        if (!inWorld || get == null) return null;
        try { return get(); }
        catch (Exception ex) when (ex is not OutOfMemoryException && ex is not AccessViolationException) { return null; }
    }

    private static string SafeText(Func<string> get)
    {
        try
        {
            string text = get?.Invoke();
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException && ex is not AccessViolationException) { return null; }
    }

    private static string Route(string key) => key switch
    {
            "BossPrepCrown" => ModText.Get("BossPrepCrown", "使用史莱姆王冠，也可在史莱姆雨期间击败足够多的史莱姆。"),
            "BossPrepNight" => ModText.Get("BossPrepNight", "夜间使用召唤物。"),
            "BossPrepWorm" => ModText.Get("BossPrepWorm", "在腐化之地使用蠕虫诱饵，或摧毁第三颗暗影珠。"),
            "BossPrepBrain" => ModText.Get("BossPrepBrain", "在猩红之地使用血腥脊椎，或摧毁第三颗猩红之心。"),
            "BossPrepBee" => ModText.Get("BossPrepBee", "在丛林使用憎恶之蜂，或破坏地下蜂巢的幼虫。"),
            "BossPrepSkeleton" => ModText.Get("BossPrepSkeleton", "夜间与地牢入口的老人交谈并选择诅咒。再次挑战也可在夜间装备服装商巫毒娃娃后击败服装商。"),
            "BossPrepDeer" => ModText.Get("BossPrepDeer", "在雪原使用鹿华。"),
            "BossPrepWall" => ModText.Get("BossPrepWall", "向导存活时，在地狱把向导巫毒娃娃丢进熔岩；也可让向导本人在地狱的熔岩中死亡。"),
            "BossPrepQueen" => ModText.Get("BossPrepQueen", "在神圣之地使用明胶水晶。"),
            "BossPrepPlant" => ModText.Get("BossPrepPlant", "击败三位机械 Boss 后，在地下丛林寻找并打破世纪之花花苞。"),
            "BossPrepGolem" => ModText.Get("BossPrepGolem", "击败世纪之花后，携带丛林蜥蜴电池，右键丛林神庙里的丛林蜥蜴祭坛。"),
            "BossPrepFishron" => ModText.Get("BossPrepFishron", "用松露虫作鱼饵，在海洋垂钓。"),
            "BossPrepEmpress" => ModText.Get("BossPrepEmpress", "击败世纪之花后，夜间在地表神圣之地寻找并击败七彩草蛉；捕捉后也可放出再击败。"),
            "BossPrepBetsy" => ModText.Get("BossPrepBetsy", "击败石巨人后，放置埃特尼亚水晶座并消耗埃特尼亚水晶开启撒旦军队，在第三阶最后一波迎战。"),
            "BossPrepCultist" => ModText.Get("BossPrepCultist", "击败石巨人后，击败地牢入口的四名邪教徒。"),
            "BossPrepMoon" => ModText.Get("BossPrepMoon", "摧毁四根天界柱；也可在击败石巨人后满足事件条件时使用天界符。"),
            _ => string.Empty
    };
}
