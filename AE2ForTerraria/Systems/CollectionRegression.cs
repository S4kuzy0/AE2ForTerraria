using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using AE2ForTerraria.Content.Tiles;
using AE2ForTerraria.Core;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace AE2ForTerraria.Systems;

internal static class CollectionRegression
{
    internal static void Run(Action<bool, string> check)
    {
        var woodGroup = RecipeGroup.recipeGroups.First(pair => pair.Value.ValidItems.Contains(ItemID.Wood)
            && pair.Value.ValidItems.Count > 1);
        int alternate = woodGroup.Value.ValidItems.First(type => type != ItemID.Wood && SavedItemGuard.IsSelectableFilterType(type));
        MaterialNeed[] mixed = { new(ItemID.Wood, woodGroup.Key, 2), new(alternate, woodGroup.Key, 1), new(ItemID.Wood, -1, 2) };
        check(MaterialNeed.TryMerge(mixed, out var merged) && merged.Length == 2 && merged[0].Group == -1 && merged[1].Count == 3,
            "concrete and alternative requirements are merged separately with exact demand first");
        var quota = new CollectionQuota(mixed, new Dictionary<int, long>());
        quota.Deposited(ItemID.Wood, 2);
        check(quota.Remaining == 3 && quota.Limit(alternate) == 3 && quota.Limit(ItemID.Wood) == 3 && quota.Limit(ItemID.Gel) == 0,
            "after exact wood is satisfied all members share the group's one remaining count");
        quota.Reconcile(new Dictionary<ItemKey, long> { [ItemKey.Crafted(ItemID.Wood)] = 2, [ItemKey.Crafted(alternate)] = 2 });
        quota.Reconcile(new Dictionary<ItemKey, long>());
        check(quota.Remaining == 1 && quota.Stored == 2 && quota.Limit(alternate) == 1,
            "other real deposits credit missing ingredients once and withdrawals do not restart a quota");
        check(!MaterialNeed.TryMerge(new MaterialNeed[] { new(0, -1, 1) }, out _)
            && !MaterialNeed.TryMerge(new MaterialNeed[] { new(ItemID.Wood, -2, 3) }, out _)
            && !MaterialNeed.TryMerge(new MaterialNeed[] { new(ItemID.Wood, -1, 0) }, out _)
            && !MaterialNeed.TryMerge(new MaterialNeed[] { new(ItemID.Wood, -1, long.MaxValue), new(ItemID.Gel, -1, 1) }, out _),
            "invalid identities, groups, nonpositive quantities and aggregate overflow are rejected");
        var fingerprint = MaterialNeed.Fingerprint(new Dictionary<int, long> { [ItemID.Wood] = 1, [ItemID.Gel] = 2 });
        check(fingerprint.SequenceEqual(MaterialNeed.Fingerprint(new Dictionary<int, long> { [ItemID.Gel] = 2, [ItemID.Wood] = 1 })),
            "collection inventory fingerprint ignores item enumeration order");
        using (var payload = new MemoryStream())
        {
            using var writer = new BinaryWriter(payload, System.Text.Encoding.UTF8, true);
            using var reader = new BinaryReader(payload, System.Text.Encoding.UTF8, true);
            MENet.WriteNeeds(writer, mixed, fingerprint); payload.Position = 0;
            check(MENet.TryReadNeeds(reader, out var decoded, out var received) && decoded.SequenceEqual(merged)
                && received.SequenceEqual(fingerprint) && payload.Position == payload.Length,
                "collection packet preserves every group, count and inventory proof");
            payload.Position = 0; writer.Write((ushort)(MaterialNeed.MaxEntries + 1)); payload.Position = 0;
            check(!MENet.TryReadNeeds(reader, out _, out _) && payload.Position == 2,
                "oversized requests are rejected before reading the body");
        }
        CheckDevices(check, woodGroup.Key, alternate);
    }

    private static void CheckDevices(Action<bool, string> check, int group, int alternate)
    {
        using var world = new RegressionWorld();
        var terminal = world.Place(new MECraftingTerminalEntity(), ModContent.TileType<MECraftingTerminalTile>(), 40, 40);
        var unit = world.Place(new MEStorageUnitEntity(), ModContent.TileType<MEStorageUnitTile>(), 41, 40);
        var a = world.Place(new MEDropCollectorEntity(), ModContent.TileType<MEDropCollectorTile>(), 42, 40);
        var b = world.Place(new MEDropCollectorEntity(), ModContent.TileType<MEDropCollectorTile>(), 43, 40);
        var point = terminal.Position;
        var anchor = MENetwork.CanonicalAnchor(MENetwork.Collect(point.X, point.Y));
        var owner = new Player { name = "Test owner", active = true };
        var guest = new Player { name = "Test guest", active = true };
        NetworkRegistry.TryClaim(anchor, owner.name);
        NetworkRegistry.SetLevel(anchor, guest.name, NetworkRegistry.LevelUse);
        byte[] Snapshot() => MaterialNeed.Fingerprint(MaterialNeed.Totals(MENetwork.Aggregate(MENetwork.CollectStorage(point.X, point.Y))));
        bool Start(Player player, MaterialNeed[] lines, byte[] snapshot = null)
            => DropCollectionOrder.Start(point, player, lines, snapshot ?? Snapshot(), out _);
        CollectionStatus Status() => DropCollectionOrder.Inspect(point);
        MaterialNeed[] need = { new(ItemID.Wood, group, 3), new(ItemID.Gel, -1, 2) };
        var before = Snapshot();
        unit.Ledger.Insert(ItemKey.Crafted(ItemID.StoneBlock), 1);
        check(!Start(guest, need) && !Start(owner, need, before) && !Status().Active,
            "use permission and a stale terminal preview cannot change active collector filters");
        a.Enabled = b.Enabled = false;
        check(!Start(owner, need) && !b.Enabled && !a.Enabled, "no task turns disabled collectors on");
        a.Enabled = b.Enabled = true;
        a.Filter = new() { ItemID.Gel }; b.Filter = new() { ItemID.Gel };
        a.MarkFilterDirty(); b.MarkFilterDirty();
        check(!Start(owner, new MaterialNeed[] { new(ItemID.Gel, -1, 1) }),
            "fully blacklisted collection requests are refused without changing any device");
        check(Start(owner, need) && Status() is { Active: true, Devices: 2, Requested: 5, Excluded: 1 }
            && ReferenceEquals(a.Collection, b.Collection) && !Start(owner, need),
            "the network owns one temporary order across two devices and reports partially excluded lines");
        int id = Status().Id;
        check(!DropCollectionOrder.Stop(point, guest, id) && !DropCollectionOrder.Stop(point, owner, id + 1)
            && Status().Id == id, "only a manager with a current task id may restore filters");
        var oldItems = Main.item;
        try
        {
            Main.item = Enumerable.Range(0, oldItems.Length).Select(_ => new Item()).ToArray();
            Item Drop(int slot, int type, int stack, int delay = 0, int distance = 0)
                => Main.item[slot] = new Item(type, stack) { active = true, position = new Vector2(42 * 16 + distance, 40 * 16), noGrabDelay = delay };
            void Scan() { for (int i = 0; i < 15; i++) { a.Update(); b.Update(); } }
            var delayed = Drop(0, ItemID.Wood, 5, 40);
            var far = Drop(1, ItemID.Wood, 5, distance: 12000);
            var stone = Drop(2, ItemID.StoneBlock, 5);
            var gel = Drop(3, ItemID.Gel, 6);
            var material = Drop(4, alternate, 8);
            unit.Ledger.MaxTypes = unit.Ledger.StoredTypeCount;
            Scan();
            check(Status().Full && Status().Remaining == 5 && material.active && material.stack == 8,
                "a full network never voids a requested ground stack in quota mode");
            unit.Ledger.MaxTypes = 100;
            Scan();
            check(delayed.stack == 5 && far.stack == 5 && stone.stack == 5 && gel.stack == 6 && material.stack == 5
                && unit.Ledger.GetTypeAmount(alternate) == 3 && Status() is { Remaining: 2, Stored: 3 },
                "two collectors share partial group pickup, preserve excess and respect delay, range and blacklist");
            check(Status().Outstanding.SequenceEqual(new MaterialNeed[] { new(ItemID.Gel, -1, 2) })
                && DropCollectionOrder.Inspect(point, includeLines: false).Outstanding == null,
                "managers see actual outstanding materials while the small device view omits the detailed list");
            unit.Ledger.Insert(ItemKey.Crafted(ItemID.Gel), 1);
            b.IsBlacklist = false; b.Filter = new() { ItemID.StoneBlock }; b.MarkFilterDirty();
            Scan();
            check(gel.stack == 5 && unit.Ledger.GetTypeAmount(ItemID.Gel) == 2 && Status() is { Remaining: 0, Stored: 4 },
                "concurrent external arrivals count toward the outstanding target without overstating collector deposits");
            unit.Ledger.Extract(ItemKey.Crafted(ItemID.Gel), 2);
            Scan();
            check(Status().Active && stone.stack == 5 && gel.stack == 5 && material.stack == 5 && Status().Remaining == 0,
                "a finished order waits instead of resuming broad pickup or collecting replacements after a withdrawal");
            var tag = new TagCompound();
            b.SaveData(tag); var reloaded = new MEDropCollectorEntity(); reloaded.LoadData(tag);
            check(reloaded.Collection == null && !reloaded.IsBlacklist && reloaded.Filter.SequenceEqual(new[] { (int)ItemID.StoneBlock }),
                "only the original filter survives saving and loading");
            check(DropCollectionOrder.Stop(b.Position, owner, id) && a.Collection == null && b.Collection == null
                && !b.IsBlacklist && b.Allows(ItemID.StoneBlock) && !b.Allows(ItemID.Gel) && !a.Allows(ItemID.Gel),
                "restore from either device releases the whole order without replacing personal filters");
            check(Start(owner, need) && Status().Id != id && !DropCollectionOrder.Stop(point, owner, id),
                "late stop events cannot cancel a later task");
            owner.active = false;
            Scan();
            check(a.Collection == null && b.Collection == null, "a departed owner releases an order");
            owner.active = true;
            check(Start(owner, need), "a connected manager can start a fresh task after the original order ended");
            NetworkRegistry.SetLevel(anchor, guest.name, NetworkRegistry.LevelManage);
            check(DropCollectionOrder.Stop(point, owner, Status().Id) && Start(guest, need),
                "another authorized manager can begin a fresh order");
            NetworkRegistry.SetLevel(anchor, guest.name, NetworkRegistry.LevelUse);
            Scan();
            check(a.Collection == null && b.Collection == null, "revoking the initiating player's management access clears the temporary order");
            check(Start(owner, need), "a manager can replace an order released after an access change");
            world.ClearTile(point.X, point.Y);
            Scan();
            check(a.Collection == null && b.Collection == null, "removing the requesting terminal releases its filters");
        }
        finally { Main.item = oldItems; }
    }
}
