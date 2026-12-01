using System;
using System.Collections.Generic;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Terraria;
using Terraria.GameContent.UI.Elements;
using Terraria.GameInput;
using Terraria.UI;

namespace AE2ForTerraria.UI;

public sealed class UIScrollText : UIElement
{
    private const int TextInset = 10;
    private const int ScrollbarSpace = 24;
    private readonly UIScrollbar _scrollbar = new();
    private readonly List<(string Text, bool Heading)> _lines = new();
    private string[] _paragraphs = Array.Empty<string>();
    private float _width = -1, _scale;
    public float TextScale = .72f;
    public float LineHeight = 19f;
    public Color TextColor = UITheme.TextDim;

    public UIScrollText()
    {
        _scrollbar.Left.Set(-18, 1);
        _scrollbar.Top.Set(4, 0);
        _scrollbar.Width.Set(14, 0);
        _scrollbar.Height.Set(-8, 1);
        Append(_scrollbar);
    }

    public void SetText(string text)
    {
        _paragraphs = (text ?? "").Replace("\r\n", "\n").Split('\n');
        _width = -1;
        _scrollbar.ViewPosition = 0;
    }

    private void ArrangeLines()
    {
        var bounds = GetDimensions();
        float width = Math.Max(1, bounds.Width - TextInset - ScrollbarSpace);
        if (width != _width || _scale != TextScale)
        {
            _width = width;
            _scale = TextScale;
            _lines.Clear();
            foreach (string paragraph in _paragraphs)
            {
                bool heading = paragraph.StartsWith("【") || paragraph.StartsWith("[");
                foreach (var line in UITextWrap.Paragraph(paragraph, width, TextScale))
                    _lines.Add((line, heading));
            }
        }
        float visible = Math.Max(1, bounds.Height - TextInset * 2);
        _scrollbar.SetView(visible, Math.Max(visible, _lines.Count * LineHeight));
    }

    public override void Update(GameTime time)
    {
        ArrangeLines();
        base.Update(time);
        if (!ContainsPoint(Main.MouseScreen)) return;
        int wheel = PlayerInput.ScrollWheelDelta / 120;
        if (wheel == 0) return;
        _scrollbar.ViewPosition -= wheel * LineHeight * 2;
        PlayerInput.ScrollWheelDelta = 0;
        PlayerInput.LockVanillaMouseScroll("AE2ForTerraria");
    }

    protected override void DrawSelf(SpriteBatch batch)
    {
        ArrangeLines();
        var bounds = GetDimensions().ToRectangle();
        UITheme.FillRounded(batch, bounds, UITheme.Panel, 4);
        UITheme.Outline(batch, bounds, UITheme.Border);
        float firstY = bounds.Y + TextInset - _scrollbar.ViewPosition;
        int firstLine = Math.Max(0, (int)Math.Ceiling(_scrollbar.ViewPosition / LineHeight));
        for (int i = firstLine; i < _lines.Count; i++)
        {
            float y = firstY + i * LineHeight;
            if (y + LineHeight > bounds.Bottom - TextInset + 1) break;
            var line = _lines[i];
            if (line.Heading)
                UITheme.Fill(batch, new Rectangle(bounds.X + 4, (int)y + 3, 2, 12), UITheme.Info);
            Utils.DrawBorderString(batch, line.Text, new Vector2(bounds.X + TextInset, y),
                line.Heading ? UITheme.Info : TextColor, TextScale);
        }
    }
}
