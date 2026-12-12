using System;
using System.Collections.Generic;
using System.Linq;
using AE2ForTerraria.Content.Tiles;
using AE2ForTerraria.Core;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.ID;
using Terraria.ModLoader;

namespace AE2ForTerraria.Systems;

internal readonly record struct CollectionStatus(int Id, int Devices, long Requested, long Stored, long Remaining,
    int Excluded, bool Full, MaterialNeed[] Outstanding = null)
{
    internal bool Active => Id > 0;
}

/// <summary>One temporary filter shared by the enabled collectors of an authorized network.
/// No changes to saved filters, enabled switches, collection radii or world data.</summary>
internal sealed class DropCollectionOrder
{
    private static int _sequence;
    private readonly Point16 _anchor, _terminal;
    private readonly Player _owner;
    private readonly string _ownerName;
    private readonly MEDropCollectorEntity[] _devices;
    internal readonly CollectionQuota Quota;
    internal readonly int Id;

    private DropCollectionOrder(Point16 anchor, Point16 terminal, Player owner, MEDropCollectorEntity[] devices, CollectionQuota quota)
    {
        _anchor = anchor; _terminal = terminal; _owner = owner; _ownerName = owner.name;
        _devices = devices;
        Quota = quota;
        Id = _sequence = _sequence == int.MaxValue ? 1 : _sequence + 1;
        foreach (var device in devices) { device.Collection = this; device.OrderBlocked = false; }
    }

    internal static bool IsTerminal(Point16 point)
    {
        if (!WorldGen.InWorld(point.X, point.Y, 0)) return false;
        var tile = Main.tile[point.X, point.Y];
        if (!tile.HasTile) return false;
        int type = MachineTiles.CanonicalType(tile.TileType);
        return type == ModContent.TileType<MECraftingTerminalTile>() || type == ModContent.TileType<MEAccessTerminalTile>();
    }

    private static bool CanManage(Point16 anchor, Point16 point, Player player)
    {
        if (anchor.X < 0 || player is not { active: true } || string.IsNullOrWhiteSpace(player.name)) return false;
        if (NetworkRegistry.GetLevel(anchor, player.name) >= NetworkRegistry.LevelManage) return true;
        return NetworkRegistry.GetOwner(anchor) == null
            && (Vector2.DistanceSquared(player.Center, point.ToWorldCoordinates()) <= 512f * 512f
                || Main.netMode == NetmodeID.Server && MENet.HasNearbyReadEntrance(point, player.whoAmI, player));
    }

    private static IEnumerable<MEDropCollectorEntity> Collectors(List<Point16> blocks)
    {
        foreach (var p in blocks)
            if (TileEntity.ByPosition.TryGetValue(p, out var entity) && entity is MEDropCollectorEntity collector)
                yield return collector;
    }

    internal static bool Start(Point16 terminal, Player player, MaterialNeed[] needs, byte[] fingerprint, out string message)
    {
        message = ModText.Get("CollectionDenied", "请打开有管理权限的终端。");
        if (Main.netMode == NetmodeID.MultiplayerClient || !IsTerminal(terminal)) return false;
        var blocks = MENetwork.Collect(terminal.X, terminal.Y);
        var anchor = MENetwork.CanonicalAnchor(blocks);
        if (!CanManage(anchor, terminal, player)) return false;
        var collectors = Collectors(blocks).ToArray();
        if (collectors.Any(c => c.Collection != null))
        { message = ModText.Get("CollectionBusy", "网络已有收集任务，请先恢复原过滤。"); return false; }
        var devices = collectors.Where(c => c.Enabled).ToArray();
        if (devices.Length == 0)
        { message = ModText.Get("CollectionNone", "请连接并开启掉落收集器。"); return false; }
        var units = MENetwork.CollectStorage(terminal.X, terminal.Y);
        if (units.Count == 0)
        { message = ModText.Get("CollectionNoStore", "当前网络没有可用存储。"); return false; }
        var initial = MaterialNeed.Totals(MENetwork.Aggregate(units));
        if (needs == null || needs.Length is < 1 or > MaterialNeed.MaxEntries || !MaterialNeed.TryMerge(needs, out var merged)
            || !MaterialNeed.Fingerprint(initial).AsSpan().SequenceEqual(fingerprint))
        { message = ModText.Get("CollectionStale", "库存或清单已变化，请刷新后再收集。"); return false; }
        var quota = new CollectionQuota(merged, initial);
        if (quota.Excluded(type => devices.Any(c => c.AcceptsOrderItem(type))) == merged.Length)
        { message = ModText.Get("CollectionAllBlocked", "所有缺料都在收集器黑名单中。"); return false; }
        if (Main.netMode == NetmodeID.Server && NetworkRegistry.GetOwner(anchor) == null)
        {
            if (!NetworkRegistry.TryClaim(anchor, player.name)) return false;
            MENet.SyncSecurity(anchor);
        }
        _ = new DropCollectionOrder(anchor, terminal, player, collectors, quota);
        message = ModText.Get("CollectionStarted", "已开始收集，收齐后待命。");
        return true;
    }

    internal bool Validate(MEDropCollectorEntity collector)
    {
        var position = collector.Position;
        var blocks = MENetwork.Collect(position.X, position.Y);
        bool connected = _owner.active && _owner.name == _ownerName
            && (Main.netMode != NetmodeID.Server || _owner.whoAmI >= 0 && _owner.whoAmI < Main.maxPlayers
                && ReferenceEquals(Main.player[_owner.whoAmI], _owner))
            && IsTerminal(_terminal) && MENetwork.CanonicalAnchor(blocks) == _anchor && blocks.Contains(_terminal);
        if (connected && (NetworkRegistry.GetLevel(_anchor, _ownerName) >= NetworkRegistry.LevelManage
            || Main.netMode == NetmodeID.SinglePlayer && NetworkRegistry.GetOwner(_anchor) == null)) return true;
        Release();
        return false;
    }

    internal static CollectionStatus Inspect(Point16 terminal, bool includeLines = true)
    {
        var devices = Collectors(MENetwork.Collect(terminal.X, terminal.Y)).ToArray();
        var order = devices.Select(c => c.Collection).FirstOrDefault(task => task != null);
        if (order == null) return new(0, devices.Count(c => c.Enabled), 0, 0, 0, 0, false);
        var active = devices.Where(c => c.Enabled && c.Collection == order).ToArray();
        int blocked = order.Quota.Excluded(type => active.Any(c => c.AcceptsOrderItem(type)));
        return new(order.Id, active.Length, order.Quota.Requested, order.Quota.Stored, order.Quota.Remaining,
            blocked, active.Any(c => c.OrderBlocked), includeLines ? order.Quota.Outstanding() : null);
    }

    internal static bool Stop(Point16 point, Player player, int id)
    {
        if (Main.netMode == NetmodeID.MultiplayerClient || id <= 0) return false;
        var blocks = MENetwork.Collect(point.X, point.Y);
        if (!CanManage(MENetwork.CanonicalAnchor(blocks), point, player)) return false;
        var order = Collectors(blocks).Select(c => c.Collection).FirstOrDefault(task => task?.Id == id);
        if (order == null) return false;
        order.Release();
        return true;
    }

    private void Release()
    {
        foreach (var c in _devices)
            if (c.Collection == this) { c.Collection = null; c.OrderBlocked = false; }
    }
}
