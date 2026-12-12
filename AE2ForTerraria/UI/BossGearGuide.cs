using System;
using System.Collections.Generic;
using System.Linq;
using AE2ForTerraria.Core;
using AE2ForTerraria.Progression;
using AE2ForTerraria.Systems;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;

namespace AE2ForTerraria.UI;

internal sealed record BossGearView(string Boss, bool Accessories = false, bool Earlier = true,
    bool ReadyOnly = false, string Query = "", int Page = 0, DamageClass Role = null,
    int PageSize = BossGearGuide.DefaultPageSize);

internal sealed class BossGearGuide
{
    internal const int DefaultPageSize = 6;
    // A one-line header takes 32px. Each equipment slot, including its gutter, takes 28px.
    internal static int Capacity(float listHeight) => Math.Clamp(((int)listHeight - 32) / 28, 1, 12);
    private readonly BossGearCraftability _craft = new();
    private BossEquipmentResult _stage;
    private IReadOnlyList<BossEquipmentEntry> _candidates = Array.Empty<BossEquipmentEntry>();
    private IReadOnlyList<BossEquipmentEntry> _stageEntries;
    private string _filterKey, _scope;
    private int _version, _recipeRevision = -1;
    private RecipeIndex _recipes;
    private string _bossName;
    internal bool Available => _craft.Available;
    internal bool Preparing => _stage?.IsPreparing == true;
    internal int PageCount { get; private set; }
    internal int PageIndex { get; private set; }
    internal string PageLabel => $"{PageIndex + 1}/{PageCount}";

    internal void Load(BossPreparationCatalog catalog, BossGearView view, int itemType)
    {
        int selected = catalog.IndexOf(view.Boss);
        _bossName = selected >= 0 ? catalog.Entries[selected].Name : "";
        _stage = BossEquipment.Read(catalog, view.Boss, view.Accessories, view.Earlier);
        ApplyFilter(view, itemType);
    }

    internal static string RoleLabel(DamageClass role)
    {
        if (role == null) return ModText.Get("GearAllRoles", "全部职业");
        if (role == DamageClass.Melee) return ModText.Get("GearMelee", "近战");
        if (role == DamageClass.Ranged) return ModText.Get("GearRanged", "远程");
        if (role == DamageClass.Magic) return ModText.Get("GearMagic", "魔法");
        if (role == DamageClass.Summon) return ModText.Get("GearSummon", "召唤");
        return role.DisplayName.Value.Trim();
    }

    internal DamageClass[] Roles()
    {
        var roles = new List<DamageClass> { null, DamageClass.Melee, DamageClass.Ranged, DamageClass.Magic, DamageClass.Summon };
        foreach (var entry in _stage.Entries)
        {
            var role = ContentSamples.ItemsByType[entry.ItemType].DamageType;
            if ((role.Mod != null || role == DamageClass.Throwing) && !roles.Contains(role)) roles.Add(role);
        }
        return roles.ToArray();
    }

    internal void ApplyFilter(BossGearView view, int itemType)
    {
        string query = view.Query.Trim();
        var role = view.Accessories ? null : view.Role;
        string key = $"{view.Boss}|{view.Accessories}|{view.Earlier}|{role?.Type}|{query}|{itemType}";
        var recipes = StorageSystem.Recipes;
        int revision = recipes?.Revision ?? -1;
        bool contextChanged = key != _filterKey || _recipes != recipes || _recipeRevision != revision;
        if (!contextChanged && ReferenceEquals(_stageEntries, _stage.Entries)) return;
        if (contextChanged) _scope = (++_version).ToString();
        _filterKey = key; _recipes = recipes; _recipeRevision = revision;
        _stageEntries = _stage.Entries;
        _candidates = itemType > 0 ? _stageEntries.Where(entry => entry.ItemType == itemType).ToArray()
            : role == null && query.Length == 0 ? _stageEntries
            : _stageEntries.Where(entry => (role == null || ContentSamples.ItemsByType[entry.ItemType].CountsAsClass(role))
                && (query.Length == 0 || ItemSearch.Matches(ItemKey.Crafted(entry.ItemType), query))).ToArray();
    }

    internal bool Advance(BossGearView view)
        => _craft.Advance(_candidates, _scope, view.ReadyOnly, Math.Min(view.Page,
            Math.Max(0, _candidates.Count - 1) / view.PageSize) * view.PageSize, view.PageSize);

    internal List<GuideRow> List(BossGearView view)
    {
        var rows = new List<GuideRow>();
        int count = view.ReadyOnly ? _craft.ReadyCount : _candidates.Count;
        int pageSize = view.PageSize;
        PageCount = Math.Max(1, (count + pageSize - 1) / pageSize);
        PageIndex = Math.Clamp(view.Page, 0, PageCount - 1);
        if (Preparing)
        {
            rows.Add(new(ModText.Get("GearPreparing", "正在整理已启用模组的装备配方…")));
            return rows;
        }
        if (!_stage.StageKnown)
        {
            rows.Add(new(ModText.Get("BossGearUnknown", "尚无法核定此目标的装备阶段。")));
            return rows;
        }
        string heading = ModText.Format("BossGearCount", "{0}战前 · {1} · {2} 件", _bossName, _stage.StageName, count);
        if (_stage.PartialProgress) heading += ModText.Get("BossGearPartial", "（仅列已确认阶段）");
        rows.Add(new(heading, Heading: true));
        if (view.ReadyOnly)
        {
            if (!Available) rows.Add(new(ModText.Get("GearNeedTerminal", "请先打开有使用权限的合成终端。")));
            else if (_craft.PendingCount > 0) rows.Add(new(ModText.Format("GearChecking", "已核对网络材料与工作站 {0}/{1} 件。", _candidates.Count - _craft.PendingCount, _candidates.Count)));
            else if (_craft.LimitedCount > 0) rows.Add(new(ModText.Format("GearLimitedCount", "另有 {0} 件尚无法通过自动规划确认。", _craft.LimitedCount)));
        }
        if (count == 0 && rows.Count == 1)
            rows.Add(new(view.ReadyOnly ? ModText.Get("GearNoReady", "当前筛选下没有已核实能制作的装备。")
                : ModText.Get("GearNoMatch", "没有匹配的装备。可更换类别、清空搜索或包含更早阶段。")));
        // While results arrive, keep room for every slot. The full progress line is available on hover.
        if (count > 0 && rows.Count == 2)
        {
            rows[0] = rows[0] with { Text = rows[1].Text + " · " + heading };
            rows.RemoveAt(1);
        }
        var page = view.ReadyOnly ? _craft.ReadyPage(PageIndex * pageSize, pageSize) : _candidates.Skip(PageIndex * pageSize).Take(pageSize);
        foreach (var entry in page)
        {
            bool ready = _craft.Get(entry.ItemType).State == GearCraftState.Ready;
            string name = Lang.GetItemNameValue(entry.ItemType);
            string badge = _craft.InStock(entry.ItemType) ? ModText.Get("GearStock", "已入库")
                : ready ? ModText.Get("GearCanMake", "可制作") : "";
            rows.Add(new(name, entry.ItemType, Link: GuideLink.GearItem, Badge: badge));
        }
        return rows;
    }

    internal List<GuideRow> Item(int type, bool expanded)
    {
        var rows = new List<GuideRow>();
        if (Preparing)
        {
            rows.Add(new(ModText.Get("GearPreparing", "正在整理已启用模组的装备配方…")));
            return rows;
        }
        var entry = _candidates.FirstOrDefault(candidate => candidate.ItemType == type);
        if (entry == null)
        {
            rows.Add(new(ModText.Get("GearRouteChanged", "阶段或配方已变化，请返回列表重新选择。")));
            return rows;
        }
        rows.Add(new(Lang.GetItemNameValue(type) + " · " + entry.TierName, type, Heading: true));
        var status = _craft.Get(type);
        bool stocked = Available && UISystem.ActiveNetworkContents.Any(pair => pair.Key.Type == type && pair.Value > 0);
        bool ordered = Available && !stocked && CraftingGoal.MissingAfterOrders(type, 1, UISystem.GetCraftingHosts()) == 0;
        bool covered = stocked || ordered;
        string check = stocked ? ModText.Get("GearStoredItem", "网络已有这件装备。")
            : ordered ? ModText.Get("GearOrderedItem", "已下单，等待入库。")
            : status.State switch
        {
            GearCraftState.NoTerminal => ModText.Get("GearNoTerminalCheck", "尚未连接可用的合成终端，当前仅核对阶段。"),
            GearCraftState.Checking => ModText.Get("GearCheckingItem", "正在核对这件装备的材料、工作站与条件。"),
            GearCraftState.Blocked => ModText.Get("GearBlockedItem", "当前网络条件不足，点配方查看缺项。"),
            GearCraftState.Limited => ModText.Get("GearLimitedItem", "自动规划未能确认，点配方逐项检查。"),
            _ => null
        };
        if (check != null) rows.Add(new(check, Satisfied: covered ? true : status.State == GearCraftState.Blocked ? false : null));
        bool ready = status.State == GearCraftState.Ready && entry.RecipeIndices.Contains(status.RecipeIndex);
        int preferred = ready ? status.RecipeIndex : entry.RecipeIndices.FirstOrDefault(-1);
        if (preferred >= 0)
        {
            string signature = BrowserContent.RecipeKey(Main.recipe[preferred]);
            if (ready && !covered && GuideCrafting.Action(type, 1, signature) is { } craft) rows.Add(craft);
            rows.Add(RecipeRow(type, preferred));
            rows.Add(BossGearGoals.Row(type, signature));
        }
        rows.Add(new(ModText.Get("GearSources", "查看获取来源"), type, Link: GuideLink.Sources));
        if (entry.RecipeIndices.Count > 1)
        {
            rows.Add(new(expanded ? ModText.Get("GearHideRecipes", "收起其他配方")
                : ModText.Format("GearOtherRecipes", "其他阶段内配方（{0}）", entry.RecipeIndices.Count - 1), Link: GuideLink.GearRecipes));
            if (expanded)
                foreach (int index in entry.RecipeIndices.Where(index => index != preferred)) rows.Add(RecipeRow(type, index));
        }
        return rows;
    }

    private static GuideRow RecipeRow(int type, int index)
    {
        var recipe = Main.recipe[index];
        var ingredients = recipe.requiredItem.Where(item => !item.IsAir).ToArray();
        string summary = string.Join(" + ", ingredients.Take(2).Select(item => $"{item.Name} ×{item.stack}"));
        if (ingredients.Length > 2) summary += " …";
        string label = summary.Length == 0 ? ModText.Get("GearRecipe", "查看配方")
            : ModText.Format("GearRecipeMaterials", "配方 · {0}", summary);
        return new(label, type, Link: GuideLink.Recipe, Recipe: BrowserContent.RecipeKey(recipe));
    }
}
