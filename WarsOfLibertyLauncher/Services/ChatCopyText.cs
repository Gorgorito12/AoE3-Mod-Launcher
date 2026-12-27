using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace WarsOfLibertyLauncher.Services;

/// <summary>What is selected of one chat line. No author: a line of the launcher's own.</summary>
internal readonly record struct ChatPiece(string? Author, string Text);

/// <summary>
/// The words behind a selection in a chat: what is copied, what is translated, and where a word or
/// a character ends. No screen here; pinned by <c>ChatCopyTextTests</c>.
/// </summary>
internal static class ChatCopyText
{
    /// <summary>One message a line. Names go in front only when more than one person wrote them: on
    /// one person's messages they are noise, and without them a conversation cannot be followed.</summary>
    internal static string ForCopy(IReadOnlyList<ChatPiece> pieces)
    {
        var named = pieces.Where(p => p.Author != null).Select(p => p.Author).Distinct(StringComparer.Ordinal).Count() > 1;
        return string.Join(Environment.NewLine, pieces.Select(p => named && p.Author != null ? $"{p.Author}: {p.Text}" : p.Text));
    }

    /// <summary>Only what people wrote: a name or a line of the launcher's would be translated too.</summary>
    internal static string ForTranslation(IReadOnlyList<ChatPiece> pieces)
        => string.Join("\n", pieces.Where(p => p.Author != null).Select(p => p.Text));

    /// <summary>The end of the character that starts at <paramref name="index"/>: an emoji is several
    /// letters of a string, and half of one is not text.</summary>
    internal static int NextCharacter(string text, int index)
        => index >= text.Length ? text.Length : index + StringInfo.GetNextTextElementLength(text.AsSpan(index));

    internal static int PreviousCharacter(string text, int index)
    {
        var at = 0;
        while (at < index && NextCharacter(text, at) is var next && next < index) at = next;
        return at;
    }

    /// <summary>The range grown to whole words. An empty one becomes the word it stands on.</summary>
    internal static (int From, int To) WholeWords(string text, int from, int to)
    {
        if (text.Length == 0) return (0, 0);
        if (from == to)
        {
            // Past the last letter of a word the mouse still means that word.
            var on = from < text.Length && (from == 0 || KindOf(text[from]) != Kind.Space) ? from : from - 1;
            from = on;
            to = on + 1;
        }
        while (from > 0 && KindOf(text[from - 1]) == KindOf(text[from])) from--;
        while (to < text.Length && KindOf(text[to]) == KindOf(text[to - 1])) to++;
        return (from, to);
    }

    private enum Kind { Space, Word, Other }

    private static Kind KindOf(char c)
        => char.IsWhiteSpace(c) ? Kind.Space
            : char.IsLetterOrDigit(c) || c == '_' || CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark ? Kind.Word
            : Kind.Other;
}
