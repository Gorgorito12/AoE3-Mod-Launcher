using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using WarsOfLibertyLauncher.Models;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// Turning the community deck table's internal names into names a player recognises.
///
/// <para>The table arrives from the server as <c>HCXPRefrigeration</c> and <c>Mexicans</c> —
/// identifiers, because that is what the game stores and what a launcher uploads. The house rule
/// is that an internal name never reaches a player, and it was already honoured for
/// civilizations and for maps; this closes the last place it was not.</para>
///
/// <para><b>Nothing here is per-mod knowledge.</b> It takes a mod id, asks the registry for that
/// mod's profile, and reads the mod's OWN files through the resolvers that already exist. A mod
/// added to the catalogue tomorrow resolves through exactly this path with no code written for
/// it — which is the point, and is pinned by <c>DeckCardNamesTests</c>.</para>
///
/// <para><b>It must not run on the UI thread the first time.</b> Underneath,
/// <see cref="CardNameResolver"/> streams the mod's tech trees — twelve megabytes for Wars of
/// Liberty — and <see cref="CardArtService"/> indexes its art archives. Both cache per install
/// for the life of the process, so only the first call for a given mod is expensive; the wrapper
/// below caches the resolved answer per mod as well, because the set of cards asked for is the
/// same on every repaint.</para>
///
/// <para><b>A mod that is not installed resolves to nothing, and that is a state and not a
/// failure.</b> Every resolver already answers an empty dictionary for an empty install path, so
/// the caller gets a result whose <see cref="Resolved"/> is false and shows the identifier with a
/// line saying why. Refusing to draw the table would hide a whole feature to avoid admitting a
/// limit.</para>
/// </summary>
internal static class DeckCardNames
{
    /// <summary>What one mod's card vocabulary came to.</summary>
    /// <param name="Effects">
    /// The card's effects already rendered into sentences, from
    /// <see cref="CardEffectRenderer.RenderAll"/> — the description with the NUMBERS in it.
    /// A card that has nothing describable is simply absent.
    /// </param>
    /// <param name="CivIcons">The civilization's flag, keyed by internal name.</param>
    /// <param name="Shipments">
    /// The corner number and the age a card can be sent in, keyed by
    /// <see cref="Services.HomeCityCardFacts.Key"/> — which is (civilization, card) and NOT the
    /// card alone, because 62 of Wars of Liberty's cards carry a different age depending on who
    /// sends them. See that class for the measurement.
    /// </param>
    /// <remarks>
    /// All three are optional and LAST on purpose: the tests build a <c>Vocabulary</c> by hand with
    /// three positional arguments, and a required member in the middle would break them without
    /// saying anything about the behaviour that actually matters.
    /// </remarks>
    internal sealed record Vocabulary(
        IReadOnlyDictionary<string, CardDetail> Cards,
        IReadOnlyDictionary<string, ImageSource> Icons,
        IReadOnlyDictionary<string, string> Civs,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? Effects = null,
        IReadOnlyDictionary<string, ImageSource>? CivIcons = null,
        IReadOnlyDictionary<string, Services.HomeCityCardFact>? Shipments = null)
    {
        /// <summary>An empty answer: the mod is not installed, or its files gave nothing.</summary>
        internal static readonly Vocabulary None = new(
            new Dictionary<string, CardDetail>(StringComparer.Ordinal),
            new Dictionary<string, ImageSource>(StringComparer.Ordinal),
            new Dictionary<string, string>(StringComparer.Ordinal));

        /// <summary>Whether anything was resolved at all. The UI says the identifier and the
        /// reason when this is false, rather than pretending or hiding.</summary>
        internal bool Resolved => Cards.Count > 0;

        /// <summary>The card's name, or the identifier it came as.</summary>
        internal string NameOf(string? internalName)
        {
            if (string.IsNullOrWhiteSpace(internalName)) return "";
            return Cards.TryGetValue(internalName!, out var d) && !string.IsNullOrWhiteSpace(d.Name)
                ? d.Name!
                : internalName!;
        }

        /// <summary>The civilization's name, or the identifier it came as.</summary>
        internal string CivOf(string? internalName)
        {
            if (string.IsNullOrWhiteSpace(internalName)) return "";
            return Civs.TryGetValue(internalName!, out var name) && !string.IsNullOrWhiteSpace(name)
                ? name
                : internalName!;
        }

        /// <summary>
        /// The name as the mod's table wrote it, colour span included, for the one caller that
        /// can paint it through <see cref="GameText.Fill"/>. Falls back to
        /// <see cref="NameOf"/> - and therefore to the identifier - so a caller using this
        /// never gets less than one using the plain name.
        /// </summary>
        internal string NameMarkupOf(string? internalName)
        {
            if (string.IsNullOrWhiteSpace(internalName)) return "";
            return Cards.TryGetValue(internalName!, out var d)
                && !string.IsNullOrWhiteSpace(d.NameMarkup)
                    ? d.NameMarkup!
                    : NameOf(internalName);
        }

        /// <summary>
        /// What the card says it does, already cleaned. Null when the mod ships none - and a
        /// card with no description is drawn as ABSENCE, never as a placeholder.
        /// </summary>
        internal string? DescriptionOf(string? internalName)
        {
            if (string.IsNullOrWhiteSpace(internalName)) return null;
            return Cards.TryGetValue(internalName!, out var d)
                && !string.IsNullOrWhiteSpace(d.Description)
                    ? d.Description
                    : null;
        }

        /// <summary>
        /// Everything the mod says about a card: the modder's own sentence when it wrote one,
        /// then the effects with their numbers.
        ///
        /// <para><b>Two blocks, not a fallback.</b> They answer different questions and a card
        /// can have either, both or neither — the same shape the deck detail panel already
        /// uses. Most of a real table has no <c>RolloverTextID</c> at all (every unit shipment
        /// and crate), which is exactly why reading only the sentence showed nothing.</para>
        ///
        /// <para>Empty is an ordinary answer, not a failure: the engine has no wording for an
        /// effect whose target is the player, so a crate genuinely says nothing beyond its own
        /// name. The caller draws that as absence.</para>
        /// </summary>
        internal IReadOnlyList<string> DescriptionLinesOf(string? internalName)
        {
            if (string.IsNullOrWhiteSpace(internalName)) return Array.Empty<string>();

            var lines = new List<string>();

            if (Cards.TryGetValue(internalName!, out var d)
                && !string.IsNullOrWhiteSpace(d.Description))
            {
                lines.Add(d.Description!);
            }

            if (Effects != null
                && Effects.TryGetValue(internalName!, out var rendered)
                && rendered != null)
            {
                lines.AddRange(rendered);
            }

            return lines;
        }

        /// <summary>The civilization's flag, or null when the mod ships none for it — which is
        /// ordinary: one WoL portrait path names a file that does not exist, and a mod that
        /// keeps <c>civs.xml</c> inside <c>Data.bar</c> resolves nothing at all.</summary>
        internal ImageSource? CivIconOf(string? internalName)
        {
            if (string.IsNullOrWhiteSpace(internalName) || CivIcons == null) return null;
            if (CivIcons.TryGetValue(internalName!, out var icon)) return icon;

            // BY DISPLAY NAME TOO. The server stores what the match report carried, which is
            // the mod's display name ("Ethiopians"), while the flags are keyed by the internal
            // one. In WoL the two mostly coincide, which is the only reason the statistics
            // tables ever showed a flag; a mod whose internal names differ from its display
            // names would show none. One reverse look-up closes that, and it is cheap: the
            // civilization list is a few dozen entries.
            foreach (var (internalKey, displayName) in Civs)
            {
                if (string.Equals(displayName, internalName, StringComparison.OrdinalIgnoreCase)
                    && CivIcons.TryGetValue(internalKey, out var byDisplay))
                    return byDisplay;
            }
            return null;
        }

        internal ImageSource? IconOf(string? internalName)
        {
            if (string.IsNullOrWhiteSpace(internalName)) return null;
            if (!Cards.TryGetValue(internalName!, out var d) || d.IconPath == null) return null;
            return Icons.TryGetValue(d.IconPath, out var icon) ? icon : null;
        }

        /// <summary>
        /// The number the game paints in this card's corner and the age it can be sent in, for
        /// ONE civilization. Both null when the mod is packed, not installed, or simply says
        /// nothing — and the grid then draws no number, which is what the game does too.
        /// </summary>
        internal Services.HomeCityCardFact ShipmentOf(string? civ, string? internalName)
        {
            if (Shipments == null || string.IsNullOrWhiteSpace(internalName)) return default;
            return Shipments.TryGetValue(
                Services.HomeCityCardFacts.Key(civ, internalName), out var fact) ? fact : default;
        }
    }

    /// <summary>
    /// A cached vocabulary, and WHAT WAS ASKED to build it.
    ///
    /// <para>The cache used to hold the vocabulary alone, keyed by mod, and whoever asked
    /// first fixed it for the session: the ranking page asking for three flags and no cards
    /// would have left the statistics page's deck table without a single card name, and the
    /// statistics page asking first left the ranking without the civilizations it had not
    /// mentioned. Remembering the asked-for names is what lets a later caller be answered from
    /// the cache when it is covered, and extend it — with the union — when it is not.</para>
    /// </summary>
    private sealed record Entry(
        Vocabulary Vocabulary,
        HashSet<string> AskedCards,
        HashSet<string> AskedCivs);

    /// <summary>One resolved vocabulary per mod. Process-lifetime, like the resolvers it wraps:
    /// the files it reads only change when the mod is reinstalled, which restarts nothing but
    /// also happens far less often than this table is drawn.</summary>
    private static readonly ConcurrentDictionary<string, Entry> Cache =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether everything in <paramref name="wanted"/> was already asked for. Pure,
    /// so the rule the cache lives by is pinned by a test rather than by a comment.</summary>
    internal static bool Covers(IEnumerable<string> asked, IEnumerable<string> wanted)
    {
        var have = asked as HashSet<string> ?? new HashSet<string>(asked, StringComparer.Ordinal);
        foreach (var w in wanted)
        {
            if (string.IsNullOrWhiteSpace(w)) continue;
            if (!have.Contains(w)) return false;
        }
        return true;
    }

    /// <summary>Mods currently being resolved, so a repaint mid-flight does not start a second
    /// twelve-megabyte scan of the same files.</summary>
    private static readonly ConcurrentDictionary<string, TaskCompletionSource> InFlight =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Whether somebody is reading this mod's files right now.</summary>
    internal static bool IsReading(string? modId) => modId != null && InFlight.ContainsKey(modId);

    /// <summary>Ends when whoever is reading this mod's files does; at once when nobody is.</summary>
    internal static Task ReadingDone(string modId) => InFlight.TryGetValue(modId, out var reading) ? reading.Task : Task.CompletedTask;

    /// <summary>What is already known for a mod, without doing any work. Null when it has not
    /// been resolved yet — the caller draws identifiers and asks for the real answer.</summary>
    internal static Vocabulary? Peek(string? modId)
        => string.IsNullOrWhiteSpace(modId) ? null
         : Cache.TryGetValue(modId!, out var v) ? v.Vocabulary
         : null;

    /// <summary>
    /// Resolve one mod's cards and civilizations, off the UI thread.
    /// </summary>
    /// <param name="modId">Which mod. Anything the registry knows; nothing is special-cased.</param>
    /// <param name="installPathOf">How to find that mod on disk. Injected rather than reached
    /// for, because the launcher's install lookup lives on the tab and this stays testable.</param>
    /// <param name="cards">The internal card names the table is about to draw.</param>
    /// <param name="civs">The internal civilization names beside them.</param>
    /// <returns>The vocabulary, which may be empty when the mod is not installed.</returns>
    internal static async Task<Vocabulary> ResolveAsync(
        string? modId,
        Func<ModProfile, string?> installPathOf,
        IEnumerable<string> cards,
        IEnumerable<string> civs)
    {
        if (string.IsNullOrWhiteSpace(modId)) return Vocabulary.None;

        // Covered: everything asked for now was asked for before, so the answer is the one
        // already held — the same instance, which is what lets a caller tell "nothing new"
        // from "repaint" by reference. Not covered: resolve again with the UNION of what was
        // asked before and now, so the two pages that share this cache complete each other.
        Cache.TryGetValue(modId!, out var cached);
        var wantedCards = cards
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var wantedCivs = civs
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (cached != null
            && Covers(cached.AskedCards, wantedCards)
            && Covers(cached.AskedCivs, wantedCivs))
        {
            return cached.Vocabulary;
        }

        // A second caller while the first is still reading gets identifiers for now and the
        // real names on the repaint the first one triggers. Better than two scans.
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!InFlight.TryAdd(modId!, done)) return cached?.Vocabulary ?? Vocabulary.None;

        try
        {
            var profile = ModRegistry.Find(modId);
            if (profile == null) return Vocabulary.None;

            string? installPath = installPathOf(profile);
            if (string.IsNullOrWhiteSpace(installPath)) return Vocabulary.None;

            if (cached != null)
            {
                wantedCards = wantedCards.Union(cached.AskedCards, StringComparer.Ordinal).ToList();
                wantedCivs = wantedCivs.Union(cached.AskedCivs, StringComparer.Ordinal).ToList();
            }

            var resolved = await Task.Run(() =>
            {
                var details = CardNameResolver.ResolveDetails(
                    installPath, profile.GameExecutable, wantedCards);

                var icons = CardArtService.Load(
                    installPath, details.Values.Select(d => d.IconPath));

                // The description with the numbers. It is BUILT, not read: the game stores the
                // figures in the card's <Effect> blocks and prints them through printf
                // templates in the mod's own string table. Both arguments this needs are
                // already here, and this is already off the UI thread, which it must be.
                var effects = CardEffectRenderer.RenderAll(
                    installPath, profile.GameExecutable, details);

                // DISPLAY NAME FIRST, then the internal one, and never a native ally — the
                // three halves of one rule, and the order is what fixes the bug.
                //
                // The callers spell a civilization two different ways and both arrive here: a
                // DECK carries the internal name, straight out of the player's home-city file,
                // while a MATCH carries the display name, because that is what the report
                // stored. Asking the internal map first is therefore wrong for half the
                // callers, and in Wars of Liberty it is actively harmful: "Mapuche" is the
                // DISPLAY name of playable block 48 (WallMapu, which ships a flag) and the
                // INTERNAL name of block 77, a native ally whose only art is a portrait
                // painting. The old order found the painting every time and never looked at
                // the civilization the player had actually played.
                //
                // Restricting the search to playable civilizations is what makes the display
                // pass safe rather than merely first: without it the same string still matches
                // two blocks and the winner is whichever the enumeration reaches.
                //
                // It also fills in a mod that was getting nothing at all. Struggle of
                // Indonesia's block is named Ottomans and displays as Surakarta, so neither an
                // internal-name lookup on "Surakarta" nor the reverse pass in CivIconOf could
                // ever resolve it — that mod has never shown a civ flag on a match row.
                var civNames = new Dictionary<string, string>(StringComparer.Ordinal);
                var civArt = new Dictionary<string, string>(StringComparer.Ordinal);
                var playable = CivNameResolver.ResolvePlayableCivs(installPath);
                foreach (var civ in wantedCivs)
                {
                    var match = playable.FirstOrDefault(c => string.Equals(
                                    c.DisplayName, civ, StringComparison.OrdinalIgnoreCase))
                             ?? playable.FirstOrDefault(c => string.Equals(
                                    c.InternalName, civ, StringComparison.OrdinalIgnoreCase));
                    if (match == null) continue;

                    // Both maps stay keyed by the string the CALLER asked about, so CivIconOf
                    // resolves on its first hop and its reverse pass stays a safety net.
                    if (!string.IsNullOrWhiteSpace(match.DisplayName))
                        civNames[civ] = match.DisplayName!;
                    if (!string.IsNullOrWhiteSpace(match.Art)) civArt[civ] = match.Art!;
                }

                var civIcons = CardArtService.Load(installPath, civArt.Values);
                var civFlags = new Dictionary<string, ImageSource>(StringComparer.Ordinal);
                foreach (var (civ, art) in civArt)
                    if (civIcons.TryGetValue(art, out var flag)) civFlags[civ] = flag;

                // The corner number and the age. A separate pass because neither is in the tech
                // tree, and it belongs INSIDE this Task.Run rather than at the call site: it is
                // file IO, and everything else that touches these folders is already here.
                var shipments = HomeCityCardFacts.Resolve(installPath, wantedCivs);

                return new Vocabulary(details, icons, civNames, effects, civFlags, shipments);
            }).ConfigureAwait(true);

            // An empty answer is NOT cached: the mod may simply not be installed yet, and
            // caching that would keep the table showing identifiers for the rest of the
            // session after the player installs it. Anything learned IS — cards, civilization
            // names or flags — because a caller that asked for flags alone (the ranking page
            // asks for no cards at all) learned exactly what it came for.
            var learned = resolved.Resolved
                || resolved.Civs.Count > 0
                || resolved.CivIcons is { Count: > 0 }
                || resolved.Shipments is { Count: > 0 };
            if (learned)
            {
                Cache[modId!] = new Entry(
                    resolved,
                    new HashSet<string>(wantedCards, StringComparer.Ordinal),
                    new HashSet<string>(wantedCivs, StringComparer.Ordinal));
            }
            return resolved;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"DeckCardNames: could not resolve '{modId}' — {ex.Message}");
            return Vocabulary.None;
        }
        finally
        {
            InFlight.TryRemove(modId!, out _);
            done.SetResult();
        }
    }
}
