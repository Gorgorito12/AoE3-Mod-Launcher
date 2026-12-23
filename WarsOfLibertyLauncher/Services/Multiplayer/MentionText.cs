using System;
using System.Collections.Generic;
using System.Linq;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>Somebody a chat line can name.</summary>
internal sealed record MentionCandidate(string UserId, string Login, string? AvatarUrl = null, bool Online = true);

/// <summary>
/// The rules of "@name" in the global chat, with no window: what is being typed after the @, whom to
/// offer, and whom a finished line names.
///
/// <para><see cref="Names"/> is the server's rule word for word (<c>src/global/mentions.ts</c>): the
/// launcher sends the ids and the server keeps only those whose name really is in the text, so a rule
/// that differed here would send mentions the server throws away.</para>
/// </summary>
internal static class MentionText
{
    internal const int MaxMentions = 5;
    internal const int MaxOffered = 5;

    /// <summary>Discord's own limit for a username.</summary>
    private const int MaxQuery = 32;

    private static bool IsWord(char c) => char.IsLetterOrDigit(c) || c == '_';

    /// <summary>The "@…" the caret is at the end of: where its @ is and what follows it, or null.</summary>
    internal static (int Start, string Query)? Typing(string? text, int caret)
    {
        if (string.IsNullOrEmpty(text) || caret <= 0 || caret > text.Length) return null;
        for (var i = caret - 1; i >= 0 && caret - i <= MaxQuery + 1; i--)
        {
            var c = text[i];
            if (c == '@')
                return i > 0 && IsWord(text[i - 1]) ? null : (i, text[(i + 1)..caret]);
            if (!IsWord(c) && c != '.' && c != '-') return null;
        }
        return null;
    }

    /// <summary>Whom to offer: names that start with what was typed, then names that hold it, each
    /// group with the people connected first. Never the player himself.</summary>
    internal static IReadOnlyList<MentionCandidate> Offer(string query, IEnumerable<MentionCandidate> people, string? me)
    {
        var known = new HashSet<string>(StringComparer.Ordinal);
        return people
            .Where(p => !string.IsNullOrEmpty(p.UserId) && !string.IsNullOrEmpty(p.Login) && p.UserId != me && known.Add(p.UserId))
            .Select(p => (Person: p, At: p.Login.IndexOf(query, StringComparison.OrdinalIgnoreCase)))
            .Where(x => x.At >= 0)
            .OrderBy(x => x.At == 0 ? 0 : 1)
            .ThenBy(x => x.Person.Online ? 0 : 1)
            .ThenBy(x => x.Person.Login, StringComparer.OrdinalIgnoreCase)
            .Take(MaxOffered)
            .Select(x => x.Person)
            .ToList();
    }

    /// <summary>The text with the name put in place of what was being typed, and where the caret goes.</summary>
    internal static (string Text, int Caret) Complete(string text, int caret, string login)
    {
        if (Typing(text, caret) is not { } typing) return (text, caret);
        var rest = text[caret..];
        var name = "@" + login + (rest.StartsWith(' ') ? "" : " ");
        var next = text[..typing.Start] + name + rest;
        return (next, typing.Start + login.Length + 2);
    }

    /// <summary>Whether the text holds "@login" as a whole name: "@kai" is not in "@kaiser".</summary>
    internal static bool Names(string body, string login)
    {
        if (string.IsNullOrEmpty(login) || string.IsNullOrEmpty(body)) return false;
        var needle = "@" + login;
        for (var at = body.IndexOf(needle, StringComparison.OrdinalIgnoreCase); at >= 0;
             at = body.IndexOf(needle, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            var end = at + needle.Length;
            var before = at > 0 && IsWord(body[at - 1]);
            var after = end < body.Length && IsWord(body[end]);
            // Discord names hold dots, so a dot ends the name only when nothing follows it.
            var dotted = end + 1 < body.Length && body[end] == '.' && IsWord(body[end + 1]);
            if (!before && !after && !dotted) return true;
        }
        return false;
    }

    /// <summary>The ids a finished line names, up to the server's limit.</summary>
    internal static IReadOnlyList<string> Mentioned(string body, IEnumerable<MentionCandidate> people)
        => body.Contains('@')
            ? people.Where(p => !string.IsNullOrEmpty(p.UserId) && Names(body, p.Login))
                .Select(p => p.UserId).Distinct(StringComparer.Ordinal).Take(MaxMentions).ToList()
            : Array.Empty<string>();
}
