using System;
using System.Collections.Generic;
using AE2ForTerraria.Content.Tiles;
using AE2ForTerraria.Core;
using AE2ForTerraria.Systems;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.DataStructures;
using Terraria.GameContent.UI.Elements;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;

namespace AE2ForTerraria.UI
{
	/// <summary>
	/// 网络概览:列出世界里的每一个 ME 网络 ——
	/// 名字、坐标、方块数、容量占用、物品类型数,并且可以就地改名。
	///
	/// 以前只能跑到方块前逐个看,装了大型模组包之后根本不知道自己在哪铺过网络。
	/// </summary>
	public sealed class NetworkOverviewUIState : MovableWindowState
	{
		private static readonly WindowGeometry Geometry = WindowGeometry.Compact();

		private sealed class Row
		{
			public Point16 Anchor;
			public int BlockCount;
			public long MaxTypes;
			public Point16? CraftTerminal;
			public Point16? AccessTerminal;
			public int Storages;
			public long UsedBytes;
			public long MaxBytes;
			public long Types;
			public long Items;

			/// <summary>方块构成:驱动器 / 存储单元 / 终端 / 装配室 / CPU / 收集器 / 总线 / 桥接器 / 线缆。</summary>
			public int Drives;
			public int Units;
			public int Terminals;
			public int Assemblers;
			public int Cpus;
			public int Collectors;
			public int Buses;
			public int Bridges;
			public int Cables;

			public bool Named => !string.IsNullOrEmpty(NetworkRegistry.GetName(Anchor));
		}

		private readonly List<Row> _rows = new List<Row>();
		private readonly List<UIElement> _spawned = new List<UIElement>();

		private UIText _status;
		private UIBrowserSearchField _nameBox;
		private bool _editingName;
		private UIButton _guideButton;
		private UIUnderlineTab _listTab;
		private UIList _permissionList;
		private UIScrollbar _permissionScroll;
		private UITextPanel<string> _renameButton;
		private UITextPanel<string> _refreshButton;
		private UITextPanel<string> _openTerminalButton;
		private UIButton _bindButton;
		private UITextPanel<string> _sourceButton;
		private UITextPanel<string> _transferButton;
		private Point16 _transferSource = new Point16(-1, -1);
		private UITextPanel<string> _prevButton;
		private UITextPanel<string> _nextButton;
		private UIText _pageLabel;

		private int _selected = -1;
		private int _page;
		/// <summary>每行现在有两行文字(信息 + 方块构成),所以行高加大了。</summary>
		private const int RowHeight = UIOverviewRow.MinimumHeight + 2;
		private const int ListTop = 90;
		private int RowsPerPage => Math.Max(1, ((int)Geo.H - ListTop - (_selected < 0 ? 66 : 98)) / RowHeight);
		private bool _showPermissions;
		private UITextPanel<string> _tabButton;
		private UIPartitionEditor _lockEditor;
		private UITextPanel<string> _lockTabButton;
		private bool _showLocks;

		/// <summary>
		/// 把「锁定清单」伪装成一份分区清单,好复用 <see cref="UIPartitionEditor"/> ——
		/// 搜索框、勾选网格、清空、导入导出全都是现成的。
		/// </summary>
		private sealed class LockListHost : IPartitionedStorage
		{
			private readonly Point16 _anchor;

			public LockListHost(Point16 anchor)
			{
				_anchor = anchor;
			}

			public List<int> Filter
			{
				get => NetworkRegistry.GetLocked(_anchor);
				set
				{
					if (Main.netMode == NetmodeID.MultiplayerClient)
					{
						MENet.SetLockedList(_anchor, value);
					}
					else
					{
						NetworkRegistry.SetLockedList(_anchor, value);
					}
				}
			}

			// 锁定清单没有白 / 黑名单的概念
			public bool IsWhitelist
			{
				get => true;
				set { }
			}

			public void MarkFilterDirty()
			{
			}
		}

		private LockListHost _lockHost;

		public override void OnInitialize()
		{
			InitWindow(Geometry, ModText.Get("TitleNetworks", "ME 网络概览"));

			_hint = new UIText(string.Empty, 0.78f) { TextColor = UITheme.TextDim };
			Window.Append(_hint);
			_status = new UIText(string.Empty, 0.82f);
			Window.Append(_status);
			_nameBox = new UIBrowserSearchField {
				Placeholder = ModText.Get("OverviewName", "网络名称"), ShowMagnifier = false,
				Focused = () => _editingName, EndInput = () => _editingName = false
			};
			_nameBox.OnLeftClick += (_, _) => _editingName = true;
			Window.Append(_nameBox);

			_renameButton = MakeButton(ModText.Get("BtnRename", "重命名"), () =>
			{
				if (_selected < 0 || _selected >= _rows.Count)
				{
					return;
				}

				Row row = _rows[_selected];

				// 多人:改名要走服务器,否则只写本地字典,重连就丢
				if (Main.netMode == NetmodeID.MultiplayerClient)
				{
					MENet.RenameNetwork(row.Anchor, _nameBox.Text);
					UIStatus.Toast(ModText.Get("OverviewRenameSent", "已请求重命名"));
				}
				else
				{
					NetworkRegistry.SetName(row.Anchor, _nameBox.Text);
					UIStatus.Toast(ModText.Get("MsgNetworkRenamed", "网络名字已更新"));
				}

				_editingName = false;
				RefreshNetworks();
			});

			_refreshButton = MakeButton(ModText.Get("BtnRefresh", "刷新"), () => {
				RefreshNetworks();
				RequestSelectedPolicy();
			});

			// 省掉「跑过去」的两个动作
			_openTerminalButton = MakeButton(ModText.Get("BtnOpenNetworkTerminal", "打开该网络的终端"), () =>
			{
				if (!TryGetSelected(out Row row))
				{
					return;
				}

				Point16? target = row.AccessTerminal is Point16 access
					? Nearest(row.CraftTerminal, access) : row.CraftTerminal;
				if (target is not Point16 spot) return;
				UISystem.OpenTerminal(spot.X, spot.Y,
					row.CraftTerminal == spot ? TerminalViewMode.Craft : TerminalViewMode.Access);
			});

			_bindButton = MakeButton(ModText.Get("BtnBindNetwork", "远程绑定"), () =>
			{
				if (!TryGetSelected(out Row row) || row.AccessTerminal is not Point16 spot) return;
				Main.LocalPlayer.GetModPlayer<MEPlayer>().BindTerminal(spot.X, spot.Y);
				UIStatus.Toast(ModText.Get("MsgBoundNetwork", "已把这个网络设为远程终端绑定"));
			});

			// 网络之间直接搬东西:先「作为来源」,再选中目标点「接收转移」
			_sourceButton = MakeButton(ModText.Get("BtnAsSource", "作为来源"), () =>
			{
				if (!TryGetSelected(out Row row))
				{
					return;
				}

				_transferSource = row.Anchor;
				Refresh();

				UIStatus.Toast(ModText.Get("MsgSourceSet",
					"已把选中的网络设为转移来源,再选中目标网络点「接收转移」"));
			});

			_transferButton = MakeButton(ModText.Get("BtnReceiveTransfer", "接收转移"), () =>
			{
				if (!TryGetSelected(out Row row))
				{
					return;
				}

				if (_transferSource.X < 0)
				{
					UIStatus.Toast(ModText.Get("MsgNoSource",
						"先选一个网络点「作为来源」"), new Color(255, 200, 150));
					return;
				}

				if (_transferSource.Equals(row.Anchor))
				{
					UIStatus.Toast(ModText.Get("MsgSameNetwork",
						"来源和目标不能是同一个网络"), new Color(255, 200, 150));
					return;
				}

				if (Main.netMode == NetmodeID.MultiplayerClient)
				{
					MENet.TransferNetwork(_transferSource, row.Anchor);
					UIStatus.Toast(ModText.Get("MsgTransferSent", "已把转移请求发给服务器"));
					return;
				}

				long moved = MENetwork.TransferBetweenNetworks(
					_transferSource.X, _transferSource.Y, row.Anchor.X, row.Anchor.Y);

				Content.Achievements.AchievementTriggers
					.Trigger<Content.Achievements.TransferNetworkAchievement>();

				UIStatus.Toast(ModText.Format("MsgTransferred", "已转移 {0} 件物品", moved),
					moved > 0 ? new Color(150, 220, 255) : new Color(255, 200, 150));

				RefreshNetworks();
			});

			_prevButton = MakeButton(ModText.Get("PrevPage", "◀ 上一页"), () => ChangePage(-1));
			_nextButton = MakeButton(ModText.Get("NextPage", "下一页 ▶"), () => ChangePage(1));
			_pageLabel = new UIText(string.Empty, 0.72f, false);
			Window.Append(_pageLabel);

			_listTab = MakeTab(ModText.Get("OverviewNetworks", "网络"), () => SwitchPage(false, false));
			_tabButton = MakeTab(ModText.Get("BtnPermissions", "权限设置"), () => SwitchPage(true, false));
			_lockTabButton = MakeTab(ModText.Get("BtnLocks", "锁定清单"), () => SwitchPage(false, true));
			_guideButton = (UIButton)MakeButton(ModText.Get("OverviewTutorial", "终端入门"),
				() => UISystem.OpenGuide(GuidePage.Tutorial));
			_permissionList = new UIList { ListPadding = 3 };
			_permissionList.ManualSortMethod = _ => { };
			_permissionScroll = new UIScrollbar();
			_permissionScroll.SetView(100, 1000);
			_permissionList.SetScrollbar(_permissionScroll);
			_lockEditor = new UIPartitionEditor {
				ShowModeButton = false, HintKey = "HintLockedList",
				HintFallback = "点选要锁定的物品，支持名称与拼音搜索"
			};
			RequestLayout();
		}

		private UIText _hint;
		public override bool SearchBoxFocused => _editingName;

		private UIUnderlineTab MakeTab(string text, Action onClick)
		{
			var tab = new UIUnderlineTab(text);
			tab.OnLeftClick += (_, _) => onClick();
			Window.Append(tab);
			return tab;
		}

		private void SwitchPage(bool permissions, bool locks)
		{
			if ((permissions || locks) && !TryGetSelected(out _)) return;
			_showPermissions = permissions;
			_showLocks = locks;
			_editingName = false;
			_permissionScroll.ViewPosition = 0;
			RequestSelectedPolicy();
			Refresh();
		}

		private void RequestSelectedPolicy()
		{
			if ((_showPermissions || _showLocks) && Main.netMode == NetmodeID.MultiplayerClient && TryGetSelectedQuiet(out Row row))
				MENet.RequestSecurity(row.Anchor);
		}

		protected override void UpdateWindow(GameTime time)
		{
			if (_editingName && Main.mouseLeft && !_nameBox.ContainsPoint(Main.MouseScreen)) _editingName = false;
			base.UpdateWindow(time);
		}

		public override void OnDeactivate()
		{
			if (_editingName) ImeInput.Blur();
			_editingName = false;
			base.OnDeactivate();
		}

		protected override void DrawHoverTooltip(Microsoft.Xna.Framework.Graphics.SpriteBatch batch)
		{
			if (_editingName) _nameBox.DrawCandidates();
			if (_bindButton.Parent != null && !_bindButton.Enabled && _bindButton.ContainsPoint(Main.MouseScreen))
				UITooltip.Draw(batch, _bindButton.Text, ModText.Get("OverviewBindingHint", "仅旧版 ME 访问终端支持远程绑定"));
		}

		private bool TryGetSelected(out Row row)
		{
			if (_selected >= 0 && _selected < _rows.Count)
			{
				row = _rows[_selected];
				return true;
			}

			row = null;
			UIStatus.Toast(ModText.Get("MsgSelectNetwork", "先点一行选中一个网络"),
				new Color(255, 200, 150));
			return false;
		}

		private static string Diagnose(Row row)
		{
			if (Main.netMode == NetmodeID.MultiplayerClient) return string.Empty;
			if (row.Storages == 0) return ModText.Get("DiagNoStorage", "连接一台磁盘驱动器");
			if (row.MaxTypes == 0) return ModText.Get("OverviewInsertDisk", "向驱动器装入存储盘");
			if (row.MaxTypes != long.MaxValue && row.Types >= row.MaxTypes)
				return ModText.Get("OverviewTypeLimit", "类别位已用完，增加磁盘可存入新类别");
			if (row.MaxBytes != long.MaxValue && row.MaxBytes > 0 && row.UsedBytes >= row.MaxBytes)
				return ModText.Get("DiagFull", "字节额度已用完，请扩容");
			if (!row.CraftTerminal.HasValue && row.Assemblers == 0)
				return ModText.Get("OverviewAddTerminal", "连接合成终端即可下单制作");
			return string.Empty;
		}

		// On a network with several entrances, prefer the one closest to the player.
		private static Point16 Nearest(Point16? current, Point16 candidate)
		{
			Vector2 player = Main.LocalPlayer.Center;
			float Distance(Point16 p) => Vector2.DistanceSquared(player, new Vector2(p.X * 16 + 8, p.Y * 16 + 8));
			return current is Point16 old && Distance(old) <= Distance(candidate) ? old : candidate;
		}

		private UIButton MakeButton(string text, System.Action onClick)
		{
			var button = new UIButton(text, 0.78f, false);
			button.OnLeftClick += (evt, element) => onClick();
			Window.Append(button);
			return button;
		}

		/// <summary>重新扫一遍世界里的网络。</summary>
		public void RefreshNetworks()
		{
			Point16? previous = TryGetSelectedQuiet(out Row selected) ? selected.Anchor : null;
			_rows.Clear();
			_selected = -1;

			foreach (List<Point16> blocks in MENetwork.CollectAllNetworks())
			{
				var row = new Row
				{
					Anchor = MENetwork.CanonicalAnchor(blocks)
				};

				foreach (Point16 point in blocks)
				{
					// 方块构成:排查「为什么没容量 / 为什么不能合成」时最有用
					if (MachineTiles.Origin(point.X, point.Y) != point) continue;
					row.BlockCount++;
					switch (MachineTiles.CanonicalType(Main.tile[point.X, point.Y].TileType))
					{
						case var t when t == MEBlocks.DiskDrive:
							row.Drives++;
							break;
						case var t when t == ModContent.TileType<MEStorageUnitTile>():
							row.Units++;
							break;
						case var t when t == ModContent.TileType<MECraftingTerminalTile>():
							row.CraftTerminal = Nearest(row.CraftTerminal, point);
							row.Terminals++;
							break;
						case var t when t == ModContent.TileType<MEAccessTerminalTile>():
							row.AccessTerminal = Nearest(row.AccessTerminal, point);
							row.Terminals++;
							break;
						case var t when t == ModContent.TileType<MEMolecularAssemblerTile>():
							row.Assemblers++;
							break;
						case var t when t == ModContent.TileType<MECraftingCpuTile>():
							row.Cpus++;
							break;
						case var t when t == ModContent.TileType<MEDropCollectorTile>():
							row.Collectors++;
							break;
						case var t when t == ModContent.TileType<MEStorageBusTile>():
							row.Buses++;
							break;
						case var t when t == MEBlocks.WirelessBridge:
							row.Bridges++;
							break;
						case var t when t == MEBlocks.Cable:
							row.Cables++;
							break;
					}

					if (Main.netMode != NetmodeID.MultiplayerClient && TileEntity.ByPosition.TryGetValue(point, out TileEntity entity)
						&& entity is IMEStorage storage)
					{
						row.Storages++;
						row.MaxTypes = StorageAmounts.Add(row.MaxTypes, storage.Ledger.MaxTypes);
						row.UsedBytes = StorageAmounts.Add(row.UsedBytes, storage.Ledger.UsedBytes);
						row.MaxBytes = StorageAmounts.Add(row.MaxBytes, storage.Ledger.MaxBytes);
						row.Types = StorageAmounts.Add(row.Types, storage.Ledger.StoredTypeCount);
						row.Items = StorageAmounts.Add(row.Items, storage.Ledger.StoredTotalAmount);
					}
				}

				_rows.Add(row);
			}

			// 有名字的排前面,然后按坐标
			_rows.Sort((a, b) =>
			{
				int byName = (b.Named ? 1 : 0).CompareTo(a.Named ? 1 : 0);
				if (byName != 0)
				{
					return byName;
				}

				int byY = a.Anchor.Y.CompareTo(b.Anchor.Y);
				return byY != 0 ? byY : a.Anchor.X.CompareTo(b.Anchor.X);
			});

			if (previous.HasValue) _selected = _rows.FindIndex(row => row.Anchor == previous.Value);
			if (_selected >= 0) {
				if (!_editingName) _nameBox.SetText(NetworkRegistry.GetName(_rows[_selected].Anchor));
			} else {
				_showPermissions = _showLocks = _editingName = false;
				_lockHost = null;
			}
			Refresh();
		}

		private void ChangePage(int direction)
		{
			int firstRow = Math.Max(0, (_page + direction) * RowsPerPage);
			_selected = -1;
			_editingName = false;
			_page = firstRow / RowsPerPage;
			Refresh();
		}

		private void Refresh()
		{
			foreach (UIElement element in _spawned)
			{
				element.Remove();
			}

			_spawned.Clear();

			int perPage = RowsPerPage;
			int pages = System.Math.Max(1, (_rows.Count + perPage - 1) / perPage);
			_page = _selected >= 0 ? _selected / perPage : Math.Clamp(_page, 0, pages - 1);

			_pageLabel.SetText(ModText.Format("StatusPageOf", "第 {0}/{1} 页", _page + 1, pages));

			ArrangeControls(pages);
			if (_showPermissions)
			{
				BuildPermissionRows();
				return;
			}

			if (_showLocks)
			{
				// 编辑器自己画列表;这里只更新标题行
				if (TryGetSelectedQuiet(out Row lockRow))
				{
					if (_lockHost == null)
					{
						_lockHost = new LockListHost(lockRow.Anchor);
						_lockEditor.Bind(_lockHost, lockRow.Anchor);
					}

					_status.SetText(ModText.Get("BtnLocks", "锁定清单") + ": "
						+ NetworkRegistry.GetLocked(lockRow.Anchor).Count + " "
						+ ModText.Get("StatusItemsSuffix", "项")
						+ "    —    " + ModText.Get("HintLocked",
							"锁定物品只有所有者 / 管理者能取"));
				}
				else
				{
					_status.SetText(ModText.Get("MsgSelectNetwork", "先点一行选中一个网络"));
				}

				return;
			}

			if (_rows.Count == 0)
			{
				_status.SetText(ModText.Get("MsgNoNetworks", "这个世界里还没找到 ME 网络"));
				return;
			}

			_status.SetText(ModText.Format("MsgNetworkCount", "共 {0} 个网络", _rows.Count));

			int start = _page * perPage;
			int shown = System.Math.Min(perPage, _rows.Count - start);

			for (int i = 0; i < shown; i++)
			{
				int index = start + i;
				Row row = _rows[index];
				float top = ListTop + i * RowHeight;

				string name = NetworkRegistry.GetName(row.Anchor)
					?? ModText.Get("LblUnnamed", "(未命名)");

				// 健康检查:直接说「缺什么导致什么不能用」,不用玩家自己点开终端试
				string warning = Diagnose(row);

				// 趋势:最近一段时间的增量(每分钟采一次样)
				bool hasTrend = NetworkHistory.TryGetDelta(row.Anchor, out long deltaBytes,
					out long deltaItems, out int minutes) && minutes > 0;

				float ratio = row.MaxBytes > 0 && row.MaxBytes != long.MaxValue
					? Math.Clamp((float)row.UsedBytes / row.MaxBytes, 0f, 1f)
					: 0f;

				var rowElement = new UIOverviewRow
				{
					Name = name,
					Position = "(" + row.Anchor.X + ", " + row.Anchor.Y + ")",
					Blocks = row.BlockCount,
					MaxTypes = row.MaxTypes,
					InventoryKnown = Main.netMode != NetmodeID.MultiplayerClient,
					Types = row.Types,
					Items = row.Items,
					UsedBytes = row.UsedBytes,
					MaxBytes = row.MaxBytes,
					Composition = new[]
					{
						row.Drives, row.Units, row.Terminals, row.Assemblers, row.Cpus,
						row.Collectors, row.Buses, row.Bridges, row.Cables
					},
					Warning = warning,
					Severity = UIOverviewRow.SeverityOf(warning, ratio, row.MaxBytes),
					TrendBytes = hasTrend ? deltaBytes : 0,
					TrendItems = hasTrend ? deltaItems : 0,
					TrendMinutes = hasTrend ? minutes : 0,
					Selected = index == _selected,
					Striped = i % 2 == 1,
					OnClick = () =>
					{
						_selected = index;
						_editingName = false;
						_lockHost = null;
						_nameBox.SetText(NetworkRegistry.GetName(row.Anchor) ?? string.Empty);
						Refresh();
					}
				};

				rowElement.Left.Set(Pad + 4f, 0f);
				rowElement.Top.Set(top, 0f);
				rowElement.Width.Set(System.Math.Max(120f, Geo.W - Pad * 2f - 8f), 0f);
				rowElement.Height.Set(UIOverviewRow.MinimumHeight, 0f);
				Window.Append(rowElement);
				_spawned.Add(rowElement);
			}
		}

		/// <summary>
		/// 权限设置页:所有者 + 每个在线玩家的权限等级(点按钮循环切换)。
		/// 只有所有者 / 管理者能改,其他人在 MP 里只能看。
		/// </summary>
		private void BuildPermissionRows()
		{
			if (!TryGetSelectedQuiet(out Row row))
			{
				_status.SetText(ModText.Get("MsgSelectNetwork", "先点一行选中一个网络"));
				return;
			}

			string owner = NetworkRegistry.GetOwner(row.Anchor);
			string myName = Main.LocalPlayer?.name ?? string.Empty;
			int myLevel = NetworkRegistry.GetLevel(row.Anchor, myName);
			bool canManage = myLevel >= Systems.NetworkRegistry.LevelManage;

			_status.SetText(ModText.Get("LblOwner", "所有者") + ": "
				+ (string.IsNullOrEmpty(owner) ? ModText.Get("LblUnnamed", "(无主)")
					: owner)
				+ "    |    " + ModText.Get("LblMyLevel", "我的权限") + ": "
				+ LevelName(myLevel)
				+ (canManage ? string.Empty
					: "    " + ModText.Get("HintNeedManage", "(只有所有者能改)")));

			_permissionList.Clear();

			foreach (Player player in Main.player)
			{
				if (player == null || !player.active || string.IsNullOrEmpty(player.name))
				{
					continue;
				}

				int level = NetworkRegistry.GetLevel(row.Anchor, player.name);

				var label = new UIText(player.name + "   " + LevelName(level), 0.78f, false);
				var playerRow = new UIElement();
				playerRow.Width.Set(0, 1); playerRow.Height.Set(24, 0);
				label.Width.Set(-134, 1); label.DynamicallyScaleDownToWidth = true;
				label.Top.Set(3, 0);
				playerRow.Append(label);

				if (canManage)
				{
					string target = player.name;
					var cycle = new UIButton(ModText.Get("BtnCycleLevel", "切换权限"), 0.75f, false);
					cycle.OnLeftClick += (evt, element) =>
					{
						int next = (NetworkRegistry.GetLevel(row.Anchor, target) + 1) % 4;

						if (Main.netMode == NetmodeID.MultiplayerClient)
						{
							MENet.SetPermission(row.Anchor, target, next);
						}
						else
						{
							NetworkRegistry.SetLevel(row.Anchor, target, next);
						}

						Refresh();
					};
					cycle.Left.Set(-126, 1);
					cycle.Width.Set(122f, 0f);
					cycle.Height.Set(24f, 0f);
					playerRow.Append(cycle);
				}

				_permissionList.Add(playerRow);
			}

			// 存取日志(审计):最近 8 条,新在前
			// 物品级锁定:把手上的东西加进 / 移出锁定清单
			List<int> locked = NetworkRegistry.GetLocked(row.Anchor);
			int heldType = Main.LocalPlayer?.HeldItem?.type ?? 0;
			bool heldLocked = heldType > 0 && locked.Contains(heldType);

			var lockButton = new UIButton(heldLocked
				? ModText.Get("BtnUnlockHeld", "解锁手上物品")
				: ModText.Get("BtnLockHeld", "锁定手上物品"), 0.75f, false);
			lockButton.OnLeftClick += (evt, element) =>
			{
				if (heldType <= 0)
				{
					UIStatus.Toast(ModText.Get("MsgNoHeldItem", "手上没有物品"),
						new Color(255, 200, 150));
					return;
				}
                if (!heldLocked && !SavedItemGuard.IsSelectableFilterType(heldType))
                {
                    UIStatus.Toast(ModText.Get("LockMissingMod","该物品的模组未加载，无法按占位物品锁定；已有锁定记录会保留"));
                    return;
                }

				if (Main.netMode == NetmodeID.MultiplayerClient)
				{
					MENet.SetLocked(row.Anchor, heldType, !heldLocked);
				}
				else
				{
					NetworkRegistry.SetLocked(row.Anchor, heldType, !heldLocked);
				}

				Refresh();
			};
			var lockRow = new UIElement();
			lockRow.Width.Set(0, 1); lockRow.Height.Set(26, 0);
			lockButton.Width.Set(140, 0); lockButton.Height.Set(24, 0);
			lockRow.Append(lockButton);

			var lockCount = new UIText(ModText.Get("LblLocked", "已锁定") + " " + locked.Count + " "
				+ ModText.Get("StatusItemsSuffix", "项")
				+ (locked.Count > 0 ? "  —  " + ModText.Get("HintLocked", "锁定物品只有所有者 / 管理者能取") : string.Empty),
				0.72f, false);
			lockCount.Left.Set(148, 0); lockCount.Top.Set(4, 0);
			lockCount.Width.Set(-150, 1); lockCount.DynamicallyScaleDownToWidth = true;
			lockRow.Append(lockCount);
			_permissionList.Add(lockRow);

			List<string> audit = NetworkRegistry.GetAudit(row.Anchor);

			var header = new UIText(ModText.Get("LblAudit", "存取日志") + " (" + audit.Count + "):",
				0.75f, false);
			_permissionList.Add(header);
			int shown = 0;

			foreach (string line in audit)
			{
				if (shown++ >= 8)
				{
					break;
				}

				// 存的是 "时间|玩家|动作|物品|数量"
				string[] parts = line.Split('|');
				string text = parts.Length >= 5
					? parts[0] + "  " + parts[1] + "  " + parts[2] + "  "
						+ parts[3] + " x" + parts[4]
					: line;

				var logLine = new UIText(text, 0.72f, false);
				logLine.Width.Set(0, 1); logLine.DynamicallyScaleDownToWidth = true;
				_permissionList.Add(logLine);
			}
		}

		private static string LevelName(int level)
		{
			return level switch
			{
				Systems.NetworkRegistry.LevelReadOnly => ModText.Get("LvlReadOnly", "只读"),
				Systems.NetworkRegistry.LevelUse => ModText.Get("LvlUse", "可存取"),
				Systems.NetworkRegistry.LevelManage => ModText.Get("LvlManage", "可管理"),
				_ => ModText.Get("LvlNone", "无权限")
			};
		}

		/// <summary>和 TryGetSelected 一样,但不弹提示(绑定刷新时用)。</summary>
		private bool TryGetSelectedQuiet(out Row row)
		{
			if (_selected >= 0 && _selected < _rows.Count)
			{
				row = _rows[_selected];
				return true;
			}

			row = null;
			return false;
		}

		private void Place(UIElement element, float x, float y, float width, float height, bool visible = true)
		{
			if (!visible) { element.Remove(); return; }
			if (element.Parent == null) Window.Append(element);
			element.Left.Set(x, 0); element.Top.Set(y, 0);
			element.Width.Set(width, 0); element.Height.Set(height, 0);
			element.Recalculate();
		}

		private void ArrangeControls(int pages)
		{
			bool list = !_showPermissions && !_showLocks;
			bool selected = TryGetSelectedQuiet(out Row row);
			bool editing = list && selected;
			float x = Pad + 4, w = Geo.W - 2 * x, bottom = Geo.H - 34;
			Place(_listTab, x, 35, 80, 22);
			Place(_tabButton, x + 84, 35, 80, 22, selected);
			Place(_lockTabButton, x + 168, 35, 80, 22, selected);
			_listTab.Selected = list;
			((UIUnderlineTab)_tabButton).Selected = _showPermissions;
			((UIUnderlineTab)_lockTabButton).Selected = _showLocks;
			Place(_refreshButton, x + w - 62, 35, 62, 22);
			Place(_status, x, 65, w, 20);
			_status.DynamicallyScaleDownToWidth = true;

			Place(_hint, x, _rows.Count == 0 ? 102 : bottom - 32, w, 23, list && !selected);
			_hint.DynamicallyScaleDownToWidth = true;
			_hint.SetText(_rows.Count == 0
				? ModText.Get("OverviewEmpty", "从一台合成终端和一台装盘的驱动器开始。")
				: ModText.Get("OverviewSelect", "选择网络，打开终端或管理设备。"));
			Place(_nameBox, x, bottom - 55, w - 180, 23, editing);
			Place(_renameButton, x + w - 174, bottom - 55, 84, 23, editing);
			Place(_bindButton, x + w - 84, bottom - 55, 84, 23, editing);
			_bindButton.Enabled = row?.AccessTerminal != null;
			_sourceButton.SetText(selected && _transferSource == row.Anchor
				? ModText.Get("BtnSourceIs", "来源已选") : ModText.Get("BtnAsSource", "作为来源"));
			float actionWidth = (w - 12) / 3;
			Place(_openTerminalButton, x, bottom - 28, actionWidth, 23, editing);
			((UIButton)_openTerminalButton).Enabled = row?.CraftTerminal != null || row?.AccessTerminal != null;
			((UIButton)_openTerminalButton).Primary = true;
			Place(_sourceButton, x + actionWidth + 6, bottom - 28, actionWidth, 23, editing);
			Place(_transferButton, x + 2 * (actionWidth + 6), bottom - 28, actionWidth, 23, editing);
			((UIButton)_transferButton).Enabled = selected && _transferSource.X >= 0 && _transferSource != row.Anchor;
			Place(_prevButton, x, bottom, 65, 22, list && pages > 1);
			Place(_nextButton, x + 71, bottom, 65, 22, list && pages > 1);
			((UIButton)_prevButton).Enabled = _page > 0;
			((UIButton)_nextButton).Enabled = _page + 1 < pages;
			Place(_pageLabel, x + 144, bottom + 3, 100, 20, list && pages > 1);
			Place(_guideButton, x + w - 88, bottom, 84, 22);

			if (_showLocks) {
				if (_lockEditor.Parent == null) Window.Append(_lockEditor);
				_lockEditor.Place(x, ListTop, w, bottom - ListTop - 5);
			} else _lockEditor.Remove();
			Place(_permissionList, x, ListTop, w - 24, bottom - ListTop - 5, _showPermissions);
			Place(_permissionScroll, x + w - 19, ListTop, 18, bottom - ListTop - 5, _showPermissions);
		}

		protected override void ApplyLayout()
		{
			base.ApplyLayout();
			Refresh();
		}
	}
}
