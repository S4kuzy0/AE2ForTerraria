using System;
using System.Collections.Generic;
using System.Linq;
using AE2ForTerraria.Core;
using AE2ForTerraria.UI;
using Terraria;
using Terraria.ID;

namespace AE2ForTerraria.Systems;

internal static class WikiGuidanceRegression
{
    internal static void Run(Action<bool, string> check)
    {
        GameDataIndex.EnsureBuilt();
        var frog = WikiGuidance.Sources(ItemID.FrogLeg);
        check(frog.Any(r => r.Text.Contains(ModText.Get("FishAny", "钓鱼：任意有效水域，无 Boss 门槛")))
            && frog.Any(r => r.Text.Contains(ModText.Get("StageFirst", "Boss 前"))),
            "wiki keeps pre-boss fishing alongside loaded drops and recipes");
        var squirrel = WikiGuidance.Sources(ItemID.Squirrel);
        check(squirrel.Any(r => r.Item == ItemID.BugNet && r.Link == GuideLink.Sources)
            && squirrel.Any(r => r.Npc == NPCID.Squirrel && r.Link == GuideLink.Npc),
            "capture guidance links the actual catchItem NPC and its required tool");
        var preview = WikiGuidance.SourcePage(ItemID.Squirrel, 2, false);
        var details = WikiGuidance.SourcePage(ItemID.Squirrel, 2, true);
        check(preview.Count <= 6 && preview.Take(4).Any(r => r.Item == ItemID.BugNet)
            && preview.Take(4).Any(r => r.Npc == NPCID.Squirrel) && preview[^1].Link == GuideLink.SourceDetails,
            "compact capture summary places the creature and its tool among the first four rows");
        check(details[1].Link == GuideLink.SourceDetails && details[0].Quantity == 2
            && details.Skip(2).SequenceEqual(WikiGuidance.Sources(ItemID.Squirrel, quantity: 2).Skip(1)), "full sources retain all registered instructions and links");
        var available = new GuideRow(ModText.Get("HelpReady", "已就绪"), ItemID.Wood, Link: GuideLink.Sources, Satisfied: true);
        var materials = new List<GuideRow> { available, new("missing", ItemID.Gel, Satisfied: false) };
        var ready = new List<GuideRow>();
        WikiGuidance.AddReadyIngredients(ready, materials, false);
        check(ready.Single().Link == GuideLink.ReadyIngredients, "ready materials take a single row when collapsed");
        ready.Clear();
        WikiGuidance.AddReadyIngredients(ready, materials, true);
        check(ready.Count == 2 && ready.Last() == available, "expanding ready materials recovers only the available links");
        check(WikiGuidance.Sources(int.MaxValue).Single().Text == ModText.Get("WikiNotLoaded", "内容当前未加载；重新启用对应模组后可继续查询。"),
            "unloaded wiki target produces an explicit unavailable page without an item lookup crash");
        check(WikiGuidance.Sources(ItemID.WorkBench).Any(r => r.Link == GuideLink.Recipe && r.Recipe.Length > 0),
            "source guide creates stable links to currently registered recipes");
        check(GameDataIndex.GetShops(ItemID.BugNet).Any(s => s.Npc == NPCID.Merchant),
            "shop guidance retains declared NPC identity without executing shop callbacks");

        var empty = new Dictionary<int, long>();
        var mythril = ContentSamples.ItemsByType[ItemID.MythrilAnvil];
        var iron = ContentSamples.ItemsByType[ItemID.IronAnvil];
        var inStock = new Dictionary<int, long> { [mythril.type] = 1 };
        var suggest = WikiGuidance.StationRequirement(TileID.Anvils, Array.Empty<Item>(), inStock, true);
        var recognize = WikiGuidance.StationRequirement(TileID.Anvils, new[] { mythril }, empty, false);
        check(suggest.Item == mythril.type && suggest.Satisfied == false && suggest.Link == GuideLink.Sources
            && recognize.Item == mythril.type && recognize.Satisfied == true,
            "station guide distinguishes an available equivalent from an installed equivalent");
        check(!RecipeStation.Provides(iron, TileID.MythrilAnvil)
            && WikiGuidance.StationRequirement(TileID.MythrilAnvil, new[] { iron }, empty, true).Satisfied == false,
            "a lower station cannot satisfy the higher one, even if the player stands near it");
        var altar = WikiGuidance.StationRequirement(TileID.DemonAltar, Array.Empty<Item>(), empty, false);
        check(!RecipeStation.DescribeStation(TileID.DemonAltar).Contains("#") && !altar.Text.Contains("#26"),
            "Demon and Crimson Altars have a useful name without a loaded map legend");
        check(altar.Satisfied == false && (altar.Item == 0
            ? altar.Link == GuideLink.None && altar.Text == ModText.Format("StationManual", "没有可装入终端的工作站 · 靠近 {0} 手工制作", RecipeStation.DescribeStation(TileID.DemonAltar))
            : altar.Link == GuideLink.Sources && TerminalCraftingExecutor.HasStation(new[] { ContentSamples.ItemsByType[altar.Item] }, TileID.DemonAltar)),
            "altar explains manual crafting or points to an actual compatible station item");
        var equivalents = ContentSamples.ItemsByType.Values.Where(i => !i.IsAir && i.createTile >= TileID.Count)
            .SelectMany(i => Terraria.ModLoader.TileLoader.GetTile(i.createTile)?.AdjTiles?.Where(tile => tile >= 0)
                .Select(tile => (item: i, tile)) ?? Enumerable.Empty<(Item item, int tile)>()).ToArray();
        check(equivalents.All(e => TerminalCraftingExecutor.HasStation(new[] { e.item }, e.tile)
            && WikiGuidance.StationRequirement(e.tile, new[] { e.item }, empty, false).Satisfied == true),
            $"all {equivalents.Length} declared mod station equivalences match terminal checks");

        var original = Main.recipe; int count = Recipe.numRecipes; bool menu = Main.gameMenu;
        try
        {
            int calls = 0;
            var unknown = new Condition("Mods.AE2ForTerraria.Tests.UnknownGuideCondition", () => ++calls > 0);
            Main.gameMenu = false;
            check(WikiGuidance.ConditionState(unknown) == null && calls == 0,
                "guidance leaves opaque condition unknown and does not execute side effects");
            Main.gameMenu = true;
            check(WikiGuidance.ConditionState(Condition.Hardmode) == null,
                "main-menu guidance does not claim current world condition state");

            void Recipes(params Recipe[] values) { Main.recipe = values; Recipe.numRecipes = values.Length; StorageSystem.Recipes.Build(); }
            BookmarkTree Build(int type, RecipeTreeStock pool)
            {
                var tree = new BookmarkTree(new BrowserBookmark(BrowserContent.Name(type)), pool);
                for (int tick = 0; tick < 1000 && !tree.Complete; tick++) tree.Advance(32);
                check(tree.Complete, "wiki next-step fixture finishes incrementally"); return tree;
            }
            var multi = Recipe.Create(ItemID.Torch, 3).AddIngredient(ItemID.Wood, 2).AddTile(TileID.WorkBenches);
            Recipes(multi);
            var lookup = WikiGuidance.SourcePage(ItemID.Torch, 20, false).Single(r => r.Link == GuideLink.Recipe);
            var checkRows = WikiGuidance.RecipeHelp(ItemID.Torch, lookup.Recipe, lookup.Quantity);
            check(lookup.Quantity == 20 && checkRows.Any(r => r.Text == ModText.Format("WikiBatches", "每次产出 {0} · 需要制作 {1} 次", "3", "7"))
                && checkRows.Any(r => r.Item == ItemID.Wood && r.Link == GuideLink.Sources && r.Quantity == 14),
                "source links preserve the requested 20 torches and round up to seven batches of two wood");
            check(checkRows.Any(r => r.Item == RecipeStation.StationItem(TileID.WorkBenches) && r.Item > 0
                && r.Link == GuideLink.Sources && r.Text.Contains(RecipeStation.DescribeStation(TileID.WorkBenches))),
                "station lookup and station link name the same placeable item");
            check(checkRows.FindIndex(r => r.Item == RecipeStation.StationItem(TileID.WorkBenches)) <
                checkRows.FindIndex(r => r.Item == ItemID.Wood),
                "unknown workstation status is visible before the material list");
            check(WikiGuidance.RecipeHelp(ItemID.Torch, "removed-route", 20)
                .Any(r => r.Link == GuideLink.Sources && r.Quantity == 20),
                "reselecting a removed recipe preserves the target quantity");
            var grouped = Recipe.Create(ItemID.Torch, 3).AddRecipeGroup(RecipeGroupID.Wood, 2);
            Recipes(grouped);
            var choices = WikiGuidance.RecipeHelp(ItemID.Torch, "", 20);
            var compact = choices.Single(r => r.Link == GuideLink.Substitutes);
            var members = WikiGuidance.Substitutes(compact.Group, compact.Item, compact.Quantity);
            check(compact.Quantity == 14 && !choices.Any(r => r.Item == ItemID.BorealWood)
                && members.Any(r => r.Item == ItemID.BorealWood && r.Quantity == 14 && r.Link == GuideLink.Sources),
                "recipe group uses a single row and carries the residual quantity into alternative sources");
            check(WikiGuidance.Substitutes(compact.Group, ItemID.Torch, 14).Single().Link == GuideLink.None,
                "an unrelated item cannot reuse an old group link");
            var target = Build(ItemID.Torch, new RecipeTreeStock(new Dictionary<int, long>()));
            check(GuideGoals.NextSteps(target).Any(r => r.Link == GuideLink.Substitutes && r.Group == compact.Group && r.Quantity == 2),
                "next steps open the whole acceptable group instead of assuming the first member");
            var recipe = Recipe.Create(ItemID.Torch).AddIngredient(ItemID.Wood, 2);
            Recipes(recipe);
            string signature = BrowserContent.RecipeKey(recipe);
            var stock = new Dictionary<int, long> { [ItemID.Wood] = 3 };
            var pool = new RecipeTreeStock(stock);
            var first = Build(ItemID.Torch, pool); var second = Build(ItemID.Torch, pool);
            check(GuideGoals.NextSteps(first).Any(r => r.Link == GuideLink.Recipe && r.Item == ItemID.Torch)
                && GuideGoals.NextSteps(second).Any(r => r.Link == GuideLink.Sources && r.Item == ItemID.Wood && r.Quantity == 1),
                "favorite next steps share inventory and distinguish crafting from collecting");
            check(stock[ItemID.Wood] == 3, "guidance never consumes the actual stock dictionary");
            check(WikiGuidance.RecipeHelp(ItemID.Torch, signature, 1).Any(r => r.Item == ItemID.Wood),
                "recipe guide reads current required ingredients");
            recipe.requiredItem[0] = new Item(ItemID.StoneBlock, 7); StorageSystem.Recipes.Build();
            check(WikiGuidance.RecipeHelp(ItemID.Torch, signature, 1).Any(r => r.Text == ModText.Get("WikiRecipeChanged", "该配方当前不可用；可能已被模组修改或移除。")),
                "changed recipe invalidates the old signature instead of silently changing a followed route");
            var changedFavorite = new BookmarkTree(new BrowserBookmark(BrowserContent.Name(ItemID.Torch), signature), new RecipeTreeStock(stock));
            for (int tick = 0; tick < 1000 && !changedFavorite.Complete; tick++) changedFavorite.Advance(32);
            check(changedFavorite.PreferredRecipeMissing && GuideGoals.NextSteps(changedFavorite)
                .Any(r => r.Satisfied == false && r.Text == ModText.Get("GoalRecipeChanged", "收藏配方已变更，当前为替代预览，请重新选择。")),
                "favorite guidance explains a replaced recipe instead of silently reusing an obsolete route");
            check(WikiGuidance.RecipeHelp(ItemID.Torch, "", 1).Any(r => r.Item == ItemID.StoneBlock)
                && !WikiGuidance.RecipeHelp(ItemID.Torch, "", 1).Any(r => r.Item == ItemID.Wood),
                "new route selection reflects changed ingredients immediately");
            Recipes();
            check(!WikiGuidance.Sources(ItemID.Torch).Any(r => r.Link == GuideLink.Recipe),
                "removed recipe disappears from source action links");
            var missing = new BookmarkTree(new BrowserBookmark("item:MissingWikiMod/FormerItem"));
            check(GuideGoals.NextSteps(missing).Single().Text == ModText.Format("GoalUnavailable", "内容未加载：{0}，收藏仍保留。", missing.MissingContent),
                "missing-mod goal retains its identity and explains why it cannot expand");
            Recipes(Recipe.Create(ItemID.StoneBlock).AddIngredient(ItemID.StoneWall, 4),
                Recipe.Create(ItemID.StoneWall, 4).AddIngredient(ItemID.StoneBlock));
            var cyclic = Build(ItemID.StoneBlock, new RecipeTreeStock(new Dictionary<int, long>()));
            check(GuideGoals.NextSteps(cyclic).Count() == 1 && GuideGoals.NextSteps(cyclic).Single().Link == GuideLink.Sources,
                "cyclic conversion becomes one collection action without a false ready-to-craft step");
        }
        finally { Main.recipe = original; Recipe.numRecipes = count; Main.gameMenu = menu; StorageSystem.Recipes.Build(); }
    }
}
