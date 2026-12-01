using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using AE2ForTerraria.UI;
using Terraria.UI;

namespace AE2ForTerraria.Systems;

internal static class SearchEmptyRegression
{
    internal static void Run(SearchUIState search, Action<bool, string> check,
        Action<SearchUIState, string> render = null)
    {
        search.ResetForOpen();
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        FieldInfo Field(string name) => typeof(SearchUIState).GetField(name, hidden);
        T Read<T>(string name) => (T)Field(name).GetValue(search);
        void Set(string name, object value) => Field(name).SetValue(search, value);
        void Refresh()
        {
            typeof(SearchUIState).GetMethod("UpdateSearchText", hidden).Invoke(search, null);
            typeof(SearchUIState).GetMethod("Refresh", hidden).Invoke(search, null);
        }
        static void Click(UIElement button)
            => button.LeftClick(new UIMouseEvent(button, button.GetDimensions().Center()));

        var action = Read<UIButton>("_emptyAction");
        var host = Read<UIElement>("_emptyHost");
        var rows = Read<List<int>>("_filtered");
        var favorites = BrowserFavorites.Entries.ToArray();
        foreach (string tab in new[] { "_itemTab", "_recipeTab", "_npcTab" })
        {
            var current = Read<UIUnderlineTab>(tab);
            Click(current);
            int total = rows.Count;
            object sort = Field("_sort").GetValue(search);
            check(total > 0 && action.Parent == null && host.IgnoresMouseInteraction,
                "populated catalogue leaves the empty-result action and its hit target hidden " + tab);

            Set("_query", "zz-AE2-no-match-zz");
            Refresh();
            check(rows.Count == 0 && action.Parent == host && !host.IgnoresMouseInteraction
                && action.Text == ModText.Get("SearchClearQuery", "清除搜索词"),
                "a miss in the active catalogue offers a clickable query reset " + tab);
            if (tab == "_itemTab") render?.Invoke(search, "Search-empty-query");
            Click(action);
            check(rows.Count == total && current.Selected && action.Parent == null,
                "clearing a search restores the same catalogue and its original entries " + tab);

            Set("_query", "zz-AE2-no-match-zz");
            Set("_modFilter", "AE2RegressionMissingMod");
            Set("_favoritesOnly", true);
            if (tab == "_npcTab") Set("_dropQuery", int.MaxValue);
            Refresh();
            Click(action);
            check(rows.Count == 0 && Read<string>("_query") == "" && Read<bool>("_favoritesOnly")
                && Read<string>("_modFilter") == "AE2RegressionMissingMod"
                && action.Text == ModText.Get("SearchClearFilters", "清除筛选"),
                "first reset preserves filters and offers a filter reset for a remaining empty result " + tab);
            Click(action);
            check(rows.Count == total && current.Selected && action.Parent == null && host.IgnoresMouseInteraction
                && Read<string>("_modFilter") == null && !Read<bool>("_favoritesOnly") && Read<int>("_dropQuery") == 0
                && Equals(sort, Field("_sort").GetValue(search)) && BrowserFavorites.Entries.SequenceEqual(favorites),
                "filter recovery restores results without altering the tab, sorting or saved favorites " + tab);
        }

        Click(Read<UIUnderlineTab>("_itemTab"));
        var all = Read<List<int>>("_allItems");
        var original = all.ToArray();
        try
        {
            all.Clear();
            Set("_query", " ");
            Refresh();
            check(rows.Count == 0 && action.Parent == null && host.IgnoresMouseInteraction,
                "an intrinsically empty catalogue with no active restrictions offers no ineffective reset");
        }
        finally { all.AddRange(original); Set("_query", ""); Refresh(); }
    }
}
