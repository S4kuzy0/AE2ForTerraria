using System;
using System.Collections.Generic;
using System.Linq;
using AE2ForTerraria.Systems;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.WorldBuilding;

namespace AE2ForTerraria.UI;

/// <summary>Recipe Browser categories, evaluated against loaded content, shared by both catalogues.</summary>
internal static class BrowserCategories
{
    internal sealed record Category(BrowserCategoryId Id, Func<Item, bool> Matches, Category[] Children = null)
    { public string Name => BrowserCategoryText.Display(Id); }
    private static Category C(BrowserCategoryId id, Func<Item, bool> match, params Category[] children) => new(id, match, children);
    private static Category Union(BrowserCategoryId id, params Category[] children) => C(id, i => children.Any(c => c.Matches(i)), children);
    private static Category[] _items;
    private static HashSet<int> _stations;
    private static readonly Dictionary<(int, int, int), bool> Results = new();
    private static readonly Dictionary<Category, int> Icons = new();
    private static Core.RecipeIndex _recipeIndex;
    private static int _recipeRevision = -1;
    public static void Reset() { _items = null; _stations = null; Results.Clear(); Icons.Clear(); _recipeIndex = null; _recipeRevision = -1; }
    private static void RefreshRecipes()
    {
        var index = Systems.StorageSystem.Recipes;
        int revision = index?.Revision ?? -1;
        if (_stations != null && ReferenceEquals(_recipeIndex, index) && _recipeRevision == revision) return;
        _stations = new HashSet<int>(Main.recipe.Take(Recipe.numRecipes).Where(r => r != null && !r.Disabled).SelectMany(r => r.requiredTile).Where(t => t >= 0));
        _recipeIndex = index; _recipeRevision = revision; Results.Clear(); Icons.Clear();
    }
    internal static int Icon(Category category)
    {
        RefreshRecipes();
        if (Icons.TryGetValue(category, out int icon)) return icon;
        icon = category.Id switch
        {
            BrowserCategoryId.All => ItemID.CopperShortsword, BrowserCategoryId.Weapons => ItemID.IronBroadsword, BrowserCategoryId.Tools => ItemID.IronPickaxe,
            BrowserCategoryId.Armor => ItemID.IronHelmet, BrowserCategoryId.Placeables => ItemID.Wood, BrowserCategoryId.Walls => ItemID.StoneWall,
            BrowserCategoryId.Potions => ItemID.LesserHealingPotion, BrowserCategoryId.Accessories => ItemID.CloudinaBottle,
            BrowserCategoryId.Expert => ItemID.DemonHeart, BrowserCategoryId.Fishing => ItemID.WoodFishingPole,
            BrowserCategoryId.Stations => ItemID.WorkBench, BrowserCategoryId.Other => ItemID.Chest,
            _ => ContentSamples.ItemsByType.Values.Where(i => i.type > 0 && i.type < ItemID.Count)
                .OrderBy(i => i.type).FirstOrDefault(category.Matches)?.type
                ?? ContentSamples.ItemsByType.Values.FirstOrDefault(category.Matches)?.type ?? ItemID.Book
        };
        Icons[category] = icon; return icon;
    }
    public static Category[] Items
    {
        get
        {
            RefreshRecipes();
            if (_items != null) return _items;
            var categories = new List<Category>
            {
                C(BrowserCategoryId.All, i => true),
                Union(BrowserCategoryId.Weapons, C(BrowserCategoryId.Melee, i => i.CountsAsClass(DamageClass.Melee) && i.pick == 0 && i.axe == 0 && i.hammer == 0),
                    C(BrowserCategoryId.Yoyos, i => ItemID.Sets.Yoyo[i.type]), C(BrowserCategoryId.Magic, i => i.CountsAsClass(DamageClass.Magic)),
                    C(BrowserCategoryId.Ranged, i => i.CountsAsClass(DamageClass.Ranged) && i.ammo == 0), C(BrowserCategoryId.Throwing, i => i.CountsAsClass(DamageClass.Throwing)),
                    C(BrowserCategoryId.Summon, i => i.CountsAsClass(DamageClass.Summon) && !i.sentry && !ProjectileID.Sets.IsAWhip[i.shoot]),
                    C(BrowserCategoryId.Whips, i => ProjectileID.Sets.IsAWhip[i.shoot]), C(BrowserCategoryId.Sentries, i => i.sentry)),
                Union(BrowserCategoryId.Tools, C(BrowserCategoryId.Pickaxes, i => i.pick > 0), C(BrowserCategoryId.Axes, i => i.axe > 0), C(BrowserCategoryId.Hammers, i => i.hammer > 0)),
                Union(BrowserCategoryId.Armor, C(BrowserCategoryId.Head, i => i.headSlot >= 0), C(BrowserCategoryId.Body, i => i.bodySlot >= 0), C(BrowserCategoryId.Legs, i => i.legSlot >= 0)),
                C(BrowserCategoryId.Placeables, i => i.createTile >= 0,
                    C(BrowserCategoryId.Stations, i => _stations.Contains(i.createTile)), C(BrowserCategoryId.Furniture, i => i.createTile > 0 && Main.tileFrameImportant[i.createTile]),
                    C(BrowserCategoryId.Blocks, i => i.createTile >= 0 && !Main.tileFrameImportant[i.createTile]), C(BrowserCategoryId.Containers, i => i.createTile >= 0 && Main.tileContainer[i.createTile]),
                    C(BrowserCategoryId.Wiring, i => ItemID.Sets.SortingPriorityWiring[i.type] > -1),
                    C(BrowserCategoryId.Statues, i => GenVars.statueList != null && GenVars.statueList.Any(p => p.X == i.createTile && p.Y == i.placeStyle)),
                    C(BrowserCategoryId.Doors, i => TileID.Sets.RoomNeeds.CountsAsDoor.Contains(i.createTile)), C(BrowserCategoryId.Chairs, i => TileID.Sets.RoomNeeds.CountsAsChair.Contains(i.createTile)),
                    C(BrowserCategoryId.Tables, i => TileID.Sets.RoomNeeds.CountsAsTable.Contains(i.createTile)), C(BrowserCategoryId.Lighting, i => TileID.Sets.RoomNeeds.CountsAsTorch.Contains(i.createTile)),
                    C(BrowserCategoryId.Torches, i => i.createTile >= 0 && TileID.Sets.Torch[i.createTile])),
                C(BrowserCategoryId.Walls, i => i.createWall >= 0), C(BrowserCategoryId.Accessories, i => i.accessory, C(BrowserCategoryId.Wings, i => i.wingSlot > 0)),
                C(BrowserCategoryId.Ammo, i => i.ammo != 0),
                C(BrowserCategoryId.Potions, i => i.UseSound?.IsTheSameAs(SoundID.Item3) == true || Food(i),
                    C(BrowserCategoryId.HealPotion, i => i.healLife > 0), C(BrowserCategoryId.ManaPotion, i => i.healMana > 0),
                    C(BrowserCategoryId.BuffPotion, i => i.UseSound?.IsTheSameAs(SoundID.Item3) == true && i.buffType > 0 && !Food(i)), C(BrowserCategoryId.Food, Food)),
                C(BrowserCategoryId.Expert, i => i.expert), C(BrowserCategoryId.Master, i => i.master),
                Union(BrowserCategoryId.Pets, C(BrowserCategoryId.Pets, i => Main.vanityPet[i.buffType]), C(BrowserCategoryId.LightPets, i => Main.lightPet[i.buffType])),
                C(BrowserCategoryId.Mounts, i => i.mountType >= 0, C(BrowserCategoryId.Minecarts, i => i.mountType >= 0 && MountID.Sets.Cart[i.mountType])),
                C(BrowserCategoryId.Hooks, i => Main.projHook[i.shoot]), Union(BrowserCategoryId.Dyes, C(BrowserCategoryId.Dyes, i => i.dye != 0), C(BrowserCategoryId.HairDyes, i => i.hairDye >= 0)),
                C(BrowserCategoryId.SummonItems, i => ItemID.Sets.SortingPriorityBossSpawns[i.type] >= 0 && !SummonExceptions.Contains(i.type)),
                C(BrowserCategoryId.Consumables, i => i.createWall <= 0 && i.createTile < 0 && !(i.ammo > 0 && !i.notAmmo) && i.consumable,
                    C(BrowserCategoryId.CaughtCreatures, i => i.makeNPC != 0)),
                C(BrowserCategoryId.Crates, i => Main.ItemDropsDB.GetRulesForItemID(i.type).Count > 0,
                    C(BrowserCategoryId.PreHardCrates, i => ItemID.Sets.IsFishingCrate[i.type] && !ItemID.Sets.IsFishingCrateHardmode[i.type]),
                    C(BrowserCategoryId.HardCrates, i => ItemID.Sets.IsFishingCrateHardmode[i.type]),
                    C(BrowserCategoryId.PreHardBags, i => ItemID.Sets.BossBag[i.type] && ItemID.Sets.PreHardmodeLikeBossBag[i.type] && i.type != ItemID.QueenSlimeBossBag),
                    C(BrowserCategoryId.HardBags, i => ItemID.Sets.BossBag[i.type] && !ItemID.Sets.PreHardmodeLikeBossBag[i.type] || i.type == ItemID.QueenSlimeBossBag),
                    C(BrowserCategoryId.Other, i => Main.ItemDropsDB.GetRulesForItemID(i.type).Count > 0 && !ItemID.Sets.BossBag[i.type] && !ItemID.Sets.IsFishingCrate[i.type])),
                Union(BrowserCategoryId.Fishing, C(BrowserCategoryId.FishingRods, i => i.fishingPole > 0), C(BrowserCategoryId.Bait, i => i.bait > 0),
                    C(BrowserCategoryId.Bobbers, i => i.type >= ItemID.FishingBobber && i.type <= ItemID.FishingBobberGlowingRainbow), C(BrowserCategoryId.QuestFish, i => i.questItem)),
                C(BrowserCategoryId.Extractinator, i => ItemID.Sets.ExtractinatorMode[i.type] >= 0)
            };
            var primary = categories.Skip(1).ToArray();
            categories.Add(C(BrowserCategoryId.Other, i => !primary.Any(c => c.Matches(i))));
            return _items = categories.ToArray();
        }
    }
    private static bool Food(Item i) => i.buffType == BuffID.WellFed || i.buffType == BuffID.WellFed2 || i.buffType == BuffID.WellFed3;
    private static readonly HashSet<int> SummonExceptions = new() { ItemID.LifeCrystal, ItemID.ManaCrystal, ItemID.LifeFruit, ItemID.TreasureMap,
        ItemID.ShellphoneDummy, ItemID.Shellphone, ItemID.ShellphoneSpawn, ItemID.ShellphoneOcean, ItemID.ShellphoneHell, ItemID.MagicConch,
        ItemID.DemonConch, ItemID.CellPhone, ItemID.IceMirror, ItemID.MagicMirror };
    public static bool Matches(int type, int category, int child)
    {
        RefreshRecipes();
        if (!ContentSamples.ItemsByType.TryGetValue(type, out var item)) return false;
        var key = (type, category, child);
        if (!Results.TryGetValue(key, out bool result))
        {
            var c = Items[category];
            result = child > 0 ? c.Children[child - 1].Matches(item) : c.Matches(item);
            Results[key] = result;
        }
        return result;
    }
    public static string[] NpcKinds => new[]
    {
        ModText.Get("BrowseAll", "全部"), ModText.Get("BookEnemies", "敌对生物"), "Boss",
        ModText.Get("BookTown", "城镇 NPC"), ModText.Get("BookCritters", "小动物"), ModText.Get("BookFriendly", "其他友好生物")
    };
    public static int NpcKind(int type)
    {
        if (!ContentSamples.NpcsByNetId.TryGetValue(type, out var npc)) return 0;
        if (npc.townNPC || NPCID.Sets.ActsLikeTownNPC[type]) return 3;
        if (npc.boss || NPCID.Sets.ShouldBeCountedAsBoss[type]) return 2;
        if (NPCID.Sets.CountsAsCritter[type]) return 4;
        return npc.friendly ? 5 : 1;
    }
}
