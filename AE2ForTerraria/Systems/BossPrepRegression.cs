using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using AE2ForTerraria.Progression;
using AE2ForTerraria.UI;
using Microsoft.Xna.Framework;
using Terraria;
using Terraria.ID;
using Terraria.ModLoader;
using Terraria.UI;

namespace AE2ForTerraria.Systems;

internal static class BossPrepRegression
{
    private static T Field<T>(object instance, string field) => (T)instance.GetType()
        .GetField(field, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(instance);

    internal static bool WindowFits(MovableWindowState state)
    {
        var bounds = state.InteractionBounds;
        var topLeft = Vector2.Transform(new Vector2(bounds.Left, bounds.Top), Main.UIScaleMatrix);
        var bottomRight = Vector2.Transform(new Vector2(bounds.Right, bounds.Bottom), Main.UIScaleMatrix);
        return bounds.Width > 0 && bounds.Height > 0 && topLeft.X >= 0 && topLeft.Y >= 0
            && bottomRight.X <= Main.screenWidth && bottomRight.Y <= Main.screenHeight;
    }

    internal static void Run(Action<bool, string> check, Action<UIElement, string> render)
    {
        using var preferences = BrowserPreferences.Isolate(Path.Combine(Main.SavePath, "AE2-Validation", "boss-prep-" + Guid.NewGuid().ToString("N")));
        var oldOverlay = UISystem.OverlayInterface.CurrentState;
        var oldNpcs = Main.npc.Count(npc => npc?.active == true);
        var oldItems = Main.item.Count(item => item?.active == true);
        try
        {
            UISystem.OverlayInterface.SetState(null);
            ModContent.GetInstance<MEGuideCommand>().Action(null, "/meguide boss", new[] { "boss" });
            var guide = (GuideUIState)UISystem.OverlayInterface.CurrentState;
            void Capture(string name)
            {
                check(WindowFits(guide),
                    $"all four window corners fit the rendered {Main.screenWidth}x{Main.screenHeight} viewport for {name}");
                render(guide, name);
            }
            var catalog = BossPreparation.Read();
            int index = catalog.Entries.ToList().FindIndex(entry => entry.SummonItems.Contains(ItemID.SuspiciousLookingEye));
            check(index >= 0, "boss preparation exposes the registered Eye of Cthulhu summon item");
            var toggle = Field<UIButton>(guide, "_targets");
            toggle.LeftClick(new UIMouseEvent(toggle, toggle.GetDimensions().Center()));
            var menu = toggle.Parent.Children.OfType<UIChoiceMenu>().Single();
            var rect = menu.GetDimensions();
            int visible = Math.Max(1, (int)((rect.Height - 8) / 30));
            int scroll = Math.Clamp(index, 0, Math.Max(0, catalog.Entries.Count - visible));
            typeof(UIChoiceMenu).GetField("_scroll", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(menu, scroll);
            menu.LeftClick(new UIMouseEvent(menu, new Vector2(rect.X + 10, rect.Y + 16 + (index - scroll) * 30)));
            guide.Update(new GameTime());
            Capture("Boss-prep-compact");
            var list = Field<UIGuideList>(guide, "_list");

            void ClickRow(GuideRow row)
            {
                render(guide, null);
                var layout = Field<List<(GuideRow Row, string[] Lines, int Top, int Height)>>(list, "_layout");
                list.Scroll = layout.First(slot => slot.Row == row).Top;
                render(guide, null);
                var hits = Field<List<(Rectangle Bounds, GuideRow Row)>>(list, "_hits");
                var bounds = hits.First(hit => hit.Row == row).Bounds;
                list.LeftClick(new UIMouseEvent(list, bounds.Center.ToVector2()));
            }

            string title = guide.Rows[0].Text;
            check(title.Contains(catalog.Entries[index].Name) && guide.Rows.Count(row => row.Link == GuideLink.Sources) == 1
                && !UIChoiceMenu.IsOpen, "selecting one boss shows one summon related item before details are expanded");
            ClickRow(guide.Rows.Single(row => row.Link == GuideLink.BossDetails));
            list.Scroll = 0;
            Capture("Boss-prep-details");
            check(guide.Rows.Any(row => row.Text == ModText.Get("BossPrepHideDetails", "收起召唤详情")),
                "the details button expands the selected boss without leaving its preparation page");
            ClickRow(guide.Rows.First(row => row.Item == ItemID.SuspiciousLookingEye && row.Link == GuideLink.Sources));
            check(guide.Rows.First().Item == ItemID.SuspiciousLookingEye, "clicking a real summon item opens its source page");
            var back = Field<UIButton>(guide, "_back");
            back.LeftClick(new UIMouseEvent(back, back.GetDimensions().Center()));
            check(guide.Rows[0].Text == title && guide.Rows.Any(row => row.Text == ModText.Get("BossPrepHideDetails", "收起召唤详情")),
                "return from a summon source restores the selected boss and expanded details");
            var add = guide.Rows.First(row => row.Item == ItemID.SuspiciousLookingEye && row.Link == GuideLink.AddBossGoal);
            ClickRow(add);
            guide.Follow(add);
            check(BrowserFavorites.Entries.Count == 1 && BrowserFavorites.Entries[0].Recipe == add.Recipe
                && BrowserFavorites.Entries[0].Quantity == 1, "repeated summon tracking retains one stable recipe target");
            ClickRow(guide.Rows.First(row => row.Item == ItemID.SuspiciousLookingEye && row.Link == GuideLink.Goals));
            check(guide.Rows.Any(row => row.Item == ItemID.SuspiciousLookingEye), "tracked summon opens the existing collection goals");
            back.LeftClick(new UIMouseEvent(back, back.GetDimensions().Center()));
            bool menuVisible = Main.gameMenu;
            try
            {
                // Only the synthetic RegressionWorld is active during this synchronous menu render.
                Main.gameMenu = false;
                // The menu test runs in one tick. The world client normally advances this index each frame.
                StorageSystem.Progression.GetTierIndex(Core.ItemKey.Crafted(ItemID.Wood));
                ClickRow(guide.Rows.Single(row => row.Link == GuideLink.BossGear));
                guide.Update(new GameTime());
                var weapons = guide.Rows.Where(row => row.Link == GuideLink.GearItem).Select(row => row.Item).ToArray();
                check(weapons.Length > 0 && weapons.Length <= BossGearGuide.Capacity(list.GetDimensions().Height), "gear view starts with a bounded page of stage-eligible weapons");
                Capture("Boss-gear-weapons");
                void ClickButton(string name)
                {
                    var button = Field<UIButton>(guide, name);
                    button.LeftClick(new UIMouseEvent(button, button.GetDimensions().Center()));
                }
                var firstPage = Field<List<(Rectangle Bounds, GuideRow Row)>>(list, "_hits").ToArray();
                check(firstPage.Length == weapons.Length && firstPage.All(hit => hit.Bounds.Height == 27)
                    && BossGearGuide.Capacity(204) == 6 && BossGearGuide.Capacity(144) == 4,
                    "a compact page shows every equipment slot in full and adapts to shorter windows");
                var drops = Field<UIButton>(guide, "_gearDrops");
                var searchBounds = Field<UIBrowserSearchField>(guide, "_gearSearch").GetDimensions();
                check(!drops.Selected && searchBounds.Width >= 100 && searchBounds.X + searchBounds.Width <= drops.GetDimensions().X,
                    "the optional drop switch starts off beside a readable search field");
                ClickButton("_gearDrops"); guide.Update(new GameTime());
                check(drops.Selected, "the stage drop filter can be enabled from the small toolbar");
                Capture("Boss-gear-drops");
                ClickButton("_gearDrops"); guide.Update(new GameTime());
                check(!drops.Selected && guide.Rows.Where(row => row.Link == GuideLink.GearItem).Select(row => row.Item).SequenceEqual(weapons),
                    "switching drops off restores the previous recipe list");
                Capture("Boss-gear-restored");
                var hover = firstPage[0].Bounds.Center.ToVector2();
                var oldItem = Main.HoverItem;
                string oldName = Main.hoverItemName;
                try
                {
                    list.ShowHover(hover);
                    check(Main.HoverItem.type == weapons[0] && BrowserHover.IsCurrent(Main.HoverItem),
                        "the full equipment row shows the registered native item tooltip");
                    Main.HoverItem = new Item();
                    list.ShowHover(new Vector2(hover.X, list.GetDimensions().Y - 1));
                    check(Main.HoverItem.IsAir, "clipped rows do not claim the pointer");
                    ClickButton("_gearRole");
                    list.ShowHover(hover);
                    check(UIChoiceMenu.IsOpen && Main.HoverItem.IsAir, "the class picker suppresses underlying equipment tooltips");
                    var picker = toggle.Parent.Children.OfType<UIChoiceMenu>().Single();
                    var popup = picker.GetDimensions();
                    picker.LeftClick(new UIMouseEvent(picker, new Vector2(popup.X + 12, popup.Y + 4 + 30 * 2 + 12)));
                    var ranged = guide.Rows.Where(r => r.Link == GuideLink.GearItem).ToList();
                    check(ranged.Count > 0 && ranged.All(r => ContentSamples.ItemsByType[r.Item].CountsAsClass(DamageClass.Ranged)),
                        "ranged filters the eligible stage routes via the native damage class");
                    check(ranged.All(r => !ItemID.Sets.CommonCoin[r.Item]), "the ranged browser page excludes currency");
                    Capture("Boss-gear-ranged");
                    ClickButton("_targets");
                    check(Field<UIButton>(guide, "_gearRole").Parent == null && guide.Rows.Any(r => r.Link == GuideLink.GearItem),
                        "the hidden weapon class does not filter accessories");
                    ClickButton("_targets");
                    check(guide.Rows.Where(r => r.Link == GuideLink.GearItem).SequenceEqual(ranged),
                        "returning to weapons restores the class filter");
                    ClickButton("_gearRole");
                    picker = toggle.Parent.Children.OfType<UIChoiceMenu>().Single();
                    popup = picker.GetDimensions();
                    picker.LeftClick(new UIMouseEvent(picker, new Vector2(popup.X + 12, popup.Y + 12)));
                }
                finally { Main.HoverItem = oldItem; Main.hoverItemName = oldName; UIChoiceMenu.Close(); }

                if (Field<UIButton>(guide, "_gearNext").Enabled)
                {
                    ClickButton("_gearNext");
                    check(guide.Rows.Any(row => row.Link == GuideLink.GearItem) && !guide.Rows.Any(row => row.Link == GuideLink.GearItem && weapons.Contains(row.Item)),
                        "page forward shows different equipment");
                    var secondPage = guide.Rows.Where(row => row.Link == GuideLink.GearItem).ToArray();
                    var originalList = Field<BossGearGuide>(guide, "_gearList");
                    ClickRow(secondPage.First());
                    ClickButton("_back");
                    check(ReferenceEquals(originalList, Field<BossGearGuide>(guide, "_gearList"))
                        && guide.Rows.Where(row => row.Link == GuideLink.GearItem).SequenceEqual(secondPage),
                        "inspecting equipment returns to the same second page");
                    ClickButton("_gearPrev");
                    int savedX = Main.mouseX, savedY = Main.mouseY, savedWheel = Terraria.GameInput.PlayerInput.ScrollWheelDelta;
                    var keys = Main.keyState;
                    try
                    {
                        Main.keyState = default;
                        var bounds = list.GetDimensions().ToRectangle();
                        Main.mouseX = bounds.Center.X; Main.mouseY = bounds.Center.Y;
                        Terraria.GameInput.PlayerInput.ScrollWheelDelta = -120;
                        list.Update(new GameTime());
                        check(originalList.PageIndex == 1 && Terraria.GameInput.PlayerInput.ScrollWheelDelta == 0
                            && guide.Rows.Where(row => row.Link == GuideLink.GearItem).SequenceEqual(secondPage),
                            "the wheel turns exactly one page inside the equipment list");
                        var next = Field<UIButton>(guide, "_gearNext");
                        var previous = Field<UIButton>(guide, "_gearPrev");
                        next.RightClick(new UIMouseEvent(next, next.GetDimensions().ToRectangle().Center.ToVector2()));
                        check(originalList.PageIndex == originalList.PageCount - 1, "right-click next goes to last equipment page");
                        previous.RightClick(new UIMouseEvent(previous, previous.GetDimensions().ToRectangle().Center.ToVector2()));
                        check(originalList.PageIndex == 0, "right-click previous goes to first equipment page");
                        Main.mouseX = 0; Main.mouseY = 0;
                        Terraria.GameInput.PlayerInput.ScrollWheelDelta = -120;
                        list.Update(new GameTime());
                        check(originalList.PageIndex == 0 && Terraria.GameInput.PlayerInput.ScrollWheelDelta == -120,
                            "outside wheel input is untouched");
                    }
                    finally
                    {
                        Main.mouseX = savedX; Main.mouseY = savedY; Main.keyState = keys;
                        Terraria.GameInput.PlayerInput.ScrollWheelDelta = savedWheel;
                    }
                }
                var gearSearch = Field<UIBrowserSearchField>(guide, "_gearSearch");
                gearSearch.SetText("AE2-fixture-no-such-stage-gear"); guide.Update(new GameTime());
                check(!guide.Rows.Any(row => row.Link == GuideLink.GearItem), "gear search filters the full candidate set");
                gearSearch.SetText(""); guide.Update(new GameTime());
                var weapon = guide.Rows.First(row => row.Link == GuideLink.GearItem);
                ClickRow(weapon);
                var recipe = guide.Rows.First(row => row.Link == GuideLink.Recipe);
                check(recipe.Item == weapon.Item && !string.IsNullOrEmpty(recipe.Recipe)
                    && guide.Rows.Any(row => row.Link == GuideLink.Sources && row.Item == weapon.Item),
                    "selected gear links a specific stage-eligible recipe and the item's sources");
                list.Scroll = 0; Capture("Boss-gear-recipes");
                var track = guide.Rows.Single(row => row.Link == GuideLink.AddBossGoal);
                ClickRow(track);
                guide.Follow(track);
                check(BrowserFavorites.Entries.Count == 2 && BrowserFavorites.Entries.Any(e => e.Recipe == recipe.Recipe && e.Quantity == 1),
                    "one equipment goal remembers the selected exact route even after a stale second click");
                ClickRow(guide.Rows.Single(row => row.Link == GuideLink.Goals));
                ClickButton("_back");
                check(guide.Rows.Any(r => r.Link == GuideLink.Goals && r.Item == weapon.Item),
                    "a tracked weapon links to the collection plan and survives back navigation");
                ClickRow(recipe);
                ClickButton("_back");
                check(guide.Rows.Any(row => row.Link == GuideLink.Recipe && row.Recipe == recipe.Recipe),
                    "recipe back returns to the selected equipment");
                ClickButton("_back"); ClickButton("_targets");
                check(guide.Rows.Any(row => row.Link == GuideLink.GearItem)
                    && guide.Rows.Where(row => row.Link == GuideLink.GearItem).All(row => ContentSamples.ItemsByType[row.Item].accessory),
                    "accessory toggle uses registered accessory items from the same stage");
                list.Scroll = 0; Capture("Boss-gear-accessories");
                ClickButton("_back");
                check(guide.Rows[0].Text == title || guide.Rows[0].Text.Contains(catalog.Entries[index].Name),
                    "leaving stage equipment returns to the selected boss");
            }
            finally { Main.gameMenu = menuVisible; }
            string formatted = BossPrepGuide.SpawnText("[c/ff0000:[i/s3:" + ItemID.Wood + "]]");
            check(formatted == $"{Lang.GetItemNameValue(ItemID.Wood)} ×3", "registered summon instructions retain localized item names and stack sizes");
            check(Main.npc.Count(npc => npc?.active == true) == oldNpcs && Main.item.Count(item => item?.active == true) == oldItems,
                "viewing and collecting boss requirements do not spawn NPCs or world items");
        }
        finally { UIChoiceMenu.Close(); UISystem.OverlayInterface.SetState(oldOverlay); }
    }
}
