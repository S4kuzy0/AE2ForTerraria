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
                check(weapons.Length is > 0 and <= BossGearGuide.PageSize, "gear view starts with a bounded page of stage-eligible weapons");
                Capture("Boss-gear-weapons");
                void ClickButton(string name)
                {
                    var button = Field<UIButton>(guide, name);
                    button.LeftClick(new UIMouseEvent(button, button.GetDimensions().Center()));
                }
                if (Field<UIButton>(guide, "_gearNext").Enabled)
                {
                    ClickButton("_gearNext");
                    check(guide.Rows.Any(row => row.Link == GuideLink.GearItem) && !guide.Rows.Any(row => row.Link == GuideLink.GearItem && weapons.Contains(row.Item)),
                        "page forward shows different equipment");
                    ClickButton("_gearPrev");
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
