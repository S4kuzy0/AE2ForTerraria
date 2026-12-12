using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Terraria;

namespace AE2ForTerraria.Core;

/// <summary>One concrete ingredient or one shared quantity across a registered recipe group.</summary>
internal readonly record struct MaterialNeed(int Item, int Group, long Count)
{
    internal const int MaxEntries = 256;
    internal bool Valid => Count > 0 && SavedItemGuard.IsSelectableFilterType(Item)
        && (Group == -1 || Group >= 0 && RecipeGroup.recipeGroups.TryGetValue(Group, out var group)
            && group.ValidItems.Contains(Item));

    internal static bool TryMerge(IEnumerable<MaterialNeed> source, out MaterialNeed[] merged)
    {
        merged = Array.Empty<MaterialNeed>();
        var totals = new Dictionary<(int Item, int Group), MaterialNeed>();
        long total = 0;
        foreach (var need in source)
        {
            if (!need.Valid || need.Count > long.MaxValue - total) return false;
            var key = (need.Group < 0 ? need.Item : 0, need.Group);
            total += need.Count;
            totals[key] = totals.TryGetValue(key, out var prev) ? prev with { Count = prev.Count + need.Count } : need;
        }
        // Spend a matching item on an exact request before spending it on a group.
        merged = totals.Values.OrderBy(n => n.Group >= 0).ToArray();
        return true;
    }

    internal static Dictionary<int, long> Totals(IReadOnlyDictionary<ItemKey, long> snapshot)
    {
        var result = new Dictionary<int, long>();
        foreach (var pair in snapshot)
            if (pair.Value > 0) result[pair.Key.Type] = StorageAmounts.Add(result.GetValueOrDefault(pair.Key.Type), pair.Value);
        return result;
    }

    // A shortfall is meaningful only against the inventory from which it was calculated.
    internal static byte[] Fingerprint(IReadOnlyDictionary<int, long> totals)
    {
        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes);
        foreach (var (type, amount) in totals.OrderBy(p => p.Key))
            if (amount > 0) { writer.Write(type); writer.Write(amount); }
        return SHA256.HashData(bytes.GetBuffer().AsSpan(0, (int)bytes.Length));
    }
}

/// <summary>Finite quotas. Arrivals reduce outstanding demand. Withdrawals never enlarge it.</summary>
internal sealed class CollectionQuota
{
    private readonly MaterialNeed[] _lines;
    private readonly Dictionary<int, List<int>> _matching = new();
    private readonly Dictionary<int, long> _observed;
    private IReadOnlyDictionary<ItemKey, long> _snapshot;
    internal long Requested { get; }
    internal long Remaining { get; private set; }
    internal long Stored { get; private set; }
    internal MaterialNeed[] Outstanding() => _lines.Where(line => line.Count > 0).ToArray();

    internal CollectionQuota(MaterialNeed[] lines, IReadOnlyDictionary<int, long> initial)
    {
        if (!MaterialNeed.TryMerge(lines, out _lines) || _lines.Length is < 1 or > MaterialNeed.MaxEntries)
            throw new ArgumentException("Invalid collection plan.");
        _observed = new(initial);
        for (int i = 0; i < _lines.Length; i++)
        {
            var line = _lines[i];
            Requested += line.Count;
            if (line.Group < 0) Add(line.Item, i);
            else foreach (int type in RecipeGroup.recipeGroups[line.Group].ValidItems)
                if (SavedItemGuard.IsSelectableFilterType(type)) Add(type, i);
        }
        Remaining = Requested;
    }

    private void Add(int type, int index)
    {
        if (!_matching.TryGetValue(type, out var lines)) _matching[type] = lines = new();
        lines.Add(index);
    }

    internal long Limit(int type)
    {
        if (Remaining == 0 || !_matching.TryGetValue(type, out var indices)) return 0;
        long limit = 0;
        foreach (int i in indices) limit += _lines[i].Count;
        return limit;
    }

    private void Credit(int type, long amount)
    {
        if (amount <= 0 || !_matching.TryGetValue(type, out var indices)) return;
        foreach (int i in indices)
        {
            var line = _lines[i];
            long used = Math.Min(line.Count, amount);
            _lines[i] = line with { Count = line.Count - used };
            amount -= used;
            Remaining -= used;
            if (amount == 0) return;
        }
    }

    internal void Deposited(int type, long amount)
    {
        if (amount <= 0) return;
        Credit(type, amount);
        Stored += amount;
        _observed[type] = StorageAmounts.Add(_observed.GetValueOrDefault(type), amount);
    }

    internal void Reconcile(IReadOnlyDictionary<ItemKey, long> snapshot)
    {
        // NetworkInventory publishes a new dictionary when any ledger changes.
        if (Remaining == 0 || ReferenceEquals(_snapshot, snapshot)) return;
        _snapshot = snapshot;
        var totals = MaterialNeed.Totals(snapshot);
        foreach (int type in _matching.Keys)
        {
            long amount = totals.GetValueOrDefault(type);
            Credit(type, amount - _observed.GetValueOrDefault(type));
            _observed[type] = amount;
        }
    }

    internal int Excluded(Func<int, bool> canCollect)
    {
        int count = 0;
        foreach (var line in _lines)
        {
            if (line.Count == 0) continue;
            bool accepted = line.Group < 0 ? canCollect(line.Item) : RecipeGroup.recipeGroups[line.Group].ValidItems.Any(canCollect);
            if (!accepted) count++;
        }
        return count;
    }
}
