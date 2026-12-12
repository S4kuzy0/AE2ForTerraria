using System;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.UI;

namespace AE2ForTerraria.UI;

/// <summary>Transient, scrollable choice list. Opening a second list closes the first one.</summary>
internal sealed class UIChoiceMenu : UIElement
{
    private static UIChoiceMenu _active;
    public static bool IsOpen => _active?.Parent != null;
    private string[] _choices;
    private UIElement _anchor, _host;
    private int _scroll, _selectedIndex = -1;
    private bool _wasDown;
    private Rectangle _anchorBounds, _hostBounds;
    public static void Close()
    {
        var menu = _active; _active = null;
        if (menu == null) return;
        UIElement ancestor = menu.Parent;
        while (ancestor != null && ancestor is not MovableWindowState) ancestor = ancestor.Parent;
        if (ancestor is MovableWindowState owner) owner.AfterChildUpdate(menu.Remove);
        else menu.Remove();
    }
    public static void Show(UIElement host, UIElement anchor, string[] choices, Action<int, string> choose, int selectedIndex = -1)
    {
        // The trigger belongs to its own popup. Toggle on click (release), never dismiss it on press.
        if (IsOpen && _active._anchor == anchor && _active._host == host) { Close(); return; }
        Close();
        if (choices == null || choices.Length == 0) return;
        var menu = new UIChoiceMenu { _choices = choices, _anchor = anchor, _host = host, _wasDown = Main.mouseLeft, _selectedIndex = selectedIndex };
        menu.OnLeftClick += (e, _) =>
        {
            float y = e.MousePosition.Y - menu.GetDimensions().Y - 4;
            int visible = menu.VisibleCount;
            if (y < 0 || y >= visible * 30 || !menu.ContainsPoint(e.MousePosition)) return;
            int index = menu._scroll + (int)(y / 30);
            if (index >= 0 && index < choices.Length) { Close(); choose(index, choices[index]); }
        };
        _active = menu; host.Append(menu); menu.Position();
        if (selectedIndex >= menu.VisibleCount) menu._scroll = Math.Min(selectedIndex - menu.VisibleCount + 1,
            Math.Max(0, choices.Length - menu.VisibleCount));
    }
    private int VisibleCount => Math.Max(1, (int)((GetDimensions().Height - 8) / 30));
    private void Position()
    {
        _anchorBounds = _anchor.GetDimensions().ToRectangle(); _hostBounds = _host.GetDimensions().ToRectangle();
        var content = _host.GetInnerDimensions(); var anchor = _anchor.GetDimensions();
        float w = Math.Min(270, content.Width - 32);
        float below = anchor.Y + anchor.Height - content.Y + 3;
        float available = Math.Max(0, content.Height - below - 16);
        float height = Math.Min(_choices.Length * 30 + 8, Math.Max(38, available));
        float y = below;
        if (available < 68 && anchor.Y - content.Y > available)
        {
            height = Math.Min(_choices.Length * 30 + 8, Math.Max(38, anchor.Y - content.Y - 19));
            y = anchor.Y - content.Y - height - 3;
        }
        Left.Set(Math.Clamp(anchor.X - content.X, 16, Math.Max(16, content.Width - w - 16)), 0);
        Top.Set(Math.Max(0, y), 0); Width.Set(w, 0); Height.Set(height, 0);
        Recalculate();
        _scroll = Math.Clamp(_scroll, 0, Math.Max(0, _choices.Length - VisibleCount));
    }
    public override void Update(GameTime time)
    {
        base.Update(time);
        if (_anchor.Parent == null || Parent != _host) { Close(); return; }
        if (_anchorBounds != _anchor.GetDimensions().ToRectangle() || _hostBounds != _host.GetDimensions().ToRectangle()) Position();
        if (Main.mouseLeft && !_wasDown && !ContainsPoint(Main.MouseScreen) && !_anchor.ContainsPoint(Main.MouseScreen)) { Close(); return; }
        _wasDown = Main.mouseLeft;
        if (!ContainsPoint(Main.MouseScreen)) return;
        int visible = VisibleCount;
        int delta = Terraria.GameInput.PlayerInput.ScrollWheelDelta / 120;
        _scroll = Math.Clamp(_scroll - delta * 3, 0, Math.Max(0, _choices.Length - visible));
        Terraria.GameInput.PlayerInput.ScrollWheelDelta = 0;
        if (Main.LocalPlayer != null) Main.LocalPlayer.mouseInterface = true;
    }
    protected override void DrawSelf(SpriteBatch batch)
    {
        var d = GetDimensions(); UITheme.Fill(batch, d.ToRectangle(), UITheme.Panel); UITheme.Outline(batch, d.ToRectangle(), UITheme.BorderHot);
        int visible = VisibleCount;
        for (int i = _scroll; i < Math.Min(_choices.Length, _scroll + visible); i++)
        {
            var rect = new Rectangle((int)d.X + 4, (int)d.Y + 4 + (i - _scroll) * 30, (int)d.Width - 8, 29);
            if (i == _selectedIndex) UITheme.Fill(batch, rect, UITheme.Accent);
            else if (rect.Contains(Main.MouseScreen.ToPoint())) UITheme.Fill(batch, rect, UITheme.BtnHot);
            string label = UITextWrap.Fit(_choices[i], .75f, rect.Width - 12);
            if (label != _choices[i] && rect.Contains(Main.MouseScreen.ToPoint())) Main.hoverItemName = _choices[i];
            Utils.DrawBorderString(batch, label, new Vector2(rect.X + 6, rect.Y + 7), UITheme.Text, .75f);
        }
        if (_choices.Length > visible) UITheme.DrawTriangleDown(batch, (int)d.X + (int)d.Width - 14, (int)d.Y + (int)d.Height - 12, UITheme.Muted);
    }
}
