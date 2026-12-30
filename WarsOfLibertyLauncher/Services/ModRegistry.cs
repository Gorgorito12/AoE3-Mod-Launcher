using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using WarsOfLibertyLauncher.Models;

namespace WarsOfLibertyLauncher.Services;

/// <summary>
/// Source of truth for "which mods does this launcher know about". Two
/// layers:
///
///   1. <see cref="_builtIn"/> — embedded at compile time. Wars of Liberty
///      plus the stock Age of Empires III (detect-only) base-game entry.
///      Always available, no network needed. The launcher boots from
///      this list so the UI is never empty even on a fresh install with no
///      internet. WoL stays hardcoded because it's the launcher's reason
///      for existing and we don't want a catalog outage to leave a fresh
///      install with zero mods to show.
///
///   2. <see cref="_runtime"/> — populated lazily by
///      <see cref="RefreshFromCatalogAsync(string, CancellationToken)"/>
///      from the community catalog repo
///      (<c>Gorgorito12/aoe3-mods-catalog</c>). When set, replaces the
///      built-in list as the source of <see cref="All"/>. The built-in
///      list is folded into it on merge: built-in always wins on id
///      collisions, so a community PR cannot shadow the official "wol"
///      entry to redirect downloads (defence-in-depth on top of the
///      catalog's own PR review).
///
/// Improvement Mod (and any other community mod) lives only in the
/// catalog — no built-in shadow entry. A cold start without network shows
/// just WoL until the catalog fetch completes; the 24h cache means after
/// the first successful fetch the community mods are available offline.
/// </summary>
public static class ModRegistry
{
    /// <summary>Wars of Liberty — full updater pipeline + community translations.</summary>
    public const string WolId = "wol";

    /// <summary>
    /// Stock Age of Empires III: The Asian Dynasties — the unmodded base
    /// game. Detect-only: the launcher locates an existing install and runs
    /// it (single-player + Radmin multiplayer), but never installs, updates,
    /// or uninstalls it. See <see cref="ModProfile.IsStockGame"/>.
    /// </summary>
    public const string StockAoe3Id = "aoe3-tad";

    /// <summary>
    /// The hard-coded set. Never mutated after construction — treat as
    /// immutable. <see cref="RefreshFromCatalogAsync"/> never edits this;
    /// it builds a fresh merged list and assigns it to
    /// <see cref="_runtime"/>.
    /// </summary>
    private static readonly List<ModProfile> _builtIn = BuildBuiltInProfiles();

    /// <summary>
    /// Set once <see cref="RefreshFromCatalogAsync"/> has successfully
    /// fetched and merged the catalog. Reads/writes are guarded by
    /// <see cref="_runtimeLock"/> so a fetch in progress doesn't tear
    /// concurrent reads from the UI thread.
    /// </summary>
    private static volatile List<ModProfile>? _runtime;
    private static readonly object _runtimeLock = new();

    /// <summary>
    /// All known mods. Returns the merged runtime list once the catalog
    /// has been fetched, or the built-in list otherwise. Safe to call
    /// from any thread.
    /// </summary>
    public static IReadOnlyList<ModProfile> All
    {
        get
        {
            // Single volatile read avoids the lock on the hot path. The
            // assignment in RefreshFromCatalogAsync writes the new list
            // before flipping the reference, so any reader that observes
            // a non-null _runtime sees a fully-populated list.
            return _runtime ?? _builtIn;
        }
    }

    /// <summary>
    /// Returns the profile with the given id, or null when nothing matches.
    /// IDs are case-insensitive — config files written by hand often use
    /// different capitalization.
    /// </summary>
    public static ModProfile? Find(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return All.FirstOrDefault(
            p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// The name a player knows a mod by, or null when this launcher does not know the mod — never
    /// the raw id: an internal name must not reach a player (the rule the statistics picker
    /// follows). The caller leaves the mod out instead.
    /// </summary>
    public static string? KnownDisplayName(string? id) => KnownDisplayName(id, All);

    /// <summary>The same rule over a given list, for the tests.</summary>
    internal static string? KnownDisplayName(string? id, IReadOnlyList<ModProfile> profiles)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        var name = profiles.FirstOrDefault(
            p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase))?.DisplayName;
        return string.IsNullOrWhiteSpace(name) ? null : name.Trim();
    }

    /// <summary>
    /// Goes up by one every time the merged list changes (a catalog prime, refresh or local
    /// manifest). A view that draws mod NAMES keys its "has anything changed" check on it, so a
    /// name that only resolves once the catalog lands is drawn when it does.
    /// </summary>
    public static int Generation => Volatile.Read(ref _generation);

    private static int _generation;

    /// <summary>
    /// Returns the profile to use when nothing is specified. Today: WoL,
    /// because the launcher started its life there and the existing
    /// installed user base expects it. When the launcher gets a proper
    /// "first-run picker" UI this will go away.
    /// </summary>
    public static ModProfile Default => Find(WolId) ?? All[0];

    /// <summary>
    /// True when the given id matches one of the hard-coded built-in
    /// profiles (WoL and the stock Age of Empires III entry). Built-ins are always treated as
    /// part of the user's mod collection — they can't be removed via
    /// the Workshop because the launcher would have nothing to show
    /// otherwise on a fresh install.
    /// </summary>
    public static bool IsBuiltIn(string? id)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        return _builtIn.Any(p => string.Equals(p.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    // -- Catalog refresh -------------------------------------------------------

    /// <summary>The catalog the launcher ships with when the config doesn't name one.</summary>
    public const string DefaultCatalogRepo = "Gorgorito12/aoe3-mods-catalog";

    /// <summary>
    /// Turns the config's <c>modsCatalogRepo</c> into the repo to actually query:
    /// empty → the shipped default, <c>"none"</c> → null (opt-out), anything else
    /// → itself. Shared by <see cref="PrimeFromCache"/> and the async refresh so the
    /// two can never disagree about WHICH catalog they're talking about — a
    /// divergence there would make the startup prime read a different cache file
    /// than the refresh writes, and the saved mod would silently fail to resolve.
    /// </summary>
    public static string? ResolveCatalogRepo(string? configured)
    {
        if (string.IsNullOrWhiteSpace(configured)) return DefaultCatalogRepo;
        if (string.Equals(configured, "none", StringComparison.OrdinalIgnoreCase)) return null;
        return configured;
    }

    /// <summary>
    /// Publishes the merged list from the ON-DISK cache only — no network, no
    /// background refresh — so <see cref="All"/> already knows the community mods
    /// before the first caller needs to resolve one. Returns true when a cache was
    /// applied.
    ///
    /// WHY this exists: the saved active mod is resolved through <see cref="Find"/>
    /// in MainWindow's constructor, but the catalog refresh only runs later (the
    /// Loaded handler's Task.WhenAll). Until then <see cref="All"/> is built-ins
    /// only, so a COMMUNITY mod id never resolved and <see cref="Default"/> (WoL)
    /// was used instead — silently, and never reconciled once the catalog landed.
    /// The launcher therefore could not open on a community mod at all.
    ///
    /// Deliberately IGNORES the cache TTL: this pass only resolves mod IDENTITY, and
    /// the normal refresh right afterwards re-merges and handles staleness (including
    /// kicking the background fetch). Safe by construction with respect to
    /// <c>ClearVanishedAssets</c>: that only runs when a PREVIOUS merge existed, and
    /// this is always the first one. Never throws — a corrupt cache must not stop the
    /// launcher from starting.
    /// </summary>
    public static bool PrimeFromCache(string? repo)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(repo)) return false;

            var cache = new ModCatalogService().LoadFromCache(repo);
            if (cache == null || cache.Manifests.Count == 0)
            {
                DiagnosticLog.Write(
                    "ModRegistry: no catalog cache to prime from — community mods " +
                    "resolve only after the startup refresh.");
                return false;
            }

            ApplyMerged(cache.Manifests, default);
            _primedStamp = CacheStamp(cache);
            DiagnosticLog.Write(
                $"ModRegistry: primed from cache ({cache.Manifests.Count} entries) so the " +
                "saved active mod can resolve before the catalog refresh.");
            return true;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"ModRegistry: prime from cache failed: {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// Fetches the community mods catalog and merges it with the built-in
    /// list. Returns the merged list (also accessible via <see cref="All"/>
    /// from any thread once this completes). On any failure (no network,
    /// rate limit, malformed manifest) returns the built-in list and the
    /// runtime cache stays empty — callers can treat null/exception cases
    /// the same as "use built-in".
    ///
    /// Idempotent: repeated calls do not duplicate entries. Each call
    /// overwrites the runtime list with a freshly merged one — perfect
    /// for a periodic refresh.
    /// </summary>
    /// <param name="repo">
    /// owner/repo of the catalog (e.g. <c>Gorgorito12/aoe3-mods-catalog</c>).
    /// Empty / null disables the fetch and is treated as "stay on
    /// built-in only" — useful for kiosk deployments or for users who
    /// don't want their launcher reaching out to GitHub.
    /// </param>
    public static async Task<IReadOnlyList<ModProfile>> RefreshFromCatalogAsync(
        string? repo, CancellationToken ct = default, bool force = false)
    {
        if (string.IsNullOrWhiteSpace(repo))
        {
            DiagnosticLog.Write("ModRegistry: catalog disabled (empty repo) — using built-in only.");
            return _builtIn;
        }

        var service = new ModCatalogService();

        // ---- Cache-first path -----------------------------------------------
        //
        // Fast path: if a cache file exists and is still within TTL, render
        // from it and skip the network entirely. This is the common case for
        // anyone who launches the app more than once in a 24h window.
        //
        // Cold path: no cache at all → fall through to the online fetch.
        //
        // Stale path: cache exists but TTL expired → render from the cached
        // copy immediately (so the UI is instant) AND kick a background
        // refresh that updates the on-disk cache for the next session. The
        // user doesn't have to wait for the refresh; if it lands while
        // they're still in the app the in-memory runtime list is updated
        // too, so a subsequent RefreshModCards call picks up any new entries.
        //
        // force=true skips BOTH cache branches and re-fetches online now — used
        // by the manual "Actualizar" button and the periodic/focus refresh so a
        // catalog edit shows up without waiting for the 24h TTL. The online
        // fetch is one GitHub API call (rate-limited 60/h per IP), so callers
        // throttle how often they force.

        var cache = force ? null : service.LoadFromCache(repo);
        if (cache != null && service.IsFresh(cache))
        {
            // The startup prime already merged this very file, seconds ago. Merging it again
            // built every community profile a second time — new instances, so the cached image
            // paths the first ones had picked up were lost — and then repainted every list that
            // shows mods. Same file, same local manifests: keep that merge. Once only, so a later
            // refresh that finds the same file still merges as it always did.
            var stamp = CacheStamp(cache);
            if (_primedStamp != null && string.Equals(_primedStamp, stamp, StringComparison.Ordinal))
            {
                _primedStamp = null;
                DiagnosticLog.Write(
                    $"ModRegistry: fresh cache is the one primed at start ({cache.Manifests.Count} entries) — keeping that merge.");
                return All;
            }
            _primedStamp = null;
            DiagnosticLog.Write(
                $"ModRegistry: using fresh cache ({cache.Manifests.Count} entries, " +
                $"fetched {cache.FetchedAt:o}).");
            return ApplyMerged(cache.Manifests, ct);
        }
        _primedStamp = null;

        if (cache != null)
        {
            DiagnosticLog.Write(
                $"ModRegistry: cache is stale (fetched {cache.FetchedAt:o}, TTL " +
                $"{ModCatalogService.CacheTtl}) — using it for now, refreshing in background.");
            var staleMerged = ApplyMerged(cache.Manifests, ct);
            _ = Task.Run(() => BackgroundRefreshAsync(repo!));
            return staleMerged;
        }

        // ---- Cold online fetch ----------------------------------------------

        List<ModCatalogEntry>? remote;
        try
        {
            remote = await FetchAndNoteAsync(service, repo!, ct);
        }
        catch (Exception ex)
        {
            // FetchAsync already swallows HttpRequestException internally and
            // logs; this catches anything more unusual (cancellation,
            // unexpected JSON shapes). Keep going with built-ins.
            DiagnosticLog.Write($"ModRegistry: catalog fetch threw: {ex.Message}");
            return _builtIn;
        }

        if (remote == null)
        {
            // Service signalled "couldn't reach the catalog" cleanly. The
            // user may be offline or rate-limited; fall back silently.
            return _builtIn;
        }

        // FetchAsync already persisted the new cache; nothing for us to do
        // on disk. Just merge in memory and return.
        return ApplyMerged(remote, ct);
    }

    /// <summary>
    /// Absolute paths of local <c>mod.json</c> files to merge in alongside the catalog,
    /// so a manifest can be tried before it is published. Set once at startup from
    /// <c>LauncherConfig.LocalCatalogModPaths</c> and again whenever the user adds or
    /// removes one.
    /// </summary>
    public static void SetLocalModPaths(IEnumerable<string>? paths)
    {
        lock (_localLock)
        {
            _localModPaths = paths?.Where(p => !string.IsNullOrWhiteSpace(p)).ToList()
                             ?? new List<string>();
        }
    }

    private static readonly object _localLock = new();
    private static List<string> _localModPaths = new();

    /// <summary>What <see cref="PrimeFromCache"/> merged, so the startup refresh that finds the
    /// same file can keep that merge instead of repeating it. Null once used.</summary>
    private static string? _primedStamp;

    /// <summary>Identifies a cache file's content as merged: when it was fetched, how many entries
    /// it holds, and which local manifests joined it.</summary>
    private static string CacheStamp(ModCatalogCache cache)
    {
        string locals;
        lock (_localLock) { locals = string.Join("|", _localModPaths); }
        return $"{cache.FetchedAt:o}#{cache.Manifests.Count}#{locals}";
    }


    /// <summary>
    /// Appends the user's local manifests to the catalog entries, with a LOCAL entry
    /// replacing a catalog one of the same id.
    ///
    /// <para>Local wins on purpose: the normal way to try a change is to copy an existing
    /// <c>mod.json</c> and edit it, and seeing the published version instead would make
    /// the feature useless. Built-ins still win over both — that rule lives in the caller
    /// and is a security property (a manifest must never redirect a first-party mod's
    /// downloads), so a local manifest with id <c>wol</c> is ignored just like a catalog
    /// one, and says so in the log.</para>
    ///
    /// <para>A manifest that no longer loads (deleted, or edited into invalid JSON mid-
    /// session) is logged and skipped rather than throwing: it must not take down the
    /// whole catalog, and the user is mid-iteration precisely when that happens.</para>
    /// </summary>
    private static List<ModCatalogEntry> MergeLocalEntries(List<ModCatalogEntry> entries)
    {
        List<string> paths;
        lock (_localLock) { paths = new List<string>(_localModPaths); }
        if (paths.Count == 0) return entries;

        var result = new List<ModCatalogEntry>(entries);
        foreach (var path in paths)
        {
            try
            {
                var local = ModCatalogService.LoadLocalEntry(path);
                result.RemoveAll(e => string.Equals(
                    e.Manifest?.Id, local.Manifest.Id, StringComparison.OrdinalIgnoreCase));
                result.Add(local);
                DiagnosticLog.Write(
                    $"ModRegistry: merged local manifest '{local.Manifest.Id}' from {path}.");
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"ModRegistry: skipping local manifest '{path}': {ex.Message}");
            }
        }
        return result;
    }
    /// <summary>
    /// Builds the built-in + community merge from a raw entries list,
    /// publishes it into <see cref="_runtime"/>, and returns it. Shared
    /// between the cache-hit, stale-cache, and cold-fetch paths so the
    /// merge rules (built-in id collisions win, bad projections skipped)
    /// stay consistent.
    /// </summary>
    private static IReadOnlyList<ModProfile> ApplyMerged(
        List<ModCatalogEntry> entries, CancellationToken ct)
    {
        var builtInIds = new HashSet<string>(
            _builtIn.Select(p => p.Id), StringComparer.OrdinalIgnoreCase);

        // Local manifests join HERE, not at the call sites. ApplyMerged is reached from
        // four of them (cache prime, fresh cache, stale cache, cold fetch); adding locals
        // in the callers means remembering four times, and whichever one is missed makes
        // a local mod vanish depending on how the refresh happened to enter.
        entries = MergeLocalEntries(entries);

        var merged = new List<ModProfile>(_builtIn);
        foreach (var entry in entries)
        {
            ct.ThrowIfCancellationRequested();
            if (entry?.Manifest == null || string.IsNullOrEmpty(entry.Manifest.Id))
                continue;

            if (builtInIds.Contains(entry.Manifest.Id))
            {
                // The built-in still wins on everything that matters — the entry
                // is never projected, so it cannot redirect downloads or paths.
                // Two whitelisted exceptions: `links` (cosmetic, sanitised) and WoL's
                // payload urls, accepted only with a SHA-256 per part. Both are gated by
                // the catalog CI's per-mod ownership check.
                ApplyBuiltInCosmeticOverlay(entry.Manifest);
                DiagnosticLog.Write(
                    $"ModRegistry: catalog entry '{entry.Manifest.Id}' shadows a built-in — " +
                    "ignoring everything but links and a pinned payload (built-in wins).");
                continue;
            }

            try
            {
                merged.Add(ProjectToProfile(entry));
            }
            catch (Exception ex)
            {
                // One bad manifest projection shouldn't drop every other
                // catalog entry. The classify_pr.py CI keeps obviously-
                // broken manifests out of main, so this is a backstop for
                // malformed-but-schema-valid edge cases.
                DiagnosticLog.Write(
                    $"ModRegistry: skipping catalog entry '{entry.Manifest.Id}': {ex.Message}");
            }
        }

        // Before publishing: a former-id claim against a mod that is still live in this
        // same merge is not a rename, it is one mod reaching for another's install.
        StripLivePreviousIds(merged);
        AssignFallbackAccents(merged);

        List<ModProfile>? previous;
        lock (_runtimeLock)
        {
            previous = _runtime;
            _runtime = merged;
        }
        // After the swap, so a reader that sees the new number also sees the new list.
        Interlocked.Increment(ref _generation);

        // Reclaim disk for community mods that dropped out of the catalog since
        // the previous merge. Built-ins and the stock game never drop, so their
        // cached assets are never touched.
        if (previous != null)
            ClearVanishedAssets(previous, merged);

        DiagnosticLog.Write(
            $"ModRegistry: refresh complete — {_builtIn.Count} built-in + " +
            $"{merged.Count - _builtIn.Count} community = {merged.Count} total.");
        DiagnosticLog.Milestone("mod registry merged");
        return merged;
    }

    /// <summary>
    /// Lets a catalog entry that shadows a built-in contribute its
    /// <c>links</c> — and, for WoL, a SHA-256-pinned payload (see
    /// <see cref="ApplyPayloadOverlay"/>) — to that built-in profile. Nothing else.
    ///
    /// Built-ins are hard-coded and never pass through
    /// <see cref="ProjectToProfile"/>, so without this the community-links row
    /// could only be given to WoL by editing this file and shipping a release —
    /// a Discord invite change would need a new binary. Widening the shadow rule
    /// by exactly one COSMETIC field keeps the property the rule exists for: the
    /// entry is still never projected, so it cannot touch install paths, payload
    /// urls or the update mechanism. The field is safe to accept because it is
    /// already defended twice over — the catalog CI's per-mod ownership gate
    /// (only a mod's declared <c>maintainers</c> can auto-merge it) and
    /// <see cref="ModLink.Sanitize"/> on this side, which the launcher applies
    /// regardless of what CI did.
    /// </summary>
    private static void ApplyBuiltInCosmeticOverlay(ModCatalogManifest manifest)
        => ApplyCosmeticOverlay(_builtIn, manifest);

    /// <summary>
    /// The pure half of <see cref="ApplyBuiltInCosmeticOverlay"/>, split out so
    /// it can be tested without touching the static built-in list.
    /// </summary>
    /// <remarks>
    /// The assignment is UNCONDITIONAL on purpose — including when the manifest
    /// ships no links at all. <c>_builtIn</c> is a <c>static readonly</c> list
    /// built once, and <see cref="ApplyMerged"/> copies the LIST but not the
    /// profiles, so this mutates the singleton and the value survives every
    /// later merge. Always assigning makes the overlay idempotent and
    /// self-correcting: dropping a link from the manifest drops it from the UI
    /// on the next refresh. Guarding this with <c>if (manifest.Links != null)</c>
    /// would leave phantom links alive until the process restarts.
    /// </remarks>
    internal static void ApplyCosmeticOverlay(
        IEnumerable<ModProfile> targets, ModCatalogManifest? manifest)
    {
        if (manifest == null || string.IsNullOrWhiteSpace(manifest.Id)) return;

        foreach (var profile in targets)
        {
            if (!string.Equals(profile.Id, manifest.Id, StringComparison.OrdinalIgnoreCase))
                continue;

            profile.Links = ModLink.Sanitize(manifest.Links);
            ApplyPayloadOverlay(profile, manifest);
            return;
        }
    }

    /// <summary>
    /// The compiled payload of each built-in, captured the first time an overlay touches it, so
    /// an override the catalog later withdraws (or breaks) falls back to it instead of sticking.
    /// Keyed by instance because the overlay mutates the singleton profiles in place.
    /// </summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<ModProfile, CompiledPayload>
        s_compiledPayload = new();

    /// <summary>A built-in's own payload urls and the version they lay down.</summary>
    private sealed record CompiledPayload(string[] Urls, string Version);

    /// <summary>
    /// The SECOND field a catalog entry may contribute to a built-in: WoL's payload, so a new
    /// payload is a catalog PR instead of a launcher release. It is the highest-impact field
    /// there is — gigabytes installed on every player's disk — so it is accepted only WITH a
    /// SHA-256 per part (<see cref="TryAcceptPayloadOverride"/>), which the download verifies.
    /// Pinned urls mean a compromised release or mirror cannot swap the bytes; only a change to
    /// the catalog, which the per-mod ownership gate restricts to WoL's maintainers, can.
    /// Like the links, the assignment is unconditional: a manifest without a valid override
    /// puts the compiled payload back.
    /// </summary>
    private static void ApplyPayloadOverlay(ModProfile profile, ModCatalogManifest manifest)
    {
        if (profile.UpdateMechanism != ModUpdateMechanism.WolPatcher || profile.Wol == null) return;

        var compiled = s_compiledPayload.GetValue(profile, p => new CompiledPayload(
            (string[])p.Wol!.PayloadZipUrls.Clone(), p.Wol.PayloadVersion ?? ""));

        if (TryAcceptPayloadOverride(manifest.Update?.Wol, out var urls, out var sha))
        {
            profile.Wol.PayloadZipUrls = urls;
            profile.Wol.PayloadSha256 = sha;
            profile.Wol.PayloadVersion = OverlayPayloadVersion(
                compiled.Urls, compiled.Version, urls, manifest.Update?.Wol?.PayloadVersion);
            DiagnosticLog.Write(
                $"ModRegistry: '{profile.Id}' payload taken from the catalog ({urls.Length} pinned part(s), " +
                $"version '{(profile.Wol.PayloadVersion.Length > 0 ? profile.Wol.PayloadVersion : "unknown")}'): " +
                string.Join(", ", urls));
        }
        else
        {
            profile.Wol.PayloadZipUrls = compiled.Urls;
            profile.Wol.PayloadSha256 = Array.Empty<string>();
            profile.Wol.PayloadVersion = compiled.Version;
            if (manifest.Update?.Wol?.PayloadZipUrls is { Length: > 0 })
                DiagnosticLog.Write(
                    $"ModRegistry: '{profile.Id}' catalog payload REJECTED (every url must be https and " +
                    "carry a SHA-256 in payloadSha256); keeping the built-in payload.");
        }
    }

    /// <summary>
    /// Which version an ACCEPTED catalog payload lays down: the one the catalog declares, else the
    /// compiled one when the catalog merely re-pins the compiled urls, else unknown. A different
    /// payload without a declared version must NOT inherit the compiled version — that label would
    /// then describe bytes it was never measured against. Pure, so it can be tested.
    /// </summary>
    internal static string OverlayPayloadVersion(
        IReadOnlyList<string> compiledUrls, string compiledVersion,
        IReadOnlyList<string> acceptedUrls, string? catalogVersion)
    {
        var declared = NormalizePayloadVersion(catalogVersion);
        if (declared.Length > 0) return declared;
        return compiledUrls.SequenceEqual(acceptedUrls, StringComparer.OrdinalIgnoreCase)
            ? NormalizePayloadVersion(compiledVersion)
            : "";
    }

    /// <summary>
    /// A payload version as the catalog may state it, or "" for anything that does not look like
    /// one. It ends up in the install manifest and in version comparisons, so free text is refused.
    /// </summary>
    internal static string NormalizePayloadVersion(string? version)
    {
        var v = (version ?? "").Trim();
        return v.Length is > 0 and <= 32 && Regex.IsMatch(v, @"^[0-9A-Za-z][0-9A-Za-z._\-]*$") ? v : "";
    }

    /// <summary>
    /// Validates a catalog payload override for a built-in. Accepts only 1-10 urls, every one
    /// allowed by <see cref="SafeUrl.IsAllowed"/> AND https, each paired with a 64-hex SHA-256.
    /// Anything else — no hashes, a count mismatch, plain http, a file url — is refused whole,
    /// never partially applied. Pure, so the refusals can be tested.
    /// </summary>
    internal static bool TryAcceptPayloadOverride(
        ModCatalogWolSettings? wol, out string[] urls, out string[] sha256)
    {
        urls = Array.Empty<string>();
        sha256 = Array.Empty<string>();
        var u = wol?.PayloadZipUrls;
        var h = wol?.PayloadSha256;
        if (u == null || h == null || u.Length == 0 || u.Length > 10 || u.Length != h.Length) return false;

        var outUrls = new string[u.Length];
        var outSha = new string[u.Length];
        for (int i = 0; i < u.Length; i++)
        {
            var url = (u[i] ?? "").Trim();
            var hash = (h[i] ?? "").Trim().ToLowerInvariant();
            if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || !SafeUrl.IsAllowed(url))
                return false;
            if (!Regex.IsMatch(hash, "^[0-9a-f]{64}$")) return false;
            outUrls[i] = url;
            outSha[i] = hash;
        }
        urls = outUrls;
        sha256 = outSha;
        return true;
    }

    /// <summary>
    /// Deletes the on-disk asset cache (icon/banner/hero/screenshots) for any
    /// community mod present in <paramref name="previous"/> but absent from
    /// <paramref name="current"/> — i.e. removed from the catalog. Best-effort;
    /// a leftover asset on disk is harmless, so all failures are swallowed.
    /// Built-ins and the stock game are excluded (they never leave the list).
    /// </summary>
    private static void ClearVanishedAssets(
        IReadOnlyList<ModProfile> previous, IReadOnlyList<ModProfile> current)
    {
        try
        {
            var live = new HashSet<string>(
                current.Select(p => p.Id), StringComparer.OrdinalIgnoreCase);
            var vanished = previous
                .Where(p => !string.IsNullOrEmpty(p.Id)
                            && !p.IsStockGame
                            && !IsBuiltIn(p.Id)
                            && !live.Contains(p.Id))
                .Select(p => p.Id)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (vanished.Count == 0) return;

            var cache = new ModAssetCacheService();
            foreach (var id in vanished)
            {
                cache.Clear(id);
                DiagnosticLog.Write($"ModRegistry: cleared cached assets for vanished mod '{id}'.");
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"ModRegistry: clear vanished assets failed: {ex.Message}");
        }
    }

    /// <summary>How the last read over the network went, whoever asked for it. Null when this session
    /// has only used the copy on disk. <see cref="CatalogSignal"/> decides with it when to read again.</summary>
    public static CatalogFetch? LastFetch => Volatile.Read(ref _lastFetch);

    private static CatalogFetch? _lastFetch;

    private static async Task<List<ModCatalogEntry>?> FetchAndNoteAsync(ModCatalogService service, string repo, CancellationToken ct)
    {
        var started = DateTime.UtcNow;
        var entries = await service.FetchAsync(repo, ct);
        Volatile.Write(ref _lastFetch, new CatalogFetch(started, entries != null && service.LastWasComplete));
        return entries;
    }

    /// <summary>
    /// Fire-and-forget refresh path used when a stale cache is rendered.
    /// Fetches the catalog online (which also rewrites the cache file via
    /// <see cref="ModCatalogService.FetchAsync"/>), then re-publishes the
    /// merged runtime list. Failures here are silent — the user already
    /// has the stale cache rendered, and the next refresh attempt will try
    /// again. Doesn't take a CancellationToken because nobody upstream
    /// awaits this task.
    /// </summary>
    private static async Task BackgroundRefreshAsync(string repo)
    {
        try
        {
            var service = new ModCatalogService();
            var entries = await FetchAndNoteAsync(service, repo, default);
            if (entries == null)
            {
                DiagnosticLog.Write("ModRegistry: background refresh got no entries — keeping stale cache.");
                return;
            }
            ApplyMerged(entries, default);
            DiagnosticLog.Write("ModRegistry: background refresh complete.");
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"ModRegistry: background refresh failed: {ex.Message}");
        }
    }

    // -- Projection ------------------------------------------------------------

    /// <summary>
    /// Translates a fetched catalog manifest into a runtime
    /// <see cref="ModProfile"/>. Handles the string→enum mapping
    /// (<c>"IsolatedFolder"</c> → <see cref="ModInstallType.IsolatedFolder"/>,
    /// etc.) and lifts nested settings (<c>update.wol</c>,
    /// <c>translations</c>) into their typed counterparts.
    ///
    /// Throws on values the schema would have rejected (unknown enum
    /// strings) — those should never reach here in practice because the
    /// catalog's CI runs <c>ajv validate</c> before merging, but being
    /// defensive lets a malformed manifest skip cleanly via the catch in
    /// the caller rather than producing a silently-wrong profile.
    /// </summary>
    internal static ModProfile ProjectToProfile(ModCatalogEntry entry)
    {
        var m = entry.Manifest;

        var installType = ParseInstallType(m.Install.Type);
        var updateMechanism = ParseUpdateMechanism(m.Update.Mechanism);

        // privateSetupPath rewrites the executable inside the install folder. For anything but a
        // launcher-made clone that folder is the player's own Age of Empires III, so the flag is
        // dropped rather than trusted — a catalogue typo must not be able to reach the patcher.
        // NativeInstallService refuses the same combination; this is the outer of the two.
        var privateSetupPath = m.Install.PrivateSetupPath && installType == ModInstallType.IsolatedFolder;
        if (m.Install.PrivateSetupPath && !privateSetupPath)
            DiagnosticLog.Write(
                $"ModRegistry: '{m.Id}' declares privateSetupPath with install.type={m.Install.Type} — " +
                "ignoring it (only IsolatedFolder may be patched).");

        // userDataFolder becomes a path under My Games (seeding, backups, the userDataRedirect
        // junction), but the schema only bars '\' and '/'. A colon is worse than invalid there:
        // "C:x" is ROOTED, so Path.Combine(docs, "My Games", "C:x") returns "C:x" and every write
        // lands outside My Games. Refused here, like privateSetupPath above, because the catalog CI
        // is not the only door. The narrower SafeFolderName rule, because dropping the folder is
        // not free: a trailing dot or space is TRIMMED rather than refused. Windows drops it, so
        // "Age of Empires 3." is the vanilla folder — and the guards downstream compare names as
        // strings, so they must see the folder Windows really uses. "..." trims to nothing.
        var declaredUserDataFolder = m.UserDataFolder ?? "";
        var userDataFolder = declaredUserDataFolder.TrimEnd('.', ' ');
        if (declaredUserDataFolder.Length > 0 && !SafeFolderName.IsUsableDeclaredName(userDataFolder))
        {
            DiagnosticLog.Write(
                $"ModRegistry: '{m.Id}' declares userDataFolder '{declaredUserDataFolder}', which is not a usable " +
                "Windows folder name — ignoring it (userDataRedirect and userDataPayload go with it).");
            userDataFolder = "";
        }

        // A user-data payload writes into the player's My Games folder, so its destination must be
        // DECLARED, never inferred. UserDataService can discover a folder for a mod that named
        // none — good enough for reading it (backups, diagnostics), not for writing into it: a
        // wrong guess would drop a mod's files into somebody else's save folder.
        var userDataPayload = (m.Install.UserDataPayload ?? "").Trim();
        if (userDataPayload.Length > 0 && string.IsNullOrWhiteSpace(userDataFolder))
        {
            DiagnosticLog.Write(
                $"ModRegistry: '{m.Id}' declares install.userDataPayload without a userDataFolder — " +
                "ignoring it (the destination has to be declared, not guessed).");
            userDataPayload = "";
        }

        var profile = new ModProfile
        {
            Id = m.Id,
            // Sanitised HERE for the same reason as Links below: every consumer —
            // the config migration and the install probe, both of which decide
            // what belongs to whom — can then treat the list as already-safe.
            PreviousIds = SanitizePreviousIds(m.PreviousIds, m.Id),
            // Empty for a catalog entry; set only for a manifest loaded off disk.
            LocalManifestPath = entry.LocalPath ?? "",
            DisplayName = string.IsNullOrEmpty(m.DisplayName) ? m.Id : m.DisplayName,
            Subtitle = m.Subtitle ?? "",
            // Without a declared colour: the one learned from its art in an earlier session, else
            // a placeholder that ApplyMerged replaces with a hue of its own (ModAccentResolver).
            AccentColor = ModAccent.TryParse(m.AccentColor, out _) ? m.AccentColor : ModAccentResolver.Hex(ModAccentResolver.Fallback(0)),
            AccentDeclared = ModAccent.TryParse(m.AccentColor, out _),
            Author = m.Author ?? "",
            OfficialWebsite = m.OfficialWebsite ?? "",
            // Sanitised HERE, not at render time, so every consumer can treat
            // profile.Links as already-safe. See ModLink.Sanitize for why this
            // repeats the catalog CI's rules.
            Links = ModLink.Sanitize(m.Links),
            Description = m.Description,
            ProductGuid = m.InstallProductGuid ?? "",
            UserDataFolder = userDataFolder,
            // Built-in pack URI stays null for community mods — they use
            // IconUrl/BannerUrl/HeroImageUrl resolved against the catalog repo.
            BannerImage = null,
            IconUrl = entry.IconUrl,
            BannerUrl = entry.BannerUrl,
            HeroImageUrl = entry.HeroImageUrl,
            HeroImageUrls = entry.HeroImageUrls ?? new(),
            ScreenshotUrls = entry.ScreenshotUrls ?? new(),
            InstallType = installType,
            DefaultInstallFolder = m.Install.DefaultFolder ?? "",
            InstallProbeFile = m.Install.ProbeFile ?? "",
            InstallMarker = m.Install.Marker ?? "",
            GameExecutable = m.Install.Executable ?? "",
            GameArguments = m.Install.Arguments ?? "",
            MultiplayerProbeFiles = m.Install.MultiplayerProbeFiles ?? new(),
            UserDataRedirect = m.Install.UserDataRedirect,
            UserDataPayload = userDataPayload,
            // Only meaningful for a clone; an InPlaceOverlay install folder IS the player's
            // own game, and RemoveSupersededCompiledXml refuses it there anyway.
            SupersedeCompiledXml = m.Install.SupersedeCompiledXml == true,
            NoTreatyRules = m.Install.NoTreatyRules == true,
            SetupPathRedirect = m.Install.SetupPathRedirect,
            PrivateSetupPath = privateSetupPath,
            UpdateMechanism = updateMechanism,
        };

        if (updateMechanism == ModUpdateMechanism.WolPatcher && m.Update.Wol != null)
        {
            profile.Wol = new WolPatcherSettings
            {
                UpdateInfoUrl = m.Update.Wol.UpdateInfoUrl ?? "",
                UpdateInfoUrlAlt = m.Update.Wol.UpdateInfoUrlAlt ?? "",
                OfficialWebsite = m.OfficialWebsite ?? "",
                PayloadZipUrls = m.Update.Wol.PayloadZipUrls ?? Array.Empty<string>(),
                PayloadVersion = NormalizePayloadVersion(m.Update.Wol.PayloadVersion),
            };
        }

        if (updateMechanism == ModUpdateMechanism.GitHubReleases)
        {
            // The schema places sourceRepo + approvedReleaseTag at the top
            // of the manifest (not inside update.*), because they identify
            // the mod's authoritative GitHub repo and could in principle
            // be used by other update mechanisms in the future. The
            // launcher only acts on them when mechanism == GitHubReleases,
            // though — for other mechanisms they're informational.
            //
            // A manifest declaring GitHubReleases as its mechanism but
            // missing one of these fields would have been rejected by the
            // catalog's CI; still, we treat them defensively here and
            // leave GitHubReleases settings null if either is empty so
            // the launcher's install pipeline can skip cleanly instead of
            // hitting an HTTP 404 against an empty URL. approvedReleaseTag
            // stays required even for followLatest mods: it's the only tag
            // installable with no network/cached state, and the fallback
            // when the /releases/latest resolution fails.
            if (!string.IsNullOrEmpty(m.SourceRepo)
                && !string.IsNullOrEmpty(m.ApprovedReleaseTag))
            {
                profile.GitHubReleases = new GitHubReleasesSettings
                {
                    SourceRepo = m.SourceRepo!,
                    ApprovedReleaseTag = m.ApprovedReleaseTag!,
                    // AssetNamePattern is a schema extension we may add
                    // later (top-level "assetNamePattern" field). For now
                    // the downloader's "first .zip wins" default covers
                    // every mod we've seen.
                    AssetNamePattern = "",
                    // External-hosting fields ride inside update.github.
                    // The downloader treats an empty template as "use the
                    // regular GitHub asset"; only modders who actively
                    // host elsewhere set these.
                    ExternalAssetUrlTemplate = m.Update.Github?.ExternalAssetUrlTemplate ?? "",
                    ExternalAssetSha256 = (m.Update.Github?.ExternalAssetSha256 ?? "").ToLowerInvariant(),
                    // Opt-in incremental delta patches (only the changed files) on normal updates.
                    DeltaPatches = m.Update.Github?.DeltaPatches ?? false,
                    // Opt-in "follow the newest stable release" (see the
                    // FollowLatest doc-comment for the seed/fallback rules).
                    FollowLatest = m.Update.Github?.FollowLatest ?? false,
                };
            }
        }

        if (m.Translations != null && !string.IsNullOrEmpty(m.Translations.Repo))
        {
            profile.Translations = new TranslationsSettings
            {
                Repo = m.Translations.Repo,
                FolderRepo = m.Translations.FolderRepo ?? "",
                CoveredFiles = m.Translations.CoveredFiles ?? new List<string>(),
            };
        }

        if (!profile.AccentDeclared && ModAccentCache.Get(ModAccentCache.ImageKeyOf(profile)) is { } learned)
        {
            profile.AccentColor = learned;
            profile.AccentLearned = true;
        }

        return profile;
    }

    /// <summary>Every undeclared mod with no colour learned from its art yet gets a hue of its own,
    /// spread by the golden angle in id order: the same on every PC with the same catalog, and no two
    /// alike (a fixed blue made all of them look like one).</summary>
    internal static void AssignFallbackAccents(IEnumerable<ModProfile> profiles)
    {
        var all = profiles.ToList();
        var taken = TakenAccents(all, except: null);
        var index = 0;
        foreach (var profile in all.Where(p => !p.AccentDeclared && !p.AccentLearned)
                     .OrderBy(p => p.Id, StringComparer.OrdinalIgnoreCase))
            profile.AccentColor = ModAccentResolver.Hex(ModAccentResolver.FallbackAvoiding(index++, taken));
    }

    /// <summary>The colours declared or learned from art, normalised as they are painted.</summary>
    internal static IReadOnlyCollection<System.Windows.Media.Color> TakenAccents(IEnumerable<ModProfile> profiles, ModProfile? except)
        => profiles.Where(p => !ReferenceEquals(p, except) && (p.AccentDeclared || p.AccentLearned))
            .Select(p => ModAccent.TryParse(p.AccentColor, out var c) ? ModAccent.Normalize(c) : (System.Windows.Media.Color?)null)
            .Where(c => c.HasValue)
            .Select(c => c!.Value)
            .ToList();

    /// <summary>
    /// The most previous ids one manifest may declare. A rename is a rare event and
    /// each entry costs a config lookup and an install-folder comparison, so the cap
    /// exists to bound both — not because five is a meaningful number. It matches the
    /// catalog schema's <c>maxItems</c>, so a manifest that passed CI never loses
    /// entries here.
    /// </summary>
    internal const int MaxPreviousIds = 5;

    /// <summary>The catalog schema's id pattern, repeated here for the same reason
    /// <see cref="ModLink.Sanitize"/> repeats the CI's link rules: the launcher does
    /// not get to assume a manifest reached it through CI.</summary>
    private static readonly Regex PreviousIdPattern =
        new("^[a-z][a-z0-9-]{1,38}$", RegexOptions.Compiled);

    /// <summary>
    /// Normalises a manifest's <c>previousIds</c> into the form the rest of the
    /// launcher may trust: trimmed, lowercased, well-formed, de-duplicated, order
    /// preserved, and capped at <see cref="MaxPreviousIds"/>.
    ///
    /// <para>Two entries are refused outright, and this is the security half of the
    /// feature. Its own <paramref name="currentId"/>, which is merely noise — it would
    /// make the probe compare a folder against the same id twice and the config migrate
    /// a key onto itself. And any <b>built-in</b> id: a manifest declaring
    /// <c>previousIds: ["wol"]</c> would otherwise let that mod adopt the WoL install
    /// directory and inherit its saved install path. Built-ins already win id collisions
    /// (see the merge rules) for exactly this reason; a former-id claim must not be a
    /// way around that.</para>
    ///
    /// <para>The remaining case — a previous id that is still a LIVE catalog mod — can
    /// only be judged once the whole merge is known, so it is filtered in
    /// <see cref="StripLivePreviousIds"/> instead.</para>
    /// </summary>
    internal static IReadOnlyList<string> SanitizePreviousIds(
        IEnumerable<string>? raw, string currentId)
    {
        if (raw == null) return Array.Empty<string>();

        var current = (currentId ?? "").Trim().ToLowerInvariant();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<string>();

        foreach (var entry in raw)
        {
            var id = (entry ?? "").Trim().ToLowerInvariant();
            if (id.Length == 0) continue;
            if (id == current) continue;
            if (!PreviousIdPattern.IsMatch(id))
            {
                DiagnosticLog.Write(
                    $"ModRegistry: '{currentId}' declares a malformed previousId '{id}' — ignoring it.");
                continue;
            }
            if (IsBuiltIn(id))
            {
                DiagnosticLog.Write(
                    $"ModRegistry: '{currentId}' declares built-in '{id}' as a previousId — " +
                    "ignoring it (a built-in's install is never adoptable).");
                continue;
            }
            if (!seen.Add(id)) continue;
            result.Add(id);
            if (result.Count == MaxPreviousIds) break;
        }

        return result.Count == 0 ? Array.Empty<string>() : result;
    }

    /// <summary>
    /// Drops any <c>previousId</c> that is still a live id in the same merge. A mod
    /// that currently publishes under that id is somebody else's mod, not this one's
    /// former self, and letting the claim stand would hand one mod the other's install
    /// folder and saved state.
    ///
    /// <para>Separate from <see cref="SanitizePreviousIds"/> because it is the only
    /// check that needs the whole merged list — a per-entry projection cannot know
    /// which ids the rest of the catalog is using.</para>
    /// </summary>
    private static void StripLivePreviousIds(List<ModProfile> merged)
    {
        var live = new HashSet<string>(
            merged.Select(p => p.Id), StringComparer.OrdinalIgnoreCase);

        foreach (var profile in merged)
        {
            if (profile.PreviousIds.Count == 0) continue;

            var kept = profile.PreviousIds.Where(id => !live.Contains(id)).ToList();
            if (kept.Count == profile.PreviousIds.Count) continue;

            foreach (var dropped in profile.PreviousIds.Where(live.Contains))
                DiagnosticLog.Write(
                    $"ModRegistry: '{profile.Id}' claims previousId '{dropped}', which is still " +
                    "a live catalog mod — ignoring it (that install belongs to the other mod).");

            profile.PreviousIds = kept.Count == 0 ? Array.Empty<string>() : kept;
        }
    }

    private static ModInstallType ParseInstallType(string? raw) => raw switch
    {
        "IsolatedFolder" => ModInstallType.IsolatedFolder,
        "InPlaceOverlay" => ModInstallType.InPlaceOverlay,
        _ => throw new ArgumentException($"Unknown install.type: '{raw}'"),
    };

    private static ModUpdateMechanism ParseUpdateMechanism(string? raw) => raw switch
    {
        "WolPatcher" => ModUpdateMechanism.WolPatcher,
        "DelegatedExternal" => ModUpdateMechanism.DelegatedExternal,
        "GitHubReleases" => ModUpdateMechanism.GitHubReleases,
        "Manual" => ModUpdateMechanism.Manual,
        // Anything else is either a typo on the modder's side or a future
        // field we don't yet support — fall back to Manual rather than
        // throwing, so the launcher at least lists the mod even if it
        // doesn't yet know how to update it.
        _ => ModUpdateMechanism.Manual,
    };

    // -- Built-in profiles -----------------------------------------------------

    private static List<ModProfile> BuildBuiltInProfiles() => new()
    {
        new ModProfile
        {
            Id = WolId,
            DisplayName = "Wars of Liberty",
            Subtitle = "Launcher",
            AccentColor = "#c8102e",
            // Preserve the original Inno Setup product GUID so the
            // launcher continues to find Add/Remove Programs entries written
            // by older builds and the (legacy) Inno installer.
            ProductGuid = "{EB448764-CABB-4766-8055-495AEA292020}_is1",
            Author = "Wars of Liberty Team",
            // Templated into error / status messages that tell the user
            // where to re-download the mod from when an update fails.
            OfficialWebsite = "http://aoe3wol.com/",
            // Links are deliberately NOT set here: they come from the catalog's
            // mods/wol/mod.json via ApplyBuiltInCosmeticOverlay, so changing a
            // Discord invite is a manifest edit, not a new release.
            // Shown on the dashboard hero + Workshop detail, and mirrored in
            // the catalog's mods/wol/mod.json. Without it the dashboard would
            // fall back to the bare "Launcher" subtitle as its description.
            Description = new Dictionary<string, string>
            {
                ["en"] = "A free, community-made total conversion for Age of Empires III: The Asian Dynasties, set in the turbulent 19th century — wars of independence and colonial struggles across the Americas and beyond. Adds a huge roster of new civilizations (the United States, Mexico, Argentina, Brazil and many more), each with their own units, home cities, maps and mechanics.",
                ["es"] = "Conversión total gratuita hecha por la comunidad para Age of Empires III: The Asian Dynasties, ambientada en el convulso siglo XIX — guerras de independencia y luchas coloniales en América y más allá. Agrega un enorme elenco de civilizaciones nuevas (Estados Unidos, México, Argentina, Brasil y muchas más), cada una con sus propias unidades, metrópolis, mapas y mecánicas.",
            },
            // WoL keeps its own save / metropolis folder under Documents.
            // Enabling this turns on the pre-install user-data backup alert
            // and the gear menu's "User data" submenu for this profile.
            UserDataFolder = "Wars of Liberty",
            // WoL.ico ships as a pack-resource specifically for this
            // tile so the WoL profile shows the real Wars of Liberty
            // logo instead of the "W" placeholder. Used to double as
            // the launcher's app icon too, but the launcher rebranded
            // to AppIcon.ico — WoL.ico stayed because it IS the WoL
            // mod's identity.
            BannerImage = "pack://application:,,,/WoL.ico",
            // Catalog-hosted icon override. The WoL Team can swap the icon by
            // committing mods/wol/icon.png to the catalog — no recompile.
            // Resolution is LocalIconPath (this, once fetched/cached) →
            // BannerImage (the embedded WoL.ico above), so if the catalog file
            // 404s or there's no internet, the packed icon still shows.
            // Best of both: editable from the catalog, offline-safe fallback.
            IconUrl = "https://raw.githubusercontent.com/Gorgorito12/aoe3-mods-catalog/main/mods/wol/icon.png",
            // Dashboard hero image. Loaded lazily by EnsureModAssetsAsync
            // and painted behind the title + PLAY button. Points at the
            // catalog repo's raw URL so the WoL Team can update the hero
            // by committing a new hero.jpg to /mods/wol/ in the catalog —
            // no launcher recompile needed. Until that file lands the
            // download silently 404s, EnsureModAssetsAsync logs it, and
            // the dashboard falls through to the neutral dark gradient.
            HeroImageUrl = "https://raw.githubusercontent.com/Gorgorito12/aoe3-mods-catalog/main/mods/wol/hero.jpg",
            InstallType = ModInstallType.IsolatedFolder,
            // Empty on purpose: lets the install dialog fall through to the
            // "sibling of detected AoE3" default (parent of AoE3 + this mod's
            // DisplayName). For Steam users this resolves to e.g.
            // `…\steamapps\common\Wars of Liberty`, sitting alongside AoE3
            // rather than inside Program Files. The user can override in the
            // dialog if they want a custom location.
            DefaultInstallFolder = "",
            // WoL labels the treaties "Not supported" and its players report they do not work,
            // so a room for it never offers them.
            NoTreatyRules = true,
            // The base game's compiled tables, which WoL's patches 1.1.0 / 1.1.0a/b / 1.1.1a/b
            // delete (etc\110*_delete.lst, 111*_delete.lst). A payload already at 1.2.0e runs no
            // patch, so without this the clone's copies survive and AoE3 reads THEM over WoL's
            // .xml: the player's own AoE3 language on screen and vanilla proto/techtree. Measured:
            // these ten are the only clone files a patched install lacks. randomnames/unithelpstrings
            // .XMB are deliberately NOT here — patched installs keep them.
            CloneFilesRemovedByPatches = new[]
            {
                @"data\proto.xml.XMB", @"data\protox.xml.XMB", @"data\protoy.xml.XMB",
                @"data\techtree.xml.XMB", @"data\techtreex.xml.XMB", @"data\techtreey.xml.XMB",
                @"data\stringtable.xml.XMB", @"data\stringtablex.xml.XMB", @"data\stringtabley.xml.XMB",
                @"data\defaultkeymap.xml.XMB",
            },
            InstallProbeFile = @"data\stringtabley.xml",
            // Content marker unique to WoL (absent from vanilla AoE3): lets the
            // launcher recognise a WoL install in a folder with ANY name, and
            // tells a real WoL folder apart from the base game (whose data\
            // files satisfy the probe too). Same marker the original Java
            // updater and RegistryService.IsValidInstall check.
            InstallMarker = @"art\zulushield",
            // Known-permanent antivirus false positive: Defender flags this AI file
            // as Trojan:Win32/DllInject!MTB and quarantines it mid-extraction, which
            // aborts the install AFTER the multi-GB download. It predates the
            // launcher and is already reported upstream, so the launcher warns before
            // installing instead of pretending it is a rare accident.
            AntivirusFalsePositiveFile = @"AI3\wolai.upl",
            // …and, because of that same file, the one mod that extracts its payload
            // straight into the install folder instead of staging a full loose copy of
            // it in %TEMP% first. See ModProfile.DirectPayloadInstall for what this
            // does and does not promise about the detection above.
            DirectPayloadInstall = true,
            // The launcher-wide payload / UpdateInfo overrides in the config were written for
            // this mod; see ModProfile.AcceptsGlobalPayloadOverride.
            AcceptsGlobalPayloadOverride = true,
            // WoL's folder shape, checked by Verify/Repair on top of the per-file hashes. It used
            // to be hardcoded for every WolPatcher mod; see ModProfile.StructuralChecks.
            StructuralChecks = new()
            {
                new StructuralCheck("art/zulushield", Recursive: true, MinFiles: 1),
                new StructuralCheck("data", "*.bar", MinFiles: 1, MinBytesEach: 1024),
                new StructuralCheck("sound", Recursive: true, MinFiles: 5),
                new StructuralCheck("AI3"),
            },
            GameExecutable = "age3y.exe",
            GameArguments = "",
            UpdateMechanism = ModUpdateMechanism.WolPatcher,
            Wol = new WolPatcherSettings
            {
                // HTTPS is the PRIMARY: aoe3wol's HTTP endpoint returns a
                // truncated ~7 KB body (fails XML parse) — consistently as of this
                // writing — while HTTPS serves the correct, complete file (verified,
                // 47 versions). HTTP stays as the alt in case it recovers. (The old
                // alt was a SourceForge mirror frozen at 1.0.9h; falling back to that
                // ancient file made a valid 1.2.0e install read as unrecognized → a
                // spurious reinstall prompt — that's the bug this pair fixes.)
                UpdateInfoUrl = "https://aoe3wol.com/updates/UpdateInfo.xml",
                UpdateInfoUrlAlt = "http://aoe3wol.com/updates/UpdateInfo.xml",
                OfficialWebsite = "http://aoe3wol.com/",
                PayloadZipUrls = new[]
                {
                    "https://github.com/papillo12/Updater/releases/download/1.2.0e/WolPayload.zip.001",
                    "https://github.com/papillo12/Updater/releases/download/1.2.0e/WolPayload.zip.002",
                    "https://github.com/papillo12/Updater/releases/download/1.2.0e/WolPayload.zip.003",
                },
                // What those three parts lay down. Move it TOGETHER with the urls, or every
                // install and repair records a version the bytes on disk are not.
                PayloadVersion = "1.2.0e",
            },
            Translations = new TranslationsSettings
            {
                // Legacy release-published packs (kept for dual mode).
                Repo = "papillo12/translations",
                // New folder-published packs (translations/<id>/ on main) in the
                // dedicated translations repo. Read alongside the legacy releases.
                FolderRepo = "Gorgorito12/translations",
                CoveredFiles = new List<string>
                {
                    @"data\stringtabley.xml",
                    @"data\unithelpstringsy.xml",
                },
            },
        },

        // Stock Age of Empires III: The Asian Dynasties. Detect-only — the
        // launcher never installs/updates/uninstalls the base game (legal:
        // it's the user's own copy). It's modelled as an InPlaceOverlay with
        // a Manual update mechanism purely so the existing detection +
        // launch + "Ready to play" UI paths light up for free:
        //   * InPlaceOverlay → ResolveInstallPath's disk scan probes the
        //     detected AoE3 install's own folder (ModRoot) for the probe
        //     file, which is exactly where the base game lives.
        //   * Manual         → ApplyCheckResult takes the non-WolPatcher
        //     branch and shows PLAY (no Install/Update buttons) when the
        //     install is valid.
        // IsStockGame=true is what actually guards the destructive paths
        // (Install/Update/Repair/Uninstall) — see ModProfile.IsStockGame.
        new ModProfile
        {
            Id = StockAoe3Id,
            DisplayName = "Age of Empires III: The Asian Dynasties",
            Subtitle = "Original base game",
            // Gold/bronze to set it apart from WoL's red and read as
            // "the classic game".
            AccentColor = "#caa14a",
            Author = "Ensemble Studios, Big Huge Games",
            OfficialWebsite = "https://www.ageofempires.com/games/aoeiii/",
            IsStockGame = true,
            // Real description, mirrored in the catalog repo at
            // mods/aoe3-tad/mod.json. Rendered under the dashboard hero title
            // (DashboardDescText). EN/ES like every other profile.
            Description = new Dictionary<string, string>
            {
                ["en"] = "The second expansion to Age of Empires III, by Ensemble Studios and Big Huge Games. The Asian Dynasties adds three Asian civilizations — Japanese, Chinese and Indians — that advance through the ages by raising Wonders, plus new campaigns, maps, the Consulate, and naval and trade additions. This is the unmodded base game: the launcher only detects and runs your own legally-owned copy, it never installs it.",
                ["es"] = "La segunda expansión de Age of Empires III, de Ensemble Studios y Big Huge Games. The Asian Dynasties suma tres civilizaciones asiáticas —japoneses, chinos e indios— que avanzan de edad construyendo Maravillas, además de nuevas campañas, mapas, el Consulado y agregados navales y de comercio. Es el juego base sin mods: el launcher solo detecta y ejecuta tu propia copia legal, nunca lo instala.",
            },
            // Branding assets are hosted in the catalog repo, same pattern as
            // WoL: drop a 1920x1080 hero.jpg / 256x256 icon.png into
            // mods/aoe3-tad/ there and they appear automatically. Until then
            // the dashboard uses the accent gradient + a monogram (the 404s
            // are swallowed by EnsureModAssetsAsync).
            HeroImageUrl = "https://raw.githubusercontent.com/Gorgorito12/aoe3-mods-catalog/main/mods/aoe3-tad/hero.jpg",
            IconUrl = "https://raw.githubusercontent.com/Gorgorito12/aoe3-mods-catalog/main/mods/aoe3-tad/icon.png",
            InstallType = ModInstallType.InPlaceOverlay,
            // Empty: there is no install dialog for the stock game.
            DefaultInstallFolder = "",
            // A TAD data file that sits at the install ROOT in every store
            // layout (Steam/GOG/retail all keep data\ at the root, with the
            // exe under bin\ on Steam). It's also one of the three files the
            // multiplayer fingerprint hashes, so "detected on disk" implies
            // "fingerprintable for multiplayer".
            InstallProbeFile = @"data\protoy.xml",
            GameExecutable = "age3y.exe",
            GameArguments = "",
            UpdateMechanism = ModUpdateMechanism.Manual,
            // No UserDataFolder on purpose: the launcher doesn't manage the
            // base game's saves/replays (no backup/restore prompts for it).
        },
    };
}
