using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Services;

/// <summary>
/// The notices saved before <see cref="NoticeText"/> existed are finished sentences. The launcher wrote
/// them, so it can tell which one each is, by comparing it with what it says in each language, and from
/// then on they follow the language like the new ones.
///
/// <para>The title and the text are read together or not at all, and one that could be read in two ways
/// is left as it was: half a notice in each language is worse than all of it in the old one. An
/// announcement is never read: its words are its author's.</para>
/// </summary>
internal static class SavedNotices
{
    private static readonly string[] Languages = { Strings.LangEn, Strings.LangEs };

    /// <summary>The titles and texts each kind has been saved with.</summary>
    private static readonly Dictionary<NotificationKind, (string Title, string[] Bodies)[]> Sentences = new()
    {
        [NotificationKind.UpdateAvailable] = new[] { ("NotifUpdateAvailableTitle", new[] { "NotifUpdateAvailableBody" }) },
        [NotificationKind.UpdateFinished] = new[] { ("NotifUpdateFinishedTitle", new[] { "NotifUpdateFinishedBody" }) },
        [NotificationKind.Installed] = new[]
        {
            ("NotifInstalledTitle", new[] { "NotifInstalledBody" }), ("NotifCopyInstalledTitle", new[] { "NotifCopyInstalledBody" }),
            ("NotifVersionInstalledTitle", new[] { "NotifVersionInstalledBody" }), ("NotifRepairFinishedTitle", new[] { "NotifRepairFinishedBody" }),
        },
        [NotificationKind.NewTranslation] = new[] { ("NotifNewTranslationTitle", new[] { "NotifNewTranslationVersionBody", "NotifNewTranslationBody" }) },
        [NotificationKind.LauncherUpdate] = new[] { ("NotifLauncherUpdateTitle", new[] { "NotifLauncherUpdateBody" }) },
        [NotificationKind.Connectivity] = new[] { ("NotifOfflineTitle", new[] { "NotifOfflineBody" }), ("NotifOnlineTitle", new[] { "NotifOnlineBody" }) },
        [NotificationKind.NewMod] = new[] { ("NotifNewModTitle", new[] { "NotifNewModBody" }) },
        [NotificationKind.ModPatchPublished] = new[] { ("NotifModPatchTitle", new[] { "NotifModPatchBody" }) },
        [NotificationKind.MatchRated] = new[]
        {
            ("NotifMatchRatedTitle", new[] { "NotifMatchRatedBodyDelta", "NotifMatchRatedBody", "NotifMatchRatedBodyPlain", "NotifMatchVoidedCrashBody", "NotifMatchSeasonClosedBody" }),
        },
    };

    /// <summary>What a saved notice says, or null when it cannot be told for certain.</summary>
    internal static (NoticeText Title, NoticeText Body)? Read(NotificationItem item)
    {
        foreach (var language in Languages)
        {
            var read = item.Kind switch
            {
                NotificationKind.RatingRefund => Refund(item, language),
                NotificationKind.MonthlyHighlights => Highlights(item, language),
                NotificationKind.AchievementUnlocked => Medals(item, language),
                _ => Plain(item, language),
            };
            if (read != null) return read;
        }
        return null;
    }

    private static (NoticeText, NoticeText)? Plain(NotificationItem item, string language)
    {
        if (!Sentences.TryGetValue(item.Kind, out var known)) return null;
        foreach (var (title, bodies) in known)
        {
            if (item.Title != Strings.GetIn(language, title)) continue;
            foreach (var body in bodies)
                if (Match(item.Body, body, language) is { } said) return (NoticeText.Of(title), said);
        }
        return null;
    }

    private static (NoticeText, NoticeText)? Refund(NotificationItem item, string language)
    {
        foreach (var mode in new[] { "MpModeTeams", "MpModeOneVsOne" })
        {
            var title = NoticeText.InOneLine(NoticeText.Of("NotifRefundTitle"), NoticeText.Of(mode));
            if (item.Title != title.SayIn(language)) continue;
            foreach (var body in new[] { "MpRefundBodyOne", "MpRefundBody" })
                if (Match(item.Body, body, language) is { } said) return (title, said);
        }
        return null;
    }

    private static (NoticeText, NoticeText)? Highlights(NotificationItem item, string language)
    {
        if (string.IsNullOrEmpty(item.TargetId)) return null;
        var title = NoticeText.Of("NotifHighlightsTitle", NoticeText.MonthOf(item.TargetId));
        if (item.Title != title.SayIn(language)) return null;
        if (Match(item.Body, "NotifHighlightsCount", language) is { } count) return (title, count);

        var facts = new List<NoticeText>();
        foreach (var part in item.Body.Split(NoticeText.Between))
        {
            var fact = new[] { "NotifHighlightsClimb", "NotifHighlightsMatches", "NotifHighlightsStreak" }
                .Select(key => Match(part, key, language)).FirstOrDefault(said => said != null);
            if (fact == null) return null;
            facts.Add(fact);
        }
        return (title, NoticeText.InOneLine(facts.ToArray()));
    }

    /// <summary>"Iron Streak · Wars of Liberty", "Promotion · Fortress Age · Wars of Liberty" or
    /// "3 new medals in Wars of Liberty".</summary>
    private static (NoticeText, NoticeText)? Medals(NotificationItem item, string language)
    {
        if (item.Title != Strings.GetIn(language, "NotifAchievementTitle")) return null;
        var title = NoticeText.Of("NotifAchievementTitle");
        if (Match(item.Body, "NotifAchievementsGeneralBody", language) is { } general) return (title, general);
        if (Match(item.Body, "NotifAchievementsBody", language) is { } several) return (title, several);

        var parts = item.Body.Split(NoticeText.Between);
        if (parts.Length is not (2 or 3) || Strings.KeyOf("Achv_", parts[0], language) is not { } name) return null;
        var medal = NoticeText.Of(name);
        if (parts.Length == 3)
        {
            var age = Enum.GetValues<RankAge>().Select(RankAges.NameKey).FirstOrDefault(key => Strings.GetIn(language, key) == parts[1]);
            if (age == null) return null;
            medal = NoticeText.InOneLine(medal, NoticeText.Of(age));
        }
        NoticeText list = parts[^1] == Strings.GetIn(language, "AchvGeneralName") ? NoticeText.Of("AchvGeneralName") : parts[^1];
        return (title, NoticeText.Of("NotifAchievementBody", medal, list));
    }

    /// <summary>
    /// The sentence with what it was filled in with, when <paramref name="said"/> is that sentence.
    /// Tried twice, each blank taking as much as it can and then as little: where the two differ, a name
    /// holds words of the sentence, and which is which cannot be told.
    /// </summary>
    private static NoticeText? Match(string said, string key, string language)
    {
        var most = Fill(said, key, language, "(.+)");
        if (most == null) return null;
        var least = Fill(said, key, language, "(.+?)");
        // "{0} {1}": which space parts them changes nothing in a language that also has them together.
        return Languages.All(l => most.SayIn(l) == least?.SayIn(l)) ? most : null;
    }

    private static NoticeText? Fill(string said, string key, string language, string blank)
    {
        var order = new List<int>();
        var pattern = Regex.Replace(Regex.Escape(Strings.GetIn(language, key)), @"\\\{(\d)}", hole =>
        {
            order.Add(hole.Groups[1].Value[0] - '0');
            return blank;
        });
        var match = Regex.Match(said, "^" + pattern + "$", RegexOptions.Singleline | RegexOptions.CultureInvariant);
        if (!match.Success) return null;

        var args = new NoticeText[order.Count];
        for (var i = 0; i < order.Count; i++)
        {
            var words = match.Groups[i + 1].Value;
            args[order[i]] = words;
            // The verdict of a match is a word of ours inside the sentence.
            if (order[i] != 0 || key is not ("NotifMatchRatedBody" or "NotifMatchRatedBodyDelta")) continue;
            var verdict = new[] { "MpResultWin", "MpResultLoss" }.FirstOrDefault(v => Strings.GetIn(language, v) == words);
            if (verdict == null) return null;
            args[0] = NoticeText.Of(verdict);
        }
        return NoticeText.Of(key, args);
    }
}
