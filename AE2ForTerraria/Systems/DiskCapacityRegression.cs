using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AE2ForTerraria.Content.Items;
using AE2ForTerraria.Content.Tiles;
using AE2ForTerraria.Core;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.ModLoader.IO;

namespace AE2ForTerraria.Systems;

/// <summary>Boundary, save and transaction checks for identity-limited disks; never loads a world.</summary>
public static class DiskCapacityRegression
{
    public static void Run(Action<bool, string> check)
    {
        CheckVariants(check);
        CheckMultiDeviceCraft(check);
        int[] tiers = { ModContent.ItemType<MEDisk1K>(), ModContent.ItemType<MEDisk4K>(),
            ModContent.ItemType<MEDisk16K>(), ModContent.ItemType<MEDisk64K>() };
        long[] capacities = { 32, 64, 128, 256 };
        var wood = ItemKey.Crafted(ItemID.Wood);
        var stone = ItemKey.Crafted(ItemID.StoneBlock);
        var drive = new MEDiskDriveEntity();
        for (int i = 0; i < tiers.Length; i++)
        {
            drive.Disks[0] = new Item(tiers[i]); drive.RefreshCapacity();
            check(drive.Ledger.MaxTypes == capacities[i] && drive.Ledger.MaxBytes == long.MaxValue
                && drive.Ledger.MaxAmountPerType == int.MaxValue,
                "disk tier " + capacities[i] + " provides identity slots and an independent Int32 quantity limit");
        }
        drive.Disks[0] = new Item(tiers[0]); drive.Disks[1] = new Item(tiers[1]); drive.RefreshCapacity();
        check(drive.Ledger.MaxTypes == 96 && drive.Ledger.MaxAmountPerType == int.MaxValue,
            "mixed ordinary disks add identity slots without multiplying the per-identity limit");
        var ledger = drive.Ledger;
        check(ledger.Insert(wood, int.MaxValue) == int.MaxValue && ledger.Insert(stone, int.MaxValue) == int.MaxValue
            && ledger.StoredTotalAmount == 2L * int.MaxValue,
            "two item identities can each reach Int32 maximum without sharing an aggregate Int32 budget");
        check(ledger.Insert(wood, 1) == 0 && ledger.Insert(wood, 1, simulate: true) == 0,
            "both real and simulated insertion reject excess units of an already full identity");
        ledger.Extract(wood, 3); int revision = ledger.Version;
        check(ledger.Insert(wood, 9, simulate: true) == 3 && ledger.Version == revision
            && ledger.Insert(wood, 9) == 3,
            "partial insertion fills only the three available units and simulation does not mutate the ledger");
        var copy = ledger.Copy();
        check(copy.MaxAmountPerType == int.MaxValue && copy.Insert(wood, 1) == 0,
            "transaction copies retain the per-identity capacity");
        check(!StorageTransaction.TryApply(new List<IMEStorage> { drive },
                new Dictionary<ItemKey, long> { [stone] = 1 }, new Dictionary<ItemKey, long> { [wood] = 1 }, out _)
            && ledger.GetAmount(stone) == int.MaxValue && ledger.GetAmount(wood) == int.MaxValue,
            "crafting cannot bypass a full output identity or consume ingredients on a rejected commit");

        drive.Disks[1].TurnToAir(); drive.RefreshCapacity(); ledger.Clear();
        for (int i = 1; i <= 32; i++) ledger.Insert(ItemKey.Crafted(i), 1);
        check(ledger.StoredTypeCount == 32 && ledger.Insert(ItemKey.Crafted(33), 1) == 0
            && ledger.Insert(ItemKey.Crafted(1), 1) == 1,
            "full type slots reject only new identities while existing identities still accept items");
        var rejected = new Item(33, 7);
        var units = new List<IMEStorage> { drive };
        int beforeVersion = ledger.Version;
        var preview = StorageOperations.PreviewDeposit(units, rejected);
        check(preview.Accepted == 0 && preview.Reason == (Terraria.Localization.Language.ActiveCulture.Name == "en-US"
                ? "Item type slots are full; add a disk to the drive. Existing types can still be stored."
                : "物品类别已满；请右键驱动器加盘，已有类别仍可存入")
            && ledger.Version == beforeVersion && rejected.stack == 7
            && MENetwork.Deposit(units, rejected) == 0 && rejected.stack == 7,
            "full-type preflight gives an add-disk reason without consuming or changing the item");
        check(StorageOperations.PreviewDeposit(units, new Item(1, 7)).Accepted == 7,
            "full-type preflight still accepts an existing identity");
        drive.Filter = new() { 1 }; drive.IsWhitelist = true; drive.MarkFilterDirty();
        check(StorageOperations.PreviewDeposit(units, rejected).Reason == (Terraria.Localization.Language.ActiveCulture.Name == "en-US"
            ? "Every storage device rejects this item through its filters" : "所有存储设备的过滤规则都拒绝此物品"),
            "preflight distinguishes partition refusal from capacity refusal");
        drive.Filter.Clear(); drive.MarkFilterDirty();
        ledger.Restore(ItemKey.Crafted(33), 5);
        check(ledger.StoredTypeCount == 33 && ledger.Insert(ItemKey.Crafted(1), 1) == 0
            && ledger.Extract(ItemKey.Crafted(33), 2) == 2,
            "legacy excess identities are retained and withdrawable while over-capacity drives reject deposits");
        for (int i = 34; i <= 80; i++) ledger.Restore(ItemKey.Crafted(i), 1);
        check(drive.CanReplaceDisk(1, new Item(tiers[0]), out _),
            "an over-capacity saved drive can add one disk even when a second disk is still needed");
        drive.Disks[1] = new Item(tiers[0]); drive.RefreshCapacity();
        check(!drive.CanRemoveDisk(1, out _), "removing capacity from an already over-capacity drive is rejected");
        var saved = new TagCompound(); drive.SaveData(saved);
        var restored = new MEDiskDriveEntity(); restored.LoadData(saved);
        check(restored.Ledger.StoredTypeCount == 80 && restored.Ledger.MaxTypes == 64
            && restored.Ledger.StoredTotalAmount == ledger.StoredTotalAmount,
            "save reload preserves all identities beyond the new type limit without truncation");
        ledger.Clear(); ledger.Restore(wood, (long)int.MaxValue + 17);
        saved = new TagCompound(); drive.SaveData(saved); restored.LoadData(saved);
        check(restored.Ledger.GetAmount(wood) == (long)int.MaxValue + 17
            && restored.Ledger.Insert(wood, 1) == 0 && restored.Ledger.Extract(wood, 17) == 17,
            "old quantities above Int32 maximum survive load and can be withdrawn without wrapping or clipping");

        drive.Disks[0] = new Item(ModContent.ItemType<MEDigitalSingularity>()); drive.RefreshCapacity();
        check(ledger.MaxTypes == long.MaxValue && ledger.MaxAmountPerType == long.MaxValue
            && ledger.Insert(wood, 1) == 1 && !drive.CanReplaceDisk(0, new Item(tiers[3]), out _),
            "digital singularity retains Int64 capacities and cannot be removed while its excess quantity is stored");
        CheckWire(check, ledger, wood);
        foreach (int hidden in new[] { ModContent.ItemType<MECraftingCpu>(), ModContent.ItemType<MEMolecularAssembler>(),
            ModContent.ItemType<MEStorageUnit>(), ModContent.ItemType<MEAccessTerminal>() })
        {
            var item = new Item(hidden);
            check(LegacyContentVisibility.IsHiddenFromCatalog(hidden) && item.ResearchUnlockCount == 0
                && !item.IsAir && item.createTile > 0
                && !Main.recipe.Take(Recipe.numRecipes).Any(r => r != null && !r.Disabled && r.createItem.type == hidden),
                "retired machine " + item.ModItem.Name + " remains loadable and placeable but leaves recipes, research and AE catalogues");
        }
        check(!LegacyContentVisibility.IsHiddenFromCatalog(tiers[0])
            && !LegacyContentVisibility.IsHiddenFromCatalog(ItemID.Wood),
            "legacy catalogue filtering leaves disks and unrelated items visible");
        int terminal=ModContent.ItemType<MECraftingTerminal>();
        check(!LegacyContentVisibility.IsHiddenFromCatalog(terminal)
            && Main.recipe.Take(Recipe.numRecipes).Any(r=>r!=null && !r.Disabled && r.createItem.type==terminal),
            "unified crafting terminal remains obtainable after hiding the legacy access terminal");
    }

    private static void CheckMultiDeviceCraft(Action<bool, string> check)
    {
        var wood = ItemKey.Crafted(ItemID.Wood);
        var stone = ItemKey.Crafted(ItemID.StoneBlock);
        var gel = ItemKey.Crafted(ItemID.Gel);
        var source = new MEStorageUnitEntity { IsWhitelist = true, Filter = new() { wood.Type } };
        source.Ledger.Restore(wood, 4);
        var full = new MEStorageUnitEntity();
        full.Ledger.MaxTypes = 1;
        full.Ledger.Restore(gel, 8);
        var small = new MEStorageUnitEntity();
        small.Ledger.MaxAmountPerType = 2;
        var spare = new MEStorageUnitEntity();
        var units = new List<IMEStorage> { source, source, full, small, spare };
        var consumed = new Dictionary<ItemKey, long> { [wood] = 5 };
        var produced = new Dictionary<ItemKey, long> { [stone] = 4 };
        int sourceVersion = source.Ledger.Version, fullVersion = full.Ledger.Version;

        check(!StorageTransaction.TryApply(units, consumed, produced, out _, out var failure)
            && failure == StorageTransactionFailure.IngredientsChanged
            && source.Ledger.GetAmount(wood) == 4 && source.Ledger.Version == sourceVersion,
            "a repeated storage reference cannot double the available ingredients or commit a partial withdrawal");

        consumed[wood] = 3;
        check(StorageTransaction.TryApply(units, consumed, produced, out _)
            && source.Ledger.GetAmount(wood) == 1 && source.Ledger.GetAmount(stone) == 0
            && small.Ledger.GetAmount(stone) == 2 && spare.Ledger.GetAmount(stone) == 2,
            "multi-device craft respects the source partition and splits output in device order at the quantity limit");
        check(full.Ledger.Version == fullVersion && full.Ledger.GetAmount(gel) == 8
            && source.Ledger.Version == sourceVersion + 1 && small.Ledger.Version == 1 && spare.Ledger.Version == 1,
            "only devices contributing ingredients or accepting output publish a new inventory revision");

        consumed[wood] = 1;
        produced[stone] = long.MaxValue;
        sourceVersion = source.Ledger.Version;
        int smallVersion = small.Ledger.Version, spareVersion = spare.Ledger.Version;
        check(!StorageTransaction.TryApply(units, consumed, produced, out _, out failure)
            && failure == StorageTransactionFailure.OutputRejected
            && source.Ledger.GetAmount(wood) == 1 && source.Ledger.Version == sourceVersion
            && small.Ledger.GetAmount(stone) == 2 && small.Ledger.Version == smallVersion
            && spare.Ledger.GetAmount(stone) == 2 && spare.Ledger.Version == spareVersion
            && full.Ledger.Version == fullVersion,
            "a rejected multi-device output leaves every live quantity and inventory revision intact");
    }

    private static void CheckVariants(Action<bool,string> check)
    {
        Item Custom(int charge)
        {
            var tag = ItemIO.Save(new Item(ItemID.CopperShortsword));
            tag["globalData"] = new List<TagCompound> { new() { ["mod"] = "AE2RegressionMissingGlobal", ["name"] = "Variant",
                ["data"] = new TagCompound { ["charge"] = charge } } };
            return ItemIO.Load(tag);
        }
        var basic = ItemKey.Crafted(ItemID.CopperShortsword);
        var sword = new Item(ItemID.CopperShortsword); sword.Prefix(PrefixID.Legendary);
        var legendary = ItemKey.FromItem(sword); var customA = ItemKey.FromItem(Custom(1)); var customB = ItemKey.FromItem(Custom(2));
        var ledger = new StorageLedger(maxTypes:1) { MaxAmountPerType = int.MaxValue };
        foreach(var key in new[]{basic,legendary,customA,customB}) check(ledger.Insert(key,1) == 1,"new variant fits an occupied base type at full category capacity");
        check(ledger.StoredTypeCount == 1 && ledger.Entries.Count == 4 && ledger.GetTypeAmount(basic.Type) == 4,
            "four exact identities share one category while retaining four independent quantities");
        var drive = new MEDiskDriveEntity(); drive.Disks[0] = new Item(ModContent.ItemType<MEDisk1K>()); drive.RefreshCapacity();
        drive.Ledger.ReplaceContents(ledger);
        var tag = new TagCompound(); drive.SaveData(tag); var loaded = new MEDiskDriveEntity(); loaded.LoadData(tag);
        check(loaded.Ledger.StoredTypeCount == 1 && loaded.Ledger.Entries.Count == 4
            && loaded.Ledger.Entries.All(e => e.Value == 1 && ItemKey.FromItem(e.Key.CreateItem()).Equals(e.Key)),
            "save/reload and ItemIO reconstruction retain every actual prefix and both custom payloads");
        CheckWire(check,ledger,customB);
        ledger.Insert(basic,int.MaxValue);
        check(ledger.GetTypeAmount(basic.Type) == int.MaxValue && ledger.GetAmount(basic) == int.MaxValue - 3
            && ledger.Insert(legendary,1,true) == 0 && ledger.Copy().Insert(customA,1) == 0,
            "all variants share one Int32 quantity budget including simulation and transaction copies");
        check(ledger.Extract(legendary,1) == 1 && ledger.StoredTypeCount == 1 && ledger.Insert(customB,3) == 1,
            "withdrawing one variant frees aggregate quantity but retains the category until every variant is gone");
        ledger.Restore(legendary,100);
        var copy = ledger.Copy();
        check(copy.GetTypeAmount(basic.Type) == (long)int.MaxValue + 100 && copy.GetAmount(legendary) == 100
            && copy.Insert(customA,1) == 0 && copy.Extract(legendary,100) == 100,
            "legacy aggregate excess is kept intact, withdrawable and rejects further deposits");
        copy.Clear(); check(copy.StoredTypeCount == 0 && copy.GetTypeAmount(basic.Type) == 0,"clear removes the category aggregate as well as identity records");
        drive.Disks[0] = new Item(ModContent.ItemType<MEDigitalSingularity>()); drive.RefreshCapacity();
        drive.Ledger.Clear(); drive.Ledger.Restore(basic,int.MaxValue); drive.Ledger.Restore(legendary,1);
        check(!drive.CanReplaceDisk(0,new Item(ModContent.ItemType<MEDisk64K>()),out _),
            "singularity downgrade checks the aggregate even when every individual variant fits Int32");
        var bytes = new StorageLedger(bytesPerType:8,amountPerByte:8,maxTypes:1) { MaxBytes = 9 };
        check(bytes.Insert(basic,4) == 4 && bytes.Insert(legendary,9) == 4 && bytes.UsedBytes == 9,
            "fixed byte storage charges the category overhead once across multiple prefixes");
    }

    private static void CheckWire(Action<bool, string> check, StorageLedger source, ItemKey key)
    {
        using var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, true);
        typeof(MENet).GetMethod("WriteLedger", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { writer, source });
        stream.Position = 0;
        var target = new StorageLedger();
        using var reader = new BinaryReader(stream);
        typeof(MENet).GetMethod("ReadLedgerInto", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { reader, target });
        check(target.MaxAmountPerType == source.MaxAmountPerType && target.MaxTypes == source.MaxTypes
            && target.GetAmount(key) == source.GetAmount(key) && stream.Position == stream.Length,
            "wire ledger round trip preserves per-identity capacity and exact stored quantities");
    }
}
