using System;
using System.Collections.Generic;
using AE2ForTerraria.Content.Tiles;
using Terraria;

namespace AE2ForTerraria.Core;

/// <summary>A one-time network stock target for one specific root recipe.</summary>
internal sealed record CraftingGoal(Recipe Recipe, long Target, IReadOnlyDictionary<int, Recipe> Materials = null)
{
    internal static long Missing(int itemType, long target, IReadOnlyDictionary<ItemKey, long> stock, IEnumerable<MECraftingCpuEntity> hosts,
        MECraftingCpuEntity.Job ignored = null)
    {
        long missing = Math.Max(0, target);
        foreach (var entry in stock)
            if (entry.Key.Type == itemType)
                missing -= Math.Clamp(entry.Value, 0, missing);
        return MissingAfterOrders(itemType, missing, hosts, ignored);
    }

    internal static long MissingAfterOrders(int itemType, long missing, IEnumerable<MECraftingCpuEntity> hosts,
        MECraftingCpuEntity.Job ignored = null)
    {
        if (missing <= 0) return 0;
        foreach (var host in hosts)
            foreach (var job in host.Jobs)
                if (job != ignored && job.Key.Type == itemType
                    && (!host.OutputToInventory || string.IsNullOrEmpty(job.RequestedBy)))
                    missing -= Math.Clamp(job.Remaining, 0, missing);
        return missing;
    }

    internal bool Allows(Recipe candidate)
    {
        int type = candidate.createItem.type;
        if (type == Recipe.createItem.type) return ReferenceEquals(candidate, Recipe);
        // A null route means consume existing stock only, never synthesize this material.
        return Materials == null || !Materials.TryGetValue(type, out var chosen) || ReferenceEquals(chosen, candidate);
    }
}
