using System;
using System.Collections.Generic;
using AE2ForTerraria.Systems;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent;
using Terraria.Localization;
using Terraria.UI;

namespace AE2ForTerraria.UI
{
	/// <summary>A selectable network summary in the network overview.</summary>
	public sealed class UIOverviewRow : UIElement
	{
		public const int MinimumHeight = 78;
		private const float BodyScale = .68f;
		private const float NameScale = .82f;
		private const float Gap = 10f;
		private static readonly Item EmptyHover = new();

		public bool InventoryKnown = true;
		public long MaxTypes = -1;
		public string Name = string.Empty;
		public string Position = string.Empty;
		public int Blocks;
		public long Types;
		public long Items;
		public long UsedBytes;
		public long MaxBytes;

		/// <summary>九类方块的数量:驱动器 / 单元 / 终端 / 装配室 / CPU / 收集器 / 总线 / 桥接 / 线缆。</summary>
		public int[] Composition;

		public string Warning = string.Empty;
		public int Severity;
		public long TrendBytes;
		public long TrendItems;
		public int TrendMinutes;

		public bool Selected;
		public bool Striped;
		public Action OnClick;

		private static readonly Color[] KindColors =
		{
			new Color(96, 148, 232),   // 驱动器
			new Color(111, 198, 232),  // 存储单元
			new Color(111, 208, 140),  // 终端
			new Color(242, 180, 87),   // 装配室
			new Color(206, 150, 245),  // CPU
			new Color(150, 220, 150),  // 收集器
			new Color(232, 150, 190),  // 总线
			new Color(160, 170, 220),  // 桥接
			new Color(130, 140, 160),  // 线缆
		};

		private static string[] _labels;
		private static GameCulture _labelCulture;

		private static string[] Labels
		{
			get
			{
				if (_labels == null || _labelCulture != Language.ActiveCulture)
				{
					_labelCulture = Language.ActiveCulture;
					_labels = new[]
					{
						ModText.Get("LblDrives", "驱动器"),
						ModText.Get("LblUnits", "单元"),
						ModText.Get("LblTerminals", "终端"),
						ModText.Get("LblAssemblers", "装配室"),
						ModText.Get("LblCpus", "CPU"),
						ModText.Get("LblCollectors", "收集器"),
						ModText.Get("LblBuses", "总线"),
						ModText.Get("LblBridges", "桥接"),
						ModText.Get("LblCables", "线缆"),
					};
				}

				return _labels;
			}
		}

		public UIOverviewRow()
		{
			OnLeftClick += (evt, element) => OnClick?.Invoke();
		}

		public override void Update(GameTime gameTime)
		{
			base.Update(gameTime);

			if (ContainsPoint(Main.MouseScreen))
			{
				Main.LocalPlayer.mouseInterface = true;
			}
		}

		/// <summary>0 = 正常,1 = 警告,2 = 严重(存不进 / 没法合成)。</summary>
		public static int SeverityOf(string warning, float ratio, long maxBytes)
		{
			if (maxBytes <= 0)
			{
				return 2;
			}

			if (ratio >= 0.95f)
			{
				return 2;
			}

			if (string.IsNullOrEmpty(warning))
			{
				return 0;
			}

			return 1;
		}

		protected override void DrawSelf(SpriteBatch batch)
		{
			var rect = GetDimensions().ToRectangle();
			bool hover = IsMouseHovering;
			Color fill = Selected ? UITheme.BtnHot : hover ? UITheme.Btn : Striped ? UITheme.PanelAlt : UITheme.Panel;
			UITheme.FillOutline(batch, rect, fill, Selected || hover ? UITheme.BorderHot : UITheme.WindowBorder);
			if (Selected) UITheme.Fill(batch, new Rectangle(rect.X + 1, rect.Y + 1, 3, rect.Height - 2), UITheme.AccentHot);

			float left = rect.Left + 10, right = rect.Right - 10;
			float width = right - left;
			string name = (Name ?? string.Empty).ReplaceLineEndings(" ");
			string position = Fit(Position, BodyScale, width * .4f);
			float positionWidth = Measure(position, BodyScale);
			string title = Fit(name, NameScale, width - positionWidth - (positionWidth > 0 ? Gap : 0));
			float headerY = rect.Y + (InventoryKnown ? 3 : 12);
			DrawText(batch, title, left, headerY, UITheme.Text, NameScale);
			DrawText(batch, position, right - positionWidth, headerY + 2, UITheme.Muted);

			if (!InventoryKnown)
			{
				string hint = ModText.Get("OverviewReadTerminal", "打开终端查看库存");
				DrawText(batch, Fit(hint, BodyScale, width), left, rect.Y + 39, UITheme.TextDim);
				if (hover) ShowHover(name + "  " + Position + "\n" + hint);
				return;
			}

			string kinds = ModText.Get("LabelKinds", "类");
			string items = ModText.Get("LabelItems", "件");
			string bytes = ModText.Get("LabelBytes", "字节");
			string blocks = ModText.Get("LabelBlocks", "方块");
			string counts = UIFormat.Count(Blocks) + " " + blocks
				+ "  ·  " + UIFormat.Count(Types) + " " + kinds + "  ·  " + UIFormat.Count(Items) + " " + items;
			string interval = TrendMinutes > 0 ? TrendMinutes + " " + ModText.Get("LblMinutes", "分钟") : string.Empty;
			string trend = TrendMinutes > 0 ? interval + "   " + SignedCount(TrendBytes) + " " + bytes
				+ "  " + SignedCount(TrendItems) + " " + items : string.Empty;
			float trendRoom = width - Measure(counts, BodyScale) - Gap;
			if (TrendMinutes > 0 && Measure(trend, BodyScale) > trendRoom)
				trend = SignedCount(TrendItems) + " " + items + " / " + interval;
			float trendWidth = Measure(trend, BodyScale);
			DrawText(batch, Fit(counts, BodyScale, width), left, rect.Y + 23, UITheme.TextDim);
			if (trendWidth > 0 && trendWidth <= trendRoom)
				DrawText(batch, trend, right - trendWidth, rect.Y + 23, UITheme.Muted);

			string capacity = CapacityCaption(kinds, bytes, out float ratio);
			string caption = Fit(capacity, BodyScale, width);
			DrawText(batch, caption, left, rect.Y + 40, UITheme.TextDim);
			float barLeft = left + Measure(caption, BodyScale) + Gap;
			if (ratio >= 0 && right - barLeft >= 30f)
				UITheme.Bar(batch, new Rectangle((int)barLeft, rect.Y + 46, (int)(right - barLeft), 7),
					ratio, UITheme.CapacityColor(ratio));

			bool hasWarning = !string.IsNullOrEmpty(Warning);
			if (hasWarning)
			{
				Color color = Severity >= 2 ? UITheme.Danger : UITheme.Warn;
				UITheme.DrawDot(batch, (int)left + 3, rect.Y + 65, 3, color);
				DrawText(batch, Fit(Warning, BodyScale, width - 13), left + 13, rect.Y + 57, color);
			}
			else DrawComposition(batch, left, right, rect.Y + 57);

			if (!hover) return;
			float mouseY = Main.MouseScreen.Y - rect.Y;
			if (mouseY < 22) ShowHover(name + "  " + Position);
			else if (mouseY < 39)
			{
				string exact = UIFormat.Exact(Blocks) + " " + blocks + "  ·  " + UIFormat.Exact(Types)
					+ " " + kinds + "  ·  " + UIFormat.Exact(Items) + " " + items;
				if (TrendMinutes > 0) exact += "\n" + interval + "   " + (TrendBytes >= 0 ? "+" : "")
					+ UIFormat.Exact(TrendBytes) + " " + bytes + "  " + (TrendItems >= 0 ? "+" : "")
					+ UIFormat.Exact(TrendItems) + " " + items;
				ShowHover(exact);
			}
			else if (mouseY < 56) ShowHover(capacity);
			else
			{
				var details = new List<string>();
				if (hasWarning) details.Add(Warning);
				for (int i = 0; i < Math.Min(Composition?.Length ?? 0, KindColors.Length); i++)
					if (Composition[i] > 0) details.Add(Labels[i] + " " + Composition[i]);
				if (details.Count > 0) ShowHover(string.Join("\n", details));
			}
		}

		private string CapacityCaption(string kinds, string bytes, out float ratio)
		{
			ratio = -1;
			if (MaxTypes == long.MaxValue)
				return ModText.Get("DigitalSingularityCapacity", "数字奇点") + "  ·  "
					+ ModText.Get("LabelUsed", "已用") + " " + UIFormat.Count(Types) + " " + kinds;

			bool finiteBytes = MaxBytes > 0 && MaxBytes < long.MaxValue;
			long used = finiteBytes ? UsedBytes : Types;
			long limit = finiteBytes ? MaxBytes : MaxTypes;
			if (limit > 0)
			{
				ratio = Math.Clamp((float)used / limit, 0, 1);
				return ModText.Get("LabelCapacity", "容量") + "  " + UIFormat.Count(used) + " / "
					+ UIFormat.Count(limit) + " " + (finiteBytes ? bytes : kinds)
					+ "  (" + (int)(ratio * 100) + "%)";
			}
			if (MaxTypes < 0 && MaxBytes == long.MaxValue)
				return ModText.Get("LabelUsed", "已用") + " " + UIFormat.Count(UsedBytes) + " " + bytes;
			return ModText.Get("StatusNoCapacity", "无容量");
		}

		private void DrawComposition(SpriteBatch batch, float left, float right, float y)
		{
			int length = Math.Min(Composition?.Length ?? 0, KindColors.Length);
			int remaining = 0;
			for (int i = 0; i < length; i++)
				if (Composition[i] > 0) remaining++;
			for (int i = 0; i < length; i++)
			{
				if (Composition[i] <= 0) continue;
				string label = Labels[i] + " " + Composition[i];
				float width = 11 + Measure(label, BodyScale);
				float more = remaining > 1 ? Gap + Measure("+" + (remaining - 1), BodyScale) : 0;
				if (left + width + more > right)
				{
					DrawText(batch, Fit("+" + remaining, BodyScale, right - left), left, y, UITheme.Muted);
					break;
				}
				UITheme.DrawSwatch(batch, (int)left, (int)y + 5, KindColors[i], 6);
				DrawText(batch, label, left + 11, y, UITheme.TextDim);
				left += width + Gap;
				remaining--;
			}
		}

		private static string SignedCount(long value)
		{
			long magnitude = value == long.MinValue ? long.MaxValue : Math.Abs(value);
			return (value < 0 ? "-" : "+") + UIFormat.Count(magnitude);
		}

		private static float Measure(string value, float scale)
			=> string.IsNullOrEmpty(value) ? 0 : FontAssets.MouseText.Value.MeasureString(value).X * scale;

		private static string Fit(string text, float scale, float width)
		{
			if (string.IsNullOrEmpty(text) || width <= 0) return string.Empty;
			if (Measure(text, scale) <= width) return text;
			const string ellipsis = "…";
			if (Measure(ellipsis, scale) > width) return string.Empty;
			int low = 0, high = text.Length;
			while (low < high)
			{
				int mid = low + (high - low + 1) / 2;
				if (Measure(text[..mid] + ellipsis, scale) <= width) low = mid;
				else high = mid - 1;
			}
			if (low > 0 && char.IsHighSurrogate(text[low - 1])) low--;
			return text[..low] + ellipsis;
		}

		private static void DrawText(SpriteBatch batch, string text, float x, float y, Color color, float scale = BodyScale)
		{
			if (!string.IsNullOrEmpty(text)) Utils.DrawBorderString(batch, text, new Vector2(x, y), color, scale);
		}

		private static void ShowHover(string text)
		{
			Main.HoverItem = EmptyHover;
			Main.hoverItemName = text;
		}
	}
}
