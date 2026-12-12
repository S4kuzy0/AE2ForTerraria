using System;
using System.Collections.Generic;
using Terraria.GameContent;

namespace AE2ForTerraria.UI;

internal static class UITextWrap
{
    internal static string Fit(string text, float scale, float width)
    {
        static float Measure(string value, float scale) => FontAssets.MouseText.Value.MeasureString(value).X * scale;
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
            if (char.IsHighSurrogate(text[split - 1]) && char.IsLowSurrogate(text[split]))
                split = split == 1 ? 2 : split - 1;
            yield return text[..split].TrimEnd();
            text = text[split..].TrimStart();
        }
        if (text.Length > 0) yield return text;
    }
}
