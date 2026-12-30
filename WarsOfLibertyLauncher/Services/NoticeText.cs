using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Serialization;
using WarsOfLibertyLauncher.Localization;

namespace WarsOfLibertyLauncher.Services;

/// <summary>
/// A sentence of a notice, kept as WHAT it says and not as the words: the bell's history outlives the
/// language it was written in. It stored the finished sentence, so a launcher changed to English went on
/// showing every earlier notice in Spanish.
///
/// <para>One of five things: a sentence of the launcher (<see cref="Key"/>, with <see cref="Args"/>), a
/// month (<see cref="Month"/>), several of them on one line (<see cref="Line"/>), words somebody wrote in
/// each language (<see cref="Each"/>), or words that belong to no language of ours (<see cref="Words"/>):
/// a mod's name, a version, an announcement written only in English.</para>
/// </summary>
public sealed class NoticeText
{
    /// <summary>What parts the facts of one line.</summary>
    internal const string Between = " \u00B7 ";

    [JsonPropertyName("key"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Key { get; set; }

    [JsonPropertyName("args"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<NoticeText>? Args { get; set; }

    [JsonPropertyName("line"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<NoticeText>? Line { get; set; }

    /// <summary>"2026-10".</summary>
    [JsonPropertyName("month"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Month { get; set; }

    /// <summary>By language: "en" and "es".</summary>
    [JsonPropertyName("each"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? Each { get; set; }

    [JsonPropertyName("words"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Words { get; set; }

    /// <summary>A sentence of the launcher. An argument that is itself one of its words ("Victory", a
    /// medal's name) goes in as another of these, or it would stay in the old language.</summary>
    public static NoticeText Of(string key, params NoticeText[] args)
        => new() { Key = key, Args = args.Length == 0 ? null : args.ToList() };

    public static NoticeText InOneLine(params NoticeText[] parts)
        => parts.Length == 1 ? parts[0] : new() { Line = parts.ToList() };

    public static NoticeText MonthOf(string month) => new() { Month = month };

    /// <summary>What somebody wrote in English and, perhaps, in Spanish.</summary>
    public static NoticeText InEach(string? english, string? spanish)
        => string.IsNullOrWhiteSpace(spanish)
            ? english
            : new NoticeText { Each = new() { [Strings.LangEn] = english ?? "", [Strings.LangEs] = spanish } };

    public static implicit operator NoticeText(string? words) => new() { Words = words ?? "" };

    public static implicit operator NoticeText(int number) => number.ToString(CultureInfo.InvariantCulture);

    /// <summary>Nothing in it changes with the language.</summary>
    [JsonIgnore]
    public bool IsPlain => Words != null;

    /// <summary>The sentence in the launcher's language, or null when this launcher cannot write it: one
    /// of a newer version, or a file edited by hand. Whoever asks has the words it was saved with.</summary>
    public string? Say() => SayIn(Strings.Language);

    internal string? SayIn(string language)
    {
        if (Words != null) return Words;
        if (Each != null) return Each.GetValueOrDefault(language) ?? Each.GetValueOrDefault(Strings.LangEn);
        if (Month != null) return NameOfMonth(Month, language);
        if (Line != null)
        {
            var parts = Line.Select(p => p?.SayIn(language)).ToList();
            return parts.Contains(null) ? null : string.Join(Between, parts);
        }
        if (Key == null || !Strings.Has(Key)) return null;
        var args = (Args ?? new()).Select(a => a?.SayIn(language)).ToArray();
        if (args.Contains(null)) return null;
        try { return Strings.FormatIn(language, Key, args); }
        catch (FormatException) { return null; }
    }

    /// <summary>"octubre" / "October".</summary>
    internal static string NameOfMonth(string month, string language)
        => DateTime.TryParseExact(month + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first)
            ? first.ToString("MMMM", CultureInfo.GetCultureInfo(language))
            : month;

    public override string ToString() => Say() ?? "";
}
