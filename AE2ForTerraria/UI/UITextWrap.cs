using System;
using System.Collections.Generic;
using Terraria.GameContent;

namespace AE2ForTerraria.UI;

internal static class UITextWrap
{
    internal static IEnumerable<string> Paragraph(string text, float width, float scale)
    {
        if (text.Length == 0) { yield return ""; yield break; }
        var font = FontAssets.MouseText.Value;
        while (font.MeasureString(text).X * scale > width && text.Length > 1)
        {
            int low = 1, high = text.Length - 1;
            while (low < high)
            {
                int middle = (low + high + 1) / 2;
                if (font.MeasureString(text[..middle]).X * scale <= width) low = middle;
                else high = middle - 1;
            }
            int split = low;
            if (char.IsAsciiLetterOrDigit(text[low - 1]) && char.IsAsciiLetterOrDigit(text[low]))
            {
                int space = text.LastIndexOf(' ', low - 1);
                if (space > 0) split = space;
            }
            yield return text[..split].TrimEnd();
            text = text[split..].TrimStart();
        }
        if (text.Length > 0) yield return text;
    }
}
