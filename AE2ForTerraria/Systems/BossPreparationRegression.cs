using System;
using System.Collections.Generic;
using System.Linq;
using AE2ForTerraria.Progression;
using Terraria.ID;
using Terraria.Localization;

namespace AE2ForTerraria.Systems;

internal static class BossPreparationRegression
{
    internal static void Run(Action<bool, string> check)
    {
        bool defeated = false;
        int descriptionCalls = 0;
        var data = new Dictionary<string, object>();
        Dictionary<string, object> Row(string id, int rank, bool boss, Func<bool> downed)
        {
            var fields = new Dictionary<string, object>
            {
                ["displayName"] = id, ["modSource"] = "Regression", ["progression"] = rank,
                ["isBoss"] = boss, ["npcIDs"] = new[] { NPCID.KingSlime }, ["downed"] = downed
            };
            data[id] = fields;
            return fields;
        }
        Row("completed", 1, true, () => true);
        Row("event", 2, false, () => false);
        var next = Row("unknown gate", 3, true, () => defeated);
        next["spawnItems"] = new[] { ItemID.SlimeCrown, 0, ItemID.SuspiciousLookingEye, ItemID.SlimeCrown, int.MaxValue };
        next["spawnInfo"] = (Func<LocalizedText>)(() =>
        {
            descriptionCalls++;
            return Language.GetText("ItemName.SlimeCrown");
        });
        Row("world locked", 4, true, () => false)["available"] = false;
        Row("failed flag", 5, true, () => throw new InvalidOperationException());
        var allowed = Row("known gate", 6, true, () => false);
        allowed["availability"] = (Func<bool>)(() => true);
        allowed["spawnInfo"] = (Func<LocalizedText>)(() => throw new InvalidOperationException());

        var tiers = new List<ProgressionTier>();
        check(new BossChecklistProvider().TryBuildFromData(data, tiers, null),
            "boss preparation accepts the official checklist dictionary shape");
        var catalog = BossPreparation.Build(tiers, inWorld: true);
        int unknown = catalog.IndexOf("bc_unknown gate"), known = catalog.IndexOf("bc_known gate");
        check(catalog.UsesChecklist && catalog.Entries.Count == 5 && catalog.IndexOf("bc_event") < 0
            && catalog.NextInOrderIndex == unknown && catalog.RecommendedIndex == known && catalog.HasUnknown,
            "checklist order distinguishes an unconfirmed mod summon from an explicitly world-available boss");
        var target = catalog.Entries[unknown];
        check(target.Available == null && target.Defeated == false && target.NpcType == NPCID.KingSlime
            && target.SummonItems.SequenceEqual(new int[] { ItemID.SlimeCrown, ItemID.SuspiciousLookingEye }),
            "mod NPC reuse does not borrow vanilla world gates and multi-item summons retain valid distinct links");
        check(descriptionCalls == 0 && target.SpawnInfo == Language.GetTextValue("ItemName.SlimeCrown")
            && target.SpawnInfo.Length > 0 && descriptionCalls == 1
            && catalog.Entries[known].SpawnInfo == "" && catalog.Entries[known].SummonItems.Count == 0,
            "official localized spawn callbacks are lazy, isolated per entry, and can describe itemless encounters");
        check(catalog.Entries[catalog.IndexOf("bc_failed flag")].Defeated == null
            && catalog.Entries[catalog.IndexOf("bc_world locked")].Available == false,
            "a throwing defeat callback is unknown and a registered unavailable encounter is skipped");
        defeated = true;
        check(BossPreparation.Build(tiers, true).NextInOrderIndex == known && target.Defeated == false,
            "a fresh guide read observes world changes without mutating a previously displayed snapshot");
        var menu = BossPreparation.Build(tiers, false);
        check(menu.NextInOrderIndex == -1 && menu.RecommendedIndex == -1 && menu.Entries.All(e => e.Defeated == null && e.Available == null),
            "a menu without an active world cannot advertise an undefeated or summonable target");

        var fallback = BossPreparation.Build(Array.Empty<ProgressionTier>(), true);
        var plant = fallback.Entries.Single(e => e.NpcType == NPCID.Plantera);
        var golem = fallback.Entries.Single(e => e.NpcType == NPCID.Golem);
        check(!fallback.UsesChecklist && fallback.Entries.Count >= 19 && plant.SummonItems.Count == 0 && plant.SpawnInfo.Length > 0
            && golem.SummonItems.SequenceEqual(new int[] { ItemID.LihzahrdAltar, ItemID.LihzahrdPowerCell }),
            "vanilla fallback supplies a bulb encounter without inventing an item and preserves both Golem altar components");
        if (StorageSystem.Progression?.ActiveProviderName == "bosschecklist")
        {
            var actual = BossPreparation.Read();
            check(actual.UsesChecklist && actual.Entries.Any(e => e.SummonItems.Contains(ItemID.SlimeCrown))
                && actual.Entries.Select(e => e.Id).Distinct().Count() == actual.Entries.Count,
                "loaded Boss Checklist entries expose a real Slime Crown summon and unique stable navigation keys");
        }
    }
}
