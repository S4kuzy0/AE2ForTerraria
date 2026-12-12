using System;
using System.Collections.Generic;
using System.IO;
using AE2ForTerraria.Content.Tiles;
using AE2ForTerraria.Core;
using Terraria;
using Terraria.DataStructures;

namespace AE2ForTerraria.Systems;

public static partial class MENet
{
    private const byte ClientCollection = (MessageTag << ProtocolShift) | 55;
    private const byte ServerCollection = (MessageTag << ProtocolShift) | 56;
    private enum CollectionAction : byte { Inspect, Start, Stop }
    private sealed class CollectionView
    {
        internal int Ticket;
        internal bool Waiting;
        internal ulong Checked, Received;
        internal CollectionStatus? Status;
    }
    private static int _collectionTicket;
    private static readonly Dictionary<Point16, CollectionView> CollectionViews = new();

    // Read on demand from an open panel. An old reply must never enable actions on a different network.
    internal static CollectionStatus? CollectionAt(Point16 point, bool includeLines = true)
    {
        if (!IsClient) return DropCollectionOrder.Inspect(point, includeLines);
        if (!CollectionViews.TryGetValue(point, out var view) || Main.GameUpdateCount - view.Checked >= (view.Waiting ? 180u : 60u))
            view = RequestCollection(point, CollectionAction.Inspect);
        return view.Status;
    }

    internal static void BeginCollection(Point16 point, MaterialNeed[] needs, byte[] fingerprint)
    {
        if (IsClient) RequestCollection(point, CollectionAction.Start, needs, fingerprint);
        else
        {
            DropCollectionOrder.Start(point, Main.LocalPlayer, needs, fingerprint, out string text);
            UIStatus.Toast(text);
        }
    }

    internal static void EndCollection(Point16 point, int id)
    {
        if (id <= 0) return;
        if (IsClient) RequestCollection(point, CollectionAction.Stop, id: id);
        else UIStatus.Toast(EndMessage(DropCollectionOrder.Stop(point, Main.LocalPlayer, id)));
    }

    private static string EndMessage(bool ok) => ok
        ? ModText.Get("CollectionEnded", "已恢复原过滤。")
        : ModText.Get("CollectionStopFailed", "任务已变化或无管理权限，请刷新。");

    private static CollectionView RequestCollection(Point16 point, CollectionAction action,
        MaterialNeed[] needs = null, byte[] fingerprint = null, int id = 0)
    {
        if (!CollectionViews.TryGetValue(point, out var view))
        {
            if (CollectionViews.Count >= 8) CollectionViews.Clear();
            CollectionViews.Add(point, view = new());
        }
        if (action != CollectionAction.Inspect || Main.GameUpdateCount - view.Received > 180) view.Status = null;
        view.Checked = Main.GameUpdateCount;
        view.Waiting = true;
        view.Ticket = _collectionTicket = _collectionTicket == int.MaxValue ? 1 : _collectionTicket + 1;
        var packet = CreatePacket();
        packet.Write(ClientCollection); packet.Write(point.X); packet.Write(point.Y);
        packet.Write((byte)action); packet.Write(view.Ticket);
        if (action == CollectionAction.Start) WriteNeeds(packet, needs, fingerprint);
        if (action == CollectionAction.Stop) packet.Write(id);
        packet.Send();
        return view;
    }

    internal static void WriteNeeds(BinaryWriter writer, MaterialNeed[] needs, byte[] fingerprint)
    {
        if (needs.Length is < 1 or > MaterialNeed.MaxEntries || fingerprint.Length != 32)
            throw new InvalidDataException("Invalid collection request");
        writer.Write((ushort)needs.Length);
        writer.Write(fingerprint);
        WriteLines(writer, needs);
    }

    private static void WriteLines(BinaryWriter writer, MaterialNeed[] needs)
    {
        foreach (var need in needs)
        {
            writer.Write(need.Item); writer.Write(need.Group); writer.Write(need.Count);
        }
    }

    internal static bool TryReadNeeds(BinaryReader reader, out MaterialNeed[] needs, out byte[] fingerprint)
    {
        needs = null;
        fingerprint = null;
        int count = reader.ReadUInt16();
        if (count is < 1 or > MaterialNeed.MaxEntries) return false;
        fingerprint = reader.ReadBytes(32);
        return fingerprint.Length == 32 && TryReadLines(reader, count, out needs);
    }

    private static bool TryReadLines(BinaryReader reader, int count, out MaterialNeed[] needs)
    {
        needs = null;
        if (count is < 1 or > MaterialNeed.MaxEntries) return false;
        var lines = new MaterialNeed[count];
        for (int i = 0; i < count; i++)
            lines[i] = new(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt64());
        return MaterialNeed.TryMerge(lines, out needs);
    }

    private static void ReceiveCollection(Point16 point, BinaryReader reader, int who)
    {
        var action = (CollectionAction)reader.ReadByte();
        int ticket = reader.ReadInt32();
        if (ticket <= 0 || action > CollectionAction.Stop || !WorldGen.InWorld(point.X, point.Y, 0)) return;
        if (!DropCollectionOrder.IsTerminal(point) && (action == CollectionAction.Start
            || !TileEntity.ByPosition.TryGetValue(point, out var entity) || entity is not MEDropCollectorEntity)) return;

        int id = 0;
        MaterialNeed[] needs = null;
        byte[] fingerprint = null;
        if (action == CollectionAction.Start && !TryReadNeeds(reader, out needs, out fingerprint)) return;
        if (action == CollectionAction.Stop && (id = reader.ReadInt32()) <= 0) return;
        // No auto-claim on an invalid, stale or empty request. Start claims only after all checks pass.
        byte permission = action == CollectionAction.Inspect ? ClientRequestLedger : ClientCollection;
        if (!CheckPermission(permission, point, who, claim: false)) return;
        if (action == CollectionAction.Start)
        {
            DropCollectionOrder.Start(point, Main.player[who], needs, fingerprint, out string message);
            Notify(who, message);
        }
        if (action == CollectionAction.Stop)
            Notify(who, EndMessage(DropCollectionOrder.Stop(point, Main.player[who], id)));
        bool manager = NetworkRegistry.GetLevel(AnchorOf(point), Main.player[who].name) >= NetworkRegistry.LevelManage;
        var status = DropCollectionOrder.Inspect(point, manager && DropCollectionOrder.IsTerminal(point));
        var packet = CreatePacket();
        packet.Write(ServerCollection); packet.Write(point.X); packet.Write(point.Y); packet.Write(ticket);
        packet.Write(status.Id); packet.Write(status.Devices); packet.Write(status.Requested);
        packet.Write(status.Stored); packet.Write(status.Remaining); packet.Write(status.Excluded); packet.Write(status.Full);
        packet.Write((ushort)(status.Outstanding?.Length ?? 0));
        if (status.Outstanding != null) WriteLines(packet, status.Outstanding);
        packet.Send(who);
    }

    private static void ReceiveCollectionStatus(Point16 point, BinaryReader reader)
    {
        int ticket = reader.ReadInt32();
        if (!CollectionViews.TryGetValue(point, out var view) || ticket != view.Ticket) return;
        var status = new CollectionStatus(reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt64(),
            reader.ReadInt64(), reader.ReadInt64(), reader.ReadInt32(), reader.ReadBoolean());
        if (status.Id < 0 || status.Devices < 0 || status.Requested < 0 || status.Stored < 0 || status.Remaining < 0
            || status.Stored > status.Requested - status.Remaining || status.Excluded < 0) return;
        int count = reader.ReadUInt16();
        if (count > 0)
        {
            if (!TryReadLines(reader, count, out var lines)) return;
            long remaining = status.Remaining;
            foreach (var line in lines) remaining -= line.Count;
            if (remaining != 0) return;
            status = status with { Outstanding = lines };
        }
        view.Status = status;
        view.Waiting = false;
        view.Received = Main.GameUpdateCount;
    }
}
