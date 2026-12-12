using System;
using System.Collections.Generic;
using System.Linq;
using AE2ForTerraria.Core;
using AE2ForTerraria.Progression;
using AE2ForTerraria.Systems;
using Terraria;

namespace AE2ForTerraria.UI;

internal enum GearCraftState { NoTerminal, Checking, Blocked, Limited, Ready }
internal readonly record struct GearCraftResult(GearCraftState State, int RecipeIndex = -1);

/// <summary>Bounded plans for the gear list share the terminal's authorized stock and type reachability.</summary>
internal sealed class BossGearCraftability
{
    private sealed class Candidate
    {
        internal int Offset;
        internal readonly HashSet<Recipe> Recipes = new();
        internal MaterialRoutes Routes = MaterialRoutes.Automatic;
        internal bool Allows(Recipe material) => !Routes.Choices.TryGetValue(material.createItem.type, out var selected)
            || ReferenceEquals(selected, material);
        internal GearCraftResult Result = new(GearCraftState.Checking);
    }

    private readonly Dictionary<int, Candidate> _registered = new();
    // Sorted candidate offsets allow the UI to visit only the requested rows.
    private readonly List<int> _ready = new();
    private IReadOnlyList<BossEquipmentEntry> _entries = Array.Empty<BossEquipmentEntry>();
    private TerminalCraftingAvailability _source;
    private CraftabilityCache _cache;
    private string _scope;
    private int _favoritesRevision = -1;
    private int _cursor, _checked, _contextRevision = -1, _stationRevision = -1;
    private ulong _lastRefresh;
    private bool _onlyReady;
    public bool Available => _source != null;
    internal bool InStock(int type) => _source?.Catalogue.HasStock(type) == true;
    public int ReadyCount => _ready.Count;
    public int LimitedCount { get; private set; }
    public int PendingCount => Available ? _entries.Count - _checked : 0;

    internal GearCraftResult Get(int itemType)
    {
        if (!Available) return new(GearCraftState.NoTerminal);
        return _registered.TryGetValue(itemType, out var entry) ? entry.Result : new(GearCraftState.Checking);
    }

    internal IEnumerable<BossEquipmentEntry> ReadyPage(int offset, int count)
    {
        for (int i = Math.Max(0, offset); i < _ready.Count && count-- > 0; i++)
            yield return _entries[_ready[i]];
    }

    internal bool Advance(IReadOnlyList<BossEquipmentEntry> entries, string scopeKey, bool onlyReady, int pageOffset = 0, int pageSize = BossGearGuide.DefaultPageSize)
    {
        var source = GuideCrafting.Available ? TerminalCraftingCacheSystem.Current : null;
        if (source != null && (!ReferenceEquals(source, _source) || Main.GameUpdateCount - _lastRefresh >= 30))
        {
            _lastRefresh = Main.GameUpdateCount;
            source.Refresh();
        }
        return Advance(source, entries, scopeKey, onlyReady, pageOffset, pageSize);
    }

    internal bool Advance(TerminalCraftingAvailability source, IReadOnlyList<BossEquipmentEntry> entries,
        string scopeKey, bool onlyReady, int pageOffset = 0, int pageSize = BossGearGuide.DefaultPageSize)
    {
        if (source?.CanUse != true) source = null;
        int revision = source == null ? -1 : BrowserFavorites.Revision;
        bool reset = revision != _favoritesRevision || !ReferenceEquals(source, _source) || _scope != scopeKey || _onlyReady != onlyReady
            || !SameRoutes(_entries, entries);
        _entries = entries;
        if (reset)
        {
            _favoritesRevision = revision;
            _source = source; _scope = scopeKey; _onlyReady = onlyReady;
            _contextRevision = _stationRevision = -1;
            _cursor = _checked = LimitedCount = 0;
            _registered.Clear(); _ready.Clear();
            _cache = source == null ? null : new CraftabilityCache(source.Catalogue,
                (type, recipe) => _registered[type].Recipes.Contains(recipe), RecordResult,
                (type, recipe) => _registered[type].Allows(recipe));
        }
        if (_cache == null) return reset;
        int before = _cache.Revision;
        bool changed = _contextRevision != source.Catalogue.ContextRevision;
        if (changed)
        {
            source.ApplyGearContext(_cache, _stationRevision != source.StationRevision);
            _contextRevision = source.Catalogue.ContextRevision;
            _stationRevision = source.StationRevision;
        }
        if (onlyReady)
        {
            // Scan the complete filtered candidate set over multiple frames. No game
            // callbacks or plans run for entries outside the selected stage/category.
            int stop = Math.Min(entries.Count, _cursor + pageSize * 2);
            for (; _cursor < stop; _cursor++) Register(_cursor);
        }
        else
        {
            int lastPage = Math.Max(0, (entries.Count - 1) / pageSize) * pageSize;
            int start = Math.Clamp(pageOffset, 0, lastPage);
            int stop = Math.Min(entries.Count, start + pageSize);
            for (int i = start; i < stop; i++) Register(i);
        }
        _cache.Advance(maxPlans: 4, milliseconds: 2);
        return reset || changed || _cache.Revision != before;
    }

    // The stage catalog publishes a new collection when its routes change.
    // Stable frames use the reference check. A refresh with identical contents
    // preserves completed plans, including when a search produced a new array.
    private static bool SameRoutes(IReadOnlyList<BossEquipmentEntry> previous, IReadOnlyList<BossEquipmentEntry> current)
    {
        if (ReferenceEquals(previous, current)) return true;
        if (previous.Count != current.Count) return false;
        for (int i = 0; i < previous.Count; i++)
        {
            if (previous[i].ItemType != current[i].ItemType || (previous[i].Loot == null) != (current[i].Loot == null)
                || !previous[i].RecipeIndices.SequenceEqual(current[i].RecipeIndices)) return false;
        }
        return true;
    }

    private void Register(int offset)
    {
        var item = _entries[offset];
        if (_registered.ContainsKey(item.ItemType)) return;
        var candidate = new Candidate { Offset = offset };
        foreach (int index in item.RecipeIndices)
            if (index >= 0 && index < Recipe.numRecipes && Main.recipe[index] is { Disabled: false } recipe
                && recipe.createItem.type == item.ItemType)
                candidate.Recipes.Add(recipe);
        if (candidate.Recipes.Count > 0 && BrowserFavorites.Find(item.ItemType) is { Materials.Length: > 0 } favorite)
        {
            var root = BrowserContent.ExactRecipe(item.ItemType, favorite.Recipe);
            candidate.Routes = new MaterialRoutes(favorite);
            candidate.Recipes.RemoveWhere(r => !candidate.Routes.Valid || !ReferenceEquals(root, r));
        }
        _registered.Add(item.ItemType, candidate);
        if (item.Loot != null && item.RecipeIndices.Count == 0)
        {
            // Drop-only rows never enter the planner, even if a later recipe exists for the item.
            candidate.Result = new(GearCraftState.Blocked);
            _checked++;
            return;
        }
        _cache.Preload(new[] {item.ItemType});
    }

    private void RecordResult(int type)
    {
        var entry = _registered[type];
        bool? ready = _cache.Checked(type, out int index, out bool limited);
        var next = ready switch
        {
            null => new GearCraftResult(GearCraftState.Checking),
            true when index >= 0 => new GearCraftResult(GearCraftState.Ready, index),
            _ => new GearCraftResult(limited || ready.Value ? GearCraftState.Limited : GearCraftState.Blocked)
        };
        var prior = entry.Result;
        entry.Result = next;
        if (prior.State == next.State) return;
        if (prior.State == GearCraftState.Checking) _checked++;
        if (next.State == GearCraftState.Checking) _checked--;
        if (prior.State == GearCraftState.Limited) LimitedCount--;
        if (next.State == GearCraftState.Limited) LimitedCount++;
        if (prior.State == GearCraftState.Ready) _ready.RemoveAt(_ready.BinarySearch(entry.Offset));
        if (next.State == GearCraftState.Ready) _ready.Insert(~_ready.BinarySearch(entry.Offset), entry.Offset);
    }
}
