using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Microsoft.Xna.Framework;
using Terraria;

namespace AE2ForTerraria.UI;

// Empty signature is an explicit "collect" choice. Absent entry lets the planner choose.
internal sealed record MaterialChoice(string Content, string Recipe);
internal sealed record BrowserBookmark(string Content, string Recipe = "", long Quantity = 1,
    MaterialChoice[] Materials = null, bool CollectOnly = false);

/// <summary>Stable personal bookmarks. Legacy item/NPC favorites are retained on upgrade.</summary>
internal static class BrowserFavorites
{
    private sealed record Saved(int Version, bool AlwaysVisible, List<BrowserBookmark> Entries, float X = -1, float Y = -1);
    private const string FileName = "AE2-BrowserFavorites.json";
    private static HashSet<string> _keys;
    private static List<BrowserBookmark> _entries;
    private static bool _alwaysVisible, _canSave;
    private static int _revision;
    private static Vector2? _position;
    internal static Vector2? Position { get { Load(); return _position; } }
    internal static void Move(Vector2 position) { Load(); _position = position; Save(); }
    internal static IReadOnlyList<BrowserBookmark> Entries { get { Load(); return _entries; } }
    internal static int Revision { get { Load(); return _revision; } }
    internal static bool AlwaysVisible
    {
        get { Load(); return _alwaysVisible; }
        set { Load(); if (_alwaysVisible == value) return; _alwaysVisible = value; Save(); }
    }
    private static void Load()
    {
        if (_keys != null) return;
        _keys = new(StringComparer.Ordinal); _entries = new(); _alwaysVisible = true; _canSave = true; _position = null;
        try
        {
            using var document = BrowserPreferences.Read(FileName);
            if (document == null) return;
            if (document.RootElement.ValueKind == JsonValueKind.Array)
            {
                foreach (string key in document.RootElement.Deserialize<List<string>>() ?? new()) Add(new BrowserBookmark(key));
            }
            else
            {
                var saved = document.RootElement.Deserialize<Saved>();
                if (saved?.Version is not (2 or 3)) throw new InvalidOperationException("Unsupported browser favorite format.");
                _alwaysVisible = saved.AlwaysVisible;
                if (float.IsFinite(saved.X) && float.IsFinite(saved.Y) && saved.X >= 0 && saved.Y >= 0)
                    _position = new Vector2(saved.X, saved.Y);
                foreach (var entry in saved.Entries ?? new()) Add(entry);
            }
        }
        catch (Exception ex)
        {
            _canSave = false;
            AE2ForTerraria.Instance?.Logger.Warn("Cannot read browser favorites; original file preserved: " + ex.Message);
        }
    }
    private static void Add(BrowserBookmark entry)
    {
        if (entry == null || string.IsNullOrEmpty(entry.Content) || entry.Content.Length > 512
            || entry.Quantity < 1 || (entry.Recipe?.Length ?? 0) > 128 || _keys.Contains(entry.Content)) return;
        if (entry.Materials != null)
        {
            if (entry.Materials.Length > MaterialRoutes.MaxChoices
                || entry.Materials.Any(m => m?.Content == null || !m.Content.StartsWith("item:", StringComparison.Ordinal)
                    || m.Content.Length > 512 || m.Content == entry.Content || m.Recipe == null || m.Recipe.Length > 128)
                || entry.Materials.Select(m => m.Content).Distinct().Count() != entry.Materials.Length)
                throw new InvalidOperationException("Invalid material choices.");
        }
        _keys.Add(entry.Content);
        _entries.Add(entry);
    }
    public static bool Contains(int type, bool npc = false) { Load(); return _keys.Contains(BrowserContent.Name(type, npc)); }
    internal static BrowserBookmark Find(int type, string signature = null)
    {
        if (!WikiGuidance.Loaded(type) || !Contains(type)) return null;
        string id = BrowserContent.Name(type);
        return _entries.FirstOrDefault(e => e.Content == id && (signature == null || e.Recipe == signature));
    }

    public static bool Toggle(int type, bool npc = false, int recipeIndex = -1, long quantity = 1)
    {
        if (type <= 0) return false;
        Load(); string key = BrowserContent.Name(type, npc);
        if (_keys.Contains(key)) return Remove(key);
        if (recipeIndex >= 0 && recipeIndex < Recipe.numRecipes && Main.recipe[recipeIndex].createItem.type != type) recipeIndex = -1;
        if (!npc && recipeIndex < 0) recipeIndex = BrowserContent.ResolveRecipe(type, "");
        string signature = recipeIndex >= 0 && recipeIndex < Recipe.numRecipes ? BrowserContent.RecipeKey(Main.recipe[recipeIndex]) : "";
        Add(new BrowserBookmark(key, signature, Math.Max(1, quantity)));
        _revision++; return Save();
    }
    internal static bool TrackDrop(int type)
    {
        Load();
        if (!_canSave || !WikiGuidance.Loaded(type) || Contains(type)) return false;
        var entry = new BrowserBookmark(BrowserContent.Name(type), CollectOnly: true);
        Add(entry);
        if (!_entries.Contains(entry)) return false;
        if (!Save()) { _entries.Remove(entry); _keys.Remove(entry.Content); return false; }
        _revision++;
        return true;
    }

    internal static bool Remove(string content)
    {
        Load(); if (!_keys.Remove(content)) return false;
        _entries.RemoveAll(entry => entry.Content == content); _revision++; return Save();
    }
    internal static bool ChangeMaterial(BrowserBookmark bookmark, string material, string signature)
    {
        Load();
        if (bookmark == null || !_canSave) return false;
        int i = _entries.FindIndex(e => ReferenceEquals(e, bookmark));
        if (i < 0 || material == bookmark.Content || string.IsNullOrEmpty(material)) return false;
        var choices = (bookmark.Materials ?? Array.Empty<MaterialChoice>()).Where(m => m.Content != material).ToList();
        if (signature != null)
        {
            if (choices.Count >= MaterialRoutes.MaxChoices
                || !BrowserContent.Resolve(material, out int type, out bool npc) || npc
                || (signature.Length != 0 && BrowserContent.ExactRecipe(type, signature) == null)) return false;
            choices.Add(new(material, signature));
        }
        _entries[i] = bookmark with { Materials = choices.Count == 0 ? null : choices.ToArray() };
        if (!Save()) { _entries[i] = bookmark; return false; }
        _revision++;
        return true;
    }

    private static bool Save()
    {
        if (_canSave) return BrowserPreferences.Write(FileName, new Saved(_entries.Any(b => b.Materials != null || b.CollectOnly) ? 3 : 2, _alwaysVisible, _entries, _position?.X ?? -1, _position?.Y ?? -1));
        Systems.UIStatus.Toast(global::AE2ForTerraria.Systems.ModText.Get("BrowserFavoriteSessionOnly","收藏仅保留本次会话：原设置文件有误，已保留原文件")); return false;
    }
    public static void Reset() { _keys = null; _entries = null; _revision++; }
}
