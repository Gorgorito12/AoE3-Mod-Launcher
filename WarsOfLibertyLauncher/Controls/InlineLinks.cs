using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The words and the flags of a line that lead somewhere (design 168): a <see cref="Hyperlink"/> around
/// each, which is what Tab, Enter and a screen reader know, looking exactly like the piece alone until the
/// pointer or the keyboard is on it.
/// </summary>
internal static class InlineLinks
{
    /// <summary>The pieces of a line as they are read, with those that lead somewhere out of their link.
    /// Whoever measures, copies or hides the pieces of a line goes through here: a link is not a piece, and
    /// its words would be missed.</summary>
    public static IEnumerable<Inline> Pieces(TextBlock line)
    {
        foreach (var inline in line.Inlines)
        {
            if (inline is Hyperlink link)
                foreach (var inside in link.Inlines) yield return inside;
            else yield return inline;
        }
    }

    /// <summary>Makes one piece of a line lead somewhere.</summary>
    /// <param name="says">What pressing it does, for a screen reader.</param>
    /// <param name="tip">Whether the pointer is told too. Not over a name: a cut line shows the rest of
    /// itself under the pointer (<see cref="RevealText"/>), and this would cover it.</param>
    public static Hyperlink Wrap(TextBlock line, Inline piece, string id, string says, Action open, bool tip = true)
    {
        // The theme colours a link blue, and red under the pointer: what has no ink of its own keeps the line's.
        var link = new Hyperlink { TextDecorations = null, Foreground = line.Foreground, Cursor = Cursors.Hand, Focusable = true };
        link.SetResourceReference(FrameworkContentElement.FocusVisualStyleProperty, "InlineLinkFocus");
        line.Inlines.InsertBefore(piece, link);
        line.Inlines.Remove(piece);
        link.Inlines.Add(piece);
        AutomationProperties.SetName(link, says);
        AutomationProperties.SetAutomationId(link, id);
        if (tip)
        {
            link.ToolTip = TooltipHelper.Wrap(says);
            // A flag says which civilization it is, and now where it leads: one tooltip, not two.
            if (piece is InlineUIContainer { Child: FrameworkElement picture }) picture.ToolTip = null;
        }
        if (piece is Run run)
        {
            void Mark(bool on) => run.TextDecorations = on ? TextDecorations.Underline : null;
            link.MouseEnter += (_, _) => Mark(true);
            link.MouseLeave += (_, _) => Mark(link.IsKeyboardFocused);
            link.IsKeyboardFocusedChanged += (_, _) => Mark(link.IsKeyboardFocused || link.IsMouseOver);
            run.Cursor = Cursors.Hand;
        }
        link.Click += (_, e) =>
        {
            e.Handled = true;
            open();
        };
        return link;
    }
}
