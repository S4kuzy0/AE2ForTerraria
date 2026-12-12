using System;
using System.Collections.Generic;
using AE2ForTerraria.Systems;
using Terraria;
using Terraria.ID;
using Terraria.Map;
using Terraria.ModLoader;

namespace AE2ForTerraria.Core
{
	/// <summary>
	/// 工作站(合成台)帮助类。泰拉瑞亚的配方用 requiredTile 表示「必须靠近哪些地块」,
	/// 这里把地块类型和「能放置它的物品」互相换算,用于判断某个方块里有没有装对应工作站。
	/// </summary>
	public static class RecipeStation
	{
        private static readonly Dictionary<int, int> StationItems = new();
        private static readonly Dictionary<int, List<int>> Choices = new();
        private static int _itemCount;

        public static void Reset()
        {
            StationItems.Clear();
            Choices.Clear();
            _itemCount = 0;
        }

        private static void EnsureIndex()
        {
            if (_itemCount == ItemLoader.ItemCount) return;
            Reset();
            _itemCount = ItemLoader.ItemCount;
            void Register(int tile, int type)
            {
                if (tile < 0) return;
                if (!Choices.TryGetValue(tile, out var list)) Choices[tile] = list = new();
                if (list.Count == 0 || list[^1] != type) list.Add(type);
            }
            for (int type = 1; type < _itemCount; type++)
            {
                if (!ContentSamples.ItemsByType.TryGetValue(type, out var item) || !Placeable(item)) continue;
                StationItems.TryAdd(item.createTile, type);
                Register(item.createTile, type);
                foreach (int other in Equivalents(item.createTile)) Register(other, type);
            }
        }

        private static bool Placeable(Item item) => item != null && !item.IsAir && item.createTile >= 0
            && item.ModItem is not Terraria.ModLoader.Default.UnloadedItem;

        internal static int StationItem(int tileType)
        {
            if (tileType < 0) return 0;
            EnsureIndex();
            return StationItems.GetValueOrDefault(tileType);
        }

        // Directed equivalence is shared by the action link and the actual terminal.
        private static ReadOnlySpan<int> Equivalents(int tile) => tile switch
        {
            TileID.MythrilAnvil => [TileID.Anvils],
            TileID.AdamantiteForge => [TileID.Furnaces, TileID.Hellforge],
            TileID.Hellforge => [TileID.Furnaces],
            TileID.AlchemyTable => [TileID.Bottles],
            _ => TileLoader.GetTile(tile)?.AdjTiles ?? Array.Empty<int>()
        };

        internal static bool Provides(Item item, int required) => required >= 0 && Placeable(item)
            && (item.createTile == required || Equivalents(item.createTile).Contains(required));

        internal static int SuggestedItem(int tile, IReadOnlyDictionary<int, long> stock, bool terminal)
        {
            int direct = StationItem(tile);
            if (tile < 0 || direct > 0 && stock.GetValueOrDefault(direct) > 0) return direct;
            if (!Choices.TryGetValue(tile, out var choices)) return direct;
            foreach (int type in choices)
                if (stock.GetValueOrDefault(type) > 0) return type;
            return direct > 0 || !terminal ? direct : choices[0];
        }

        public static List<int> GetRequiredStations(Recipe recipe)
		{
			var tiles = new List<int>();
			if (recipe == null || recipe.requiredTile == null)
			{
				return tiles;
			}

			foreach (int tile in recipe.requiredTile)
			{
				if (tile >= 0)
				{
					tiles.Add(tile);
				}
			}

			return tiles;
		}

		public static bool IsHandCraftable(Recipe recipe)
		{
			return GetRequiredStations(recipe).Count == 0;
		}

		/// <summary>取得某个「地块类型」对应的显示名,用于提示缺哪个工作站。</summary>
		public static string DescribeStation(int tileType)
		{
            int type = StationItem(tileType);
            if (type > 0)
            {
                string name = Lang.GetItemNameValue(type);
                if (!string.IsNullOrWhiteSpace(name)) return name;
            }

            // Both altar styles use one tile ID. Dedicated servers have no map legend.
            if (tileType == TileID.DemonAltar)
                return ModText.Get("StationAltars", "恶魔祭坛或猩红祭坛");
			if (tileType >= 0 && tileType < TileLoader.TileCount && Lang._mapLegendCache != null)
			{
				int lookup = MapHelper.TileToLookup((ushort)tileType, 0);
				if (lookup >= 0 && lookup < Lang._mapLegendCache.Length)
				{
					string name = Lang.GetMapObjectName(lookup);
					if (!string.IsNullOrWhiteSpace(name))
					{
						return name;
					}
				}
			}

            if (tileType >= TileID.Count && tileType < TileLoader.TileCount && TileLoader.GetTile(tileType) is { } modTile)
                return modTile.PrettyPrintName();
			return ModText.Format("LblTileHash", "地块 #{0}", tileType);
		}
	}
}
