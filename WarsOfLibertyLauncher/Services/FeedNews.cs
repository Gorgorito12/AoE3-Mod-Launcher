using System;
using System.Collections.Generic;
using System.Linq;

namespace WarsOfLibertyLauncher.Services;

/// <summary>
/// What of the central feed is news for THIS launcher. No I/O and no window, so each rule is pinned by a
/// test (<c>FeedNewsTests</c>).
/// </summary>
public static class FeedNews
{
    /// <param name="Desktop">Said on the desktop too. Only the newest: several at once each opened a
    /// notice of their own on top of the last, with its own sound.</param>
    public sealed record Ring(NotificationFeedAnnouncement Item, bool Desktop);

    /// <summary>
    /// The announcements to ring now, oldest first, so that the newest ends on top of the bell.
    /// </summary>
    /// <param name="published">As the feed gives them: newest first.</param>
    /// <param name="running">This launcher's version.</param>
    public static List<Ring> Announcements(
        IReadOnlyList<NotificationFeedAnnouncement>? published, ICollection<string> alreadySaid, string running)
    {
        var said = new HashSet<string>(alreadySaid, StringComparer.OrdinalIgnoreCase);
        var fresh = ForThisVersion(published, running).Where(a => said.Add(a.Id)).ToList();
        return fresh.Select((a, i) => new Ring(a, Desktop: i == 0)).Reverse().ToList();
    }

    /// <summary>
    /// Leaves out the news of a version this launcher does not have yet. Whoever has not updated is told
    /// that there is an update, which is what they can act on; what is new in it is said once they have it.
    /// </summary>
    public static IEnumerable<NotificationFeedAnnouncement> ForThisVersion(
        IReadOnlyList<NotificationFeedAnnouncement>? published, string running)
        => (published ?? Array.Empty<NotificationFeedAnnouncement>())
            .Where(a => a != null && !string.IsNullOrWhiteSpace(a.Id) && !string.IsNullOrWhiteSpace(a.Title)
                        && !CopyVersions.IsNewer(a.LauncherVersion, running));

    /// <summary>
    /// Whether the feed knows of a launcher newer than this one, so that it is worth asking GitHub now
    /// and not at the next half hour. Asking is all it does: what is offered, and from where, is GitHub's
    /// answer, and the download has to carry the same signature as always.
    /// </summary>
    /// <param name="alreadyAsked">The version GitHub was last asked about because of this.</param>
    public static bool NewerLauncher(NotificationFeedLauncher? said, string running, string? alreadyAsked)
        => said != null && CopyVersions.IsNewer(said.Version, running)
           && !string.Equals(said.Version, alreadyAsked, StringComparison.OrdinalIgnoreCase);

    /// <param name="Names">Every name the pack goes by, all of them remembered: a pack published as a
    /// release is its tag here and <c>id@hash</c> when the launcher reads the source itself, and rang
    /// once for each.</param>
    public sealed record Pack(IReadOnlyList<string> Names, string Id, NotificationFeedTranslation? Info, string Label);

    /// <param name="Quietly">Names to remember without ringing: the first look at a mod, or the other
    /// name of a pack already known.</param>
    public sealed record Packs(IReadOnlyList<string> Quietly, IReadOnlyList<Pack> Ring);

    /// <summary>One mod's published translations against those already known.</summary>
    /// <param name="baselineSeeded">A complete look was already taken at this mod.</param>
    public static Packs Translations(NotificationFeedMod entry, ICollection<string> known, bool baselineSeeded)
    {
        var all = (entry.Translations ?? new())
            .Where(k => !string.IsNullOrWhiteSpace(k))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(k =>
            {
                var info = entry.TranslationsInfo?.FirstOrDefault(i =>
                    string.Equals(string.IsNullOrWhiteSpace(i?.Tag) ? i?.Key : i!.Tag, k, StringComparison.OrdinalIgnoreCase));
                var names = new[] { k, info?.Key ?? "" }
                    .Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var at = k.IndexOf('@');
                var label = at > 0 ? k[..at] : k;
                return new Pack(names, string.IsNullOrWhiteSpace(info?.Id) ? label : info!.Id, info, label);
            })
            .ToList();

        if (known.Count == 0 && !baselineSeeded)
            return new Packs(all.SelectMany(p => p.Names).ToList(), Array.Empty<Pack>());

        var said = new HashSet<string>(known, StringComparer.OrdinalIgnoreCase);
        // Known by one of its names: the other is remembered, and nothing rings.
        var quietly = all.Where(p => p.Names.Any(said.Contains))
            .SelectMany(p => p.Names).Where(n => !said.Contains(n)).ToList();
        return new Packs(quietly, all.Where(p => !p.Names.Any(said.Contains)).ToList());
    }

    /// <summary>What the notice of a pack says: with its version and translator when the feed knows them.</summary>
    public static NoticeText SayTranslation(string mod, Pack pack)
    {
        var name = !string.IsNullOrWhiteSpace(pack.Info?.Name) ? pack.Info!.Name
            : !string.IsNullOrWhiteSpace(pack.Info?.Language) ? pack.Info!.Language
            : pack.Label;
        return string.IsNullOrWhiteSpace(pack.Info?.Version) || string.IsNullOrWhiteSpace(pack.Info?.Author)
            ? NoticeText.Of("NotifNewTranslationBody", mod, name)
            : NoticeText.Of("NotifNewTranslationVersionBody", mod, name, pack.Info!.Version, pack.Info.Author);
    }
}
