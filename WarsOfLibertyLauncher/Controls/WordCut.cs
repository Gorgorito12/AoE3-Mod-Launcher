using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WarsOfLibertyLauncher.Localization;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// A text of so many lines, cut at a word. A <c>MaxHeight</c> with an ellipsis does not do it: WPF drops
/// the last line when the next one would not fit, so two lines showed one and four showed three with a hole.
/// </summary>
internal static class WordCut
{
    /// <summary><paramref name="text"/> whole when it fits in <paramref name="lines"/> of this block at its
    /// present width; the block's <c>LineHeight</c> must be set.</summary>
    internal static string ToLines(string text, TextBlock block, int lines)
    {
        var face = new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch);
        double dpi = VisualTreeHelper.GetDpi(block).PixelsPerDip;
        bool Fits(string t) => new FormattedText(t, Strings.Culture, FlowDirection.LeftToRight, face, block.FontSize, Brushes.White, dpi)
            { MaxTextWidth = Math.Max(1, block.ActualWidth), LineHeight = block.LineHeight }.Height < (lines + 0.5) * block.LineHeight;

        if (text.Length == 0 || Fits(text)) return text;
        var ends = Enumerable.Range(1, text.Length - 1).Where(i => text[i] == ' ').ToList();
        int low = 0, high = ends.Count;
        while (low < high)
        {
            int mid = (low + high + 1) / 2;
            if (Fits(text[..ends[mid - 1]] + "…")) low = mid; else high = mid - 1;
        }
        return low == 0 ? text : text[..ends[low - 1]].TrimEnd(' ', ',', '.', '·') + "…";
    }
}
