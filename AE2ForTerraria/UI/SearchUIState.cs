using System;
using System.Collections.Generic;
using System.Linq;
using Terraria.ID;
using AE2ForTerraria.Core;
using AE2ForTerraria.Systems;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent.UI.Elements;
using Terraria.ModLoader;
using Terraria.UI;

namespace AE2ForTerraria.UI
{
	/// <summary>
	/// 物品、配方、NPC 查询。紧凑工具栏与分类在上，点击条目打开覆盖详情。
	/// 空白区域及四边拖动窗口，只有右下角斜线手柄缩放；输入沿用游戏原生 IME。
	/// </summary>
	public sealed class SearchUIState : MovableWindowState
	{
		private enum SortMode
		{
			Default,
			Tier,
			Name,
			Recent, Value, Rarity, Damage, Defence, UseTime, Pick, Axe, Hammer, Fishing, Bait, Tile, WingFlight
		}

		private enum Category
		{
			Item,
            Recipes,
			Npc
		}

		private static readonly WindowGeometry Geometry =
			WindowGeometry.Compact();

		// —— 版式 ——
		/// <summary>第一行(分类标签 / 排序 / 收藏 / 重置 / 关闭)。</summary>
		private const float HeaderTop = Pad;
		private const float HeaderHeight = 22f;
		private const float SearchTop = HeaderTop + HeaderHeight + 6f;
		private const float SearchHeight = 24f;
		private const float GridTop = SearchTop + SearchHeight + 5f;

		private UIUnderlineTab _itemTab;
		private UIUnderlineTab _npcTab;
        private UIUnderlineTab _recipeTab;
        private UIBrowserCategoryBar _categories;
        private UIBrowserDetails _details;
        private UIButton _modButton, _filterButton, _categoryButton;
        private string _modFilter;
        private int _filter;
        private readonly BestiaryView _bestiary = new();
        private BestiaryStatus? BestiaryFilter => _category != Category.Npc ? null : _filter switch
        {
            3 => BestiaryStatus.Recorded,
            4 => BestiaryStatus.Unrecorded,
            5 => BestiaryStatus.Unknown,
            _ => null
        };
        private int _dropQuery, _rightType;
        private double _rightAt = -10;
        private UIButton _clearDrop;
        private static string AllModsLabel => ModText.Get("SearchAllMods", "全部模组");
        private bool IsFavorite(int type) => BrowserFavorites.Contains(type, _category == Category.Npc);

		// 搜索框完全自己做:一个面板当外框,一个 UIText 显示查询串。
		private UISearchField _searchPanel;
		private UIText _searchText;
		private string _query = string.Empty;
		private UIButton _sortButton;
        private UIIconButton _directionButton;
		private UIIconButton _wrench;
		private UIButton _historyButton;
		private bool _favoritesOnly;
		
		private UIButton _helpButton;
		private UIText _status;
		private UIElement _emptyHost;
		private UIButton _emptyAction;
		private UIItemGrid _grid;
		private UIGridScrollBar _scrollBar;

		private readonly List<int> _allItems = new List<int>();
		private string[] _itemMods = Array.Empty<string>();
		private readonly List<int> _filtered = new List<int>();

		private Category _category = Category.Item;
		private SortMode _sort = SortMode.Default;
        private bool _sortDescending;
		private bool _built;

		private bool _typing;
		private bool _cheatMode;
		private bool _prevMouseLeft;
		private bool _wrenchAttached;
		private static bool _loggedOpen;

		/// <summary>光标位置(0.._query.Length)。</summary>
		private int _caret;

		/// <summary>Ctrl+A 之后置位:下一次输入 / 删除会先把整串清掉。</summary>
		private bool _selectAll;

		private static KeyboardState _prevKeys;

		private static void LogOnce(string message)
		{
			if (_loggedOpen || !MEConfig.DiagnosticsEnabled)
			{
				return;
			}

			_loggedOpen = true;
			Terraria.ModLoader.ModContent.GetInstance<AE2ForTerraria>()?.Logger.Info("[诊断] " + message);
		}

		public override bool SearchBoxFocused => _typing;
		protected override bool CornerResizeOnly => true;
		protected override bool HighlightFrame => false;
		protected override float ResetButtonWidth => 42f;
		protected override float ChromeGap => 4f;
		protected override float FramelessChromeHeight => HeaderHeight;

		public override void OnInitialize()
		{
			// Keep the existing preference key so a UI update preserves the player's layout.
			Geometry.Key = "SearchUIState.v3";

			// 没有标题栏:**任意空位**按住左键就能拖(见 UIWindowPanel)
			InitWindow(Geometry, ModText.Get("TitleItemBrowser", "物品浏览器"), frameless: true);

			_itemTab = new UIUnderlineTab(ModText.Get("TabItems", "物品"), 0.75f);
			_itemTab.OnLeftClick += (evt, element) => SwitchCategory(Category.Item);
			Window.Append(_itemTab);

			_npcTab = new UIUnderlineTab(ModText.Get("TabNpcs", "怪物"), 0.75f);
			_npcTab.OnLeftClick += (evt, element) => SwitchCategory(Category.Npc);
			Window.Append(_npcTab);
            _npcTab.SetText(ModText.Get("BookTab", "怪物 / NPC"));
            _recipeTab = new UIUnderlineTab(ModText.Get("BrowseRecipes", "配方"), .75f);
            _recipeTab.OnLeftClick += (_, _) => SwitchCategory(Category.Recipes);
            Window.Append(_recipeTab);
            Window.BackgroundColor = UITheme.WindowBg;
            _categories = new UIBrowserCategoryBar { Compact = true };
            _categories.Changed = () => { RequestLayout(); Refresh(); };
            _categoryButton = new UIButton(ModText.Get("BrowseCategories", "分类"));
            _categoryButton.OnLeftClick += (_, _) => AfterChildUpdate(() =>
            {
                if (_categories.Parent == null) Window.Append(_categories);
                else _categories.Remove();
                RequestLayout();
            });
            Window.Append(_categoryButton);
            _details = new UIBrowserDetails(Window);
            _details.FavoriteChanged = Refresh;
            _modButton = new UIButton(AllModsLabel);
            _modButton.OnLeftClick += (_, _) => ShowModMenu();
            Window.Append(_modButton);
            _filterButton = new UIButton(ModText.Get("BrowseFilter", "筛选"));
            _filterButton.OnLeftClick += (_, _) => ShowFilterMenu();
            Window.Append(_filterButton);
            _clearDrop = new UIButton(ModText.Get("BrowseClearDrops", "清除反查"));
            _clearDrop.OnLeftClick += (_, _) => { _dropQuery = 0; _clearDrop.Remove(); Refresh(); };

			// 圆角输入框:框内左侧放大镜,聚焦时描边变强调色
			_searchPanel = new UISearchField { OverflowHidden = true };
			_searchPanel.OnLeftClick += (evt, element) =>
			{
				_typing = true;
				UpdateSearchText();
				UpdateStatus();
			};
			Window.Append(_searchPanel);

			_searchText = new UIText(string.Empty, 0.85f, false) { TextOriginX = 0 };
			_searchPanel.Append(_searchText);
			UpdateSearchText();

			// 帮助:**单独开一个子页面**
			_helpButton = new UIButton(ModText.Get("BrowseHelp", "帮助"), 0.78f, false);
			_helpButton.OnLeftClick += (evt, element) =>
			{
				_typing = false;
				UISystem.OpenHelp();
			};
			Window.Append(_helpButton);

			_historyButton = new UIButton(ModText.Get("BrowseHistory", "历史"));
            _historyButton.OnLeftClick += (_, _) =>
            {
                var visits = BrowserHistory.Entries.ToArray();
                if (visits.Length == 0) { UIStatus.Toast(ModText.Get("BrowseNoHistory", "暂无浏览记录")); return; }
                UIChoiceMenu.Show(Window, _historyButton, visits.Select(visit => visit.Label).ToArray(),
                    (index, _) => _details.ShowVisit(visits[index]));
            };
			Window.Append(_historyButton);

			_sortButton = new UIButton(SortLabel(), 0.78f, false);
			_sortButton.OnLeftClick += (evt, element) =>
			{
				_typing = false;
				CycleSort();
			};
			Window.Append(_sortButton);
            _directionButton = new UIIconButton(UIIconButton.IconKind.Up) { Hint = ModText.Get("BrowseAsc", "正序，点击切换倒序") };
            _directionButton.OnLeftClick += (_,_) =>
            {
                UIChoiceMenu.Close(); _sortDescending = !_sortDescending;
                _directionButton.Icon = _sortDescending ? UIIconButton.IconKind.Down : UIIconButton.IconKind.Up;
                _directionButton.Hint = _sortDescending ? ModText.Get("BrowseDesc", "倒序，点击切换正序") : ModText.Get("BrowseAsc", "正序，点击切换倒序");
                Refresh();
            };
            Window.Append(_directionButton);

			_grid = new UIItemGrid { CellSize = 44, IsFavorite = key => IsFavorite(key.Type), InputBlocked = () => _details.BlocksPointer || UIBossOrderPanel.IsOpen || UIChoiceMenu.IsOpen || UISystem.SecondaryInterface?.CurrentState != null || UISystem.OverlayInterface?.CurrentState != null };
			// 回车 = 打开这一项的来源(和左键同一个动作)
			_grid.OnActivated = key =>
			{
				if (!key.IsAir)
				{
					Activate(key.Type, false);
				}
			};
			_grid.OnLeftClick += (evt, element) => OnGridLeftClick();
            _grid.OnUsed = key => Activate(key.Type, true);
			_grid.OnRightClick += (evt, element) =>
			{
				_typing = false;

				if (_grid.HoveredType > 0)
				{
					int type = _grid.HoveredType;
                    if (_category != Category.Npc && type == _rightType && UIStatus.Now - _rightAt < .35)
                    {
                        SwitchCategory(Category.Npc); _dropQuery = type; Window.Append(_clearDrop); RequestLayout(); Refresh(); _rightType = 0;
                    }
                    else { Activate(type, true); _rightType = type; _rightAt = UIStatus.Now; }
				}
			};
			Window.Append(_grid);
			AddDragTarget(_categories);
			Window.AdditionalDragTarget = (target, point) => target == _grid
				&& _grid.InputBlocked?.Invoke() != true && !_grid.HasContentAt(point);

			// 细滚动条:网格右边可以拖
			_scrollBar = new UIGridScrollBar { Target = _grid };
			Window.Append(_scrollBar);

			// 作弊模式:红扳手(点亮 = Shift + 左键直接拿物品)
			_wrench = new UIIconButton(UIIconButton.IconKind.Wrench);
			_wrench.OnLeftClick += (evt, element) => ToggleCheat();
			Window.Append(_wrench);
			ApplyWrenchVisual();
			_wrenchAttached = true;

			_status = new UIText(string.Empty, 0.7f, false);
			_status.TextColor = UITheme.TextDim; _status.TextOriginX = 0;
			_status.DynamicallyScaleDownToWidth = true;
			Window.Append(_status);

			// Keep recovery above the grid and below any later menu or detail overlay.
			_emptyHost = new UIElement { IgnoresMouseInteraction = true };
			Window.Append(_emptyHost);
			_emptyAction = new UIButton(string.Empty);
			_emptyAction.Width.Set(0, 1);
			_emptyAction.Height.Set(0, 1);
			_emptyAction.OnLeftClick += (_, _) => RecoverEmptyResults();
			AddDragTarget(_status);

			RequestLayout();
		}

		public void ResetForOpen()
		{
			if (_category == Category.Npc) SetFilter(0);
			_category = Category.Item;
            _sortButton.SetText(SortLabel());
            _dropQuery = 0; _clearDrop.Remove();
            _categories.SetMode(false); _details.Close(); RequestLayout(); Refresh();
			_grid.NpcMode = false;
			// Search takes keyboard focus only after an explicit click.
			_typing = false;
			_caret = _query?.Length ?? 0;
			_selectAll = false;
			ApplyTabVisuals();
			UpdateSearchText();

			GameDataIndex.EnsureBuilt();
			LogOnce("浏览器已打开");
		}

		public override void OnDeactivate()
		{
			base.OnDeactivate(); UIBossOrderPanel.Close();
            _bestiary.Reset();
            _details?.Close();
            UIChoiceMenu.Close();
			ReleaseIme();
		}

		/// <summary>关窗口时放开输入法。</summary>
		public static void ReleaseIme()
		{
			ImeInput.Blur();
		}

		/// <summary>模组卸载时调一次,免得重载后输入法状态卡住。</summary>
		public static void ReleaseImeForUnload()
		{
			ImeInput.Blur();
		}

		private void SwitchCategory(Category category)
		{
			_typing = false;

			if (_category == category)
			{
				_categories.SetMode(category == Category.Npc); _details.Close(); RequestLayout(); Refresh();
				return;
			}

			_category = category;
            if (category == Category.Npc && _sort != SortMode.Name) _sort = SortMode.Default;
            _sortButton.SetText(SortLabel());
            _dropQuery = 0; _clearDrop.Remove();
            SetFilter(0);
            _categories.SetMode(category == Category.Npc);
            _details.Close();
            RequestLayout();
			_grid.NpcMode = category == Category.Npc;
			ApplyTabVisuals();
			Refresh();
		}

		private void ApplyTabVisuals()
		{
			// 下划线标签:选中项底下一条强调色,而不是整块变色
			_itemTab.Selected = _category == Category.Item;
			_npcTab.Selected = _category == Category.Npc;
			_itemTab.Refresh();
			_npcTab.Refresh();
            _recipeTab.Selected = _category == Category.Recipes; _recipeTab.Refresh();
		}

		private void ToggleCheat()
		{
			// 配置里没开作弊模式就不允许用
			if (MEConfig.Instance == null || !MEConfig.Instance.CheatModeEnabled)
			{
				Main.NewText(ModText.Get("MsgCheatDisabled",
					"作弊模式已在配置里关闭(设置 → 模组配置 → AE2 for Terraria)"), 255, 200, 150);
				return;
			}

			_typing = false;
			_cheatMode = !_cheatMode;
			ApplyWrenchVisual();

			Main.NewText(_cheatMode
				? ModText.Get("MsgCheatOn", "作弊模式:开(Shift + 左键 直接拿物品)")
				: ModText.Get("MsgCheatOff", "作弊模式:关"), 255, 200, 150);

			UpdateStatus();
		}

		/// <summary>红色 = 作弊模式开着,灰蓝 = 关着。</summary>
		private void ApplyWrenchVisual()
		{
			if (_wrench == null)
			{
				return;
			}

			_wrench.BackgroundColor = _cheatMode
				? new Color(200, 40, 40)
				: UITheme.Btn;
			_wrench.GlyphColor = UITheme.Danger;
		}

		/// <summary>
		/// 按配置决定扳手按钮是否显示。
		/// 配置是服务器端的,开服的人不开作弊模式,客户端就看不到这个按钮。
		/// </summary>
		private void SyncWrenchVisibility()
		{
			bool want = MEConfig.Instance != null && MEConfig.Instance.CheatModeEnabled;
			if (want == _wrenchAttached)
			{
				return;
			}

			if (want)
			{
				Window.Append(_wrench);
			}
			else
			{
				_wrench.Remove();
				_cheatMode = false;
				ApplyWrenchVisual();
			}

			_wrenchAttached = want;
			RequestLayout();
		}

		private void OnGridLeftClick()
		{
			_typing = false;
			if (Window.Dragged) return;

			if (_grid.HoveredType <= 0)
			{
				return;
			}

			if (FavoriteInput.IsDown)
			{
				int type = _grid.HoveredType;

                FavoriteInput.Toggle(type, _category == Category.Npc);
				Refresh();
				return;
			}

			if (_cheatMode && _category == Category.Item && IsShiftDown())
			{
				GiveItem(_grid.HoveredType);
				return;
			}

			Activate(_grid.HoveredType, false);
		}

		private static bool IsShiftDown()
		{
			return Main.keyState.IsKeyDown(Keys.LeftShift)
				|| Main.keyState.IsKeyDown(Keys.RightShift);
		}

		private static bool IsCtrlDown()
		{
			return Main.keyState.IsKeyDown(Keys.LeftControl)
				|| Main.keyState.IsKeyDown(Keys.RightControl);
		}

		private void GiveItem(int itemType)
		{
			int maxStack = Terraria.ID.ContentSamples.ItemsByType[itemType].maxStack;
			if (maxStack <= 0)
			{
				maxStack = 1;
			}

			Player player = Main.LocalPlayer;
			player.QuickSpawnItem(new EntitySource_Misc("AE2ForTerraria"), itemType, maxStack);

			Main.NewText(ModText.Get("MsgCheatGave", "作弊:获得") + " "
				+ Lang.GetItemNameValue(itemType) + " x" + maxStack, 255, 180, 180);
		}

		private void Activate(int type, bool uses)
		{
			if (type <= 0)
			{
				return;
			}

			if (_category == Category.Npc)
			{
				_details.ShowNpc(type);
			}
			else
			{
				ShowDetails(type, uses);
			}
		}

        public void ShowDetails(int type, bool uses = false) { _typing = false; _details.Show(ItemKey.Crafted(type), uses: uses); }
        public void ShowNpcDetails(int type) { _typing = false; _details.ShowNpc(type); }
        public bool CloseDetails() { if (UIBossOrderPanel.Close()) return true; if (!_details.IsOpen) return false; _details.Close(); return true; }
        private static void Place(UIElement e, float x, float y, float w, float h)
        { e.Left.Set(x, 0); e.Top.Set(y, 0); e.Width.Set(w, 0); e.Height.Set(h, 0); }
        protected override void ApplyLayout()
        {
            base.ApplyLayout();
            if (_categories == null || _grid == null) return;
            float w = Geo.W, h = Geo.H, inner = w - Pad * 2;
            float favoriteX = w - Pad - 26 - ChromeGap - ResetButtonWidth - ChromeGap - ResetButtonWidth;
            float tabWidth = Math.Min(80, (favoriteX - 84 - Pad - 12) / 3);
            Place(_itemTab, Pad, Pad, tabWidth, 22); Place(_recipeTab, Pad + tabWidth + 4, Pad, tabWidth, 22);
            Place(_npcTab, Pad + 2 * (tabWidth + 4), Pad, tabWidth, 22);
            Place(_historyButton, favoriteX, Pad, ResetButtonWidth, HeaderHeight);
            Place(_helpButton, favoriteX - 42, Pad, 38, HeaderHeight);
            Place(_filterButton, favoriteX - 84, Pad, 38, HeaderHeight);
            const float categoryWidth = 68, modWidth = 114, gap = 4;
            float searchWidth = inner - categoryWidth - modWidth - 2 * gap;
            Place(_searchPanel, Pad, SearchTop, searchWidth, SearchHeight);
            Place(_searchText, 26, 4, searchWidth - 44, 24);
            Place(_categoryButton, Pad + searchWidth + gap, SearchTop, categoryWidth, SearchHeight);
            Place(_modButton, w - Pad - modWidth, SearchTop, modWidth, SearchHeight);
            bool expanded = _categories.Parent != null;
            _categoryButton.Selected = expanded || _categories.Category != 0;
            string category = _categories.Category == 0 ? ModText.Get("BrowseCategories", "分类")
                : _categories.NpcMode ? BrowserCategories.NpcKinds[_categories.Category] : BrowserCategories.Items[_categories.Category].Name;
            _categoryButton.SetText(category);
            float top = GridTop;
            if (expanded)
            {
                Place(_categories, Pad, top, inner, 24);
                top += _categories.Arrange(inner) + gap;
            }
            float sortX = w - Pad - 138 - (_wrenchAttached ? 110 : 0);
            Place(_status, Pad, top + 5, Math.Max(120, sortX - Pad - 112), 22);
            Place(_clearDrop, sortX - 106, top, 100, 26);
            Place(_sortButton, sortX, top, 104, 26);
            Place(_directionButton, sortX + 108, top, 30, 26);
            Place(_wrench, w - Pad - 104, top, 104, 26);
            top += 32;
            float gridHeight = Math.Max(43, h - Pad - top);
            Place(_grid, Pad, top, inner - 12, gridHeight);
            Place(_scrollBar, w - Pad - 9, top, 9, Math.Min(gridHeight, Math.Max(12, h - 28 - top)));
            if (_emptyHost != null)
                Place(_emptyHost, Pad + (inner - 12 - 150) / 2, top + (gridHeight - 28) / 2, 150, 28);
            // Cover the catalogue without rebuilding it, so returning keeps search and scroll.
            _details.SetBounds(Pad, SearchTop, inner, Math.Max(120, h - Pad - SearchTop));
            KeepResizeGripInFront();
            Window.Recalculate();
        }

		protected override void UpdateWindow(GameTime gameTime)
		{
			if (!_built && !Main.gameMenu)
			{
				BuildLists();
				_built = true;
				Refresh();
			}

            if (_built && BestiaryFilter.HasValue && _bestiary.Advance()) Refresh();

			// 窗口内任何一次左键点击都保持输入态(不只是点搜索框)
			bool mouseLeftNow = Main.mouseLeft;
			if (mouseLeftNow && !_prevMouseLeft && Window.ContainsPoint(Main.MouseScreen))
			{
				_typing = !_details.IsOpen && _searchPanel.ContainsPoint(Main.MouseScreen);

				// 刚聚焦时先清掉「上一刻按下的键」,免得打开窗口的那一下按键被当成输入
				Main.clrInput();
				UpdateSearchText();
			}

			_prevMouseLeft = mouseLeftNow;

			// 搜索框聚焦时描边变强调色(一眼看出"现在能打字")
			if (_searchPanel != null)
			{
				_searchPanel.Focused = _typing;
			}

			SyncWrenchVisibility();
			HandleTyping(gameTime);

			// 搜索框在输入时方向键归它(移动光标);否则方向键在网格里选格子
			_grid.KeyboardEnabled = !_typing && !_details.IsOpen;
		}

		/// <summary>
		/// 文本输入。**文字全部交给原版的 `Main.GetInputText`** ——
		/// 中文输入法上屏、打字、退格、Ctrl+V 粘贴、Ctrl+Z 清空都在它里面,
		/// 我们只负责(1)把输入法打开,(2)把原版"总在末尾增删"的变化搬到我们的光标位置上。
		/// </summary>
		private void HandleTyping(GameTime gameTime)
		{
			KeyboardState now = Keyboard.GetState();

			if (!_typing || _searchPanel == null)
			{
				_prevKeys = now;
				ImeInput.Blur();
				return;
			}

			// 输入法打开(和聊天框同一套)
			ImeInput.Focus();

			bool ctrl = now.IsKeyDown(Keys.LeftControl) || now.IsKeyDown(Keys.RightControl);
			bool changed = false;

			string vanilla = Main.GetInputText(_query ?? string.Empty);
			changed |= ApplyVanillaEdit(vanilla);

			// 方向键 / Home / End / Delete 原版不管,自己处理
			foreach (Keys key in now.GetPressedKeys())
			{
				if (_prevKeys.IsKeyDown(key))
				{
					continue;
				}

				switch (key)
				{
					case Keys.Left:
						_caret = Math.Max(0, _caret - 1);
						_selectAll = false;
						break;

					case Keys.Right:
						_caret = Math.Min(_query.Length, _caret + 1);
						_selectAll = false;
						break;

					case Keys.Home:
						_caret = 0;
						break;

					case Keys.End:
						_caret = _query.Length;
						break;

					case Keys.Delete:
						if (!string.IsNullOrEmpty(_query))
						{
							if (_selectAll)
							{
								_query = string.Empty;
								_caret = 0;
								_selectAll = false;
							}
							else if (_caret < _query.Length)
							{
								_query = _query.Remove(_caret, 1);
							}

							changed = true;
						}

						break;
				}
			}

			// Ctrl+A = 全选(近似:下一次输入 / 删除先把整串清掉)
			if (ctrl && now.IsKeyDown(Keys.A) && _prevKeys.IsKeyUp(Keys.A))
			{
				_selectAll = !string.IsNullOrEmpty(_query);
			}

			// 回车 / Esc 结束输入(回车是原版给的标志,必须看它,
			// 否则输入法用回车上屏时会被我们自己吞掉)
			if (Main.inputTextEnter
				|| (now.IsKeyDown(Keys.Escape) && _prevKeys.IsKeyUp(Keys.Escape)))
			{
				_typing = false;
				_selectAll = false;
			}

			_prevKeys = now;
			_caret = Math.Clamp(_caret, 0, _query.Length);

			UpdateSearchText();

			if (changed)
			{
				Refresh();
			}
			else
			{
				UpdateStatus();
			}
		}

		/// <summary>
		/// 把原版文本输入的结果并到带光标的查询串上。
		/// 原版只会「在末尾追加」或「从末尾删」,所以:
		///  - 变长 → 多出来的是新输入(含输入法上屏的一整串),插到光标处;
		///  - 变短 → 删掉的是末尾那些字符,改成删光标前面的;
		///  - 被清空 → 全清。
		/// </summary>
		private bool ApplyVanillaEdit(string vanilla)
		{
			string text = _query ?? string.Empty;

			if (vanilla == text)
			{
				return false;
			}

			if (vanilla.Length >= text.Length && vanilla.StartsWith(text, StringComparison.Ordinal))
			{
				string inserted = vanilla.Substring(text.Length);

				if (inserted.Length == 0)
				{
					return false;
				}

				if (_selectAll)
				{
					text = string.Empty;
					_caret = 0;
					_selectAll = false;
				}

				_caret = Math.Clamp(_caret, 0, text.Length);
				_query = text.Insert(_caret, inserted);
				_caret += inserted.Length;
				return true;
			}

			if (vanilla.Length < text.Length && text.StartsWith(vanilla, StringComparison.Ordinal))
			{
				if (vanilla.Length == 0)
				{
					_query = string.Empty;
					_caret = 0;
					_selectAll = false;
					return true;
				}

				int removed = text.Length - vanilla.Length;

				if (_selectAll)
				{
					_query = string.Empty;
					_caret = 0;
					_selectAll = false;
					return true;
				}

				int caret = Math.Clamp(_caret, 1, text.Length);
				int start = Math.Max(0, caret - removed);

				_query = text.Remove(start, caret - start);
				_caret = start;
				return true;
			}

			// 其它情况(理论上不会发生):照原版结果走
			_query = vanilla;
			_caret = Math.Clamp(_caret, 0, vanilla.Length);
			_selectAll = false;
			return true;
		}

		private void UpdateSearchText()
		{
			if (_searchText == null)
			{
				return;
			}

			string shown = string.IsNullOrEmpty(_query)
				? ModText.Get("SearchHint", "点这里输入(支持中文 / 拼音)")
				: _query;

			if (!_typing)
			{
				_searchText.SetText(shown);
				return;
			}

			// 光标画在 _caret 的位置
			int caret = string.IsNullOrEmpty(_query)
				? shown.Length
				: Math.Clamp(_caret, 0, shown.Length);

			_searchText.SetText(shown.Insert(caret, "|"));
		}

		private void BuildLists()
		{
			_allItems.Clear();
			var owners = new HashSet<string>(StringComparer.Ordinal);
			int total = ItemLoader.ItemCount;

			for (int type = 1; type < total; type++)
			{
				if (LegacyContentVisibility.IsHiddenFromCatalog(type)
					|| !ContentSamples.ItemsByType.TryGetValue(type, out var item) || item.IsAir
					|| string.IsNullOrWhiteSpace(Lang.GetItemNameValue(type)))
				{
					continue;
				}

				_allItems.Add(type);
				string owner = item.ModItem?.Mod.Name ?? "Terraria";
				if (owner != "ModLoader") owners.Add(owner);
			}
			_itemMods = owners.OrderBy(name => name == "Terraria" ? 0 : 1).ThenBy(name => name, StringComparer.OrdinalIgnoreCase).ToArray();
			if (_modFilter != null && !owners.Contains(_modFilter)) { _modFilter = null; _modButton.SetText(AllModsLabel); }
			_built = true;

			// 一次性把「名字 / 全拼 / 首字母」算好,免得第一次按键卡一下。
			PinyinIndex.Prewarm(_allItems);

			NpcIndex.EnsureBuilt();
		}

		private void ShowModMenu()
		{
			if (!_built) BuildLists();
			UIChoiceMenu.Show(Window, _modButton, new[] { AllModsLabel }.Concat(_itemMods).ToArray(),
				(index, label) => { _modFilter = index == 0 ? null : label; _modButton.SetText(label); Refresh(); });
		}

		/// <summary>鼠标停在格子上时显示名字。输入法候选词也在这里画(压在所有东西上面)。</summary>
		public override void Draw(SpriteBatch spriteBatch)
		{
			base.Draw(spriteBatch);

			if (!_typing || Window == null)
			{
				return;
			}

			// 候选词列表画在搜索框下面一点(和聊天框的候选框是同一套)
			ImeInput.DrawCandidates(new Vector2(
				Window.Left.Pixels + 24f,
				Window.Top.Pixels + SearchTop + SearchHeight + 38f));
		}

        private int FavoritesIndex => _category == Category.Npc ? 2 : 6;

        private void ShowFilterMenu()
        {
            string all = ModText.Get("BrowseAll", "全部");
            string favorites = ModText.Get("BrowseFavorites", "已收藏");
            string[] choices = _category == Category.Npc
                ? new[] { all, ModText.Get("BrowseDrops", "有掉落物"), favorites,
                    NpcBestiary.FilterLabel(BestiaryStatus.Recorded), NpcBestiary.FilterLabel(BestiaryStatus.Unrecorded),
                    NpcBestiary.FilterLabel(BestiaryStatus.Unknown) }
                : new[] { all, ModText.Get("BrowseMaterial", "材料"), ModText.Get("BrowseCrafted", "有配方"),
                    ModText.Get("BrowseDropped", "有掉落来源"), ModText.Get("BrowseVanity", "时装"),
                    ModText.Get("BrowseNonVanity", "非时装"), favorites };
            UIChoiceMenu.Show(Window, _filterButton, choices, (index, _) =>
            {
                SetFilter(index);
                Refresh();
            }, _favoritesOnly ? FavoritesIndex : _filter);
        }

        private void SetFilter(int index)
        {
            _favoritesOnly = index == FavoritesIndex;
            _filter = _favoritesOnly ? 0 : index;
            _filterButton.Selected = index != 0;
            if (!BestiaryFilter.HasValue) _bestiary.Reset();
        }

        private string SortLabel() => ModText.Get("BrowseSort", "排序：") + (_category == Category.Npc && _sort == SortMode.Default ? ModText.Get("BrowseBook", "图鉴") : SortName(_sort));

        private void CycleSort()
        {
            SortMode[] modes = _category == Category.Npc ? new[] { SortMode.Default, SortMode.Name } : Enum.GetValues<SortMode>();
            var choices = modes.Select(mode => _category == Category.Npc && mode == SortMode.Default ? ModText.Get("BrowseBookOrder", "图鉴顺序") : SortName(mode))
                .Concat(new[]{ModText.Get("BrowseOrder", "调整 Boss 顺序")}).ToArray();
            UIChoiceMenu.Show(Window, _sortButton, choices, (index, _) =>
            {
                if(index == modes.Length)
                { _typing = false; ImeInput.Blur(); UIBossOrderPanel.Show(this,Window,Refresh); return; }
                _sort = modes[index];
                _sortButton.SetText(SortLabel()); Refresh();
            }, Array.IndexOf(modes,_sort));
        }
        private static string SortName(SortMode mode) => mode switch
        {
            SortMode.Tier => ModText.Get("BrowseTier", "获取阶段"), SortMode.Name => ModText.Get("BrowseName", "名称"), SortMode.Recent => ModText.Get("BrowseRecent", "最近查看"), SortMode.Value => ModText.Get("BrowseValue", "价值"),
            SortMode.Rarity => ModText.Get("BrowseRarity", "稀有度"), SortMode.Damage => ModText.Get("BrowseDamage", "伤害"), SortMode.Defence => ModText.Get("BrowseDefense", "防御"), SortMode.UseTime => ModText.Get("BrowseSpeed", "使用速度"),
            SortMode.Pick => ModText.Get("BrowsePick", "镐力"), SortMode.Axe => ModText.Get("BrowseAxe", "斧力"), SortMode.Hammer => ModText.Get("BrowseHammer", "锤力"), SortMode.Fishing => ModText.Get("BrowseFishing", "渔力"),
            SortMode.Bait => ModText.Get("BrowseBait", "饵力"), SortMode.Tile => ModText.Get("BrowseTile", "物块编号"), SortMode.WingFlight => ModText.Get("BrowseFlight", "翅膀飞行时间"), _ => ModText.Get("BrowseDefault", "默认")
        };
        private static int CompareBestiaryOrder(int left, int right)
        {
            bool hasLeft = ContentSamples.NpcBestiarySortingId.TryGetValue(left, out int leftOrder);
            bool hasRight = ContentSamples.NpcBestiarySortingId.TryGetValue(right, out int rightOrder);
            if (hasLeft != hasRight) return hasLeft ? -1 : 1;
            int order = hasLeft ? leftOrder.CompareTo(rightOrder) : 0;
            return order != 0 ? order : left.CompareTo(right);
        }
        private static float SortValue(Item item, SortMode mode) => mode switch
        {
            SortMode.Value => item.value, SortMode.Rarity => item.rare, SortMode.Damage => item.damage, SortMode.Defence => item.defense,
            SortMode.UseTime => item.useTime, SortMode.Pick => item.pick, SortMode.Axe => item.axe, SortMode.Hammer => item.hammer,
            SortMode.Fishing => item.fishingPole, SortMode.Bait => item.bait, SortMode.Tile => item.createTile,
            SortMode.WingFlight => item.wingSlot > 0 ? ArmorIDs.Wing.Sets.Stats[item.wingSlot].FlyTime : 0, _ => 0
        };

		private void Refresh()
		{
			string query = _query?.Trim() ?? string.Empty;
			_filtered.Clear();

			if (_category == Category.Npc)
			{
                var wanted = BestiaryFilter;
				foreach (int type in NpcIndex.AllTypes)
				{
                    if (wanted.HasValue && !_bestiary.Matches(type, wanted.Value)) continue;
					if ((_dropQuery == 0 || GameDataIndex.GetDrops(type).Any(d => d.item == _dropQuery)) && _categories.Matches(type) && (!_favoritesOnly || IsFavorite(type)) && (_filter != 1 || GameDataIndex.GetDrops(type).Count > 0)
                        && (_modFilter == null || (NPCLoader.GetNPC(type)?.Mod.Name ?? "Terraria") == _modFilter) && NpcIndex.Matches(type, query))
					{
						_filtered.Add(type);
					}
				}

				_filtered.Sort((a,b) => Direction(_sort == SortMode.Name ? string.Compare(NpcIndex.GetName(a), NpcIndex.GetName(b), StringComparison.OrdinalIgnoreCase) : CompareBestiaryOrder(a,b)));
			}
			else
			{
				// 以 @ 开头 = 按模组筛选(和 JEI 的 @mod 一个意思)。
				string modFilter = _modFilter;
				string nameQuery = query;

				if (query.StartsWith("@"))
				{
					modFilter = query.Substring(1).Trim();
					nameQuery = string.Empty;
				}

				foreach (int type in _allItems)
				{
					if (!_categories.Matches(type) || _category == Category.Recipes && StorageSystem.Recipes.GetRecipesFor(ItemKey.Crafted(type)).Count == 0 || !MatchesFilter(type) || _favoritesOnly && !IsFavorite(type))
					{
						continue;
					}

					if (modFilter != null)
					{
						string modName = UIItemNames.ModNameOf(type);
						if (modName == null || (query.StartsWith("@")
							? modName.IndexOf(modFilter, StringComparison.OrdinalIgnoreCase) < 0
							: !string.Equals(modName, modFilter, StringComparison.Ordinal)))
						{
							continue;
						}
					}
					if (!PinyinIndex.Matches(type, nameQuery))
					{
						continue;
					}

					_filtered.Add(type);
				}

				ApplySort();
			}

			_grid.GroupOf = _category != Category.Npc && _sort == SortMode.Tier ? DisplayStageOf : null;
            _grid.GroupIdentity = stage => Systems.StorageSystem.Progression?.GetTier(stage)?.Id ?? "unknown";
            _grid.GroupLabel = StageLabel; _grid.ProgressionTooltip = _grid.GroupOf != null;
            _grid.SetItems(_filtered);
			UpdateEmptyAction();
			UpdateStatus();
		}

		private bool HasCatalogFilters => _modFilter != null || _filter != 0 || _favoritesOnly
			|| _dropQuery != 0 || _categories.Category != 0 || _categories.Child != 0;

		private void UpdateEmptyAction()
		{
			bool hasQuery = !string.IsNullOrWhiteSpace(_query);
			if (!_built || _filtered.Count != 0 || BestiaryFilter.HasValue && !_bestiary.Ready || !hasQuery && !HasCatalogFilters)
			{
				_emptyHost.IgnoresMouseInteraction = true;
				_emptyAction.Remove();
				return;
			}
			_emptyAction.SetText(hasQuery ? ModText.Get("SearchClearQuery", "清除搜索词")
				: ModText.Get("SearchClearFilters", "清除筛选"));
			_emptyHost.IgnoresMouseInteraction = false;
			if (_emptyAction.Parent == null) _emptyHost.Append(_emptyAction);
		}

		private void RecoverEmptyResults()
		{
			if (_filtered.Count != 0 || _emptyAction.Parent == null || _grid.InputBlocked?.Invoke() == true) return;
			_typing = false;
			ImeInput.Blur();
			if (string.IsNullOrWhiteSpace(_query))
			{
				_modFilter = null;
				_modButton.SetText(AllModsLabel);
				SetFilter(0);
				_dropQuery = 0;
				_clearDrop.Remove();
				if (_categories.Category != 0 || _categories.Child != 0) _categories.SetMode(_category == Category.Npc);
				RequestLayout();
			}
			_query = string.Empty;
			_caret = 0;
			_selectAll = false;
			UpdateSearchText();
			Refresh();
		}

        private int Direction(int value) => _sortDescending ? -Math.Sign(value) : value;
        private static int DisplayStageOf(int type) => StorageSystem.Progression?.GetDisplayTierIndex(StageOf(type)) ?? -1;
        private static int StageOf(int type) => StorageSystem.Progression?.GetTierIndex(ItemKey.Crafted(type)) ?? -1;
        private static string StageLabel(int tier) => StorageSystem.Progression?.GetIntervalName(tier) ?? ModText.Get("StageUnknown", "阶段未知");
        private void ApplySort()
        {
            var recent = new Dictionary<int,int>();
            if(_sort == SortMode.Recent)
                foreach(var visit in BrowserHistory.Entries)
                    if(BrowserContent.Resolve(visit.Content,out int type,out bool npc) && !npc) recent.TryAdd(type,recent.Count);
            _filtered.Sort((a,b) =>
            {
                if(_sort == SortMode.Tier)
                {
                    int left = StageOf(a), right = StageOf(b);
                    if((left < 0) != (right < 0)) return left < 0 ? 1 : -1;
                    if(left != right) return Direction(left.CompareTo(right));
                }
                bool favoriteA = IsFavorite(a), favoriteB = IsFavorite(b);
                if(favoriteA != favoriteB) return favoriteA ? -1 : 1;
                int order = 0;
                if(_sort == SortMode.Name) order = string.Compare(Lang.GetItemNameValue(a),Lang.GetItemNameValue(b),StringComparison.OrdinalIgnoreCase);
                else if(_sort == SortMode.Recent)
                {
                    bool hasA = recent.TryGetValue(a,out int rankA), hasB = recent.TryGetValue(b,out int rankB);
                    if(hasA != hasB) return hasA ? -1 : 1;
                    order = rankA.CompareTo(rankB);
                }
                else if((int)_sort >= (int)SortMode.Value)
                    order = SortValue(ContentSamples.ItemsByType[a],_sort).CompareTo(SortValue(ContentSamples.ItemsByType[b],_sort));
                return Direction(order != 0 ? order : a.CompareTo(b));
            });
        }

        private bool MatchesFilter(int type)
        {
            var item = ContentSamples.ItemsByType[type];
            return _filter switch { 1 => item.material, 2 => StorageSystem.Recipes.GetRecipesFor(ItemKey.Crafted(type)).Count > 0,
                3 => GameDataIndex.GetNpcSources(type).Count > 0, 4 => item.vanity, 5 => !item.vanity, _ => true };
        }
        protected override void DrawHoverTooltip(SpriteBatch batch)
        {
            _grid?.DrawTooltip(batch); _details?.DrawTooltip(batch);
        }
        private void UpdateStatus()
        {
            if (_status == null) return;
            string result = _filtered.Count == 0 ? ModText.Get("SearchNoResults", "没有匹配结果")
                : ModText.Format("SearchResultCount", "共 {0} 项", _filtered.Count);
            if (BestiaryFilter is { } wanted)
                result = !_bestiary.Ready ? ModText.Get("BookChecking", "正在读取图鉴…")
                    : NpcBestiary.Label(wanted) + " · " + result;
            _status.SetText(result);
        }
	}

}
