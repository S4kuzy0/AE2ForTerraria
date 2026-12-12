using System;
using System.Collections.Generic;
using System.Linq;
using AE2ForTerraria.Core;
using AE2ForTerraria.Progression;
using AE2ForTerraria.Systems;
using Terraria;
using Terraria.ID;

namespace AE2ForTerraria.UI;

internal enum GuidePage { Sources, Goals, Recipe, Storage, Tutorial, Npc, BossPrep, BossGear, GearItem, Materials, MaterialChoice, Collection, Alternatives, Substitutes }
internal enum GuideLink { None, Sources, Recipe, Npc, Tutorial, Storage, Network, BossDetails, AddBossGoal, Goals, CraftGoal, BossGear, GearItem, GearRecipes,
    Materials, MaterialChoice, ChooseMaterial, Collection, Collect, StopCollect, GoalSteps, TrackDrop, Alternatives, ChooseAlternative, Substitutes, SourceDetails, ReadyIngredients }
internal sealed record GuideRow(string Text, int Item = 0, int Npc = 0, GuideLink Link = GuideLink.None,
    bool Heading = false, bool? Satisfied = null, long Quantity = 1, string Recipe = "", Terraria.DataStructures.Point16? Terminal = null,
    string Badge = "", BrowserBookmark Favorite = null, string Material = null, int Group = -1);

/// <summary>Read-only guidance over the currently registered content. Never runs acquisition callbacks.</summary>
internal static class WikiGuidance
{
    internal static bool Loaded(int type) => type > 0 && ContentSamples.ItemsByType.TryGetValue(type, out var item)
        && !item.IsAir && item.ModItem is not Terraria.ModLoader.Default.UnloadedItem;
    internal static GuideRow ItemLink(int type, string prefix, long quantity = 1) =>
        new(prefix + Lang.GetItemNameValue(type), type, Link: GuideLink.Sources, Quantity: quantity);

    internal static bool? ConditionState(Condition condition)
    {
        if (Main.gameMenu || condition == null) return null;
        if (!AdaptiveProgressionConditions.TryRead(condition.Predicate, out var expression)) return null;
        try
        {
            return expression.Evaluate(field => field.IsStatic ? field.GetValue(null) as bool?
                : field.DeclaringType == typeof(Player) ? field.GetValue(Main.LocalPlayer) as bool? : null);
        }
        catch { return null; }
    }

    private static GuideRow RecipeLink(int type, Recipe recipe, long quantity)
    {
        string stations = string.Join(" / ", RecipeStation.GetRequiredStations(recipe).Select(RecipeStation.DescribeStation));
        return new(ModText.Format("WikiCheckOutput", "检查配方 · 产出 {0} · {1}", recipe.createItem.stack,
            stations.Length == 0 ? ModText.Get("WikiByHand", "徒手") : stations), type,
            Link: GuideLink.Recipe, Quantity: quantity, Recipe: BrowserContent.RecipeKey(recipe));
    }

    internal static DropRecord SuggestedDrop(IReadOnlyList<DropRecord> records, int preferred, bool expert, bool master)
    {
        DropRecord first = null;
        foreach (var record in records)
        {
            if (record.NpcType <= 0 || record.Probability == 0 || record.StackMax <= 0
                || !record.MatchesDifficulty(expert, master, requireKnown: false)) continue;
            if (record.NpcType == preferred) return record;
            first ??= record;
        }
        return first;
    }

    // Keep details behind a single action without evaluating every drop condition on the first page.
    internal static List<GuideRow> SourcePage(int type, long quantity, bool expanded)
    {
        if (!Loaded(type)) return Sources(type);
        quantity = Math.Max(1, quantity);
        if (expanded)
        {
            var full = Sources(type, quantity: quantity);
            full.Insert(1, new(ModText.Get("WikiSummary", "返回来源摘要"), Link: GuideLink.SourceDetails));
            return full;
        }

        GameDataIndex.EnsureBuilt();
        var rows = new List<GuideRow> { SourceTitle(type, quantity) };
        var graph = StorageSystem.Progression;
        int captured = GameDataIndex.GetCaptures(type).FirstOrDefault();
        var shops = GameDataIndex.GetShops(type);
        var hints = graph?.GetSourceHints(type).ToArray() ?? Array.Empty<ProgressionGraph.SourceHint>();
        int preferred = hints.FirstOrDefault(h => h.Npc > 0)?.Npc ?? 0;
        if (graph != null)
        {
            string explanation = graph.GetExplanation(type);
            bool redundant = captured > 0 || hints.Any(h => h.MiningTool > 0 && explanation.EndsWith("\n" + h.Text, StringComparison.Ordinal))
                || shops.Any(s => explanation.EndsWith(
                ModText.Format("WorldShop", "商店 · {0}（含已知到达及商品条件）", s.Name), StringComparison.Ordinal));
            rows.Add(new(redundant ? graph.GetIntervalName(graph.GetTierIndex(ItemKey.Crafted(type))) : explanation));
        }

        if (captured > 0)
            rows.Add(new(ModText.Get("WikiCatch", "捕捉：") + NpcIndex.GetName(captured), Npc: captured, Link: GuideLink.Npc));
        // A critter may also come from a crate. Put its registered net before unrelated containers.
        var inputs = hints.SelectMany(h => h.Inputs)
            .Where(i => i != type && Loaded(i)).Distinct()
            .OrderByDescending(i => captured > 0 && i is ItemID.BugNet or ItemID.GoldenBugNet or ItemID.FireproofBugNet)
            .Take(2).ToList();
        if (inputs.Count > 0) rows.Add(ItemLink(inputs[0], ModText.Get("WikiInput", "所需工具 / 输入：")));
        var recipes = StorageSystem.Recipes?.GetRecipesFor(ItemKey.Crafted(type));
        if (recipes is { Count: > 0 })
        {
            string favorite = Main.gameMenu || Main.dedServ ? null : BrowserFavorites.Find(type)?.Recipe;
            int index = string.IsNullOrEmpty(favorite) ? recipes[0]
                : recipes.FirstOrDefault(n => BrowserContent.RecipeKey(Main.recipe[n]) == favorite, -1);
            if (index >= 0) rows.Add(RecipeLink(type, Main.recipe[index], quantity));
            else rows.Add(new(ModText.Get("WikiRecipeChanged", "该配方当前不可用；可能已被模组修改或移除。"), Satisfied: false));
        }

        if (rows.Count < 5 && shops.FirstOrDefault() is { } shop)
            rows.Add(new(ModText.Get("WikiShop", "购买：") + shop.Name + " · " + shop.Price + Conditional(shop.Conditions.Length),
                Npc: shop.Npc, Link: GuideLink.Npc));
        if (rows.Count < 5 && SuggestedDrop(GameDataIndex.GetNpcSources(type),
            preferred, Main.expertMode, Main.masterMode) is { } drop)
            rows.Add(new(ModText.Get("WikiDefeat", "击败：") + NpcIndex.GetName(drop.NpcType)
                + " · " + drop.Chance + drop.BriefConditions(), Npc: drop.NpcType, Link: GuideLink.Npc));
        if (rows.Count < 5 && hints.FirstOrDefault(h => Loaded(h.MiningTool)) is { } mining)
            rows.Add(new(mining.Text, mining.MiningTool, Link: GuideLink.Sources));
        if (rows.Count < 5 && GameDataIndex.GetContainerSources(type).FirstOrDefault(b =>
            b.Probability != 0 && b.MatchesDifficulty(Main.expertMode, Main.masterMode, requireKnown: false)) is { } bag
            && !rows.Any(r => r.Item == bag.ContainerType))
            rows.Add(new(ModText.Get("WikiContainer", "开启容器：") + Lang.GetItemNameValue(bag.ContainerType)
                + bag.BriefConditions(), bag.ContainerType, Link: GuideLink.Sources));
        if (rows.Count < 5 && inputs.Count > 1 && !rows.Any(r => r.Item == inputs[1]))
            rows.Add(ItemLink(inputs[1], ModText.Get("WikiInput", "所需工具 / 输入：")));
        if (rows.Count <= 2)
        {
            string instructions = hints.FirstOrDefault(h => h.Instructions.Length > 0)?.Instructions;
            if (!string.IsNullOrEmpty(instructions)) rows.Add(new(instructions));
        }
        rows.Add(new(ModText.Get("WikiAllSources", "查看全部来源、步骤与限制"), Link: GuideLink.SourceDetails));
        return rows;
    }

    private static string Conditional(int count) => count > 0 ? ModText.Get("WikiConditional", " · 有条件") : "";

    private static GuideRow SourceTitle(int type, long quantity)
    {
        string target = Lang.GetItemNameValue(type) + (quantity > 1 ? " ×" + UIFormat.Count(quantity) : "");
        return new(target + ModText.Get("WikiSources", " · 获取说明"), type, Heading: true, Quantity: quantity);
    }

    internal static List<GuideRow> Sources(int type, bool includeDrops = true, long quantity = 1)
    {
        var rows = new List<GuideRow>();
        if (!Loaded(type)) { rows.Add(new(ModText.Get("WikiNotLoaded", "内容当前未加载；重新启用对应模组后可继续查询。"))); return rows; }
        GameDataIndex.EnsureBuilt();
        quantity = Math.Max(1, quantity);
        rows.Add(SourceTitle(type, quantity));
        int preferred = 0;
        if (StorageSystem.Progression is { } progression)
        {
            string explanation = progression.GetExplanation(type);
            var all = progression.GetSourceHints(type).ToArray();
            preferred = all.FirstOrDefault(h => h.Npc > 0)?.Npc ?? 0;
            if (all.Any(h => h.MiningTool > 0 && explanation.EndsWith("\n" + h.Text, StringComparison.Ordinal)))
                explanation = progression.GetIntervalName(progression.GetTierIndex(ItemKey.Crafted(type)));
            rows.Add(new(ModText.Get("WikiEarliest", "最早已知路线：") + explanation));
            var hints = all.Where(h => !includeDrops || h.Npc <= 0).GroupBy(h => (h.Text, h.MiningTool, Inputs: string.Join(",", h.Inputs)));
            foreach (var group in hints)
            {
                var hint = group.First();
                if (Loaded(hint.MiningTool))
                {
                    rows.Add(new(hint.Text, hint.MiningTool, Link: GuideLink.Sources));
                    continue;
                }
                if (!explanation.EndsWith("\n" + hint.Text, StringComparison.Ordinal))
                    rows.Add(new(hint.Text, Heading: true));
                if (hint.Instructions.Length > 0) rows.Add(new(hint.Instructions));
                foreach (int input in hint.Inputs.Distinct().Where(Loaded)) rows.Add(ItemLink(input, ModText.Get("WikiInput", "所需工具 / 输入：")));
            }
        }
        // catchItem is a current declaration. A modded catch/spawn hook may still add restrictions.
        foreach (int species in GameDataIndex.GetCaptures(type))
        {
            if (!ContentSamples.NpcsByNetId.TryGetValue(species, out var npc)) continue;
            rows.Add(new(ModText.Get("WikiCatch", "捕捉：") + npc.FullName, Npc: npc.type, Link: GuideLink.Npc, Heading: true));
            rows.Add(new(ModText.Get("WikiCatchHelp", "操作：使用合适的捕虫网捕捉活的小动物；特殊生物可能要求专用网或额外条件。")));
            string habitat = StorageSystem.Acquisition.GetSpawnCondition(npc.type);
            rows.Add(new(ModText.Get("WikiHabitat", "出没信息：") + (string.IsNullOrWhiteSpace(habitat) ? ModText.Get("WikiNoHabitat", "未提供公开地点 / 时间信息") : habitat)));
            if (npc.ModNPC != null) rows.Add(new(ModText.Get("WikiCatchMod", "模组捕捉限制尚需在游戏中核对，不能仅凭 catchItem 判定当前可捕捉。")));
        }
        foreach (var shop in GameDataIndex.GetShops(type))
        {
            rows.Add(new(ModText.Get("WikiShop", "购买：") + shop.Name, Npc: shop.Npc, Link: GuideLink.Npc, Heading: true));
            rows.Add(new(ModText.Format("WikiShopPrice", "找该 NPC 打开商店 · 基础价格 {0}，实际价格以商店为准。", shop.Price)));
            foreach (var condition in shop.Conditions) rows.Add(new(ModText.Get("WikiShopCondition", "出售条件：") + condition.Description.Value, Satisfied: ConditionState(condition)));
            if (shop.Conditions.Length == 0) rows.Add(new(ModText.Get("WikiShopOpen", "商品声明没有附加条件；仍需 NPC 在场，动态商店可能另有调整。")));
        }
        if (includeDrops) AddDropSources(rows, GameDataIndex.GetNpcSources(type), preferred);
        foreach (var drop in includeDrops ? GameDataIndex.GetContainerSources(type) : Array.Empty<DropRecord>())
        {
            rows.Add(new(ModText.Get("WikiContainer", "开启容器：") + Lang.GetItemNameValue(drop.ContainerType), drop.ContainerType, Link: GuideLink.Sources, Heading: true));
            rows.Add(new(ModText.Get("WikiContainerHelp", "操作：先获得容器，再在背包中右键开启；钥匙、模式和特殊限制以该容器要求为准。")));
            rows.Add(new(ModText.Get("WikiOutput", "产出：") + drop.Summary));
            foreach (string condition in drop.ConditionDescriptions()) rows.Add(new(ModText.Get("WikiOpenCondition", "开启 / 掉落条件：") + condition));
        }
        var recipes = StorageSystem.Recipes?.GetRecipesFor(ItemKey.Crafted(type)) ?? Array.Empty<int>();
        if (recipes.Count > 0)
        {
            rows.Add(new(ModText.Format("WikiRecipes", "制作路线（{0} 种）", recipes.Count), Heading: true));
            foreach (int index in recipes)
            {
                var recipe = Main.recipe[index];
                rows.Add(RecipeLink(type, recipe, quantity));
            }
        }
        // Keep explicitly registered information, including third-party Mod.Call additions.
        var extra = StorageSystem.Acquisition.GetSources(ItemKey.Crafted(type)).Where(s => !GameDataIndex.IsIndexedSourceText(s)).Distinct();
        foreach (string text in extra) rows.Add(new(ModText.Get("WikiExtra", "补充登记：") + text));
        rows.Add(new(ModText.Get("WikiSourceHelp", "点击带图标的条目可继续查工具、材料或 NPC；以下为当前已登记路线，未收录不代表无法获得。")));
        rows.Add(new(ModText.Get("WikiUnknownTip", "条件没有状态标记时，表示尚不能安全自动判断；阶段排序不等于当前满足全部条件。")));
        return rows;
    }

    internal static void AddDropSources(List<GuideRow> rows, IEnumerable<DropRecord> records, int preferred)
    {
        var routes = records.GroupBy(d => d.NpcType).OrderByDescending(g => g.Key == preferred);
        foreach (var npc in routes)
        {
            rows.Add(new(ModText.Get("WikiDefeat", "击败：") + NpcIndex.GetName(npc.Key), Npc: Math.Max(0, npc.Key),
                Link: npc.Key > 0 ? GuideLink.Npc : GuideLink.None, Heading: true));
            // Keep every rule's rate, stack and conditions on its own line. Never sum
            // overlapping rules or move conditions from one variant to another.
            foreach (var drop in npc.OrderByDescending(d => d.MatchesDifficulty(Main.expertMode, Main.masterMode, requireKnown: false)))
            {
                string text = ModText.Format("WikiDropSummary", "掉落 · {0}", drop.Summary);
                if (drop.Conditions.Count > 0) text += " · " + string.Join(" · ", drop.ConditionDescriptions().Distinct());
                rows.Add(new(text));
            }
            string habitat = StorageSystem.Acquisition.GetSpawnCondition(npc.Key);
            rows.Add(new(ModText.Get("WikiHabitat", "出没信息：") + (string.IsNullOrWhiteSpace(habitat)
                ? ModText.Get("WikiNoSpawn", "该 NPC 未登记公开生成条件；点名称查看详情。") : habitat)));
        }
    }

    internal static Dictionary<int, long> Stock(out string source)
    {
        var result = new Dictionary<int, long>();
        var snapshot = PinnedInventory.Snapshot(); source = PinnedInventory.Status;
        void Add(int type, long count) => result[type] = StorageAmounts.Add(result.GetValueOrDefault(type), count);
        if (snapshot != null) foreach (var entry in snapshot) Add(entry.Key.Type, entry.Value);
        else if (!Main.gameMenu && Main.LocalPlayer?.inventory != null)
            foreach (var item in Main.LocalPlayer.inventory) if (item != null && !item.IsAir) Add(item.type, item.stack);
        return result;
    }

    internal static List<GuideRow> Npc(int type)
    {
        var rows = new List<GuideRow>();
        if (type <= 0 || !ContentSamples.NpcsByNetId.TryGetValue(type, out var npc)) return new() { new(ModText.Get("WikiNoNpc", "NPC 当前未加载。")) };
        GameDataIndex.EnsureBuilt();
        rows.Add(new(npc.FullName, Npc: type, Heading: true));
        rows.Add(new(NpcBestiary.Describe(type)));
        rows.Add(new(ModText.Format("BookStats", "生命 {0}    伤害 {1}    防御 {2}", npc.lifeMax, npc.damage, npc.defense)));
        string habitat = StorageSystem.Acquisition.GetSpawnCondition(type);
        rows.Add(new(ModText.Get("WikiSpawn", "出没 / 入住信息：") + (string.IsNullOrWhiteSpace(habitat) ? ModText.Get("WikiSpawnNotListed", "未登记公开条件，特殊生成规则尚不能自动确认。") : habitat)));
        foreach (var drop in GameDataIndex.GetNpcDropRecords(type))
        {
            rows.Add(new(Lang.GetItemNameValue(drop.ItemType) + " · " + drop.Summary, drop.ItemType, Link: GuideLink.Sources));
            foreach (string condition in drop.ConditionDescriptions()) rows.Add(new(ModText.Get("WikiDropCondition", "掉落条件：") + condition));
        }
        return rows;
    }

    // A recipe group is one requirement. Expand members only when the player asks for them.
    internal static List<GuideRow> Substitutes(int id, int original, long quantity)
    {
        if (!Loaded(original) || !RecipeGroup.recipeGroups.TryGetValue(id, out var group)
            || !group.ValidItems.Contains(original))
            return new() { new(ModText.Get("WikiGroupChanged", "替代材料已变化，请返回并重新检查配方。")) };

        var stock = Stock(out string source);
        var rows = new List<GuideRow>
        {
            new(group.GetText() + " · " + source, Heading: true),
            new(ModText.Get("WikiGroupHelp", "任选一种或混用 · 显示库存总量，点击查来源"))
        };
        foreach (int type in group.ValidItems.Where(Loaded)
            .OrderByDescending(t => stock.GetValueOrDefault(t)).ThenBy(Lang.GetItemNameValue).ThenBy(t => t))
        {
            string label = ModText.Format("WikiMember", "{0} · 持有 {1}", Lang.GetItemNameValue(type),
                UIFormat.Count(stock.GetValueOrDefault(type)));
            rows.Add(new(label, type, Link: GuideLink.Sources, Quantity: Math.Max(1, quantity)));
        }
        return rows;
    }

    internal static void AddReadyIngredients(List<GuideRow> rows, List<GuideRow> ingredients, bool expanded)
    {
        int count = ingredients.Count(row => row.Satisfied == true);
        if (count == 0) return;
        rows.Add(new(expanded ? ModText.Format("WikiHideReady", "收起已备材料（{0}）", count)
            : ModText.Format("WikiShowReady", "已备材料（{0}）· 展开", count),
            Link: GuideLink.ReadyIngredients, Satisfied: true));
        if (expanded) rows.AddRange(ingredients.Where(r => r.Satisfied == true));
    }

    internal static GuideRow StationRequirement(int tile, IReadOnlyList<Item> installed,
        IReadOnlyDictionary<int, long> stock, bool? nearby)
    {
        bool terminal = installed != null;
        Item active = installed?.FirstOrDefault(item => RecipeStation.Provides(item, tile));
        int item = active?.type ?? RecipeStation.SuggestedItem(tile, stock, terminal);
        string station = RecipeStation.DescribeStation(tile);
        if (terminal && item <= 0)
            return new(ModText.Format("StationManual", "没有可装入终端的工作站 · 靠近 {0} 手工制作", station), Satisfied: false);
        if (item > 0 && item != RecipeStation.StationItem(tile))
            station = ModText.Format("StationEquivalent", "{0}（可代替 {1}）", Lang.GetItemNameValue(item), station);
        string label = terminal ? ModText.Format("WikiTerminalSlot", "终端工作站槽 · {0}", station)
            : ModText.Format("WikiNearby", "角色附近 · {0}", station);
        return new(label, item, Link: item > 0 ? GuideLink.Sources : GuideLink.None,
            Satisfied: terminal ? active != null : nearby);
    }

    internal static List<GuideRow> RecipeHelp(int type, string signature, long amount, bool showReady = false)
    {
        var rows = new List<GuideRow>();
        if (!Loaded(type)) return new() { new(ModText.Get("WikiMissingItem", "物品当前未加载；记录保留，不能跳转到其他物品。")) };
        var recipes = StorageSystem.Recipes.GetRecipesFor(ItemKey.Crafted(type));
        int index = string.IsNullOrEmpty(signature) ? recipes.FirstOrDefault(-1)
            : recipes.FirstOrDefault(i => BrowserContent.RecipeKey(Main.recipe[i]) == signature, -1);
        rows.Add(new(ModText.Get("WikiRecipeCheck", "制作检查：") + Lang.GetItemNameValue(type), type, Heading: true));
        if (index < 0)
        {
            rows.Add(new(ModText.Get("WikiRecipeChanged", "该配方当前不可用；可能已被模组修改或移除。")));
            rows.Add(ItemLink(type, ModText.Get("WikiReselect", "重新选择获取路线："), Math.Max(1, amount))); return rows;
        }
        var recipe = Main.recipe[index];
        var stock = Stock(out string source);
        var pool = new RecipeTreeStock(stock);
        amount = Math.Max(1, amount);
        long output = Math.Max(1, recipe.createItem.stack), batches = amount / output + (amount % output == 0 ? 0 : 1);
        rows.Add(new(ModText.Format("WikiReadOnly", "制作 {0} 件 · {1} · 仅检查，不消耗物品", UIFormat.Count(amount), source)));
        if (output > 1)
            rows.Add(new(ModText.Format("WikiBatches", "每次产出 {0} · 需要制作 {1} 次", UIFormat.Count(output), UIFormat.Count(batches))));
        var ingredients = new List<GuideRow>();
        foreach (var item in recipe.requiredItem.Where(i => !i.IsAir))
        {
            int groupId = recipe.acceptedGroups.FirstOrDefault(id =>
                RecipeGroup.recipeGroups.TryGetValue(id, out var candidate) && candidate.ValidItems.Contains(item.type), -1);
            RecipeGroup group = RecipeGroup.recipeGroups.GetValueOrDefault(groupId);
            bool overflow = batches > long.MaxValue / Math.Max(1, item.stack);
            long need = overflow ? long.MaxValue : batches * item.stack, missing = need;
            if (group == null) missing -= pool.Take(item.type, missing);
            else foreach (int candidate in group.ValidItems.Where(Loaded).OrderBy(t => t))
            {
                missing -= pool.Take(candidate, missing);
                if (missing == 0) break;
            }
            ingredients.Add(new(ModText.Format("WikiIngredient", "{0} · 需要 {1} · 缺 {2}", group?.GetText() ?? item.Name, UIFormat.Count(need), UIFormat.Count(missing))
                + (overflow ? ModText.Get("WikiOverflow", "（数量超出范围）") : group == null ? "" : ModText.Get("WikiChoose", " · 查看替代")),
                item.type, Link: group == null ? GuideLink.Sources : GuideLink.Substitutes, Group: groupId,
                Satisfied: !overflow && missing == 0, Quantity: overflow ? 1 : Math.Max(1, missing)));
        }
        var requirements = new List<GuideRow>();
        var terminal = PinnedInventory.HasOpenTerminal && UISystem.TerminalReadable ? UISystem.ActiveCraftingTerminal : null;
        var stations = terminal?.ConnectedStations();
        var required = RecipeStation.GetRequiredStations(recipe);
        foreach (int tile in required)
        {
            bool? nearby = !Main.gameMenu && Main.LocalPlayer?.adjTile is { } adjacent
                && tile >= 0 && tile < adjacent.Length ? adjacent[tile] : null;
            requirements.Add(StationRequirement(tile, stations, stock, nearby));
        }
        bool manualStation = terminal != null && requirements.Any(r => r.Satisfied == false && r.Item == 0);
        if (required.Count == 0) requirements.Add(new(ModText.Get("WikiNoStation", "工作站：徒手"), Satisfied: true));
        foreach (var condition in recipe.Conditions)
            requirements.Add(new(ModText.Get("WikiCondition", "环境 / 解锁：") + condition.Description.Value, Satisfied: ConditionState(condition)));

        // Show the first blocker of each kind before long ingredient or condition lists.
        var pending = requirements.Where(r => r.Satisfied != true).OrderBy(r => r.Satisfied == null).ToList();
        if (pending.Count > 0) rows.Add(pending[0]);
        var shortages = ingredients.Where(r => r.Satisfied == false).ToList();
        if (shortages.Count > 0) rows.Add(new(ModText.Get("WikiDirect", "直接材料 · 点击缺项查来源"), Heading: true));
        rows.AddRange(shortages.Take(2));
        rows.AddRange(pending.Skip(1));
        rows.AddRange(shortages.Skip(2));
        rows.AddRange(requirements.Where(r => r.Satisfied == true));
        AddReadyIngredients(rows, ingredients, showReady);
        if (PinnedInventory.HasOpenTerminal)
        {
            var favorite = BrowserFavorites.Find(type, BrowserContent.RecipeKey(recipe));
            var routes = favorite?.Materials == null ? MaterialRoutes.Automatic : new MaterialRoutes(favorite);
            rows.Add(new(ModText.Get("GuideCraftCheck", "终端完整路线检查 · 当前配方"), Heading: true));
            if (favorite?.Materials != null)
                rows.Add(new(ModText.Get("RouteEdit", "材料路线 · 换配方或直接采集"), Link: GuideLink.Materials, Favorite: favorite));
            if (!routes.Valid)
            {
                rows.Add(new(ModText.Get("RouteUnavailable", "所选路线失效或出现循环，请检查材料路线。"), Satisfied: false));
                return rows;
            }
            var plan = TerminalCraftingCacheSystem.Current.Plan(ItemKey.Crafted(type), amount, recipe, routes.Choices);
            foreach (string reason in plan.BlockedReasons) rows.Add(new(reason, Link: GuideLink.Tutorial, Satisfied: false));
            foreach (var missing in plan.Missing)
            {
                if (shortages.Any(r => r.Link == GuideLink.Sources && r.Item == missing.Key.Type && r.Quantity == missing.Amount)) continue;
                rows.Add(new(ModText.Format("WikiPlanMissing", "缺少 {0} ×{1}", missing.ItemName, UIFormat.Count(missing.Amount)),
                    missing.Key.Type, Link: GuideLink.Sources, Satisfied: false, Quantity: missing.Amount));
            }
            if (plan.FullySatisfied) rows.Add(new(ModText.Get("WikiPlanReady", "完整计划已满足；执行前仍会复核输出容量和动态条件。"), Satisfied: true));
            else if (plan.Limited) rows.Add(new(ModText.Get("WikiPlanLimited", "规划尚未完成；可缩小数量或分批制作。")));
            rows.Add(new(ModText.Get("WikiStorageHelp", "排查库存容量、过滤和权限"), Link: GuideLink.Storage));
        }
        if (terminal == null || manualStation)
            rows.Add(new(required.Count == 0 ? ModText.Get("WikiHandCraft", "满足条件后，在背包制作栏徒手制作。")
                : ModText.Get("WikiVanillaCraft", "普通制作：靠近工作站并满足上方环境后，在原版制作栏操作。")));
        else rows.Add(new(ModText.Get("WikiTerminalCraft", "终端制作：将工作站物品放入终端工作站槽，环境按下单玩家判断。绿色材料状态仍须经过权限及完整计划复核。")));
        rows.Add(new(ModText.Get("WikiTutorial", "查看终端入门：工作站怎么放、怎样存取与合成"), Link: GuideLink.Tutorial));
        return rows;
    }
}
