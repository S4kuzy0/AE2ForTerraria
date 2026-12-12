using System;
using System.Diagnostics;
using Terraria;
using Terraria.GameContent.Bestiary;
using Terraria.ID;
using Terraria.ModLoader;

namespace AE2ForTerraria.Systems;

internal enum BestiaryStatus : byte { Unknown, Unrecorded, Recorded }

internal static class NpcBestiary
{
    // Let the game's provider resolve town conversations, sightings, shared entries and kills.
    internal static BestiaryStatus Read(int type)
    {
        if (Main.gameMenu || Main.BestiaryTracker == null || Main.BestiaryDB == null
            || type <= 0 || type >= NPCLoader.NPCCount) return BestiaryStatus.Unknown;
        try
        {
            return Main.BestiaryDB.FindEntryByNPCID(type)?.UIInfoProvider?.GetEntryUICollectionInfo().UnlockState switch
            {
                BestiaryEntryUnlockState.NotKnownAtAll_0 => BestiaryStatus.Unrecorded,
                >= BestiaryEntryUnlockState.CanShowPortraitOnly_1
                    and <= BestiaryEntryUnlockState.CanShowDropsWithDropRates_4 => BestiaryStatus.Recorded,
                _ => BestiaryStatus.Unknown
            };
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // A modded provider can depend on unavailable data. Never report it as a missing sighting.
            return BestiaryStatus.Unknown;
        }
    }

    internal static string Label(BestiaryStatus status) => status switch
    {
        BestiaryStatus.Recorded => ModText.Get("BookRecorded", "已记录"),
        BestiaryStatus.Unrecorded => ModText.Get("BookUnrecorded", "未记录"),
        _ => ModText.Get("BookUnknown", "未知")
    };

    internal static string FilterLabel(BestiaryStatus status) =>
        ModText.Format("BookWorld", "本世界图鉴 · {0}", Label(status));

    internal static string Describe(int type)
    {
        var status = Read(type);
        if (status == BestiaryStatus.Recorded && ContentSamples.NpcsByNetId.TryGetValue(type, out var npc))
        {
            int kills = Main.BestiaryTracker.Kills.GetKillCount(npc);
            if (kills > 0) return ModText.Format("BookKilled", "图鉴已记录 · 击杀 {0}", kills);
        }
        return FilterLabel(status);
    }
}

// Only active in the three bestiary filters. Publish whole passes so rows don't jump during a scan.
internal sealed class BestiaryView
{
    private BestiaryDatabase _db;
    private BestiaryUnlocksTracker _tracker;
    private int _world, _cursor, _cooldown;
    private BestiaryStatus[] _visible, _pending;
    internal bool Ready => _visible != null;
    internal bool Matches(int type, BestiaryStatus wanted) =>
        Ready && type > 0 && type < _visible.Length && _visible[type] == wanted;

    internal void Reset()
    {
        _db = null;
        _tracker = null;
        _visible = _pending = null;
        _cursor = _cooldown = 0;
    }

    internal bool Advance()
    {
        if (Main.gameMenu)
        {
            bool hadResults = Ready;
            Reset();
            return hadResults;
        }
        int count = NPCLoader.NPCCount;
        bool changedWorld = _world != Main.worldID || _db != Main.BestiaryDB || _tracker != Main.BestiaryTracker
            || _pending?.Length != count;
        if (changedWorld)
        {
            Reset();
            _world = Main.worldID;
            _db = Main.BestiaryDB;
            _tracker = Main.BestiaryTracker;
            _pending = new BestiaryStatus[count];
        }

        if (_cooldown > 0) { _cooldown--; return false; }
        var types = NpcIndex.AllTypes;
        long start = Stopwatch.GetTimestamp();
        int end = Math.Min(_cursor + 96, types.Count);
        while (_cursor < end)
        {
            int type = types[_cursor++];
            _pending[type] = NpcBestiary.Read(type);
            if (Stopwatch.GetElapsedTime(start).TotalMilliseconds >= 1) break;
        }
        if (_cursor < types.Count) return changedWorld;

        _cursor = 0;
        _cooldown = 120;
        if (Ready && _visible.AsSpan().SequenceEqual(_pending)) return false;
        (_visible, _pending) = (_pending, _visible ?? new BestiaryStatus[count]);
        return true;
    }
}
