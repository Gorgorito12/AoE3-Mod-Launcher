using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;

namespace WarsOfLibertyLauncher.Services;

/// <summary>
/// Aggregated progress information sent to the UI during an update operation.
/// Carries enough detail for the UI to render version transitions, per-patch
/// progress, overall progress across all patches, current speed, and ETA.
/// </summary>
public record UpdateProgress(
    string FromVersion,         // version the user is currently on (full chain start)
    string ToVersion,           // version the chain ends at (latest available)
    string PatchFromVersion,    // start version of the patch currently being applied
    string PatchToVersion,      // end version of the patch currently being applied
    int CurrentStep,            // 1-based index of the current patch
    int TotalSteps,             // total number of patches in the chain
    long PatchBytesDone,        // bytes downloaded of current patch
    long PatchBytesTotal,       // total bytes of current patch
    long OverallBytesDone,      // bytes downloaded across ALL patches so far
    long OverallBytesTotal,     // sum of sizes of all patches in the chain
    double BytesPerSecond,      // smoothed download speed
    TimeSpan? Eta);             // estimated time remaining (null if unknown)

/// <summary>
/// Sub-phases the update flow goes through for each individual patch. Drives
/// the mini-breadcrumb shown to the user (3 dots: download → verify → apply)
/// and lets the UI swap the speed label between "Download" and "Apply" so
/// the bytes/sec figure is honestly described.
/// </summary>
public enum UpdatePhase
{
    /// <summary>Idle / not started.</summary>
    None,
    /// <summary>Downloading the .tar.xz from the server.</summary>
    Download,
    /// <summary>Computing CRC32 to confirm the .tar.xz isn't corrupt.</summary>
    Verify,
    /// <summary>Backing up files about to be overwritten + extracting + applying delete list.</summary>
    Apply,
    /// <summary>This patch is finished; ready to start the next one (or all done).</summary>
    Complete,
}

/// <summary>
/// Orchestrates the full update flow, mirroring the original Java updater (v1.4):
///
///   1. Detect WoL install path (registry or config)
///   2. Fetch UpdateInfo.xml (primary, fallback to alt)
///   3. Compute MD5 of three key files (proto/tech/string XMLs)
///   4. Match against known versions to determine the current version
///   5. Determine which downloads (.tar.xz patches) are needed
///   6. For each download:
///       a. If a valid copy already exists locally, skip the download
///       b. Otherwise download with primary/alt fallback + resume
///       c. Verify CRC32
///       d. Extract with backup safety net
///       e. Apply delete list
///       f. Optionally open postUpdatePage in browser
/// </summary>
public class UpdateService
{
    public const string ProtoRelativePath = @"data\protoy.xml";
    public const string TechRelativePath = @"data\techtreey.xml";
    public const string StrRelativePath = @"data\stringtabley.xml";

    private readonly LauncherConfig _config;
    private readonly ModProfile _profile;
    private readonly UpdateInfoService _infoService;
    private readonly DownloadService _downloader;
    private readonly ArchiveService _archive;

    public UpdateService(LauncherConfig config, ModProfile profile)
    {
        _config = config;
        _profile = profile;
        _infoService = new UpdateInfoService();
        _downloader = new DownloadService();
        _archive = new ArchiveService();

        // Fast-path: if a previous session already detected this mod's
        // install path AND that location is still valid on disk, populate
        // InstallPath right now (synchronously). Two file-system syscalls
        // — Directory.Exists + File.Exists for the probe file — so this is
        // essentially free.
        //
        // The UI relies on this: when the user switches to a mod, we want
        // to show "Installed" immediately if we've seen this mod before,
        // not flash "Not installed" while the async CheckAsync does its
        // work. CheckAsync will run shortly after and refine version info,
        // pending patches, etc. — but the install-state badge is correct
        // from frame zero.
        //
        // If the cache is stale (user uninstalled the mod manually between
        // sessions), CheckAsync's full ResolveInstallPath will catch up
        // and clear InstallPath. The worst case is a one-frame "Installed
        // → Not installed" flicker, which is much rarer and less jarring
        // than the previous "Not installed → Installed" flicker that
        // happened on every single mod switch.
        var state = _config.GetState(_profile.Id);

        // 1. Cached install path. A few file-system syscalls (Directory.Exists
        //    + File.Exists for the probe file + the content marker) →
        //    essentially free. Avoids flashing "Not installed" on mod switch.
        //    IsRealInstall rejects stale entries that point at a vanilla AoE3
        //    folder — the probe file alone isn't enough (vanilla AoE3 carries
        //    data\stringtabley.xml too), so the mod's content marker
        //    (WoL: art\zulushield) is required as well when one is declared.
        var cachedPath = state.InstallPath;
        bool pathCacheHit = !string.IsNullOrWhiteSpace(cachedPath)
            && IsRealInstall(cachedPath);
        if (pathCacheHit)
        {
            InstallPath = cachedPath.TrimEnd('\\', '/');
        }

        // 2. Cached version strings. Only meaningful for mods that compute
        //    versions (i.e. WolPatcher). We synthesise placeholder
        //    VersionInfo objects carrying just the .Ver field — enough for
        //    the UI to render "Installed (v1.2.0c2)" and "Latest: 1.2.0c2"
        //    instead of the alarming "Unknown version" red badge and the
        //    "—" placeholder while CheckAsync's MD5 pass + manifest fetch
        //    run. The real VersionInfo (with TechMd5 / StrMd5 / ProtoMd5
        //    populated for matching) replaces them as soon as CheckAsync
        //    finishes — exactly one frame later for cache hits, ~1-2 s for
        //    cold sessions.
        var cachedVer = state.LastKnownVersion;
        if (pathCacheHit && !string.IsNullOrWhiteSpace(cachedVer))
        {
            CurrentVersion = new Models.VersionInfo { Ver = cachedVer };
        }

        var cachedLatest = TestChannel.Target(_profile, state, state.LastKnownLatestVersion);
        if (!string.IsNullOrWhiteSpace(cachedLatest))
        {
            LatestVersion = new Models.VersionInfo { Ver = cachedLatest };
        }

        DiagnosticLog.Write(
            $"UpdateService ctor for '{_profile.Id}': cachedPath='{cachedPath ?? "(empty)"}' " +
            $"pathCacheHit={pathCacheHit} cachedVer='{cachedVer ?? "(empty)"}' " +
            $"cachedLatest='{cachedLatest ?? "(empty)"}' -> " +
            $"InstallPath='{InstallPath ?? "(null)"}' " +
            $"CurrentVersion='{CurrentVersion?.Ver ?? "(null)"}' " +
            $"LatestVersion='{LatestVersion?.Ver ?? "(null)"}'");
    }

    /// <summary>The mod profile this service is operating on (active mod).</summary>
    public ModProfile Profile => _profile;

    // ------------------------------------------------------------------------
    // Effective settings — the profile is the source of truth, but if the
    // user has explicitly written a value into launcher-config.json (a
    // non-empty override) we honour it. Lets advanced users redirect URLs
    // without us having to expose a UI for it. Public so the UI layer can
    // use the same resolution rules instead of re-implementing them.
    // ------------------------------------------------------------------------

    public string EffectiveUpdateInfoUrl() =>
        _profile.AcceptsGlobalPayloadOverride && !string.IsNullOrWhiteSpace(_config.UpdateInfoUrl)
            ? _config.UpdateInfoUrl
            : _profile.Wol?.UpdateInfoUrl ?? "";

    public string EffectiveUpdateInfoUrlAlt() =>
        _profile.AcceptsGlobalPayloadOverride && !string.IsNullOrWhiteSpace(_config.UpdateInfoUrlAlt)
            ? _config.UpdateInfoUrlAlt
            : _profile.Wol?.UpdateInfoUrlAlt ?? "";

    public string[] EffectivePayloadZipUrls()
    {
        // User override wins (allows pointing at a private mirror). An empty
        // override array means "no override" — fall through to the profile.
        // Only for the profile the override was written for — see AcceptsGlobalPayloadOverride.
        if (_profile.AcceptsGlobalPayloadOverride
            && _config.PayloadZipUrls != null && _config.PayloadZipUrls.Length > 0)
            return _config.PayloadZipUrls;
        return _profile.Wol?.PayloadZipUrls ?? System.Array.Empty<string>();
    }

    /// <summary>
    /// GitHub repo (<c>owner/repo</c>) the launcher scans for community
    /// translations of the active mod. Returns empty when the active mod
    /// doesn't participate in the translation system.
    /// </summary>
    /// <remarks>
    /// The PROFILE decides participation: a mod only has community
    /// translations if its <see cref="ModProfile.Translations"/> block
    /// declares a repo. The stock base game (and any mod without a
    /// Translations block) returns "" so it shows no packs — we must NOT
    /// fall back to the global, WoL-centric <c>config.TranslationsRepo</c>
    /// for those, or every mod would inherit WoL's Spanish pack and could
    /// overwrite its own data files with WoL strings. For a participating
    /// mod, the global override still wins (lets a power user point WoL at
    /// a fork/mirror); otherwise the profile's own repo is used.
    /// </remarks>
    public string EffectiveTranslationsRepo()
    {
        var profileRepo = _profile.Translations?.Repo;
        if (string.IsNullOrWhiteSpace(profileRepo))
            return "";
        // Master off-switch disables the legacy releases path too.
        if (_config.CommunityTranslationsDisabled)
            return "";
        return !string.IsNullOrWhiteSpace(_config.TranslationsRepo)
            ? _config.TranslationsRepo!
            : profileRepo!;
    }

    /// <summary>
    /// The folder repos to scan for community translations of the active mod:
    /// the profile's own <see cref="TranslationsSettings.FolderRepo"/> (the
    /// default) FIRST, then the user's <see cref="LauncherConfig.ExtraTranslationsFolderRepos"/>
    /// (de-duplicated, default excluded). All are fetched and their packs merged.
    /// </summary>
    /// <remarks>
    /// Participation gate first: a mod with no <see cref="ModProfile.Translations"/>
    /// block returns an EMPTY list regardless of the user's extra repos — so
    /// pointing the launcher at a repo can't inject foreign strings into a mod
    /// that opted out (the stock base game shows no packs). The master
    /// <see cref="LauncherConfig.CommunityTranslationsDisabled"/> switch also
    /// yields an empty list. Order matters: the default is first so its metadata
    /// wins on id collision and it ranks as "newest" in OrderForDisplay.
    /// </remarks>
    public IReadOnlyList<string> EffectiveTranslationsFolderRepos()
    {
        if (_profile.Translations == null) return Array.Empty<string>();
        if (_config.CommunityTranslationsDisabled) return Array.Empty<string>();

        var list = new List<string>();
        var def = _profile.Translations.FolderRepo;
        if (!string.IsNullOrWhiteSpace(def))
            list.Add(def!);
        foreach (var r in _config.GetExtraTranslationsFolderRepos())
            if (!list.Contains(r, StringComparer.OrdinalIgnoreCase))
                list.Add(r);
        return list;
    }

    /// <summary>
    /// Every source this mod's translations are read from, in fetch order: the profile's own
    /// folder repository and its own releases (OFFICIAL — decided by identity, never by position
    /// in a list), then every source the player added, repositories and index links alike.
    /// Sources are launcher-wide; each pack's <c>targetMod</c> decides which mod shows it.
    /// </summary>
    /// <remarks>
    /// Same participation gate as <see cref="EffectiveTranslationsFolderRepos"/>: a mod with no
    /// Translations block, or the master switch off, yields <see cref="TranslationSources.Empty"/>
    /// — an added source can't inject packs into a mod that doesn't take translations.
    /// </remarks>
    public TranslationSources EffectiveTranslationSources()
    {
        var tx = _profile.Translations;
        if (tx == null || _config.CommunityTranslationsDisabled) return TranslationSources.Empty;

        var list = new List<(TranslationSourceRef, bool)>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(TranslationSourceRef source, bool official)
        {
            if (seen.Add(source.Key)) list.Add((source, official));
        }

        if (TranslationSourceRef.TryNormalizeRepo(tx.FolderRepo ?? "", out var folder))
            Add(TranslationSourceRef.Repo(folder), true);
        if (TranslationSourceRef.TryNormalizeRepo(EffectiveTranslationsRepo(), out var releases))
            Add(TranslationSourceRef.Releases(releases),
                string.Equals(releases, (tx.Repo ?? "").Trim(), StringComparison.OrdinalIgnoreCase));
        foreach (var r in _config.GetExtraTranslationsFolderRepos())
            if (TranslationSourceRef.TryNormalizeRepo(r, out var repo))
                Add(TranslationSourceRef.Repo(repo), false);
        foreach (var u in _config.GetExtraTranslationIndexUrls())
            Add(TranslationSourceRef.IndexUrl(u), false);
        return new TranslationSources(list);
    }

    /// <summary>
    /// True when the last <see cref="CheckAsync"/> cleared an active translation the disk proved
    /// wasn't applied, so the UI can rebuild its Language tab.
    /// </summary>
    public bool StaleTranslationCleared { get; private set; }

    /// <summary>
    /// The "in use" mark is a note the launcher wrote when a copy succeeded; it survives a
    /// reinstall, a change of folder, an update that put English back. This checks it against
    /// the disk (<see cref="TranslationService.AssessApplied"/>) and CLEARS it when the pack is
    /// provably not applied — it never applies anything. Mixed or unreadable results change
    /// nothing. The comparison runs off the caller's thread; the decision runs back on it, and
    /// only if the player didn't apply or revert something in the meantime.
    /// </summary>
    private async Task ReconcileStaleActiveTranslationAsync(bool valid, CancellationToken ct)
    {
        StaleTranslationCleared = false;
        try
        {
            if (!valid || _profile.Translations == null || string.IsNullOrEmpty(InstallPath)) return;
            if (!_config.Mods.TryGetValue(_profile.Id, out var state)) return;
            var id = state.ActiveTranslationId;
            if (string.IsNullOrEmpty(id)) return;
            // A different copy is being checked than the one the note belongs to.
            if (!ModState.PathEquals(state.InstallPath, InstallPath)) return;

            var hash = state.ActiveTranslationContentHash;
            var source = state.ActiveTranslationSource;
            var installPath = InstallPath;
            var profile = _profile;
            var (verdict, installedHash) = await Task.Run(() =>
            {
                var ts = TranslationService.ForProfile(installPath, profile);
                var v = ts.AssessApplied(id);
                var h = v == TranslationAppliedState.Applied
                    ? TranslationCompat.EffectiveContentHash(ts.GetInstalled(id))
                    : "";
                return (v, h);
            }, ct);
            DiagnosticLog.Write($"Translation check: '{id}' is {verdict} on disk.");

            if (!string.Equals(state.ActiveTranslationId, id, StringComparison.Ordinal)
                || !string.Equals(state.ActiveTranslationContentHash, hash, StringComparison.Ordinal)
                || !string.Equals(state.ActiveTranslationSource, source, StringComparison.Ordinal))
                return;

            if (verdict == TranslationAppliedState.NotApplied)
            {
                state.ClearActiveTranslation();
                _config.Save();
                StaleTranslationCleared = true;
                DiagnosticLog.Write($"Translation '{id}' was marked active but isn't on disk — cleared (English is live).");
            }
            else if (verdict == TranslationAppliedState.Applied && string.IsNullOrEmpty(hash)
                     && !string.IsNullOrEmpty(installedHash))
            {
                state.ActiveTranslationContentHash = installedHash;
                _config.Save();
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Translation check failed (non-fatal): {ex.Message}");
        }
    }

    /// <summary>True while a download is paused.</summary>
    public bool IsPaused
    {
        get => _downloader.Pause;
        set => _downloader.Pause = value;
    }

    /// <summary>The currently detected install path (set during CheckAsync).</summary>
    public string? InstallPath { get; private set; }

    /// <summary>The currently detected mod version (set during CheckAsync).</summary>
    public VersionInfo? CurrentVersion { get; private set; }

    /// <summary>The latest available version on the server.</summary>
    public VersionInfo? LatestVersion { get; private set; }

    /// <summary>
    /// Set by <see cref="ApplyUpdatesAsync"/> when a just-updated mod's active
    /// translation was reverted to English for incompatibility. The UI reads it
    /// after the update to notify the user, then clears it. Null when nothing
    /// was reverted.
    /// </summary>
    public Models.TranslationRevertNotice? LastTranslationRevertNotice { get; set; }

    /// <summary>Result of a check operation.</summary>
    /// <param name="Degraded">
    /// True when this result was synthesised from LOCAL state because the network
    /// was unreachable (offline) — see <see cref="BuildOfflineResult"/>. The UI
    /// applies it (so PLAY renders from the local install) but MUST NOT cache it, or
    /// a later online re-check this session would replay the stale offline result and
    /// never surface the real updates. Defaults to false: a normal online result.
    /// </param>
    public record CheckResult(
        UpdateInfo Info,
        VersionInfo? CurrentVersion,
        VersionInfo? LatestVersion,
        List<DownloadInfo> PendingDownloads,
        bool IsValidInstall,
        bool Degraded = false);

    /// <summary>
    /// Step 1: detect install + fetch manifest + figure out what needs updating.
    ///
    /// Offline-resilient by design: the LOCAL install detection never touches the
    /// network, and the network-touching core is wrapped so that ANY connectivity
    /// failure degrades to a local-state result (<see cref="BuildOfflineResult"/>)
    /// instead of throwing. This is GLOBAL — it covers every
    /// <see cref="ModUpdateMechanism"/>, present or future, not just the WoL patcher
    /// that fetches a manifest today — so "the launcher works offline" holds for all
    /// mods. Mirrors <c>LauncherUpdateService.CheckAsync</c>, which likewise never
    /// throws on a network error.
    /// </summary>
    public async Task<CheckResult> CheckAsync(
        IProgress<string>? status = null,
        CancellationToken ct = default,
        string? forceInstallPath = null)
    {
        DiagnosticLog.WriteSection("CheckAsync");

        // Local-only detection (no network): compute it BEFORE the guarded core so
        // `valid` — the on-disk truth — is available to the offline fallback.
        // `forceInstallPath` is a folder the user just picked in the manual folder
        // picker (already content-validated): it's adopted directly so a valid pick
        // is honoured even if the normal cached-path resolution can't see it.
        status?.Report(Strings.Format("StatusDetectingInstall", _profile.DisplayName));
        InstallPath = ResolveInstallPath(forceInstallPath);
        // The full gate, deliberately: this `valid` becomes CheckResult.IsValidInstall,
        // which drives _modIsInstalled and therefore the PLAY-vs-INSTALL CTA. On the
        // probe file alone it was LOOSER than the resolution above, so a path arriving
        // from a route that skips the content gate (registry, broad scan) could still
        // read as a real install and offer PLAY for a folder the game can't run.
        bool valid = IsRealInstall(InstallPath);
        DiagnosticLog.Write($"Install path detected: '{InstallPath}' (valid: {valid})");

        // Broad fallback (OFF the UI thread): when the cheap resolution above
        // (cache, registry, near-AoE3 scan) found nothing, the mod may be
        // installed somewhere unrelated to a detected AoE3 install — another
        // drive, an arbitrary folder, or AoE3 itself wasn't detected. This scan
        // is expensive, so it runs at most ONCE per session per profile
        // (s_broadScanAttempted), only for isolated-folder mods with a content
        // marker (so it can't false-positive on vanilla AoE3), and never for the
        // stock game. The on-demand "search" button bypasses this guard.
        if (!valid && ShouldBroadScan() && s_broadScanAttempted.Add(_profile.Id))
        {
            status?.Report(Strings.Format("StatusDetectingInstall", _profile.DisplayName));
            var found = await Task.Run(() => BroadFallbackScan(ct), ct);
            if (!string.IsNullOrEmpty(found))
            {
                InstallPath = found;
                // Same gate as above. This site used to ask only the probe-file half,
                // which happened to be harmless (BroadFallbackScan validates its hits)
                // but is exactly how the two halves drift apart.
                valid = IsRealInstall(InstallPath);
                DiagnosticLog.Write($"Broad fallback resolved install: '{InstallPath}' (valid: {valid})");
            }
        }

        // A stale "in use" translation (the id outlived a reinstall or a move, or an update put
        // English back) is cleared here, where InstallPath is final and before anything reads it.
        await ReconcileStaleActiveTranslationAsync(valid, ct);

        try
        {
            // "Online" is reported by the actual network calls (UpdateInfoService for
            // WolPatcher, plus the catalog / self-update checks). The non-WolPatcher
            // mechanisms short-circuit with NO network, so returning from the core is
            // NOT evidence we reached the internet — don't report success here.
            return await CheckCoreAsync(valid, status, ct);
        }
        catch (OperationCanceledException)
        {
            // User cancellation surfaces as "cancelled", never "offline".
            throw;
        }
        catch (Exception ex)
        {
            // A cancellation that landed inside UpdateInfoService's UNFILTERED inner
            // catch is rewrapped as InvalidOperationException; rethrow it as
            // cancellation here so it isn't mistaken for offline.
            ct.ThrowIfCancellationRequested();

            // Network unreachable (offline / server down / proxy blocked): don't throw
            // away the locally-known install. Record the observed offline state and
            // return a local-only result so PLAY works and we simply don't offer
            // updates we can't verify. Returning here also skips the version
            // persistence in the core, so a good cached LastKnownVersion is preserved.
            ConnectivityState.ReportFailure(ex);
            DiagnosticLog.Write(
                $"CheckAsync: network unreachable, degrading to local state: {ex.Message}");
            return BuildOfflineResult(valid);
        }
    }

    /// <summary>
    /// The network-touching core of <see cref="CheckAsync"/>, split out so the public
    /// method can wrap it in one try/catch and degrade ANY mechanism's network failure
    /// to a local-state result. <paramref name="valid"/> is the already-computed
    /// on-disk validity.
    /// </summary>
    private async Task<CheckResult> CheckCoreAsync(
        bool valid, IProgress<string>? status, CancellationToken ct)
    {
        // Short-circuit for mods that don't have a WoL-style updater (e.g.
        // Improvement Mod, which ships its own external patcher). We still
        // detect the install path so the PLAY button works and the gear
        // menu can open the right folder, but we skip the manifest fetch
        // and version match — those are WoL-specific concepts.
        //
        // GitHubReleases is a special case: the version IS the catalog's
        // approved release tag (no MD5-of-files calculus), and the
        // currently-installed tag was persisted into ModState at install
        // time. Both are cheap synchronous lookups, so we surface them in
        // the StatusCard instead of leaving "—" / "—" — the rendering path
        // already reads CurrentVersion/LatestVersion uniformly.
        if (_profile.UpdateMechanism != ModUpdateMechanism.WolPatcher)
        {
            DiagnosticLog.Write(
                $"Profile '{_profile.Id}' uses '{_profile.UpdateMechanism}'; skipping manifest fetch.");

            if (_profile.UpdateMechanism == ModUpdateMechanism.GitHubReleases)
            {
                var gh = _profile.GitHubReleases;
                var ghTag = gh?.ApprovedReleaseTag ?? "";
                var ghState = _config.GetState(_profile.Id);
                var ghInstalled = ghState.LastKnownVersion;
                string? newETag = null;
                bool ghDirty = false;

                // Follow-latest: resolve "latest" from the modder's newest
                // stable release instead of the catalog-pinned tag, so a new
                // release reaches users with no catalog PR. External hosting
                // is excluded (its SHA-256 only covers the approved tag).
                // GetLatestReleaseTagAsync never throws (except cancel) —
                // deliberately, so a rate-limit 403 or API blip degrades ONLY
                // this bonus, not the whole check (which would fall to
                // BuildOfflineResult and hide even the approved-tag update).
                // Fallback chain: fresh tag (200) → cached tag (304 or
                // failure) → approved tag.
                bool followLatest = gh is { FollowLatest: true }
                    && !string.IsNullOrWhiteSpace(gh.SourceRepo)
                    && string.IsNullOrEmpty(gh.ExternalAssetUrlTemplate);
                if (followLatest)
                {
                    // The cached tag+ETag belong to ONE repo. When the catalog
                    // migrates a mod elsewhere, that pair is stale in the worst
                    // possible way: the old ETag still matches the OLD repo, so
                    // asking it again returns 304 → no fresh tag → we fall back to
                    // the cached (old-repo) tag and the user NEVER sees the new
                    // version, with nothing logged as wrong. Discard the pair when
                    // the repo changed and resolve fresh — the same rule
                    // ModCatalogService.LoadFromCache applies to the catalog cache.
                    bool cacheMatchesRepo = string.Equals(
                        ghState.LatestReleaseRepo, gh!.SourceRepo, StringComparison.OrdinalIgnoreCase);
                    if (!cacheMatchesRepo
                        && (!string.IsNullOrEmpty(ghState.LastKnownLatestVersion)
                            || !string.IsNullOrEmpty(ghState.LatestReleaseETag)))
                    {
                        DiagnosticLog.Write(
                            $"GitHubReleases: cached latest-release pair belongs to " +
                            $"'{ghState.LatestReleaseRepo}' but the mod now points at " +
                            $"'{gh.SourceRepo}' — discarding it and resolving fresh.");
                    }

                    var cachedTag = cacheMatchesRepo ? ghState.LastKnownLatestVersion : "";
                    // Only send the ETag when we still hold the tag it vouches
                    // for — a 304 has no body, so a lone ETag would leave us
                    // tagless.
                    var etag = !string.IsNullOrEmpty(cachedTag) ? ghState.LatestReleaseETag : null;
                    var latestRelease = await new GitHubReleaseDownloader()
                        .GetLatestReleaseTagAsync(gh!.SourceRepo, etag, ct);
                    if (!string.IsNullOrEmpty(latestRelease.Tag))
                    {
                        ghTag = latestRelease.Tag!;
                        newETag = latestRelease.ETag;
                    }
                    else if (!string.IsNullOrEmpty(cachedTag))
                    {
                        ghTag = cachedTag; // 304-confirmed, or last known good
                    }
                }

                // The installed version of a GitHubReleases mod is only ever a
                // string WE stamped at install time — there's no manifest to read
                // it back from, so a mod detected on disk, updated by hand, or
                // migrated to another repo has no usable version and can never be
                // compared against the latest (i.e. never gets offered an update).
                // Identify it for real by CRC-matching a few local files against
                // the releases' zip indexes, read remotely via range requests
                // (~250 KB per release, on the asset CDN — no API budget).
                //
                // Runs ONLY when the stored version is missing or isn't a real tag
                // of the current repo, so it costs nothing on a healthy install and
                // never repeats: the identified tag is persisted below.
                // Test versions (off by default): the list of releases says which there are. ghTag stays the
                // stable one; what is offered comes from both (TestChannel.Target).
                if (gh != null) TestChannel.ForgetIfMoved(ghState, gh.SourceRepo);
                if (TestChannel.On(_profile, ghState))
                {
                    // Against another stable version the comparison is another, and a 304 carries no list.
                    bool same = string.Equals(ghState.TestReleasesFor, ghTag, StringComparison.OrdinalIgnoreCase);
                    var list = await new GitHubReleaseDownloader()
                        .TryListReleasesAsync(gh!.SourceRepo, same ? ghState.TestReleasesETag : null, ct);
                    if (list.Releases != null)
                    {
                        TestChannel.Learn(ghState, gh.SourceRepo, list.Releases, ghTag, list.ETag);
                        ghDirty = true;
                    }
                }

                if (valid && !string.IsNullOrWhiteSpace(gh?.SourceRepo)
                    && string.IsNullOrEmpty(gh!.ExternalAssetUrlTemplate)
                    // The stable one, or one of the test ones: already known to be a real version.
                    && !string.Equals(ghInstalled, ghTag, StringComparison.OrdinalIgnoreCase)
                    && !(TestChannel.On(_profile, ghState) && TestChannel.IsTest(ghState, ghInstalled))
                    && NeedsVersionIdentification(ghInstalled, ghTag))
                {
                    var identified = await TryIdentifyInstalledVersionAsync(gh, ct);
                    if (!string.IsNullOrEmpty(identified))
                    {
                        ghInstalled = identified!;
                        ghState.LastKnownVersion = identified!;
                        try { _config.Save(); }
                        catch (Exception ex)
                        {
                            DiagnosticLog.Write($"Failed to persist identified version: {ex.Message}");
                        }
                    }
                }

                var ghTarget = TestChannel.Target(_profile, ghState, ghTag);
                LatestVersion = !string.IsNullOrEmpty(ghTarget)
                    ? new VersionInfo { Ver = ghTarget }
                    : null;
                CurrentVersion = (!string.IsNullOrEmpty(ghInstalled) && valid)
                    ? new VersionInfo { Ver = ghInstalled }
                    : null;

                // Mirror the WolPatcher path: persist LastKnownLatestVersion
                // so a cold-start UI render sees the right "Latest" before
                // the next CheckAsync runs — and, for follow-latest mods, so
                // the synchronous resolvers (EffectiveGitHubTag) know which
                // tag to install. The installed tag is persisted separately
                // at install time, so we don't touch it here.
                if (!string.IsNullOrEmpty(ghTag) && ghState.LastKnownLatestVersion != ghTag)
                {
                    ghState.LastKnownLatestVersion = ghTag;
                    ghDirty = true;
                }
                if (!string.IsNullOrEmpty(newETag) && ghState.LatestReleaseETag != newETag)
                {
                    ghState.LatestReleaseETag = newETag;
                    ghDirty = true;
                }
                // Stamp WHICH repo the pair above came from, so a later catalog
                // migration can tell the cache is stale. Only for follow-latest
                // mods — they're the only ones that populate the pair.
                var ghRepo = _profile.GitHubReleases?.SourceRepo ?? "";
                if (!string.IsNullOrEmpty(ghTag) && !string.IsNullOrEmpty(ghRepo)
                    && ghState.LatestReleaseRepo != ghRepo)
                {
                    ghState.LatestReleaseRepo = ghRepo;
                    ghDirty = true;
                }
                if (ghDirty)
                {
                    try { _config.Save(); }
                    catch (Exception ex)
                    {
                        DiagnosticLog.Write($"Failed to persist GH latest-version cache: {ex.Message}");
                    }
                }

                DiagnosticLog.Write(
                    $"GitHubReleases: CurrentVersion='{CurrentVersion?.Ver ?? "(null)"}' " +
                    $"LatestVersion='{LatestVersion?.Ver ?? "(null)"}'");

                return new CheckResult(
                    new UpdateInfo(), CurrentVersion, LatestVersion,
                    new List<DownloadInfo>(), valid);
            }

            CurrentVersion = null;
            LatestVersion = null;
            return new CheckResult(new UpdateInfo(), null, null, new List<DownloadInfo>(), valid);
        }

        status?.Report(Strings.Get("StatusFetchingManifest"));
        // cacheKey: keeps the last VALIDATED manifest per mod, so a flaky host can't
        // leave a good install with no known version (see UpdateInfoService.IsUsable).
        var info = await _infoService.FetchAsync(
            EffectiveUpdateInfoUrl(), EffectiveUpdateInfoUrlAlt(), ct, _profile.Id);

        VersionInfo? current = null;
        if (valid)
        {
            status?.Report(Strings.Get("StatusIdentifyingVersion"));
            current = await DetectCurrentVersionAsync(InstallPath!, info.Versions, ct);
        }

        // The XML lists versions in descending order (newest first), so the
        // latest available version is the FIRST element.
        var latest = info.Versions.FirstOrDefault();
        DiagnosticLog.Write($"Detected local version: {current?.Ver ?? "(NO MATCH)"}");
        DiagnosticLog.Write($"Latest server version: {latest?.Ver ?? "(none)"}");
        if (current != null)
            DiagnosticLog.Write($"current.MinReqDownload = {current.MinReqDownload}");

        var pending = ComputePendingDownloads(info, current);
        DiagnosticLog.Write($"Pending downloads: {pending.Count}");
        foreach (var d in pending)
            DiagnosticLog.Write($"  -> id={d.Id} version={d.Version} size={d.Size}");

        CurrentVersion = current;
        LatestVersion = latest;

        // Persist the just-detected versions into per-mod state so the next
        // mod switch back to this profile can render the badges correctly
        // from frame zero (see ctor's cache-hit logic).
        //   * Current version: only saved when we actually identified one;
        //     leaving the cache stale on a failed detection is fine, the
        //     constructor's IsRealInstall gate prevents misleading the
        //     user, and the next successful CheckAsync will repair it.
        //   * Latest version: saved whenever the manifest fetch returns
        //     something — it's a server-side fact that doesn't depend on
        //     the local install being detected.
        var modState = _config.GetState(_profile.Id);
        bool dirty = false;

        if (current != null && valid && modState.LastKnownVersion != current.Ver)
        {
            modState.LastKnownVersion = current.Ver;
            dirty = true;
        }
        if (latest != null && !string.IsNullOrEmpty(latest.Ver)
            && modState.LastKnownLatestVersion != latest.Ver)
        {
            modState.LastKnownLatestVersion = latest.Ver;
            dirty = true;
        }
        if (dirty)
        {
            try { _config.Save(); }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Failed to persist version cache: {ex.Message}");
            }
        }

        return new CheckResult(info, current, latest, pending, valid);
    }

    /// <summary>
    /// Builds the local-only <see cref="CheckResult"/> returned when the network is
    /// unreachable. Gathers the local inputs (cached ModState + install manifest) and
    /// delegates to the pure <see cref="BuildOfflineResultData"/>.
    /// </summary>
    /// <summary>
    /// Cheap pre-gate for the fingerprint pass, so a healthy install pays NOTHING
    /// (not even an API call). Only an unknown version, or one that isn't the
    /// latest, is worth investigating — the deeper "is this even a real tag of
    /// this repo?" test needs the release list and lives in
    /// <see cref="TryIdentifyInstalledVersionAsync"/>.
    /// </summary>
    private static bool NeedsVersionIdentification(string installed, string latest)
    {
        if (string.IsNullOrEmpty(installed)) return true;
        return !string.Equals(installed, latest, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Work out which release is actually installed. Returns null when it can't
    /// tell, or when the stored version is already a genuine tag of this repo
    /// (nothing to fix).
    ///
    /// SELF-TERMINATING by design: the caller persists whatever we return, which
    /// makes the stored version a real tag, so the next check exits at the
    /// membership test below instead of fingerprinting again. Without that
    /// property this would re-run on every single check for anyone who simply
    /// hasn't updated yet.
    ///
    /// Non-fatal throughout — a failure here must never break a version check.
    /// </summary>
    private async Task<string?> TryIdentifyInstalledVersionAsync(
        GitHubReleasesSettings gh, CancellationToken ct)
    {
        try
        {
            var installPath = InstallPath;
            if (string.IsNullOrEmpty(installPath)) return null;

            var state = _config.GetState(_profile.Id);
            var (candidates, tags) = await new GitHubReleaseDownloader()
                .ListReleaseCandidatesAsync(
                    gh.SourceRepo, ModVersionFingerprint.MaxCandidates, TestChannel.On(_profile, state), ct);
            if (candidates.Count == 0) return null;

            // Already a real tag of THIS repo → the stored version is trustworthy
            // (the user is simply behind), so don't spend range reads on it.
            var installed = state.LastKnownVersion;
            if (!string.IsNullOrEmpty(installed)
                && tags.Contains(installed, StringComparer.OrdinalIgnoreCase))
                return null;

            return await ModVersionFingerprint.IdentifyAsync(installPath, candidates, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Version identification failed for '{_profile.Id}': {ex.Message}");
            return null;
        }
    }

    private CheckResult BuildOfflineResult(bool valid)
    {
        var state = _config.GetState(_profile.Id);
        InstallManifest? manifest = null;
        if (valid && !string.IsNullOrEmpty(InstallPath))
        {
            try { manifest = InstallManifest.TryLoad(InstallPath!); }
            catch { /* best-effort local read; absence just means no manifest version */ }
        }
        var result = BuildOfflineResultData(state, manifest, valid);
        // Keep the service's cached version properties consistent with what we surface.
        CurrentVersion = result.CurrentVersion;
        LatestVersion = result.LatestVersion;
        return result;
    }

    /// <summary>
    /// Pure construction of the offline <see cref="CheckResult"/> (no I/O, no
    /// network), exposed internal for testing. When the install is valid,
    /// CurrentVersion is non-null — preferring the cached LastKnownVersion, then the
    /// install manifest's stamped version, then an empty marker — so the UI renders
    /// PLAY (not Install) for an installed mod it simply couldn't version-check.
    /// LatestVersion == CurrentVersion (we can't know a newer one offline, and equal
    /// versions render a clean "up to date" status instead of a misleading "reinstall
    /// from the website" one). PendingDownloads is empty: with no manifest we can't
    /// compute or verify an update, so we don't nag about one. Degraded = true so the
    /// caller does not cache it.
    /// </summary>
    internal static CheckResult BuildOfflineResultData(
        ModState state, InstallManifest? manifest, bool valid)
    {
        VersionInfo? current = null;
        if (valid)
        {
            string ver = state.LastKnownVersion;
            if (string.IsNullOrEmpty(ver))
                ver = manifest?.Version ?? "";
            current = new VersionInfo { Ver = ver };
        }
        return new CheckResult(
            new UpdateInfo(), current, current, new List<DownloadInfo>(), valid, Degraded: true);
    }

    /// <summary>
    /// Pure rule for which GitHub tag a GitHubReleases mod should install /
    /// update to when the user made no explicit version choice. Static and
    /// network-free (testable): follow-latest reads the CACHED latest tag
    /// (<see cref="ModState.LastKnownLatestVersion"/>, written by CheckAsync)
    /// so the synchronous install/update resolvers never do I/O. External
    /// hosting is excluded INSIDE this rule — the catalog-pinned SHA-256 only
    /// covers the approved tag, and centralizing the exclusion here means
    /// <c>ResolveAssetAsync</c>'s external branch can never receive a
    /// non-approved tag from a default path.
    /// </summary>
    public static string ResolveEffectiveGitHubTag(GitHubReleasesSettings? gh, string? cachedLatest)
    {
        var approved = gh?.ApprovedReleaseTag ?? "";
        if (gh == null || !gh.FollowLatest) return approved;
        if (!string.IsNullOrEmpty(gh.ExternalAssetUrlTemplate)) return approved;
        return string.IsNullOrWhiteSpace(cachedLatest) ? approved : cachedLatest;
    }

    /// <summary>The recommended version of a mod: what every copy without the test channel goes to.</summary>
    internal static string RecommendedTag(ModProfile profile, ModState state)
        => ResolveEffectiveGitHubTag(profile.GitHubReleases, state.LastKnownLatestVersion);

    /// <summary>The version THIS copy goes to by default (<see cref="TestChannel.Target"/>).</summary>
    internal static string EffectiveTag(ModProfile profile, ModState state)
        => TestChannel.Target(profile, state, RecommendedTag(profile, state));

    /// <summary>
    /// Step 2: actually apply all pending downloads, reporting rich progress.
    /// </summary>
    public async Task ApplyUpdatesAsync(
        List<DownloadInfo> downloads,
        IProgress<UpdateProgress>? progress = null,
        IProgress<string>? status = null,
        IProgress<UpdatePhase>? phase = null,
        CancellationToken ct = default,
        Action? beforeFirstWrite = null)
    {
        if (string.IsNullOrEmpty(InstallPath))
            throw new InvalidOperationException(Strings.Get("ErrInstallPathMissing"));
        bool wroteAny = false;

        // Derived from AppPaths.InstallTempRoot, not rebuilt inline: this is the folder
        // the antivirus-exclusion advice names, and patches land here too — a .tar.xz
        // extracted into it is exposed to the same Defender false positive an install is.
        // A second copy of the path could drift and leave the advice pointing at a folder
        // updates no longer use, which fails silently.
        var tempDir = AppPaths.InstallTempRoot;
        Directory.CreateDirectory(tempDir);

        // Pre-compute totals so we can show overall progress across all patches.
        long overallBytesTotal = downloads.Sum(d => d.Size);
        long overallBytesDoneFromCompletedPatches = 0;
        var speedTracker = new SpeedTracker();

        string fromVersion = CurrentVersion?.Ver ?? "?";
        string toVersion = LatestVersion?.Ver ?? "?";

        // Accumulates the install-relative paths every patch in this session wrote
        // (created + overwritten), so the post-update step can re-fingerprint
        // exactly what changed and keep a patched install verifiable.
        var touchedByPatches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Engine files present before any patch, so the re-stamp can tell a file a delete list
        // removed from one that was already missing (EngineBaseline).
        var engineBefore = EngineBaseline.SnapshotExisting(InstallPath);

        for (int i = 0; i < downloads.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var dl = downloads[i];
            int stepIndex = i;
            int humanStep = i + 1;

            // Resolve the "from" version of this specific patch by looking up
            // the version with MinReqDownload == dl.Id - 1 in the chain.
            // If we can't find one, fall back to the previous patch's target.
            string patchFromVersion = i == 0
                ? fromVersion
                : downloads[i - 1].Version;
            string patchToVersion = string.IsNullOrEmpty(dl.Version) ? "?" : dl.Version;

            var archivePath = Path.Combine(tempDir, $"update_{dl.Id}.tar.xz");

            // Helper that builds an UpdateProgress snapshot reflecting the
            // current state of the operation. Captured by reference in the
            // download callback below.
            void Report(long patchBytesDone, long patchBytesTotal)
            {
                long overallDone = overallBytesDoneFromCompletedPatches + patchBytesDone;
                speedTracker.Sample(overallDone);
                var eta = speedTracker.EstimateTimeRemaining(overallBytesTotal - overallDone);
                progress?.Report(new UpdateProgress(
                    FromVersion: fromVersion,
                    ToVersion: toVersion,
                    PatchFromVersion: patchFromVersion,
                    PatchToVersion: patchToVersion,
                    CurrentStep: humanStep,
                    TotalSteps: downloads.Count,
                    PatchBytesDone: patchBytesDone,
                    PatchBytesTotal: patchBytesTotal,
                    OverallBytesDone: overallDone,
                    OverallBytesTotal: overallBytesTotal,
                    BytesPerSecond: speedTracker.BytesPerSecond,
                    Eta: eta));
            }

            // ---- 1. Skip download if a valid .tar.xz already exists ----
            // Saves bandwidth and time when a previous run downloaded the file
            // but crashed or was cancelled before extraction completed.
            bool needsDownload = true;
            if (File.Exists(archivePath) && !string.IsNullOrEmpty(dl.Crc32))
            {
                phase?.Report(UpdatePhase.Verify);
                status?.Report(Strings.Format("StatusVerifyingExisting", dl.Id));
                var existingCrc = await HashService.ComputeCrc32Async(archivePath, ct);
                if (CrcMatches(existingCrc, dl.Crc32))
                {
                    DiagnosticLog.Write(
                        $"Skipping download of #{dl.Id}: already present locally with valid CRC32.");
                    needsDownload = false;
                    Report(dl.Size, dl.Size);
                }
                else
                {
                    DiagnosticLog.Write(
                        $"Local file #{dl.Id} has invalid CRC ({existingCrc} vs {dl.Crc32}); will re-download.");
                    File.Delete(archivePath);
                }
            }

            // ---- 2. Download (if needed) ----
            if (needsDownload)
            {
                phase?.Report(UpdatePhase.Download);
                status?.Report(Strings.Format("StatusDownloading", dl.Id, patchToVersion));

                var dlProgress = new Progress<DownloadProgress>(p =>
                    Report(p.BytesReceived, Math.Max(p.TotalBytes, dl.Size)));

                await _downloader.DownloadWithFallbackAsync(
                    dl.Link, dl.AltLink, archivePath, dlProgress, ct);

                // ---- 3. Verify CRC32 of the freshly downloaded file ----
                phase?.Report(UpdatePhase.Verify);
                status?.Report(Strings.Format("StatusVerifyingDownload", dl.Id));
                if (!string.IsNullOrEmpty(dl.Crc32))
                {
                    var actual = await HashService.ComputeCrc32Async(archivePath, ct);
                    if (!CrcMatches(actual, dl.Crc32))
                    {
                        throw new InvalidDataException(
                            Strings.Format("ErrCorruptDownload", dl.Id, dl.Crc32, actual));
                    }
                }
            }

            // ---- 4. Extract with backup ----
            phase?.Report(UpdatePhase.Apply);
            status?.Report(Strings.Format("StatusApplying", dl.Id));
            var backupDir = Path.Combine(InstallPath, $"upd_backup_{dl.Id}");

            var extractStatus = new Progress<string>(s => status?.Report(s));

            // Forward archive-level extract progress to the same UpdateProgress
            // pipeline the download phase uses, so the bar keeps moving while
            // SharpCompress is decompressing the .tar.xz instead of freezing
            // at 100% from the download. We map BytesRead/BytesTotal from the
            // archive to PatchBytesDone/PatchBytesTotal so the existing UI
            // bindings (PatchProgress, PatchBytesText) light up automatically.
            var extractByteProgress = new Progress<ArchiveExtractProgress>(p =>
            {
                Report(p.BytesRead, p.BytesTotal);
            });

            // The first byte written into the install (everything before it downloaded and
            // verified). The caller records the operation here, so a cancelled download
            // never reads as an interrupted update.
            if (!wroteAny) { wroteAny = true; beforeFirstWrite?.Invoke(); }
            var touched = await _archive.ExtractTarXzWithBackupAsync(
                archivePath, InstallPath, backupDir,
                extractStatus, extractByteProgress, ct);
            foreach (var t in touched) touchedByPatches.Add(t);

            // ---- 5. Apply delete list ----
            // The official UpdateInfo.xml gives deleteList as an install-
            // RELATIVE PATH (e.g. "etc\1013c_delete.lst") to a text file the
            // patch itself just extracted — the Java updater reads it locally
            // and deletes the listed files. We must do the same; the older
            // "download it as a URL" path silently failed for every real WoL
            // patch (the value isn't a URL), so patch deletions never applied.
            // A http(s) URL is still honoured as a fallback for other mods.
            if (!string.IsNullOrEmpty(dl.DeleteList))
            {
                try
                {
                    status?.Report(Strings.Format("StatusCleanup", dl.Id));
                    string deleteListContent;
                    if (dl.DeleteList.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                        || dl.DeleteList.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                    {
                        deleteListContent = await _downloader.DownloadStringAsync(dl.DeleteList, ct);
                    }
                    else
                    {
                        deleteListContent = ArchiveService.ReadLocalDeleteList(InstallPath, dl.DeleteList);
                    }
                    ArchiveService.ApplyDeleteList(InstallPath, deleteListContent);
                }
                catch
                {
                    // Non-fatal: the original updater also tolerates delete-list failures.
                }
            }

            // ---- 6. Cleanup ----
            try
            {
                File.Delete(archivePath);
                if (Directory.Exists(backupDir))
                    Directory.Delete(backupDir, recursive: true);
            }
            catch
            {
                // Best-effort cleanup; don't fail the update over leftover temp files.
            }

            // ---- 7. Roll forward overall progress and open post-update page ----
            overallBytesDoneFromCompletedPatches += dl.Size;
            Report(0, 0);   // signal that this patch is fully done
            phase?.Report(UpdatePhase.Complete);

            if (_config.OpenPostUpdatePages
                && !string.IsNullOrEmpty(dl.PostUpdatePage)
                && (dl.PostUpdatePage.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    || dl.PostUpdatePage.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                try
                {
                    Services.HarnessMode.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = dl.PostUpdatePage,
                        UseShellExecute = true
                    });
                }
                catch
                {
                    // Browser launch is non-critical
                }
            }
        }

        // ---- Post-update: reconcile the active translation (shared helper) ----
        // The patches just overwrote the covered files with the latest English
        // versions. ReconcileAfterUpdate re-snapshots, then re-applies a still-
        // compatible pack or reverts to English (and reports it) when not. The
        // same helper runs on the GitHubReleases re-overlay path (MainWindow).
        try
        {
            var translations = TranslationService.ForProfile(InstallPath!, _profile);
            LastTranslationRevertNotice =
                translations.ReconcileAfterUpdate(_config, _profile.Id, LatestVersion?.Ver);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Post-update translation step failed (non-fatal): {ex.Message}");
        }

        // Post-update parity hook. RemoveStaleBuildArtifacts is now a
        // no-op (the launcher installs the payload byte-faithfully and
        // strips nothing — everything it used to remove is also present
        // in a canonical setup+updater install, so removing it diverged
        // us from peers). The call is kept as the single home for the
        // "strip nothing" policy; wrapped in try/catch out of caution.
        try
        {
            NativeInstallService.RemoveStaleBuildArtifacts(_profile, InstallPath);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Post-update RemoveStaleBuildArtifacts failed (non-fatal): {ex.Message}");
        }

        // Refresh (don't discard) the manifest's per-file fingerprints so a
        // PATCHED install stays verifiable archive-by-archive — a patched WoL is
        // the normal state, and the old "clear" left it on the weak spot-check.
        // Re-fingerprint exactly what the patches touched (ArchiveService returned
        // the written set), merge into the existing overlay hashes, prune deleted
        // files, and recompute the curated engine hashes. MUST run AFTER the
        // translation reconcile above so the _originals snapshot is fresh (covered
        // files are hashed via the snapshot, localization-invariant). Non-fatal.
        try
        {
            var manifest = InstallManifest.TryLoad(InstallPath);
            if (manifest != null && touchedByPatches.Count > 0)
            {
                // Report a moving count so the end-of-update re-fingerprint pass
                // (minutes on a multi-GB install) never looks frozen at 100%.
                var rehashProgress = new Progress<VerifyService.VerifyProgress>(p =>
                {
                    if (p.Total > 0)
                        status?.Report(Strings.Format("StatusRevalidating", p.Done, p.Total));
                });
                var (overlay, engine) = NativeInstallService.RecaptureHashes(
                    InstallPath, touchedByPatches, manifest.OverlayFiles,
                    _profile.Translations?.CoveredFiles, rehashProgress, ct);
                foreach (var kv in overlay) manifest.FileHashes[kv.Key] = kv.Value;
                manifest.FileHashes = NativeInstallService.PruneMissingHashes(InstallPath, manifest.FileHashes);
                // Only the engine files a patch actually wrote get a new fingerprint; the rest keep
                // the one recorded when they were laid, so a damaged DLL stays flagged.
                manifest.EngineFileHashes =
                    EngineBaseline.Applies(_profile) && InstallIdentity.BelongsTo(manifest, _profile)
                        ? EngineBaseline.Merge(
                            manifest.EngineFileHashes, engine, touchedByPatches, manifest.FileHashes.Keys,
                            EngineBaseline.ExistsUnder(InstallPath), engineBefore.Contains)
                        : engine;

                // Re-stamp the version-KEY baseline (the 3 MD5s) + the reached version
                // TOO. KeyFileHashes was only ever stamped at install/repair, never
                // after patches, so a patched install kept the PRE-patch baseline →
                // "live files drifted" → the manifest couldn't recognize it (the exact
                // failure that made a valid, patched-to-current install read as
                // unrecognized when the UpdateInfo was stale). Computed the SAME way
                // DetectCurrentVersion reads the keys (proto/tech live, stringtabley
                // from the _originals snapshot), and only together with the version so
                // the two never disagree. LatestVersion is the version the full patch
                // chain reaches.
                if (!string.IsNullOrEmpty(LatestVersion?.Ver))
                {
                    manifest.KeyFileHashes = await ComputeRecognitionKeyHashesAsync(InstallPath, ct);
                    manifest.Version = LatestVersion!.Ver;
                }

                manifest.Save();
                DiagnosticLog.Write(
                    $"Post-update: refreshed manifest hashes — {manifest.FileHashes.Count} overlay, " +
                    $"{engine.Count} engine ({touchedByPatches.Count} files touched); " +
                    $"baseline re-stamped to version {manifest.Version}.");
            }

            // Put the user's addons back. A patch can overwrite files an addon
            // owned, which would otherwise leave it half-applied with no warning
            // — the worst outcome, since the install looks fine. Runs AFTER the
            // hash refresh above because re-applying re-captures those files
            // again with the addon's bytes. Only the files the patches wrote (or
            // deleted) are re-based: every other addon file still holds the
            // addon's bytes, and backing THOSE up lost the mod's originals.
            await ReapplyAddonsAsync(touchedByPatches, ct);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Post-update hash refresh failed (non-fatal): {ex.Message}");
        }

        status?.Report(Strings.Get("StatusAllDone"));
    }

    // ---- Helpers ----

    /// <summary>
    /// Resolve install path for the active mod profile. Priority:
    ///   1. Config (user-set or cached from previous detection)
    ///   2. Windows Registry (Inno Setup GUID — WoL only, since ModDB-style
    ///      mods like IM don't register with the OS uninstaller)
    ///   3. Disk scan: per profile install type — isolated mods are looked
    ///      for as subfolders of AoE3 installs, in-place mods are detected
    ///      by their probe file sitting inside the AoE3 folder itself.
    /// </summary>
    private string? ResolveInstallPath(string? forced = null)
    {
        var state = _config.GetState(_profile.Id);

        // Decisive diagnostic: the manual-picker "change folder" path sets
        // state.InstallPath and then calls CheckAsync, yet a report showed this
        // reading back empty. Log exactly what we read (and the forced pick) so a
        // future bundle pins the cause. Cheap, one line per check.
        DiagnosticLog.Write(
            $"ResolveInstallPath('{_profile.Id}'): cached state.InstallPath=" +
            $"'{state.InstallPath}', forced='{forced ?? "(none)"}', " +
            $"hasMultiple={state.HasMultipleInstalls}.");

        // Which translation pack is applied. A pack overwrites the live
        // stringtabley.xml, so it explains both a non-English UI and an in-menu
        // version string that lags the installed build (the pack carries the
        // strings of whatever version it was built from). The config is excluded
        // from diagnostic bundles on purpose (it holds the Discord token), so
        // without this line a bundle has no way to tell a pack is even active.
        DiagnosticLog.Write(string.IsNullOrWhiteSpace(state.ActiveTranslationId)
            ? "  active translation: (none — English)"
            : $"  active translation: '{state.ActiveTranslationId}'" +
              $" v{(string.IsNullOrWhiteSpace(state.ActiveTranslationVersion) ? "?" : state.ActiveTranslationVersion)}" +
              (string.IsNullOrWhiteSpace(state.ActiveTranslationContentHash) ? "" : $" ({state.ActiveTranslationContentHash})") +
              (string.IsNullOrWhiteSpace(state.ActiveTranslationSource) ? "" : $" from {state.ActiveTranslationSource}"));

        // 0. User-picked folder (manual folder picker). The picker already
        //    content-validated it (probe + marker), so adopt it DIRECTLY here
        //    instead of relying on the cached-path read below — that read was
        //    observed returning empty for a folder the picker had just Matched,
        //    leaving a valid manual pick un-adopted. Re-validate defensively; an
        //    invalid `forced` falls through to normal resolution (we never adopt a
        //    folder that isn't a real install of this mod).
        if (!string.IsNullOrWhiteSpace(forced) && IsRealInstall(forced))
        {
            var picked = forced.TrimEnd('\\', '/');
            state.InstallPath = picked;
            try { _config.Save(); }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Failed to persist user-picked install path: {ex.Message}");
            }
            DiagnosticLog.Write(
                $"ResolveInstallPath: adopted user-picked path '{picked}' for '{_profile.Id}'.");
            return picked;
        }

        // 1. Path cached for THIS mod from a previous detection (per-mod —
        //    cannot leak across profiles). The content marker is what saves this
        //    from a stale cache pointing at a vanilla AoE3 location (e.g.
        //    <Steam>\…\Age Of Empires 3\bin): the probe file
        //    (data\stringtabley.xml etc.) exists in vanilla AoE3 too, but the
        //    marker (WoL: art\zulushield) does not. Detection is by content, not
        //    folder name, so a renamed install folder still resolves here instead
        //    of being wiped.
        if (!string.IsNullOrWhiteSpace(state.InstallPath))
        {
            if (IsRealInstall(state.InstallPath))
            {
                return state.InstallPath.TrimEnd('\\', '/');
            }
            // NO-HIJACK: when the mod has MULTIPLE registered installs, the
            // active slot's path is authoritative. If it's temporarily missing
            // (drive unplugged, folder moved/renamed), DON'T wipe it and DON'T
            // disk-scan to adopt a sibling copy or a random subfolder — that would
            // silently repoint a registered slot at another copy. Keep the path;
            // the caller reports it as "missing on disk" until it returns. Only
            // single-install configs self-heal via the wipe + disk-scan below.
            if (state.HasMultipleInstalls)
            {
                DiagnosticLog.Write(
                    $"ResolveInstallPath: active install for '{_profile.Id}' not present at " +
                    $"'{state.InstallPath}' but the mod has registered copies — keeping the slot " +
                    "(no wipe, no disk-scan).");
                return state.InstallPath.TrimEnd('\\', '/');
            }

            // Single-install: cache is stale or pointing at vanilla AoE3 — wipe it
            // so the tile-side ProbeInstalledState and the next session both arrive
            // here with a clean slate. Versions stay (they're a separate axis); the
            // install-path miss alone is enough to force a fresh detection.
            DiagnosticLog.Write(
                $"ResolveInstallPath: rejecting stale cache for '{_profile.Id}': '{state.InstallPath}' " +
                "(failed probe-file or content-marker check). Clearing.");
            state.InstallPath = "";
            try { _config.Save(); }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"Failed to persist cleared install path: {ex.Message}");
            }
        }

        // 2. Registry — only the WoL profile has a known Inno Setup product
        //    GUID. Other profiles skip this step.
        if (string.Equals(_profile.Id, ModRegistry.WolId, StringComparison.OrdinalIgnoreCase))
        {
            var detected = RegistryService.FindInstallPath();
            if (!string.IsNullOrEmpty(detected))
            {
                state.InstallPath = detected;
                _config.Save();
                return detected;
            }
        }

        // 2b. Stock game (aoe3-tad) — detect-only, no saved InstallPath. Resolve
        //     the base AoE3 root CONFIG-AWARE so a manually-pointed / non-standard
        //     install is recognized (FindAll alone misses e.g. "Microsoft Studios\
        //     …Complete Collection" and never reads config.GameExecutable /
        //     Aoe3ManualPath). We do NOT persist it into state.InstallPath — the
        //     stock game deliberately keeps no saved path (uninstall safety); it's
        //     resolved fresh each check.
        if (_profile.IsStockGame)
        {
            var stockRoot = GameLauncher.FindAoe3InstallRoot(_config);
            if (!string.IsNullOrEmpty(stockRoot))
            {
                DiagnosticLog.Write(
                    $"Resolved stock game '{_profile.Id}' base root: {stockRoot}");
                return stockRoot.TrimEnd('\\', '/');
            }
        }

        // 3. Disk scan — strategy depends on whether the mod lives in its
        //    own folder or on top of AoE3.
        var aoe3Installs = AoE3Detector.FindAll();
        foreach (var install in aoe3Installs)
        {
            var candidates = _profile.InstallType == ModInstallType.IsolatedFolder
                ? IsolatedCandidates(install)
                : InPlaceCandidates(install);

            foreach (var candidate in candidates)
            {
                if (IsRealInstall(candidate))
                {
                    // Name the EVIDENCE, not just the hit. This adoption is silent and it
                    // PERSISTS, so when it goes wrong the log is the only account of why —
                    // and reading the incident where a stray `age3n.exe` made every cloned
                    // folder look like Napoleonic Era meant reconstructing that from
                    // timestamps on disk. "own-manifest" is proof; "content" is inference.
                    DiagnosticLog.Write(
                        $"Found '{_profile.Id}' via disk scan: {candidate} "
                        + $"(evidence: {(ModInstallProbe.OwnerOf(candidate) != null ? "own-manifest" : "content signals only")})");
                    state.InstallPath = candidate;
                    _config.Save();
                    return candidate;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Profiles for which the automatic broad fallback scan has already run this
    /// session, keyed by profile id. Session-lived + static so switching the
    /// active mod (which builds a fresh <see cref="UpdateService"/>) doesn't
    /// re-trigger the expensive scan; the on-demand "search" button scans fresh
    /// regardless. Never cleared — a genuinely-new install is picked up by the
    /// button or the folder picker.
    /// </summary>
    private static readonly HashSet<string> s_broadScanAttempted =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// True when the broad fallback scan is appropriate for this profile: an
    /// isolated-folder mod (not the stock game) that declares a content signal
    /// (probe/marker) so the scan can't false-positive.
    /// </summary>
    private bool ShouldBroadScan()
        => _profile.InstallType == ModInstallType.IsolatedFolder
           && !_profile.IsStockGame
           && (!string.IsNullOrEmpty(_profile.InstallProbeFile)
               || !string.IsNullOrEmpty(_profile.InstallMarker));

    /// <summary>
    /// Bounded, content-gated scan of curated likely-install roots for an existing
    /// install of this mod. Returns the first match (adopting + caching it), or
    /// null. Swallows everything except cancellation. Runs off the UI thread.
    ///
    /// CONSERVATIVE on purpose: this runs automatically (no user prompt), so it
    /// does NOT enumerate whole drive roots (includeDriveRoots:false) and uses a
    /// lower directory cap — whole-drive enumeration is a ransomware-adjacent
    /// behavioural signal antivirus heuristics watch. It still covers
    /// AoE3-adjacent roots + Steam <c>steamapps\common</c> + Program Files. A mod
    /// sitting on a bare drive root (e.g. <c>D:\WoL</c>) is found via the MANUAL
    /// "search for my install" button / folder picker instead.
    /// </summary>
    private string? BroadFallbackScan(CancellationToken ct)
    {
        try
        {
            foreach (var hit in ModInstallScanner.FindBroad(
                _profile, maxDepth: 2, ct, includeDriveRoots: false, maxDirs: 6000))
            {
                if (IsRealInstall(hit))
                {
                    DiagnosticLog.Write($"Found '{_profile.Id}' via broad fallback scan: {hit}");
                    var state = _config.GetState(_profile.Id);
                    state.InstallPath = hit;
                    try { _config.Save(); }
                    catch (Exception ex)
                    {
                        DiagnosticLog.Write($"Failed to persist broad-scan install path: {ex.Message}");
                    }
                    return hit.TrimEnd('\\', '/');
                }
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Broad fallback scan for '{_profile.Id}' failed: {ex.Message}");
        }
        return null;
    }

    /// <summary>
    /// Probe locations for an isolated-folder mod (e.g. WoL). Two passes:
    /// first the fast happy-path guesses where the folder is named after the
    /// mod (<c>profile.DisplayName</c> or the leaf of
    /// <c>profile.DefaultInstallFolder</c>); then a CONTENT scan of every
    /// child folder one level under the AoE3 root, its <c>bin\</c>, and the
    /// parent that may hold the mod as a sibling — yielding any that look like
    /// a real install of this mod by content (probe file + marker). The scan
    /// is what makes detection independent of the folder name, and the marker
    /// is what keeps it from matching vanilla AoE3 (whose <c>data\</c> files
    /// satisfy an ambiguous probe). Each candidate is re-validated by the
    /// caller, so emitting a few extra is harmless.
    /// </summary>
    private IEnumerable<string> IsolatedCandidates(AoE3Detector.Installation install)
    {
        var parent = Path.GetDirectoryName(install.ModRoot.TrimEnd('\\', '/'));

        // Pass 1 — folder named after the mod. Prefer the leaf of an absolute
        // DefaultInstallFolder ("C:\\…\\Improvement Mod" → "Improvement Mod"),
        // else fall back to the DisplayName. Either through SafeFolderName: unchanged for every
        // name that already worked, while a name with a colon is looked for under the folder name
        // the install actually gives it ("X: …" also made Path.Combine drop the root).
        var folderName = SafeFolderName.From(
            string.IsNullOrEmpty(_profile.DefaultInstallFolder)
                ? _profile.DisplayName
                : Path.GetFileName(_profile.DefaultInstallFolder.TrimEnd('\\', '/')),
            _profile.Id);

        if (!string.IsNullOrEmpty(folderName))
        {
            yield return Path.Combine(install.ModRoot, folderName);
            yield return Path.Combine(install.GameFolder, folderName);
            // Sibling-of-AoE3: when DefaultInstallFolder is empty the install
            // dialog suggests "<parent of AoE3>\<DisplayName>" as the default.
            if (!string.IsNullOrEmpty(parent))
                yield return Path.Combine(parent, folderName);
        }

        // Pass 2 — content scan, so the mod is found in a folder with ANY
        // name. Needs a content signal to match against; without one, every
        // subfolder would match. Scans the AoE3 root and its bin\ TWO levels
        // deep (catches a nested "…\Age Of Empires 3\Mods\WoL"), and the
        // parent-that-holds-AoE3-as-sibling one level deep. A shared visited-set
        // keeps overlapping trees (bin\ is under the root) from being walked
        // twice. Still bounded to the AoE3 tree — the broad, whole-drive scan is
        // a separate off-thread fallback in CheckAsync.
        bool hasContentSignal = !string.IsNullOrEmpty(_profile.InstallProbeFile)
            || !string.IsNullOrEmpty(_profile.InstallMarker);
        if (!hasContentSignal)
            yield break;

        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (baseDir, depth) in new[]
                 {
                     (install.ModRoot, 2),
                     (install.GameFolder, 2),
                     (parent, 1),
                 })
        {
            if (string.IsNullOrEmpty(baseDir)) continue;
            foreach (var hit in ModInstallScanner.FindDeep(baseDir!, _profile, depth, default, visited))
                yield return hit;
        }
    }

    /// <summary>Probe locations for an in-place overlay mod (e.g. IM).</summary>
    private static IEnumerable<string> InPlaceCandidates(AoE3Detector.Installation install)
    {
        // Steam ships AoE3 with a `bin\` subfolder for the executables;
        // IM extracts there. Non-Steam users extract straight into the
        // game folder. Both are valid.
        yield return install.GameFolder;
        yield return install.ModRoot;
    }

    /// <summary>
    /// <b>The</b> question "is this folder a real install of the active mod", asked in
    /// exactly one place. Every adoption route in this class — the constructor's cache
    /// fast-path, a user's manual pick, the saved path, the registry, the near-AoE3
    /// scan, the broad scan — goes through here.
    ///
    /// <para>The rule is <see cref="ModInstallProbe"/>'s (folder → probe file → content
    /// marker → base-game engine), plus one legacy allowance: a profile that declares
    /// NO probe file falls back to the WoL marker via
    /// <see cref="RegistryService.IsValidInstall"/>, which is how installs made before
    /// probe files existed are still recognised. <see cref="ModInstallProbe.Inspect"/>
    /// skips the probe step for such a profile, so without this the fallback would be
    /// lost.</para>
    ///
    /// <para><b>Why one method and not two calls.</b> This used to be a pair —
    /// <c>IsProfileInstalled(p) &amp;&amp; LooksLikeRealModInstall(p)</c> — written out at six
    /// sites, and the second half had already gone missing at one of them (the
    /// post-broad-scan validity computation). The first half was also redundant
    /// wherever a probe file IS declared, because Inspect checks it too. A conjunction
    /// you have to remember to write is not a single source of truth; a method is. The
    /// hazard it guards is real and documented: dropping the content gate is what let
    /// a folder holding only a mod's overlay — no engine — read as installed, offer
    /// PLAY, and launch an executable that died two seconds later with nothing
    /// explaining why.</para>
    /// </summary>
    private bool IsRealInstall(string? path)
    {
        if (string.IsNullOrEmpty(path)) return false;

        if (string.IsNullOrEmpty(_profile.InstallProbeFile)
            && !RegistryService.IsValidInstall(path))
            return false;

        return ModInstallProbe.LooksLikeModInstall(path, _profile);
    }

    /// <summary>
    /// Identifies the user's current mod version by computing MD5 of three key files
    /// and matching against the known versions in UpdateInfo.xml.
    ///
    /// IMPORTANT: when a community translation is active, the live
    /// <c>data\stringtabley.xml</c> is the translated version — its hash
    /// won't match any known mod version. We get around this by hashing
    /// the canonical English snapshot in <c>translations\_originals\</c>
    /// instead. <see cref="TranslationService"/> manages that snapshot.
    /// </summary>
    internal static async Task<VersionInfo?> DetectCurrentVersionAsync(
        string installPath,
        List<VersionInfo> knownVersions,
        CancellationToken ct)
    {
        // protoy.xml and techtreey.xml are NOT covered by translations
        // (they're code/data, not localized strings) so always hash live.
        var protoMd5 = await HashService.ComputeMd5Async(
            Path.Combine(installPath, ProtoRelativePath), ct);
        var techMd5 = await HashService.ComputeMd5Async(
            Path.Combine(installPath, TechRelativePath), ct);

        // stringtabley.xml IS localized — defer to the translation service
        // for the right path to hash (snapshot if a translation is active,
        // live file otherwise).
        var translations = new TranslationService(installPath);
        var strHashPath = translations.ResolveHashableFile(StrRelativePath);
        var strMd5 = await HashService.ComputeMd5Async(strHashPath, ct);

        var strLivePath = Path.Combine(installPath, StrRelativePath);
        bool usedSnapshot = !string.Equals(strHashPath, strLivePath, StringComparison.OrdinalIgnoreCase);
        // Hash of the LIVE file — only computed when a snapshot shadowed it. Used
        // for diagnostics AND for the stale-snapshot fallback further down.
        string strLiveMd5 = "";

        DiagnosticLog.Write("MD5 of local files:");
        DiagnosticLog.Write($"  protoy.xml       = {protoMd5}");
        DiagnosticLog.Write($"  techtreey.xml    = {techMd5}");
        if (!usedSnapshot)
        {
            DiagnosticLog.Write($"  stringtabley.xml = {strMd5}");
        }
        else
        {
            DiagnosticLog.Write($"  stringtabley.xml = {strMd5}  (from _originals snapshot)");

            // Also record the LIVE file, which detection deliberately ignores.
            // The game reads the live file — the version string it prints in the
            // main menu (stringtabley's cStringAoMVersion) comes from there — so a
            // bundle that only carries the snapshot hash is blind to the exact file
            // a "the launcher says X but the game shows an older Y" report is about.
            // The match below still prefers the snapshot, keeping version detection
            // localization-invariant; the live hash is a diagnostic AND the input to
            // the stale-snapshot fallback below.
            strLiveMd5 = await HashService.ComputeMd5Async(strLivePath, ct);
            DiagnosticLog.Write(string.Equals(strLiveMd5, strMd5, StringComparison.OrdinalIgnoreCase)
                ? $"  live file        = {strLiveMd5}  (same as snapshot — no translation applied)"
                : $"  live file        = {strLiveMd5}  (DIFFERS — translation active, or drift)");
        }
        DiagnosticLog.Write($"Searching for a match among {knownVersions.Count} known versions...");

        var match = knownVersions.FirstOrDefault(v =>
            string.Equals(v.ProtoMd5, protoMd5, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(v.TechMd5, techMd5, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(v.StrMd5, strMd5, StringComparison.OrdinalIgnoreCase));

        if (match != null)
        {
            DiagnosticLog.Write($"Match: version {match.Ver}, MinReqDownload={match.MinReqDownload}");
            return match;
        }

        // ---- Fallback: the _originals snapshot may be STALE ----
        // The snapshot is a copy of the live file taken at install/patch/pack time.
        // A patch applied BY HAND (copy-pasting the files, a workaround that circulates
        // in the community) refreshes data\ but never touches translations\_originals\,
        // leaving a snapshot from an older version. Detection then hashes that stale
        // file and matches NOTHING — which is not cosmetic: the install becomes
        // unusable. It reports no version, so the UI queues the ENTIRE patch chain
        // (44 downloads from 1.0.13) instead of offering a real update, and
        // ModHashService — which hashes the same three files through the same snapshot
        // — produces a hybrid fingerprint that matches no peer, so every lobby join is
        // rejected as a version mismatch. Seen in the wild: proto+tech at 1.2.0e with
        // an _originals stringtabley still at 1.2.0c2.
        //
        // So when the snapshot matched nothing, retry with the LIVE file.
        if (usedSnapshot && !string.IsNullOrEmpty(strLiveMd5))
        {
            var liveMatch = knownVersions.FirstOrDefault(v =>
                string.Equals(v.ProtoMd5, protoMd5, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(v.TechMd5, techMd5, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(v.StrMd5, strLiveMd5, StringComparison.OrdinalIgnoreCase));

            if (liveMatch != null)
            {
                // The live file matching a KNOWN version is what proves it is the
                // canonical English one — so re-snapshotting it is correct, and it
                // also repairs the multiplayer fingerprint (same snapshot, no change
                // needed in ModHashService).
                //
                // That condition is load-bearing: with a translation applied the live
                // file is the TRANSLATED one and matches no version, so we never get
                // here and never refresh. Refreshing unconditionally would copy the
                // translated file over _originals and permanently destroy both the
                // revert-to-English backup and the fingerprint.
                DiagnosticLog.Write(
                    $"Stale _originals snapshot: it matched no version, but the LIVE " +
                    $"stringtabley.xml matches v{liveMatch.Ver} (snapshot={strMd5}, " +
                    $"live={strLiveMd5}). A hand-applied patch updates data\\ but not " +
                    $"translations\\_originals\\. Re-syncing the snapshot from the live file.");
                translations.RefreshOriginalsSnapshot();

                DiagnosticLog.Write(
                    $"Match: version {liveMatch.Ver}, MinReqDownload={liveMatch.MinReqDownload} " +
                    "(via live-file fallback)");
                return liveMatch;
            }
        }

        DiagnosticLog.Write("No exact match. Per-version comparison:");
        foreach (var v in knownVersions)
        {
            bool p = string.Equals(v.ProtoMd5, protoMd5, StringComparison.OrdinalIgnoreCase);
            bool t = string.Equals(v.TechMd5, techMd5, StringComparison.OrdinalIgnoreCase);
            bool s = string.Equals(v.StrMd5, strMd5, StringComparison.OrdinalIgnoreCase);
            if (p || t || s)
            {
                DiagnosticLog.Write(
                    $"  v{v.Ver}: proto={(p ? "OK" : "X")} tech={(t ? "OK" : "X")} str={(s ? "OK" : "X")}");
            }
        }

        // No UpdateInfo MD5 match. The launcher's own byte-faithful payload
        // never matches any UpdateInfo version (it's a faithful copy of a
        // canonical install, whose data bytes differ from what UpdateInfo
        // records), so recognize it via the install-manifest the launcher
        // stamped at install/repair time.
        return RecognizeFromManifest(installPath, knownVersions, protoMd5, techMd5, strMd5);
    }

    /// <summary>
    /// Computes the three version-key MD5s the SAME way
    /// <see cref="DetectCurrentVersionAsync"/> reads them — proto/tech from the
    /// live files, stringtabley from the <c>_originals</c> snapshot
    /// (localization-invariant) — keyed like
    /// <see cref="Models.InstallManifest.KeyFileHashes"/> (forward-slash rel
    /// paths). Used to re-stamp the manifest baseline after a patch so it matches
    /// exactly what recognition later compares against.
    /// </summary>
    internal static async Task<Dictionary<string, string>> ComputeRecognitionKeyHashesAsync(
        string installPath, CancellationToken ct)
    {
        var proto = await HashService.ComputeMd5Async(Path.Combine(installPath, ProtoRelativePath), ct);
        var tech = await HashService.ComputeMd5Async(Path.Combine(installPath, TechRelativePath), ct);
        var strPath = new TranslationService(installPath).ResolveHashableFile(StrRelativePath);
        var str = await HashService.ComputeMd5Async(strPath, ct);
        return new Dictionary<string, string>
        {
            [ProtoRelativePath.Replace('\\', '/')] = proto,
            [TechRelativePath.Replace('\\', '/')] = tech,
            [StrRelativePath.Replace('\\', '/')] = str,
        };
    }

    /// <summary>
    /// Recognizes a launcher byte-faithful install that doesn't MD5-match any
    /// UpdateInfo version, using the install-manifest stamped at install/repair
    /// time. Returns a <see cref="VersionInfo"/> carrying the right
    /// <see cref="VersionInfo.MinReqDownload"/> (so pending-downloads compute
    /// correctly), or null when the install can't be trusted.
    /// </summary>
    private static VersionInfo? RecognizeFromManifest(
        string installPath,
        List<VersionInfo> knownVersions,
        string liveProto, string liveTech, string liveStr)
    {
        var manifest = InstallManifest.TryLoad(installPath);
        return RecognizeFromManifestData(manifest, knownVersions, liveProto, liveTech, liveStr);
    }

    /// <summary>
    /// Pure (no I/O) core of <see cref="RecognizeFromManifest"/> — exposed
    /// internal for testing. Decides whether to trust the manifest as the
    /// install's identity given the live key-file hashes.
    /// </summary>
    internal static VersionInfo? RecognizeFromManifestData(
        InstallManifest? manifest,
        List<VersionInfo> knownVersions,
        string liveProto, string liveTech, string liveStr)
    {
        if (manifest == null || string.IsNullOrEmpty(manifest.Version))
            return null;  // no manifest / pre-versioning manifest → genuinely unknown

        static bool Eq(string a, string b) =>
            string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        string? H(string rel) =>
            manifest.KeyFileHashes.TryGetValue(rel.Replace('\\', '/'), out var v) ? v : null;

        var bProto = H(ProtoRelativePath);
        var bTech = H(TechRelativePath);
        var bStr = H(StrRelativePath);
        bool hasBaseline = !string.IsNullOrEmpty(bProto)
            && !string.IsNullOrEmpty(bTech)
            && !string.IsNullOrEmpty(bStr);

        if (hasBaseline)
        {
            // Baseline path: the recorded hashes must match the live files,
            // otherwise the install drifted from what the launcher laid down
            // (corruption / external edit) and we must NOT claim it's intact.
            bool intact = Eq(bProto!, liveProto) && Eq(bTech!, liveTech) && Eq(bStr!, liveStr);
            if (!intact)
            {
                DiagnosticLog.Write(
                    "Manifest baseline present but live files drifted — not trusting it.");
                return null;
            }
            DiagnosticLog.Write($"Recognized via manifest baseline: version {manifest.Version}");
        }
        else
        {
            // Migration path for installs written before baseline recording:
            // trust the recorded Version. The caller only reaches here when the
            // install is valid (IsRealInstall — probe, marker and engine — has
            // already passed), so this can't mask a missing/partial install. The next
            // Repair re-stamps a real baseline and self-heals.
            DiagnosticLog.Write(
                $"No manifest baseline (pre-baseline manifest); trusting recorded version {manifest.Version}.");
        }

        return ResolveVersionInfo(manifest.Version, knownVersions);
    }

    /// <summary>
    /// Resolves a recognized version string to a <see cref="VersionInfo"/>
    /// carrying the correct <see cref="VersionInfo.MinReqDownload"/>. If the
    /// string matches a known UpdateInfo version by Ver, return that entry (so
    /// any genuinely-pending patch still chains). If it isn't known (payload
    /// newer than every UpdateInfo entry), synthesize one with
    /// MinReqDownload=0 → "at latest, nothing pending".
    /// </summary>
    internal static VersionInfo ResolveVersionInfo(string version, List<VersionInfo> knownVersions)
    {
        var known = knownVersions.FirstOrDefault(
            v => string.Equals(v.Ver, version, StringComparison.OrdinalIgnoreCase));
        if (known != null)
        {
            DiagnosticLog.Write(
                $"Resolved '{version}' to known version (MinReqDownload={known.MinReqDownload}).");
            return known;
        }
        DiagnosticLog.Write(
            $"Version '{version}' not in UpdateInfo; treating as latest (MinReqDownload=0).");
        return new VersionInfo { Ver = version, MinReqDownload = 0 };
    }

    /// <summary>
    /// Determines which downloads need to be applied:
    ///  - If we recognize the current version, return all downloads with
    ///    id &gt;= current.MinReqDownload (these chain you up to the latest).
    ///  - If we don't recognize it, return all downloads (matches the
    ///    Java updater's "redownload everything" fallback).
    /// </summary>
    private static List<DownloadInfo> ComputePendingDownloads(
        UpdateInfo info,
        VersionInfo? current)
    {
        // If user is on the latest version (MinReqDownload=0 in the newest entry),
        // there's nothing to do.
        if (current != null && current.MinReqDownload == 0)
            return new List<DownloadInfo>();

        int startId = current?.MinReqDownload ?? 0;
        return info.Downloads
            .Where(d => d.Id >= startId)
            .OrderBy(d => d.Id)        // apply oldest patch first
            .ToList();
    }

    /// <summary>
    /// CRC32 comparison that tolerates leading-zero differences (e.g. "abc" vs "00000abc").
    /// The Java updater has a "fixCrc32" helper for the same reason.
    /// </summary>
    private static bool CrcMatches(string actual, string expected)
    {
        var a = actual.TrimStart('0').ToLowerInvariant();
        var e = expected.TrimStart('0').ToLowerInvariant();
        if (a.Length == 0) a = "0";
        if (e.Length == 0) e = "0";
        return a == e;
    }

    /// <summary>
    /// Re-applies the addons this install had enabled, after patches have
    /// re-laid files they owned.
    ///
    /// Non-fatal by construction: a cosmetic overlay failing to come back must
    /// never turn a successful update into a failed one, so
    /// <see cref="AddonService.ReapplyRelaidAsync"/> swallows and logs per addon
    /// and this wrapper catches whatever is left.
    /// </summary>
    private async Task ReapplyAddonsAsync(IReadOnlyCollection<string> touchedByPatches, CancellationToken ct)
    {
        try
        {
            var enabled = _config.GetState(_profile.Id).EnabledAddons;
            if (enabled == null || enabled.Count == 0 || string.IsNullOrEmpty(InstallPath)) return;

            await AddonService.ReapplyRelaidAsync(
                InstallPath, enabled.ToList(), touchedByPatches, AddonStore.ResolveAsync, _profile, ct);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Post-update addon re-apply failed: {ex.Message}");
        }
    }
}
