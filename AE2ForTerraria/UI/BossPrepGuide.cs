using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using AE2ForTerraria.Progression;
using AE2ForTerraria.Systems;
using Terraria;
using Terraria.ModLoader;

namespace AE2ForTerraria.UI;

internal static class BossPrepGuide
{
    private static readonly Regex ItemTag = new(@"\[(?:i|item)(?:/(?<options>[^:\]]+))?:(?<id>[^\]]+)\]", RegexOptions.IgnoreCase);
    private static readonly Regex ColorTag = new(@"\[(?:c|color)/[0-9a-f]{6}:([^\]]*)\]", RegexOptions.IgnoreCase);

    internal static string SpawnText(string text)
    {
        string items = ItemTag.Replace(text, match =>
        {
            string id = match.Groups["id"].Value;
            if (!int.TryParse(id, out int type) && id.Contains('/') && ModContent.TryFind<ModItem>(id, out var modItem))
                type = modItem.Type;
            string name = WikiGuidance.Loaded(type) ? Lang.GetItemNameValue(type) : id;
            foreach (string option in match.Groups["options"].Value.Split(','))
                if (option.Length > 1 && option[0] is 's' or 'x' && int.TryParse(option.AsSpan(1), out int count) && count > 1)
                    return $"{name} ×{count}";
            return name;
        });
        return ColorTag.Replace(items, "$1");
    }

    internal static List<GuideRow> Rows(BossPreparationCatalog catalog, int index, bool expanded)
    {
        var rows = new List<GuideRow>();
        if (index < 0 || index >= catalog.Entries.Count)
        {
            rows.Add(new(ModText.Get("BtnBossPrep", "Boss 备战"), Heading: true));
            rows.Add(new(catalog.Entries.Count == 0 ? ModText.Get("BossPrepNoEntries", "当前没有可读取的 Boss 条目。")
                : catalog.Entries.All(entry => entry.Defeated == true) ? ModText.Get("BossPrepComplete", "清单中的 Boss 均已击败。可从“切换 Boss”查看已有目标。")
                : ModText.Get("BossPrepNoNext", "当前没有可确认的下一场战斗。可从“切换 Boss”手动选目标。")));
            return rows;
        }

        var boss = catalog.Entries[index];
        string title = index == catalog.NextInOrderIndex ? ModText.Format("BossPrepNextName", "清单下一位 · {0}", boss.Name) : boss.Name;
        rows.Add(new(title, Npc: boss.NpcType, Heading: true));
        if (boss.Defeated == true) rows.Add(new(ModText.Get("BossPrepDefeated", "本世界已击败"), Satisfied: true));
        else if (boss.Available == false) rows.Add(new(ModText.Get("BossPrepUnavailable", "当前世界条件不符"), Satisfied: false));
        else if (boss.Defeated == null) rows.Add(new(ModText.Get("BossPrepUnknownProgress", "当前击败进度待确认。")));
        else if (boss.Available == null) rows.Add(new(ModText.Get("BossPrepUnknownConditions", "召唤条件待确认。")));
        rows.Add(new(ModText.Get("BossGearOpen", "本阶段装备"), Link: GuideLink.BossGear));

        var items = boss.SummonItems.Where(WikiGuidance.Loaded).Distinct().ToArray();
        if (items.Length > 0) AddSummonItem(rows, items[0]);
        else rows.Add(new(ModText.Get("BossPrepNoItem", "此目标未登记召唤物。")));
        bool hasInfo = !string.IsNullOrWhiteSpace(boss.SpawnInfo);
        if (hasInfo || items.Length > 1)
        {
            rows.Add(new(expanded ? ModText.Get("BossPrepHideDetails", "收起召唤详情")
                : ModText.Get("BossPrepDetails", "查看召唤详情"), Link: GuideLink.BossDetails));
            if (expanded)
            {
                if (hasInfo) rows.Add(new(SpawnText(boss.SpawnInfo)));
                foreach (int item in items.Skip(1)) AddSummonItem(rows, item);
            }
        }
        return rows;
    }

    private static void AddSummonItem(List<GuideRow> rows, int item)
    {
        rows.Add(new(ModText.Format("BossPrepSummonSource", "相关召唤物品 · {0}", Lang.GetItemNameValue(item)),
            item, Link: GuideLink.Sources));
        int recipe = BrowserContent.ResolveRecipe(item, "");
        if (recipe < 0) return;
        string signature = BrowserContent.RecipeKey(Main.recipe[recipe]);
        if (BrowserFavorites.Contains(item))
            rows.Add(new(ModText.Get("BossPrepOpenGoal", "已加入目标 · 查看采集清单"), item, Link: GuideLink.Goals));
        else rows.Add(new(ModText.Get("BossPrepAddGoal", "加入采集目标"), item, Link: GuideLink.AddBossGoal, Recipe: signature));
        var craft = GuideCrafting.Action(item, 1, signature);
        if (craft != null) rows.Add(craft);
    }

    internal static void AddGoal(GuideRow row)
    {
        if (!WikiGuidance.Loaded(row.Item) || BrowserFavorites.Contains(row.Item)) return;
        int recipe = BrowserContent.ResolveRecipe(row.Item, row.Recipe);
        if (recipe >= 0 && BrowserContent.RecipeKey(Main.recipe[recipe]) == row.Recipe)
            BrowserFavorites.Toggle(row.Item, recipeIndex: recipe);
    }
}
