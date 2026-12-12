using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.CompilerServices;
using AE2ForTerraria.Core;
using AE2ForTerraria.Systems;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.Localization;
using Terraria.ModLoader;

namespace AE2ForTerraria.Progression;

internal sealed record BossEquipmentEntry(int ItemType, string TierName, IReadOnlyList<int> RecipeIndices,
    BossLootSource Loot = null);
internal sealed record BossEquipmentResult(bool StageKnown, bool PartialProgress, string StageName,
    IReadOnlyList<BossEquipmentEntry> Entries, bool IsPreparing = false);

internal static partial class BossEquipment
{
    internal readonly record struct Route(int RecipeIndex, int ItemType, int Tier, bool Accessory);
    internal sealed record StagePlan(ProgressionTier Target, int Prefix, int Current, bool Partial, bool[] Allowed);
    private sealed class Cache
    {
        public IReadOnlyList<Route> Routes;
        public StagePlan Plan;
        public GameCulture Culture;
        public readonly Dictionary<(bool Accessories, bool Earlier, bool Drops), BossEquipmentResult> Results = new();
        public Dictionary<int, BossLootSource> Loot;
        public (bool Expert, bool Master, int Revision) World;
        public (string Id, int Npc, bool? Defeated, bool? Available)[] Bosses;
        public Dictionary<int, int> Materials;
        public IEnumerator<int> MaterialWork;
    }

    private static readonly ConditionalWeakTable<ProgressionGraph, Cache> Caches = new();
    private static readonly BossEquipmentResult Unknown = new(false, true, "", Array.Empty<BossEquipmentEntry>());

    // Consumable throwing weapons count, while ammunition, mining tools, vanity and damage-dealing
    // accessories belong elsewhere. Mod weapons need no particular damage class or base-game ID.
    internal static bool IsEquipment(Item item) => !item.IsAir && !item.vanity && (item.accessory
        || item.damage > 0 && item.useStyle > 0 && item.pick == 0 && item.axe == 0 && item.hammer == 0
        // Coins can have ranged damage and a use animation for the Coin Gun.
        && !ItemID.Sets.CommonCoin[item.type] && (item.ammo == 0 || item.notAmmo));

    public static BossEquipmentResult Read(BossPreparationCatalog bosses, string bossId, bool accessories, bool includeEarlier, bool includeDrops = false)
    {
        if (Main.gameMenu || StorageSystem.Progression is not { } graph || bosses == null) return Unknown;
        return Read(graph, StorageSystem.Recipes, bosses, bossId, accessories, includeEarlier, includeDrops);
    }

    internal static BossEquipmentResult Read(ProgressionGraph graph, RecipeIndex recipes, BossPreparationCatalog bosses,
        string bossId, bool accessories, bool includeEarlier, bool includeDrops = false)
    {
        int selected = bosses.IndexOf(bossId);
        if (selected < 0) return Unknown;
        var order = graph.DefaultOrder.Count == 0 ? graph.Tiers : graph.DefaultOrder;
        var plan = GetPlan(order, bosses, bosses.Entries[selected]);
        if (plan == null) return Unknown;
        string StageName(int index) => graph.Tiers[index].Id == "start"
            ? ModText.Get("Vanilla_start", "开局") : graph.Tiers[index].DisplayName;
        var routes = graph.RequestEquipmentRoutes();
        if (routes == null) return new(true, plan.Partial, StageName(plan.Current), Array.Empty<BossEquipmentEntry>(), true);
        var cache = Caches.GetValue(graph, static _ => new Cache());
        var world = (Main.expertMode, Main.masterMode, GameDataIndex.Revision);
        var flags = bosses.Entries.Select(b => (b.Id, b.NpcType, b.Defeated, b.Available));
        if (!ReferenceEquals(cache.Routes, routes) || cache.Culture != Language.ActiveCulture
            || world != cache.World || cache.Bosses == null || !cache.Bosses.SequenceEqual(flags)
            || cache.Plan?.Target != plan.Target || cache.Plan.Partial != plan.Partial
            || !cache.Plan.Allowed.AsSpan().SequenceEqual(plan.Allowed))
        {
            cache.Results.Clear();
            cache.Loot = null;
            cache.World = world;
            cache.Bosses = flags.ToArray();
            cache.MaterialWork?.Dispose();
            cache.MaterialWork = null;
            cache.Materials = null;
            cache.Plan = plan;
            cache.Routes = routes;
            cache.Culture = Language.ActiveCulture;
        }
        var filter = (accessories, includeEarlier, includeDrops);
        if (cache.Results.TryGetValue(filter, out var existing)) return existing;

        bool hasLaterStage = Array.IndexOf(plan.Allowed, true, plan.Prefix + 1) >= 0;
        if (hasLaterStage && cache.Materials == null)
        {
            cache.Materials = ConfirmedDrops(graph, plan, bosses);
            if (cache.Materials.Count > 0)
                cache.MaterialWork = ExtendMaterials(graph, recipes, plan, cache.Materials).GetEnumerator();
        }
        if (cache.MaterialWork != null)
            return new(true, plan.Partial, StageName(plan.Current), Array.Empty<BossEquipmentEntry>(), true);

        var eligible = new Dictionary<int, List<Route>>();
        foreach (var route in routes)
        {
            if (route.Accessory != accessories) continue;
            var recipe = Main.recipe[route.RecipeIndex];
            if (recipe.Disabled || recipe.createItem.type != route.ItemType) continue;
            int tier = route.Tier;
            if (tier > plan.Prefix)
            {
                // A single bottleneck rank cannot prove that every ingredient was available if the
                // player skipped a boss. Require an independent route for each input in this case.
                if (!hasLaterStage || recipe.Conditions.Count > 0) continue;
                tier = ProvenRecipeTier(graph, recipe, plan.Prefix, cache.Materials);
            }
            tier = AllowedTier(graph, plan, route.ItemType, tier);
            if (tier < 0) continue;
            if (!eligible.TryGetValue(route.ItemType, out var list)) eligible.Add(route.ItemType, list = new());
            list.Add(route with { Tier = tier });
        }
        if (includeDrops)
        {
            cache.Loot ??= EquipmentDrops(graph, plan, bosses, Main.expertMode, Main.masterMode);
            foreach (int type in cache.Loot.Keys)
                if (ContentSamples.ItemsByType[type].accessory == accessories)
                    eligible.TryAdd(type, new());
        }
        var indices = order.Select((tier, index) => (tier.Index, Position: index)).ToDictionary(t => t.Index, t => t.Position);
        var entries = eligible.Select(pair =>
        {
            // A late alternate recipe must not promote starter equipment to a new unlock.
            var loot = includeDrops ? cache.Loot.GetValueOrDefault(pair.Key) : null;
            int first = pair.Value.Count == 0 ? loot.Tier : pair.Value.MinBy(route => indices[route.Tier]).Tier;
            if (loot != null && indices[loot.Tier] < indices[first]) first = loot.Tier;
            return (First: first, Entry: new BossEquipmentEntry(pair.Key, StageName(first),
                pair.Value.Select(route => route.RecipeIndex).ToArray(), loot));
        }).Where(pair => includeEarlier || SameStage(graph.Tiers[pair.First], graph.Tiers[plan.Current]))
          .OrderByDescending(pair => indices[pair.First]).ThenBy(pair => pair.Entry.ItemType)
          .Select(pair => pair.Entry).ToArray();
        return cache.Results[filter] = new(true, plan.Partial, StageName(plan.Current), entries);
    }

    private static bool SameStage(ProgressionTier a, ProgressionTier b)
        => a == b || a.ChecklistRank.HasValue && a.ChecklistRank == b.ChecklistRank;

    internal static StagePlan GetPlan(IReadOnlyList<ProgressionTier> order, BossPreparationCatalog bosses, BossPreparationEntry selection)
    {
        var target = order.FirstOrDefault(t => t.Id == selection.Id);
        if (target == null && !bosses.UsesChecklist && selection.NpcType > 0)
        {
            // A broad event or a guessed encounter order is not an exact boss milestone.
            var matches = order.Where(t => t.Source != "inferred" && t.NpcIds.Contains(selection.NpcType)).ToArray();
            if (matches.Length == 1) target = matches[0];
        }
        if (target == null || order.Count == 0 || order[0].Id != "start") return null;
        bool before = true, partial = order.Where((tier, position) => tier.Index != position).Any();
        int current = order[0].Index;
        var allowed = new bool[order.Count];
        allowed[current] = true;
        foreach (var tier in order)
        {
            if (tier.Id == "start") continue;
            if (tier == target)
            {
                before = false;
                if (!bosses.UsesChecklist && bosses.Entries.Count(b => tier.NpcIds.Contains(b.NpcType)) > 1)
                    partial = true;
                continue;
            }
            if (!before && !SameStage(tier, target)) continue;
            var entry = bosses.Entries.FirstOrDefault(b => b.Id == tier.Id);
            bool? downed = entry?.Defeated;
            if (entry == null)
            {
                var group = bosses.UsesChecklist ? Array.Empty<BossPreparationEntry>()
                    : bosses.Entries.Where(b => tier.NpcIds.Contains(b.NpcType)).ToArray();
                downed = group.Length == 0 ? BossPreparation.ReadFlag(tier.IsDowned, true)
                    : group.All(b => b.Defeated == true);
            }
            if (downed == true) { allowed[tier.Index] = true; current = tier.Index; }
            else partial = true;
        }
        int prefix = 0;
        while (prefix + 1 < allowed.Length && allowed[prefix + 1]) prefix++;
        return new(target, prefix, current, partial || allowed.Skip(prefix + 1).Contains(true), allowed);
    }

    private static int AllowedTier(ProgressionGraph graph, StagePlan plan, int type, int tier)
    {
        if (tier < 0 || !plan.Allowed[tier]) return -1;
        int gate = graph.ExplicitEquipmentStage(type);
        // A later, beaten peer must not mask an earlier, skipped explicit gate.
        return gate >= 0 && !plan.Allowed[gate] ? -1 : Math.Max(gate, tier);
    }

    private static Dictionary<int, int> ConfirmedDrops(ProgressionGraph graph, StagePlan plan, BossPreparationCatalog bosses)
    {
        var result = new Dictionary<int, int>();
        foreach (var tier in graph.DefaultOrder)
        {
            if (tier.Index <= plan.Prefix || !plan.Allowed[tier.Index]) continue;
            foreach (var boss in bosses.Entries)
            {
                if (boss.Defeated != true || boss.NpcType <= 0 || (bosses.UsesChecklist
                    ? boss.Id != tier.Id : !tier.NpcIds.Contains(boss.NpcType))) continue;
                foreach (var drop in GameDataIndex.GetNpcDropRecords(boss.NpcType))
                {
                    if (drop.Conditions.Count != 0 || !(drop.Probability > 0)) continue;
                    int stage = AllowedTier(graph, plan, drop.ItemType, tier.Index);
                    if (stage >= 0) result.TryAdd(drop.ItemType, stage);
                }
            }
        }
        return result;
    }

    // The graph's ordinary rank can cross a missing boss. Start only from proven drops,
    // then relax dependent recipes until no item's earliest proven tier improves.
    internal static IEnumerable<int> ExtendMaterials(ProgressionGraph graph, RecipeIndex recipes, StagePlan plan,
        Dictionary<int, int> materials)
    {
        var pending = new Queue<int>(materials.Keys);
        var queued = new HashSet<int>(materials.Keys);
        while (pending.TryDequeue(out int input))
        {
            queued.Remove(input);
            foreach (int index in recipes.GetRecipesUsing(input))
            {
                yield return index;
                var recipe = Main.recipe[index];
                if (recipe.Disabled || recipe.Conditions.Count != 0) continue;
                int output = recipe.createItem.type;
                int known = graph.GetTierIndex(ItemKey.Crafted(output));
                if (known >= 0 && known <= plan.Prefix) continue;
                int tier = AllowedTier(graph, plan, output, ProvenRecipeTier(graph, recipe, plan.Prefix, materials));
                if (tier < 0 || materials.TryGetValue(output, out int previous) && previous <= tier) continue;
                materials[output] = tier;
                if (queued.Add(output)) pending.Enqueue(output);
            }
        }
    }

    internal static void UpdateMaterials(ProgressionGraph graph)
    {
        if (!Caches.TryGetValue(graph, out var cache) || cache.MaterialWork == null) return;
        // A recipe rebuild or changed anchor retires the route snapshot before we touch Main.recipe.
        if (ReferenceEquals(graph.RequestEquipmentRoutes(), cache.Routes))
        {
            long started = Stopwatch.GetTimestamp();
            while (cache.MaterialWork.MoveNext())
                if (Stopwatch.GetElapsedTime(started).TotalMilliseconds >= 2) return;
        }
        cache.MaterialWork.Dispose();
        cache.MaterialWork = null;
    }

    internal static int ProvenRecipeTier(ProgressionGraph graph, Recipe recipe, int prefix, Dictionary<int, int> materials)
    {
        int Evidence(int type)
        {
            int tier = graph.GetTierIndex(ItemKey.Crafted(type));
            return tier >= 0 && tier <= prefix ? tier : materials.GetValueOrDefault(type, -1);
        }
        bool EarlyStationItem(int type)
        {
            int stage = graph.GetTierIndex(ItemKey.Crafted(type));
            return stage >= 0 && stage <= prefix;
        }
        // Stations after a gap are intentionally omitted; the placed tile alone cannot establish
        // which acquisition route was possible before the selected boss.
        foreach (int tile in recipe.requiredTile)
            if (tile >= 0 && !graph.EquipmentStationKnown(tile, prefix, EarlyStationItem)) return -1;
        int latest = 0;
        foreach (var item in recipe.requiredItem)
        {
            if (item.IsAir) continue;
            int best = Evidence(item.type);
            foreach (int groupId in recipe.acceptedGroups)
                if (RecipeGroup.recipeGroups.TryGetValue(groupId, out var group) && group.ValidItems.Contains(item.type))
                    foreach (int alternate in group.ValidItems)
                    {
                        int stage = Evidence(alternate);
                        if (stage >= 0 && (best < 0 || stage < best)) best = stage;
                    }
            if (best < 0) return -1;
            latest = Math.Max(latest, best);
        }
        return latest;
    }
}

// UpdateUI also runs in single-player inventory autopause. The shared graph advances only when
// the guide requested its cold index; ordinary synchronous callers can finish the same work.
[Autoload(Side = ModSide.Client)]
internal sealed class EquipmentIndexUpdates : ModSystem
{
    public override void UpdateUI(GameTime gameTime)
    {
        if (Main.gameMenu || StorageSystem.Progression is not { } graph) return;
        graph.UpdateEquipmentIndex();
        BossEquipment.UpdateMaterials(graph);
    }
}
