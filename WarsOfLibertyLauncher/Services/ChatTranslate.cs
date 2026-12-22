using System;
using System.Globalization;

namespace WarsOfLibertyLauncher.Services;

/// <summary>
/// The Google Translate page for a chat message. The browser opens it because the player asked:
/// the launcher has no translator of its own, and sends nothing by itself. Pure, pinned by
/// <c>ChatTranslateTests</c>.
/// </summary>
public static class ChatTranslate
{
    /// <summary>The longest address handed to the shell, which refuses some past 2,083.</summary>
    public const int MaxUrlLength = 2000;

    /// <summary>The page translating <paramref name="text"/> into <paramref name="language"/>, or
    /// null for a message with nothing in it. A message too long for one address is cut at a whole
    /// character.</summary>
    public static string? UrlFor(string? text, string language)
    {
        var message = (text ?? "").Trim();
        if (message.Length == 0) return null;
        var url = $"https://translate.google.com/?sl=auto&tl={Uri.EscapeDataString(language)}&op=translate&text=";
        var room = MaxUrlLength - url.Length;
        var escaped = new System.Text.StringBuilder();
        var letters = StringInfo.GetTextElementEnumerator(message);
        while (letters.MoveNext())
        {
            var next = Uri.EscapeDataString(letters.GetTextElement());
            if (escaped.Length + next.Length > room) break;
            escaped.Append(next);
        }
        return url + escaped;
    }
}
