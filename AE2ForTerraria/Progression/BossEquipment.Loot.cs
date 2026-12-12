using System;
using System.Collections.Generic;
using System.Linq;
using AE2ForTerraria.Systems;
using Terraria;
using Terraria.GameContent.ItemDropRules;
using Terraria.ID;

namespace AE2ForTerraria.Progression;

internal sealed record BossLootSource(int Npc, int Bag, int Tier, DropRecord Drop);

internal static partial class BossEquipment
{
    // A reported rate can be conditional. Only accept rules we can prove for this world
    // without executing arbitrary drop callbacks or approximating a skipped milestone.
    internal static bool MatchesWorld(DropRecord drop, bool expert, bool master)
    {
        if (drop.Probability is not (> 0 and <= 1) || drop.StackMax < 1) return false;
        foreach (var condition in drop.Conditions)
        {
            var type = condition?.GetType();
            if (type == typeof(Conditions.IsExpert) && expert || type == typeof(Conditions.NotExpert) && !expert
                || type == typeof(Conditions.IsMasterMode) && master || type == typeof(Conditions.NotMasterMode) && !master)
                continue;
            return false;
        }
        return true;
    }

    internal static Dictionary<int, BossLootSource> EquipmentDrops(ProgressionGraph graph, StagePlan plan,
        BossPreparationCatalog bosses, bool expert, bool master)
    {
        var result = new Dictionary<int, BossLootSource>();
        var order = graph.DefaultOrder.Count == 0 ? graph.Tiers : graph.DefaultOrder;
        var target = bosses.Entries.FirstOrDefault(b => b.Id == plan.Target.Id);
        foreach (var tier in order)
        {
            if (tier == plan.Target || tier.Id == "start" || !plan.Allowed[tier.Index]) continue;
            foreach (var boss in bosses.Entries)
            {
                if (boss.Defeated != true || boss.Available == false || boss.NpcType <= 0
                    || (bosses.UsesChecklist ? boss.Id != tier.Id : !tier.NpcIds.Contains(boss.NpcType))) continue;
                var npcs = bosses.UsesChecklist ? tier.NpcIds.Prepend(boss.NpcType).Distinct() : new[] { boss.NpcType };
                foreach (int npc in npcs)
                {
                    if (npc <= 0 || npc == target?.NpcType || plan.Target.NpcIds.Contains(npc)) continue;
                    foreach (var drop in GameDataIndex.GetNpcDropRecords(npc))
                    {
                        if (!MatchesWorld(drop, expert, master)) continue;
                        if (ItemID.Sets.BossBag[drop.ItemType])
                        {
                            // Prove both edges. A bag name in Checklist metadata is not a drop rule.
                            if (!expert || drop.ItemType == plan.Target.TreasureBag
                                || AllowedTier(graph, plan, drop.ItemType, tier.Index) < 0) continue;
                            foreach (var loot in GameDataIndex.GetContainerDrops(drop.ItemType))
                                if (MatchesWorld(loot, expert, master)) Add(loot, npc, drop.ItemType, tier.Index);
                        }
                        else Add(drop, npc, 0, tier.Index);
                    }
                }
            }
        }
        return result;

        void Add(DropRecord drop, int npc, int bag, int stage)
        {
            int type = drop.ItemType;
            if (result.ContainsKey(type) || !ContentSamples.ItemsByType.TryGetValue(type, out var item)
                || !IsEquipment(item)) return;
            int allowed = AllowedTier(graph, plan, type, stage);
            if (allowed >= 0) result.Add(type, new(npc, bag, allowed, drop));
        }
    }
}
