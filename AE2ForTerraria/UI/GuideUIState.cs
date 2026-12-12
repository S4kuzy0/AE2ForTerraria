using System;
using System.Collections.Generic;
using System.Linq;
using AE2ForTerraria.Core;
using AE2ForTerraria.Progression;
using AE2ForTerraria.Systems;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;
using Terraria.GameInput;
using Terraria;
using Terraria.UI;
using Terraria.ID;

namespace AE2ForTerraria.UI;

internal sealed class GuideUIState : MovableWindowState
{
    private static readonly WindowGeometry Geometry = new(430, 320, 360, 260);
    private sealed record Page(GuidePage Kind, string Content, string Recipe, long Quantity, int Scroll = 0,
        bool Expanded = false, BossGearView Gear = null, string Material = null, int Group = -1);
    private Page _page = new(GuidePage.Tutorial, "", "", 1);
    private readonly Stack<Page> _history = new();
    private GuideGoals _goals = new();
    private UIButton _back, _targets, _tutorial, _refresh;
    private UIDragBar _titleBar;
    private UIGuideList _list;
    // A detail lookup must not evict the authorized, incrementally checked list.
    private readonly BossGearGuide _gearList = new(), _gearDetail = new();
    private BossGearGuide Gear => _page.Kind == GuidePage.GearItem ? _gearDetail : _gearList;
    private UIButton _gearRole, _gearDrops;
    private UIBrowserSearchField _gearSearch;
    private UIButton _gearPrev, _gearNext;
    private Terraria.GameContent.UI.Elements.UIText _gearPageLabel;
    private bool _gearTyping;
    public override bool SearchBoxFocused => _gearTyping;
    private ulong _refreshAt;
    private int _recipeRevision = -1;
    private BossPreparationCatalog _bossCatalog;
    private int _bossIndex = -1;
    internal IReadOnlyList<GuideRow> Rows => _list?.Rows ?? Array.Empty<GuideRow>();

    public override void OnInitialize()
    {
        InitWindow(Geometry, ModText.Get("GuideTitle", "行动指南"));
        _titleBar = Window.Children.OfType<UIDragBar>().Single();
        _back = Button(ModText.Get("GuideBack", "返回"), Back);
        _targets = Button("", TargetAction);
        _tutorial = Button("", TutorialAction);
        _refresh = Button(ModText.Get("GuideRefresh", "重新检查"), RefreshAction);
        _list = new UIGuideList { Navigate = Follow, TurnPage = GearPage }; Window.Append(_list);
        _gearSearch = new UIBrowserSearchField { Focused = () => _gearTyping, EndInput = () => _gearTyping = false,
            Placeholder = ModText.Get("GearSearch", "名称、拼音或 @模组") };
        _gearSearch.OnLeftClick += (_, _) => _gearTyping = true;
        Window.OnLeftMouseDown += (evt, _) => { if (evt.Target != _gearSearch) _gearTyping = false; };
        _gearRole = Button("", ChooseRole); _gearRole.Dropdown = true; _gearRole.Remove();
        _gearDrops = Button(ModText.Get("GearDrop", "掉落"), () =>
            ChangeGear(_page.Gear with { Drops = !_page.Gear.Drops, ReadyOnly = false, Page = 0 }, true));
        _gearDrops.Remove();
        _gearPrev = Button("‹", () => GearPage(-1)); _gearPrev.Remove();
        _gearNext = Button("›", () => GearPage(1)); _gearNext.Remove();
        _gearPrev.OnRightClick += (_, _) => GearPage(-Gear.PageCount);
        _gearNext.OnRightClick += (_, _) => GearPage(Gear.PageCount);
        _gearPageLabel = new Terraria.GameContent.UI.Elements.UIText("", .68f) { IgnoresMouseInteraction = true, DynamicallyScaleDownToWidth = true };
        RequestLayout();
    }
    private UIButton Button(string label, Action action)
    {
        var button = new UIButton(label, .7f); button.OnLeftClick += (_, _) => action(); Window.Append(button); return button;
    }
    internal void Show(GuidePage kind, int item = 0, string recipe = "", long quantity = 1, bool remember = true, BossGearView gear = null, string material = null, int group = -1)
    {
        if (!remember) _history.Clear();
        if (remember && _list != null)
        {
            if (_history.Count >= BrowserHistory.Capacity)
            {
                var recent = _history.Take(BrowserHistory.Capacity - 1).Reverse().ToArray();
                _history.Clear(); foreach (var entry in recent) _history.Push(entry);
            }
            string content = _page.Kind == GuidePage.BossPrep && _bossIndex >= 0 ? _bossCatalog.Entries[_bossIndex].Id : _page.Content;
            _history.Push(_page with { Content = content, Scroll = _list.Scroll });
        }
        _page = new(kind, item > 0 ? BrowserContent.Name(item, kind == GuidePage.Npc) : "", recipe, Math.Max(1, quantity), Gear: gear, Material: material, Group: group);
        _list.Scroll = 0; Refresh(true);
    }
    private void TargetAction()
    {
        if (_page.Kind == GuidePage.BossGear) ChangeGear(_page.Gear with { Accessories = !_page.Gear.Accessories, Page = 0 }, true);
        else if (_page.Kind == GuidePage.BossPrep) ChooseBoss();
        else Show(GuidePage.Goals);
    }
    private void TutorialAction()
    {
        if (_page.Kind == GuidePage.BossGear) ChangeGear(_page.Gear with { Earlier = !_page.Gear.Earlier, Page = 0 }, true);
        else if (_page.Kind == GuidePage.BossPrep) SelectBoss("");
        else Show(GuidePage.Tutorial);
    }
    private void RefreshAction()
    {
        if (_page.Kind == GuidePage.BossGear) ChangeGear(_page.Gear with { ReadyOnly = !_page.Gear.ReadyOnly, Drops = false, Page = 0 }, _page.Gear.Drops);
        else Refresh(true);
    }
    private void GearPage(int step)
    {
        if (_page.Kind != GuidePage.BossGear || UIChoiceMenu.IsOpen) return;
        int page = BossGearGuide.TurnPage(Gear.PageIndex, Gear.PageCount, step);
        if (page != Gear.PageIndex) ChangeGear(_page.Gear with { Page = page });
    }

    private void ChangeGear(BossGearView view, bool stageChanged = false)
    {
        var previous = _page.Gear;
        _page = _page with { Gear = view }; _list.Scroll = 0;
        if (stageChanged) Refresh(true);
        else
        {
            if (view.Query != previous.Query || view.Role != previous.Role) Gear.ApplyFilter(view, 0);
            Gear.Advance(view);
            UpdateGearRows(0);
        }
    }
    private void ChooseRole()
    {
        var roles = Gear.Roles();
        UIChoiceMenu.Show(Window, _gearRole, roles.Select(BossGearGuide.RoleLabel).ToArray(),
            (index, _) => ChangeGear(_page.Gear with { Role = roles[index], Page = 0 }),
            Array.IndexOf(roles, _page.Gear.Role));
    }
    private void ChooseBoss()
    {
        var entries = _bossCatalog.Entries;
        UIChoiceMenu.Show(Window, _targets, entries.Select(entry => entry.Name).ToArray(),
            (index, _) => SelectBoss(entries[index].Id), _bossIndex);
    }
    private void SelectBoss(string id)
    {
        _page = _page with { Content = id, Expanded = false };
        _list.Scroll = 0;
        Refresh(true);
    }
    private void Back()
    {
        if (_history.Count == 0) { UISystem.Close(); return; }
        _page = _history.Pop(); Refresh(true); _list.Scroll = _page.Scroll;
    }
    internal void Follow(GuideRow row)
    {
        switch (row.Link)
        {
            case GuideLink.Sources: Show(GuidePage.Sources, row.Item, quantity: row.Quantity); break;
            case GuideLink.SourceDetails when _page.Kind == GuidePage.Sources:
            case GuideLink.ReadyIngredients when _page.Kind == GuidePage.Recipe:
                if (!_list.Rows.Contains(row)) break;
                _page = _page with { Expanded = !_page.Expanded };
                if (_page.Kind == GuidePage.Sources) _list.Scroll = 0;
                Refresh(false);
                break;
            case GuideLink.Substitutes:
                if (_list.Rows.Contains(row)) Show(GuidePage.Substitutes, row.Item, quantity: row.Quantity, group: row.Group);
                break;
            case GuideLink.Recipe: Show(GuidePage.Recipe, row.Item, row.Recipe, row.Quantity); break;
            case GuideLink.Tutorial: Show(GuidePage.Tutorial); break;
            case GuideLink.Storage: Show(GuidePage.Storage); break;
            case GuideLink.Network: UISystem.OpenNetworkOverview(); break;
            case GuideLink.Npc: if (row.Npc > 0) Show(GuidePage.Npc, row.Npc); break;
            case GuideLink.Goals: Show(GuidePage.Goals); break;
            case GuideLink.Materials:
            case GuideLink.MaterialChoice:
                if (row.Favorite != null && BrowserContent.Resolve(row.Favorite.Content, out int root, out bool isNpc) && !isNpc)
                    Show(row.Link == GuideLink.Materials ? GuidePage.Materials : GuidePage.MaterialChoice, root, material: row.Material);
                break;
            case GuideLink.ChooseMaterial:
                if (row.Favorite == null || row.Favorite.Content != _page.Content || !_list.Rows.Contains(row)
                    || !BrowserFavorites.ChangeMaterial(row.Favorite, row.Material, row.Recipe))
                {
                    UIStatus.Toast(ModText.Get("RouteSaveFailed", "路线未保存，请刷新或检查收藏设置。"));
                    Refresh(true); break;
                }
                if (_page.Kind == GuidePage.MaterialChoice) Back(); else Refresh(true);
                break;
            case GuideLink.GoalSteps:
                if (row.Favorite != null && _page.Kind == GuidePage.Goals && _list.Rows.Contains(row))
                { _goals.ToggleSteps(row.Favorite); _list.SetRows(_goals.Rows()); }
                break;
            case GuideLink.Alternatives:
                if (_page.Kind == GuidePage.Collection && _list.Rows.Contains(row)) Show(GuidePage.Alternatives, group: row.Group);
                break;
            case GuideLink.ChooseAlternative:
                if (_page.Kind == GuidePage.Alternatives && _page.Group == row.Group && _list.Rows.Contains(row))
                {
                    _goals.ChooseAlternative(row);
                    _list.Scroll = 0;
                    _list.SetRows(GoalRows());
                }
                break;
            case GuideLink.Collection: Show(GuidePage.Collection); break;
            case GuideLink.Collect:
            case GuideLink.StopCollect:
                if (_page.Kind == GuidePage.Collection && _list.Rows.Contains(row)) _goals.Collect(row);
                Refresh(true);
                break;
            case GuideLink.BossGear:
                if (_page.Kind == GuidePage.BossPrep && _bossIndex >= 0)
                    Show(GuidePage.BossGear, gear: new BossGearView(_bossCatalog.Entries[_bossIndex].Id));
                break;
            case GuideLink.GearItem:
                if (_page.Kind == GuidePage.BossGear) Show(GuidePage.GearItem, row.Item, gear: _page.Gear);
                break;
            case GuideLink.GearRecipes:
                if (_page.Kind == GuidePage.GearItem && BrowserContent.Resolve(_page.Content, out int gearType, out _))
                { _page = _page with { Expanded = !_page.Expanded }; UpdateGearRows(gearType); }
                break;
            case GuideLink.BossDetails:
                if (_page.Kind == GuidePage.BossPrep && _bossIndex >= 0)
                {
                    _page = _page with { Content = _bossCatalog.Entries[_bossIndex].Id, Expanded = !_page.Expanded };
                    Refresh(false);
                }
                break;
            case GuideLink.TrackDrop:
                if (_page.Kind != GuidePage.GearItem || !_list.Rows.Contains(row)) break;
                Refresh(false);
                if (_list.Rows.Contains(row) && !BrowserFavorites.TrackDrop(row.Item))
                    UIStatus.Toast(ModText.Get("GearTrackFailed", "未能保存目标，请检查收藏设置。"));
                Refresh(false);
                break;
            case GuideLink.AddBossGoal: BossGearGoals.Add(row); Refresh(false); break;
            case GuideLink.CraftGoal:
                if (!GuideCrafting.Submit(row)) Show(GuidePage.Recipe, row.Item, row.Recipe, GuideCrafting.Missing(row.Item, row.Quantity));
                else Refresh(true);
                break;
        }
    }
    private void Refresh(bool force)
    {
        _refreshAt = Main.GameUpdateCount; _recipeRevision = StorageSystem.Recipes?.Revision ?? -1;
        bool bossPage = _page.Kind == GuidePage.BossPrep;
        bool gearList = _page.Kind == GuidePage.BossGear;
        bool gearDetail = _page.Kind == GuidePage.GearItem;
        SetGearControlsVisible(gearList);
        if (gearList) _page = _page with { Gear = FitGearPage(_page.Gear) };
        int type = !bossPage && BrowserContent.Resolve(_page.Content, out int resolved, out bool npc) && npc == (_page.Kind == GuidePage.Npc) ? resolved : 0;
        List<GuideRow> rows;
        switch (_page.Kind)
        {
            case GuidePage.Goals:
            case GuidePage.Alternatives:
            case GuidePage.Collection:
            case GuidePage.Materials:
            case GuidePage.MaterialChoice:
                _goals.Update(force);
                rows = GoalRows();
                break;
            case GuidePage.Sources: rows = WikiGuidance.SourcePage(type, _page.Quantity, _page.Expanded); break;
            case GuidePage.Npc: rows = WikiGuidance.Npc(type); break;
            case GuidePage.Substitutes: rows = WikiGuidance.Substitutes(_page.Group, type, _page.Quantity); break;
            case GuidePage.Recipe: rows = WikiGuidance.RecipeHelp(type, _page.Recipe, _page.Quantity, _page.Expanded); break;
            case GuidePage.Storage: rows = TerminalGuide.Storage(); break;
            case GuidePage.BossPrep:
                _bossCatalog = BossPreparation.Read();
                _bossIndex = string.IsNullOrEmpty(_page.Content) ? _bossCatalog.NextInOrderIndex : _bossCatalog.IndexOf(_page.Content);
                rows = BossPrepGuide.Rows(_bossCatalog, _bossIndex, _page.Expanded); break;
            case GuidePage.BossGear:
            case GuidePage.GearItem:
                _gearSearch.SetText(_page.Gear.Query);
                Gear.Load(BossPreparation.Read(), _page.Gear, type);
                Gear.Advance(_page.Gear);
                rows = gearList ? Gear.List(_page.Gear) : Gear.Item(type, _page.Expanded); break;
            default: rows = TerminalGuide.Tutorial(); break;
        }
        _list.SetRows(rows, gearList); _back.Enabled = true;
        _titleBar.Title = bossPage ? ModText.Get("BtnBossPrep", "Boss 备战") : ModText.Get("GuideTitle", "行动指南");
        _targets.SetText(bossPage ? ModText.Get("BossPrepChoose", "切换 Boss") : ModText.Get("GuideTargetsShort", "采集清单"), .7f, false);
        _tutorial.SetText(bossPage ? ModText.Get("BossPrepNext", "清单下一位") : ModText.Get("GuideTutorial", "终端入门"), .7f, false);
        _targets.Dropdown = bossPage;
        _targets.Enabled = !bossPage || _bossCatalog.Entries.Count > 0;
        _tutorial.Enabled = !bossPage || _bossCatalog.NextInOrderIndex >= 0;
        _targets.Selected = _page.Kind == GuidePage.Goals; _tutorial.Selected = _page.Kind == GuidePage.Tutorial;
        _refresh.SetText(ModText.Get("GuideRefresh", "重新检查"), .7f, false);
        _refresh.Selected = false; _refresh.Enabled = true;
        if (gearList || gearDetail) _titleBar.Title = ModText.Get("BossGearOpen", "本阶段装备");
        if (gearList) SetGearLabels();
        if (_page.Kind is GuidePage.Materials or GuidePage.MaterialChoice)
            _titleBar.Title = ModText.Get("RouteTitle", "材料路线");
        if (_page.Kind is GuidePage.Alternatives or GuidePage.Substitutes) _titleBar.Title = ModText.Get("CollectionAlternatives", "替代材料");
        if (_page.Kind == GuidePage.Collection) _titleBar.Title = ModText.Get("CollectionTitle", "收集缺料");
    }
    private List<GuideRow> GoalRows() => _page.Kind switch
    {
        GuidePage.Goals => _goals.Rows(),
        GuidePage.Collection => _goals.CollectionRows(),
        GuidePage.Alternatives => _goals.Alternatives(_page.Group),
        _ => MaterialGuide.Rows(_goals.Trees.FirstOrDefault(t => t.Bookmark.Content == _page.Content), _page.Material)
    };

    private void UpdateGearRows(int itemType)
    {
        if (_page.Kind == GuidePage.GearItem) _list.SetRows(Gear.Item(itemType, _page.Expanded));
        else { _list.SetRows(Gear.List(_page.Gear), true); SetGearLabels(); }
    }
    private void SetGearLabels()
    {
        var view = _page.Gear;
        _gearRole.SetText(BossGearGuide.RoleLabel(view.Role), .68f, false);
        _gearRole.Selected = view.Role != null;
        _gearDrops.Selected = view.Drops;
        _targets.SetText(view.Accessories ? ModText.Get("GearAccessories", "饰品") : ModText.Get("GearWeapons", "武器"), .7f, false);
        _tutorial.SetText(view.Earlier ? ModText.Get("GearEarlier", "含早期装备") : ModText.Get("GearCurrent", "仅本阶段"), .7f, false);
        _refresh.SetText(Gear.Available || view.ReadyOnly ? ModText.Get("GearReadyOnly", "只看能做") : ModText.Get("GearNeedsHost", "需合成终端"), .7f, false);
        _refresh.Enabled = Gear.Available || view.ReadyOnly; _refresh.Selected = view.ReadyOnly;
        _gearPrev.Enabled = Gear.PageIndex > 0; _gearNext.Enabled = Gear.PageIndex + 1 < Gear.PageCount;
        if (_gearPageLabel.Text != Gear.PageLabel) _gearPageLabel.SetText(Gear.PageLabel);
    }
    private void SetGearControlsVisible(bool visible)
    {
        bool roleVisible = visible && !_page.Gear.Accessories;
        if (roleVisible != (_gearRole.Parent != null))
        {
            if (roleVisible) Window.Append(_gearRole); else _gearRole.Remove();
            RequestLayout();
        }
        if (visible == (_gearSearch.Parent != null)) return;
        if (!visible) { _gearTyping = false; ImeInput.Blur(); }
        foreach (var element in new UIElement[] { _gearSearch, _gearDrops, _gearPrev, _gearNext, _gearPageLabel })
            if (visible) Window.Append(element); else element.Remove();
        RequestLayout();
    }
    private BossGearView FitGearPage(BossGearView view)
    {
        int size = BossGearGuide.Capacity(Geo.H - GearListTop - 20);
        return size == view.PageSize ? view : view with { PageSize = size, Page = view.Page * view.PageSize / size };
    }
    protected override void UpdateWindow(GameTime time)
    {
        base.UpdateWindow(time);
        if (_page.Kind == GuidePage.BossGear)
        {
            var next = FitGearPage(_page.Gear);
            if (_gearSearch.Text != next.Query) next = next with { Query = _gearSearch.Text, Page = 0 };
            if (next != _page.Gear) ChangeGear(next);
        }
        if (_page.Kind is GuidePage.BossGear or GuidePage.GearItem)
        {
            if (_recipeRevision != (StorageSystem.Recipes?.Revision ?? -1) || Main.GameUpdateCount - _refreshAt >= (Gear.Preparing ? 30u : 300u)) Refresh(false);
            else if (Gear.Advance(_page.Gear))
            {
                BrowserContent.Resolve(_page.Content, out int gearType, out _);
                UpdateGearRows(gearType);
            }
        }
        else if (_page.Kind is GuidePage.Goals or GuidePage.Collection or GuidePage.Alternatives or GuidePage.Materials or GuidePage.MaterialChoice)
        {
            bool updated = _goals.Update();
            if (updated || (_page.Kind is GuidePage.Collection or GuidePage.Alternatives) && Main.GameUpdateCount - _refreshAt >= 30)
            {
                _refreshAt = Main.GameUpdateCount;
                _list.SetRows(GoalRows());
            }
        }
        else if (_recipeRevision != (StorageSystem.Recipes?.Revision ?? -1)
            || Main.GameUpdateCount - _refreshAt >= (_page.Kind is GuidePage.Sources or GuidePage.BossPrep ? 180u : 60u)) Refresh(false);
    }
    public override void OnDeactivate()
    {
        if (_page.Kind is GuidePage.BossPrep or GuidePage.BossGear) UIChoiceMenu.Close();
        if (_gearTyping) { _gearTyping = false; ImeInput.Blur(); }
        base.OnDeactivate();
    }
    private const int GearListTop = 96;
    protected override void ApplyLayout()
    {
        base.ApplyLayout(); if (_list == null) return;
        var buttons = new[] { _back, _targets, _tutorial, _refresh };
        float width = (Geo.W - Pad * 2 - 12) / 4;
        for (int i = 0; i < buttons.Length; i++)
        { buttons[i].Left.Set(Pad + i * (width + 4), 0); buttons[i].Top.Set(34, 0); buttons[i].Width.Set(width, 0); buttons[i].Height.Set(24, 0); }
        bool gearList = _gearSearch?.Parent != null;
        float top = gearList ? GearListTop : 64;
        if (gearList)
        {
            var layout = GearToolbar.Layout((int)Geo.W, (int)Pad, _gearRole.Parent != null);
            _gearSearch.Placeholder = layout.Search.Width < 178 ? ModText.Get("GearSearchShort", "搜索装备")
                : ModText.Get("GearSearch", "名称、拼音或 @模组");
            Place(_gearSearch, layout.Search);
            if (_gearRole.Parent != null) Place(_gearRole, layout.Role);
            Place(_gearDrops, layout.Drops);
            Place(_gearPrev, layout.Previous);
            Place(_gearPageLabel, layout.Counter);
            Place(_gearNext, layout.Next);
        }
        _list.Left.Set(Pad, 0); _list.Top.Set(top, 0); _list.Width.Set(Geo.W - Pad * 2, 0); _list.Height.Set(Geo.H - top - 20, 0);
        Window.Recalculate();
    }
    private static void Place(UIElement element, Rectangle box)
    {
        element.Left.Set(box.X, 0); element.Top.Set(box.Y, 0);
        element.Width.Set(box.Width, 0); element.Height.Set(box.Height, 0);
    }
    protected override void DrawHoverTooltip(SpriteBatch batch)
    {
        if (UIChoiceMenu.IsOpen) return;
        if (_gearTyping) { _gearSearch.DrawCandidates(); return; }
        if (_gearSearch?.Parent != null && _gearSearch.ContainsPoint(Main.MouseScreen))
        {
            Main.hoverItemName = ModText.Get("GearSearch", "名称、拼音或 @模组");
            return;
        }
        if (_gearPrev?.Parent != null && (_gearPrev.ContainsPoint(Main.MouseScreen)
            || _gearNext.ContainsPoint(Main.MouseScreen) || _gearPageLabel.ContainsPoint(Main.MouseScreen)))
        {
            UITooltip.Draw(batch, Gear.PageLabel, ModText.Get("GearPageTip",
                "滚轮翻页，按住 Shift 每次翻 5 页。右键左右箭头直达首页或末页。"));
            return;
        }
        if (_gearDrops?.Parent != null && _gearDrops.ContainsPoint(Main.MouseScreen))
        {
            UITooltip.Draw(batch, ModText.Get("GearDrop", "掉落"),
                ModText.Get("GearDropTip", "同时显示已击败 Boss 的装备和宝藏袋。只看能做时隐藏。"));
            return;
        }
        _list?.ShowHover(Main.MouseScreen);
    }
}

/// <summary>Wrapped action rows in a clipped viewport; scrollbar stops above the resize handle.</summary>
internal sealed class UIGuideList : UIElement
{
    internal IReadOnlyList<GuideRow> Rows { get; private set; } = Array.Empty<GuideRow>();
    internal Action<GuideRow> Navigate;
    internal Action<int> TurnPage;
    private int _wheelRemainder;
    internal int Scroll;
    private readonly List<(GuideRow Row, string[] Lines, int Top, int Height)> _layout = new();
    private readonly List<(Rectangle Bounds, GuideRow Row)> _hits = new();
    private bool _paged;
    private float _width = -1;
    private int _height;
    private readonly Canvas _canvas;
    private static int TextInset(GuideRow row) => row.Link == GuideLink.GearItem ? 34 : row.Item > 0 || row.Npc > 0 || row.Satisfied.HasValue ? 28 : 10;
    internal UIGuideList()
    {
        OverflowHidden = true;
        _canvas = new Canvas(this) { IgnoresMouseInteraction = true };
        _canvas.Width.Set(0, 1); _canvas.Height.Set(0, 1); Append(_canvas);
        OnLeftClick += (evt, _) =>
        {
            if (UIChoiceMenu.IsOpen || !ContainsPoint(evt.MousePosition)) return;
            foreach (var hit in _hits)
                if (hit.Bounds.Contains(evt.MousePosition.ToPoint())) { Navigate?.Invoke(hit.Row); return; }
        };
    }
    internal void SetRows(IReadOnlyList<GuideRow> rows, bool paged = false)
    {
        if (_paged == paged && Rows.SequenceEqual(rows)) return;
        if (_paged != paged) _wheelRemainder = 0;
        _paged = paged;
        Rows = rows; _width = -1; _hits.Clear();
    }

    internal void ShowHover(Vector2 position)
    {
        if (UIChoiceMenu.IsOpen || !ContainsPoint(position)) return;
        var area = GetDimensions().ToRectangle();
        foreach (var entry in _layout)
        {
            var bounds = new Rectangle(area.X + 2, area.Y + entry.Top - Scroll, area.Width - 9, entry.Height);
            if (!bounds.Contains(position.ToPoint())) continue;
            var row = entry.Row;
            if ((row.Heading || row.Link == GuideLink.GearItem || position.X < bounds.X + 27)
                && row.Npc == 0 && WikiGuidance.Loaded(row.Item))
                BrowserHover.Item(ItemKey.Crafted(row.Item));
            else if (row.Link != GuideLink.None || _paged) Main.hoverItemName = row.Text;
            return;
        }
    }
    private void ArrangeRows()
    {
        float width = GetDimensions().Width;
        if (_width == width) return;
        _width = width; _layout.Clear(); _height = 0;
        bool singleLine = _paged && Rows.Any(row => row.Link == GuideLink.GearItem);
        foreach (var row in Rows)
        {
            float available = Math.Max(24, width - 9 - TextInset(row) - (row.Link == GuideLink.None ? 6 : 17));
            if (singleLine)
            {
                if (row.Badge.Length > 0) available -= 68;
                _layout.Add((row, new[] { UITextWrap.Fit(row.Text, .64f, available) }, _height, row.Heading ? 28 : 27));
                _height += row.Heading ? 32 : 28;
                continue;
            }
            var lines = new List<string>();
            foreach (string paragraph in row.Text.Split('\n'))
                lines.AddRange(UITextWrap.Paragraph(paragraph, available, .64f));
            int height = Math.Max(27, lines.Count * 18 + 10);
            _layout.Add((row, lines.ToArray(), _height, height)); _height += height + (row.Heading ? 4 : 1);
        }
    }
    public override void Update(GameTime gameTime)
    {
        base.Update(gameTime); ArrangeRows();
        if (!UIChoiceMenu.IsOpen && ContainsPoint(Main.MouseScreen))
        {
            Main.LocalPlayer.mouseInterface = true;
            int delta = PlayerInput.ScrollWheelDelta;
            if (delta != 0)
            {
                PlayerInput.ScrollWheelDelta = 0;
                PlayerInput.LockVanillaMouseScroll("AE2ForTerraria");
                if (_paged && Rows.Any(row => row.Link == GuideLink.GearItem))
                {
                    bool fast = Main.keyState.IsKeyDown(Keys.LeftShift) || Main.keyState.IsKeyDown(Keys.RightShift);
                    int step = BossGearGuide.WheelPages(delta, fast, ref _wheelRemainder);
                    if (step != 0) TurnPage?.Invoke(step);
                }
                else Scroll -= delta / 120 * 54;
            }
        }
        else _wheelRemainder = 0;
        Scroll = Math.Clamp(Scroll, 0, Math.Max(0, _height - (int)GetDimensions().Height));
    }
    private sealed class Canvas(UIGuideList owner) : UIElement
    {
        protected override void DrawSelf(SpriteBatch batch)
        {
            owner.ArrangeRows(); var area = owner.GetDimensions().ToRectangle(); owner._hits.Clear();
            owner.Scroll = Math.Clamp(owner.Scroll, 0, Math.Max(0, owner._height - area.Height));
            UITheme.Fill(batch, area, UITheme.Panel);
            foreach (var entry in owner._layout)
            {
                int y = area.Y + entry.Top - owner.Scroll;
                if (y >= area.Bottom || y + entry.Height <= area.Top) continue;
                var bounds = new Rectangle(area.X + 2, y, area.Width - 9, entry.Height);
                bool hover = !UIChoiceMenu.IsOpen && owner.ContainsPoint(Main.MouseScreen) && bounds.Contains(Main.MouseScreen.ToPoint());
                if (entry.Row.Heading || entry.Row.Link != GuideLink.None)
                    UITheme.Fill(batch, bounds, hover && entry.Row.Link != GuideLink.None ? UITheme.BtnHot : UITheme.PanelAlt);
                if (entry.Row.Link is GuideLink.CraftGoal or GuideLink.Collect or GuideLink.TrackDrop)
                {
                    UITheme.Fill(batch, bounds, Color.Lerp(hover ? UITheme.BtnHot : UITheme.PanelAlt, UITheme.Ok, hover ? .31f : .14f));
                    UITheme.Fill(batch, new Rectangle(bounds.X, y + 2, 2, bounds.Height - 4), UITheme.Ok);
                }
                if (entry.Row.Heading)
                    UITheme.Fill(batch, new Rectangle(bounds.X, y + 3, 2, bounds.Height - 6), UITheme.Info);
                if (entry.Row.Link == GuideLink.GearItem)
                {
                    var slot = new Rectangle(bounds.X + 4, y + 2, 23, 23);
                    var tint = UITheme.Rarity(ContentSamples.ItemsByType[entry.Row.Item].rare);
                    UITheme.FillRounded(batch, slot, UITheme.Field, 3);
                    UITheme.Outline(batch, slot, hover ? tint : Color.Lerp(UITheme.Field, tint, .45f));
                    UIBrowserDetails.DrawIcon(batch, entry.Row.Item, 0, slot);
                    if (entry.Row.Badge.Length > 0)
                        Utils.DrawBorderString(batch, entry.Row.Badge, new Vector2(bounds.Right - 19, y + 5), UITheme.Ok, .64f, 1);
                }
                else if (entry.Row.Item > 0 || entry.Row.Npc > 0)
                    UIBrowserDetails.DrawIcon(batch, entry.Row.Item, entry.Row.Npc, new Rectangle(bounds.X + 2, y + 2, 23, 23));
                else if (entry.Row.Satisfied.HasValue)
                    UITheme.Fill(batch, new Rectangle(bounds.X + 9, y + 10, 6, 6), entry.Row.Satisfied.Value ? UITheme.Ok : UITheme.Warn);
                if ((entry.Row.Item > 0 || entry.Row.Npc > 0) && entry.Row.Satisfied.HasValue)
                    UITheme.Fill(batch, new Rectangle(bounds.X + 20, y + 20, 5, 5), entry.Row.Satisfied.Value ? UITheme.Ok : UITheme.Warn);
                Color color = entry.Row.Satisfied == false ? UITheme.Warn : entry.Row.Satisfied == true ? UITheme.Ok : entry.Row.Heading ? UITheme.Info : UITheme.Text;
                for (int i = 0; i < entry.Lines.Length; i++)
                    Utils.DrawBorderString(batch, entry.Lines[i], new Vector2(bounds.X + TextInset(entry.Row), y + 5 + i * 18), color, .64f);
                if (entry.Row.Link != GuideLink.None)
                {
                    UITheme.DrawTriangle(batch, bounds.Right - 8, bounds.Center.Y, true, hover ? UITheme.Text : UITheme.Info);
                    owner._hits.Add((Rectangle.Intersect(bounds, area), entry.Row));
                }
            }
            if (owner._height > area.Height)
            {
                int thumb = Math.Max(12, area.Height * area.Height / owner._height);
                int y = area.Y + (area.Height - thumb) * owner.Scroll / Math.Max(1, owner._height - area.Height);
                UITheme.Fill(batch, new Rectangle(area.Right - 4, y, 3, thumb), UITheme.Accent);
            }
        }
    }
}
