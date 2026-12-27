using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// A chat line whose text can be selected and copied, with a right-click menu: copy, copy the whole
/// message, translate. Shared by the room chat, the global chat and the match window.
///
/// <para>What is selected can cover several lines: that is <see cref="ChatSelection"/>'s, one for
/// each chat, and the menu is about all of it.</para>
///
/// <para>A read-only <see cref="TextBox"/>, because a TextBlock cannot be selected. It looks like the
/// TextBlock it replaces: no box, no tab stop, and the wheel still scrolls the chat around it.</para>
/// </summary>
internal static class ChatText
{
    /// <param name="lineHeight">The row's line height; null for the font's own.</param>
    /// <param name="translate">False for the launcher's own lines, already in the player's language.</param>
    /// <param name="author">Who wrote it, as copied beside other people's; null for the launcher's own.</param>
    /// <param name="key">What finds this message again in a chat that draws all its rows anew.</param>
    internal static TextBox Build(string body, double? lineHeight, bool translate, string? author = null, string? key = null)
    {
        var box = new TextBox
        {
            Text = body,
            IsReadOnly = true,
            IsUndoEnabled = false,
            IsTabStop = false,
            TextWrapping = TextWrapping.Wrap,
            AcceptsReturn = true,
            Cursor = Cursors.IBeam,
            // The text view insets its lines by 2 px a side; the chat's own columns must not move.
            Margin = new Thickness(-2, 0, -2, 0),
        };
        box.SetValue(LineProperty, new Line(author, key));
        box.SetResourceReference(FrameworkElement.StyleProperty, "DialogBareText");
        if (lineHeight is { } height)
        {
            TextBlock.SetLineHeight(box, height);
            TextBlock.SetLineStackingStrategy(box, LineStackingStrategy.BlockLineHeight);
        }
        box.ContextMenu = BuildMenu(box, translate);
        return box;
    }

    private sealed record Line(string? Author, string? Key);

    private static readonly DependencyProperty LineProperty =
        DependencyProperty.RegisterAttached("Line", typeof(Line), typeof(ChatText));

    internal static bool IsLine(TextBox box) => box.GetValue(LineProperty) is Line;

    internal static string? AuthorOf(TextBox box) => (box.GetValue(LineProperty) as Line)?.Author;

    internal static string? KeyOf(TextBox box) => (box.GetValue(LineProperty) as Line)?.Key;

    /// <summary>The items are made when it opens: a chat keeps hundreds of rows and few are ever
    /// right-clicked. The menu itself must exist, or the text box shows Windows' own.</summary>
    private static ContextMenu BuildMenu(TextBox box, bool translate)
    {
        var menu = new ContextMenu();
        menu.SetResourceReference(FrameworkElement.StyleProperty, "LibraryMenu");
        menu.Opened += (_, _) => FillMenu(menu, box, translate);
        return menu;
    }

    internal static void FillMenu(ContextMenu menu, TextBox box, bool translate)
    {
        menu.Items.Clear();
        var chat = ChatSelection.Of(box);
        var selected = chat?.CopyText ?? box.SelectedText;
        menu.Items.Add(Item("ChatCopy", selected.Length > 0, () => Copy(selected)));
        menu.Items.Add(Item("ChatCopyMessage", true, () => Copy(box.Text)));
        if (!translate) return;
        var words = selected.Length == 0 ? box.Text : chat?.TranslationText ?? selected;
        var url = ChatTranslate.UrlFor(words, Strings.Language);
        menu.Items.Add(Item("ChatTranslate", url != null, () => SafeUrl.TryOpen(url)));
    }

    private static MenuItem Item(string key, bool enabled, Action click)
    {
        var item = new MenuItem { Header = Strings.Get(key), IsEnabled = enabled };
        if (!enabled) item.Opacity = 0.45;
        item.SetResourceReference(FrameworkElement.StyleProperty, "LibraryMenuItem");
        item.Click += (_, _) => click();
        return item;
    }

    internal static void Copy(string text)
    {
        if (HarnessMode.Block("copy a chat message")) return;
        // Another program can hold the clipboard; there is nothing to do about it here.
        try { Clipboard.SetText(text); }
        catch (Exception ex) { DiagnosticLog.Write($"ChatText.Copy: {ex.Message}"); }
    }
}
