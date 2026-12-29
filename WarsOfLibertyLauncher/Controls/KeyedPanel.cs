using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using WarsOfLibertyLauncher.Localization;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>One thing of a panel: everything it says, as text, and how it is drawn.</summary>
internal readonly record struct Piece(string Key, Func<FrameworkElement> Build);

/// <summary>
/// Panels drawn by key: a list that is read again every few seconds keeps the elements whose text is
/// the same, so they keep the pointer, the focus, a half-written word and their place under a click.
/// Used by the Friends window and by the rooms list. Whoever draws a panel this way owns all of it:
/// anything else found in it is taken out.
/// </summary>
internal sealed class KeyedPanel
{
    private readonly Dictionary<Panel, List<(string Key, FrameworkElement Element)>> _drawn = new();

    /// <summary>Put a panel as the pieces say.</summary>
    internal void Redraw(Panel panel, IEnumerable<Piece> pieces)
    {
        // Read first: a piece being built may take a field out of the one it replaces.
        var focused = Keyboard.FocusedElement is FrameworkElement f && panel.IsAncestorOf(f) ? f : null;
        var was = _drawn.GetValueOrDefault(panel) ?? new();
        var spare = was.ToLookup(d => d.Key, d => d.Element).ToDictionary(g => g.Key, g => new Queue<FrameworkElement>(g));
        var now = pieces.Select(p => (p.Key, Element: spare.TryGetValue(p.Key, out var same) && same.Count > 0 ? same.Dequeue() : p.Build())).ToList();
        _drawn[panel] = now;
        var keep = now.Select(d => d.Element).ToHashSet<UIElement>();
        foreach (var gone in panel.Children.OfType<UIElement>().Where(c => !keep.Contains(c)).ToList()) panel.Children.Remove(gone);
        for (var i = 0; i < now.Count; i++)
        {
            if (i < panel.Children.Count && ReferenceEquals(panel.Children[i], now[i].Element)) continue;
            panel.Children.Remove(now[i].Element);
            panel.Children.Insert(i, now[i].Element);
        }
        // A piece drawn again under the keyboard gives the focus to the one in its place, and so does a
        // field that was moved into it. One that was taken out still says it has the focus: WPF looks later.
        if (focused == null || (panel.IsAncestorOf(focused) && focused.IsKeyboardFocused)) return;
        panel.UpdateLayout();
        if (panel.IsAncestorOf(focused)) focused.Focus();
        else if (AutomationProperties.GetAutomationId(focused) is { Length: > 0 } id) FindById(panel, id)?.Focus();
    }

    /// <summary>Empty a panel and forget what it held, so the next drawing starts over.</summary>
    internal void Forget(Panel panel)
    {
        _drawn.Remove(panel);
        panel.Children.Clear();
    }

    internal static FrameworkElement? FindById(DependencyObject under, string id)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(under).OfType<FrameworkElement>())
        {
            if (AutomationProperties.GetAutomationId(child) == id) return child;
            if (FindById(child, id) is { } found) return found;
        }
        return null;
    }

    /// <summary>What a piece's key is made of: whatever it shows, in the language it is shown in.</summary>
    internal static string KeyOf(params object?[] parts) => Strings.Culture.Name + "|" + string.Join("|", parts);
}
