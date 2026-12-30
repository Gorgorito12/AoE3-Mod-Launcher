using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using WarsOfLibertyLauncher.Models;

namespace WarsOfLibertyLauncher.Services;

/// <summary>
/// Discovers community mods by listing the contents of <c>/mods/</c> in a
/// catalog repository (default <c>papillo12/aoe3-mods-catalog</c>) and
/// reading the <c>mod.json</c> manifest in each subfolder.
///
/// Modelled directly on <see cref="TranslationRegistryService"/>: same
/// HTTP client style, same defensive parsing (skip-on-error, never throw
/// from <see cref="FetchAsync"/>), same diagnostic-log breadcrumbs. The
/// only structural difference is that mods live in folders (one
/// long-lived entry each) instead of releases (one snapshot each), which
/// matches how mods are versioned: their internal version comes from
/// their own update server, not from the catalog.
///
/// Returns null when:
///   - the repo string is empty (the user hasn't enabled the catalog yet)
///   - the GitHub API is unreachable / rate-limited
///   - the JSON is malformed
/// In all those cases, callers fall back to the built-in
/// <see cref="ModRegistry"/> entries — the launcher always has at least
/// the WoL profile available offline. Improvement Mod and any other
/// community mod live in the catalog only, so a cold start with no
/// network shows just WoL until the first successful fetch (then the
/// 24h cache keeps them available offline).
/// </summary>
public class ModCatalogService
{
    private static readonly HttpClient Shared = CreateHttpClient();

    private readonly HttpClient _http;
    private readonly string _cachePath;

    public ModCatalogService() : this(Shared, CacheFilePath) { }

    /// <summary>For the tests: another server, another folder.</summary>
    internal ModCatalogService(HttpClient http, string cachePath) => (_http, _cachePath) = (http, cachePath);

    /// <summary>
    /// How long a cached catalog is considered fresh. After this window
    /// the launcher will refresh the cache in the background (a stale
    /// cache is still rendered immediately so the UI never waits on the
    /// network).
    ///
    /// 24h is the right grain for community-mod catalogs: new entries
    /// land via PR and don't need to be seen within minutes, while
    /// keeping the user out of GitHub's anonymous rate limit (60
    /// req/hour per IP) even if they launch the app many times a day.
    /// </summary>
    public static TimeSpan CacheTtl { get; } = TimeSpan.FromHours(24);

    /// <summary>
    /// Layout version of what <see cref="SaveCache"/> writes. A cache stamped with
    /// anything else is discarded on load and refetched.
    ///
    /// <para><b>BUMP THIS whenever a property is added to <see cref="ModCatalogManifest"/>,
    /// <see cref="ModCatalogInstall"/>, <see cref="ModCatalogUpdate"/> or
    /// <see cref="ModCatalogEntry"/>.</b> The cache stores those objects serialised, so a
    /// file written by an older build contains only the properties that build knew about.
    /// It still deserializes cleanly — the new field just comes back empty — which means
    /// the feature that field exists for silently does nothing, for up to
    /// <see cref="CacheTtl"/>, on every machine that ran the previous build recently.</para>
    ///
    /// <para>That is not hypothetical. Version 1 exists because <c>previousIds</c> shipped
    /// without it: users updated to the build that was supposed to carry their renamed
    /// mod's installation across, and it kept reporting their own install as a foreign
    /// one, because it was reading a cache written hours earlier by a build for which the
    /// field did not exist.</para>
    ///
    /// <para>The cost of a bump is one <c>contents/mods</c> listing plus a small CDN read
    /// per mod, once. The TTL is there to survive restarts and the 60 req/h anonymous
    /// limit — not launcher upgrades.</para>
    /// </summary>
    public const int CacheSchemaVersion = 1;

    /// <summary>
    /// On-disk path for the cache file. Lives under per-user LocalAppData
    /// so we can write without UAC, and so the cache survives launcher
    /// upgrades that may overwrite the install folder.
    /// </summary>
    public static string CacheFilePath { get; } = System.IO.Path.Combine(AppPaths.DataDir, "catalog-cache.json");

    /// <summary>Whether the last <see cref="FetchAsync"/> heard from every mod's file and kept them on
    /// disk. One that did not answer is missing from the list until the catalog is read again.</summary>
    public bool LastWasComplete { get; private set; }

    /// <summary>
    /// Fetches the manifest of every mod folder in <paramref name="repo"/>'s
    /// <c>/mods/</c> directory. Returns the raw <see cref="ModCatalogManifest"/>
    /// list paired with the resolved asset URLs (icon / banner) — the
    /// projection to <see cref="ModProfile"/> is done by the caller, in the
    /// same step that merges with the built-in registry.
    ///
    /// One GitHub API call (the <c>contents/mods</c> listing, ~5 KB) plus
    /// one CDN call per mod folder for the manifest itself (each ~1-3 KB,
    /// not rate-limited because <c>raw.githubusercontent.com</c> is a
    /// separate host from <c>api.github.com</c>).
    /// </summary>
    public async Task<List<ModCatalogEntry>?> FetchAsync(
        string repo, CancellationToken ct = default)
    {
        LastWasComplete = false;
        var unanswered = 0;
        if (string.IsNullOrWhiteSpace(repo))
        {
            DiagnosticLog.Write("ModCatalog: no repo configured — skipping fetch.");
            return null;
        }

        // List the /mods directory. The API returns one entry per child;
        // we only care about subdirectories (each a candidate mod).
        var listingUrl = $"https://api.github.com/repos/{repo}/contents/mods";
        DiagnosticLog.Write($"ModCatalog: listing {listingUrl}");

        List<GitHubContent>? listing;
        try
        {
            listing = await _http.GetFromJsonAsync<List<GitHubContent>>(listingUrl, ct);
            // Reached the network → online. This is the recurring call (Activated /
            // 5-min timer force a re-fetch), so it's what clears the offline chip on
            // reconnect. We report only SUCCESS here, never failure: a 403 rate-limit
            // also throws HttpRequestException and must NOT read as "offline".
            ConnectivityState.ReportSuccess();
        }
        catch (HttpRequestException ex)
        {
            // Most common reason in the wild: rate limit (60 req/h
            // unauthenticated) or transient 5xx. Either way, the user gets
            // the built-in mods and we'll try again next session.
            DiagnosticLog.Write($"ModCatalog: API unreachable: {ex.Message}");
            return null;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"ModCatalog: listing failed: {ex.Message}");
            return null;
        }

        if (listing == null || listing.Count == 0)
        {
            LastWasComplete = true;
            DiagnosticLog.Write("ModCatalog: /mods is empty.");
            return new List<ModCatalogEntry>();
        }

        // One task per mod folder rather than a `foreach` with the await inside. These are raw-CDN
        // reads, NOT the rate-limited api.github.com listing above, so parallelising them costs no
        // API budget — and it is worth real time: measured against the live catalog, five manifests
        // took 2,386 ms one at a time against 441 ms together. That gap was being paid at startup,
        // on the way to the first tab the user looks at.
        //
        // Results are collected BY POSITION, not by completion order, so the cache file and the
        // merge stay deterministic however the network happens to answer.
        var slots = new ModCatalogEntry?[listing.Count];
        var fetches = new List<Task>(listing.Count);
        for (var slot = 0; slot < listing.Count; slot++)
        {
            var index = slot;
            var item = listing[index];
            fetches.Add(FetchOneAsync(index, item));
        }

        await Task.WhenAll(fetches);

        var entries = new List<ModCatalogEntry>(listing.Count);
        foreach (var e in slots)
            if (e != null) entries.Add(e);

        async Task FetchOneAsync(int index, GitHubContent item)
        {
            ct.ThrowIfCancellationRequested();
            if (!string.Equals(item.Type, "dir", StringComparison.OrdinalIgnoreCase))
                return;
            if (string.IsNullOrEmpty(item.Name))
                return;

            // Each mod folder must contain mod.json. We pull it via the raw
            // CDN to avoid burning API quota — raw.githubusercontent.com
            // isn't rate-limited the same way.
            var manifestUrl =
                $"https://raw.githubusercontent.com/{repo}/main/mods/{item.Name}/mod.json";

            try
            {
                var json = await _http.GetStringAsync(manifestUrl, ct);
                var manifest = JsonSerializer.Deserialize<ModCatalogManifest>(json);
                if (manifest == null || string.IsNullOrEmpty(manifest.Id))
                {
                    DiagnosticLog.Write(
                        $"  '{item.Name}': mod.json missing 'id' — skipped");
                    return;
                }

                // Folder name and manifest id must agree. If they don't,
                // someone messed up the PR — skip rather than guess which
                // is right.
                if (!string.Equals(manifest.Id, item.Name, StringComparison.Ordinal))
                {
                    DiagnosticLog.Write(
                        $"  '{item.Name}': mod.json id='{manifest.Id}' mismatches " +
                        "folder name — skipped");
                    return;
                }

                // Resolve relative asset filenames (icon, banner) into
                // absolute raw-CDN URLs. The manifest only carries the
                // filename ("icon.png") and the CDN base depends on the
                // folder, so we splice them here, not in the manifest DTO.
                var entry = new ModCatalogEntry
                {
                    Manifest = manifest,
                    IconUrl = ResolveAssetUrl(repo, item.Name, manifest.Icon),
                    BannerUrl = ResolveAssetUrl(repo, item.Name, manifest.Banner),
                    HeroImageUrl = ResolveAssetUrl(repo, item.Name, manifest.HeroImage),
                    // Resolve each rotating-hero / screenshot filename; the same
                    // path-traversal guard in ResolveAssetUrl drops anything unsafe
                    // (returns null → filtered).
                    HeroImageUrls = (manifest.HeroImages ?? new())
                        .Select(f => ResolveAssetUrl(repo, item.Name, f))
                        .Where(u => u != null)
                        .Select(u => u!)
                        .ToList(),
                    ScreenshotUrls = (manifest.Screenshots ?? new())
                        .Select(f => ResolveAssetUrl(repo, item.Name, f))
                        .Where(u => u != null)
                        .Select(u => u!)
                        .ToList(),
                };
                slots[index] = entry;
                DiagnosticLog.Write(
                    $"  '{item.Name}': loaded ('{manifest.DisplayName}' v{manifest.ApprovedReleaseTag ?? "n/a"})");
            }
            catch (Exception ex)
            {
                // One bad manifest shouldn't kill the whole listing — log
                // and keep going. Same defensive strategy as
                // TranslationRegistryService. Swallowing it INSIDE the per-item
                // task is what keeps that true now they run together: an
                // exception escaping here would fault the Task.WhenAll and lose
                // every other manifest with it.
                // A file that is not there, or says nothing readable, HAS answered; asking again
                // brings the same.
                if (ex is not JsonException && ex is not HttpRequestException { StatusCode: System.Net.HttpStatusCode.NotFound })
                    Interlocked.Increment(ref unanswered);
                DiagnosticLog.Write(
                    $"  '{item.Name}': manifest fetch/parse failed: {ex.Message}");
            }
        }

        LastWasComplete = unanswered == 0;
        DiagnosticLog.Write(
            $"ModCatalog: {entries.Count} valid manifests from {listing.Count} entries"
            + (unanswered > 0 ? $", {unanswered} did not answer." : "."));

        // Persist successful fetches so the next launcher session can skip
        // the network entirely (or at least render from cache while a
        // background refresh runs). Failures here are non-fatal: the user
        // just doesn't get the speed-up.
        try { SaveCache(repo, entries); }
        catch (Exception ex)
        {
            LastWasComplete = false;
            DiagnosticLog.Write($"ModCatalog: cache save failed (non-fatal): {ex.Message}");
        }

        return entries;
    }

    // -- Cache load/save ------------------------------------------------------

    /// <summary>
    /// Read the on-disk catalog cache synchronously. Returns null when the
    /// file doesn't exist, can't be parsed, or was built from a different
    /// repo than the one currently configured (so a user switching their
    /// <c>modsCatalogRepo</c> doesn't see stale entries from the old one).
    ///
    /// Caller is responsible for deciding what to do with the result;
    /// freshness is checked separately via <see cref="IsFresh"/> so the
    /// "stale cache" code path can still use the data for an immediate
    /// render while a background fetch runs.
    /// </summary>
    public ModCatalogCache? LoadFromCache(string repo)
    {
        if (string.IsNullOrWhiteSpace(repo)) return null;
        if (!File.Exists(_cachePath)) return null;

        try
        {
            var json = File.ReadAllText(_cachePath);
            return AcceptCache(JsonSerializer.Deserialize<ModCatalogCache>(json), repo);
        }
        catch (Exception ex)
        {
            // Corrupt cache → log + behave as if there's no cache. The next
            // successful fetch will overwrite with a clean file.
            DiagnosticLog.Write($"ModCatalog: cache load failed: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Whether a deserialised cache may be used, or null to discard and refetch. Pure, so
    /// it can be pinned without touching the real cache file in the user's profile.
    ///
    /// <para>Two reasons to refuse, both logged rather than dropped quietly: the user
    /// pointed the launcher at a different catalog repo, or the file was written by a
    /// build with a different idea of what a manifest contains. The second one is the one
    /// that hurts — its symptom is a feature doing nothing for up to a day, and the only
    /// way to see it in a bug report is for the discard to say so out loud.</para>
    /// </summary>
    internal static ModCatalogCache? AcceptCache(ModCatalogCache? cache, string repo)
    {
        if (cache == null) return null;

        if (!string.Equals(cache.Repo, repo, StringComparison.OrdinalIgnoreCase))
        {
            DiagnosticLog.Write(
                $"ModCatalog: cache repo '{cache.Repo}' doesn't match active '{repo}' — discarding.");
            return null;
        }

        if (cache.Schema != CacheSchemaVersion)
        {
            DiagnosticLog.Write(
                $"ModCatalog: cache schema {cache.Schema} != {CacheSchemaVersion} " +
                "(written by a different build) — discarding and refetching.");
            return null;
        }

        return cache;
    }

    /// <summary>
    /// True if the cache is still within the TTL window. A fresh cache
    /// should be used directly without touching the network; a stale one
    /// is OK to render but should be refreshed in the background.
    /// </summary>
    public bool IsFresh(ModCatalogCache cache) =>
        cache != null && (DateTime.UtcNow - cache.FetchedAt) < CacheTtl;

    /// <summary>
    /// Write the cache to disk. Called automatically by <see cref="FetchAsync"/>
    /// after a successful online fetch; also exposed so external callers
    /// (e.g. a "force refresh" button) can trigger persistence after their
    /// own fetch if needed.
    /// </summary>
    public void SaveCache(string repo, List<ModCatalogEntry> entries)
    {
        if (string.IsNullOrWhiteSpace(repo) || entries == null) return;

        var dir = Path.GetDirectoryName(_cachePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var cache = new ModCatalogCache
        {
            FetchedAt = DateTime.UtcNow,
            Repo = repo,
            Schema = CacheSchemaVersion,
            Manifests = entries,
        };

        // Write through a temp file + atomic move so a process crash mid-
        // write doesn't leave a half-serialised JSON that the next session
        // chokes on.
        var tmpPath = _cachePath + ".tmp";
        var json = JsonSerializer.Serialize(
            cache, new JsonSerializerOptions { WriteIndented = true });
        File.WriteAllText(tmpPath, json);
        if (File.Exists(_cachePath)) File.Delete(_cachePath);
        File.Move(tmpPath, _cachePath);

        DiagnosticLog.Write(
            $"ModCatalog: cache saved ({entries.Count} entries, repo='{repo}').");
    }

    /// <summary>
    /// Thrown when a local <c>mod.json</c> can't be turned into a catalog entry. The
    /// message is shown to the user verbatim, so it must name the actual problem.
    /// </summary>
    public sealed class LocalManifestException : Exception
    {
        public LocalManifestException(string message) : base(message) { }
        public LocalManifestException(string message, Exception inner) : base(message, inner) { }
    }

    /// <summary>
    /// Loads a single <c>mod.json</c> from disk as a catalog entry, so a manifest can be
    /// tried in the Workshop before it is published.
    ///
    /// <para>Same deserializer as the remote path — the point is to exercise the REAL
    /// projection, otherwise "it worked locally" would prove nothing about the PR. Assets
    /// resolve to files sitting NEXT TO the manifest instead of raw-CDN URLs;
    /// <see cref="Models.ModProfile.ResolveIconSource"/> → <c>TryLoadTileImage</c> already
    /// paints on-disk paths, so nothing downstream needs to know the difference.</para>
    ///
    /// <para><b>The traversal guard applies here too.</b> A manifest is not more
    /// trustworthy for being on disk — the user may well be trying someone else's file —
    /// and without it a declared icon of <c>../../../secret.png</c> would be read and
    /// rendered from outside the mod's folder.</para>
    /// </summary>
    /// <exception cref="LocalManifestException">
    /// Unreadable file, invalid JSON, or a manifest with no <c>id</c>. Callers surface the
    /// message: telling a modder WHY their manifest was rejected is the whole feature —
    /// otherwise they only find out from the catalog CI after opening a PR.
    /// </exception>
    public static ModCatalogEntry LoadLocalEntry(string modJsonPath)
    {
        if (string.IsNullOrWhiteSpace(modJsonPath) || !File.Exists(modJsonPath))
            throw new LocalManifestException($"File not found: {modJsonPath}");

        var folder = Path.GetDirectoryName(Path.GetFullPath(modJsonPath));
        if (string.IsNullOrEmpty(folder))
            throw new LocalManifestException($"Could not resolve the folder of {modJsonPath}");

        ModCatalogManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<ModCatalogManifest>(File.ReadAllText(modJsonPath));
        }
        catch (JsonException ex)
        {
            // Line/position included — that is what makes the message actionable.
            throw new LocalManifestException($"Invalid JSON: {ex.Message}", ex);
        }
        catch (Exception ex)
        {
            throw new LocalManifestException($"Could not read the file: {ex.Message}", ex);
        }

        if (manifest == null)
            throw new LocalManifestException("The file is empty or is not a mod manifest.");
        if (string.IsNullOrWhiteSpace(manifest.Id))
            throw new LocalManifestException("The manifest has no \"id\" field.");

        return new ModCatalogEntry
        {
            Manifest = manifest,
            LocalPath = Path.GetFullPath(modJsonPath),
            IconUrl = ResolveLocalAsset(folder, manifest.Icon),
            BannerUrl = ResolveLocalAsset(folder, manifest.Banner),
            HeroImageUrl = ResolveLocalAsset(folder, manifest.HeroImage),
            HeroImageUrls = (manifest.HeroImages ?? new())
                .Select(f => ResolveLocalAsset(folder, f))
                .Where(u => u != null).Select(u => u!).ToList(),
            ScreenshotUrls = (manifest.Screenshots ?? new())
                .Select(f => ResolveLocalAsset(folder, f))
                .Where(u => u != null).Select(u => u!).ToList(),
        };
    }

    /// <summary>
    /// Local sibling of <see cref="ResolveAssetUrl"/>: same rejection rules, absolute
    /// on-disk path instead of a CDN URL. A declared asset that isn't actually there
    /// returns null rather than a broken path, so the UI falls back to its monogram.
    /// </summary>
    internal static string? ResolveLocalAsset(string folder, string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        if (fileName.Contains('/') || fileName.Contains('\\') || fileName.Contains(".."))
            return null;
        var full = Path.Combine(folder, fileName);
        return File.Exists(full) ? full : null;
    }

    // -- Internals ------------------------------------------------------------

    /// <summary>
    /// Builds the raw-CDN URL for an asset that the manifest references by
    /// bare filename. Returns null if either the asset is unset or the
    /// filename contains anything that smells like a path-traversal
    /// attempt — the schema regex blocks this server-side, but treat
    /// downloaded JSON as untrusted defensively.
    /// </summary>
    private static string? ResolveAssetUrl(string repo, string folder, string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return null;
        if (fileName.Contains('/') || fileName.Contains('\\') || fileName.Contains(".."))
            return null;
        return $"https://raw.githubusercontent.com/{repo}/main/mods/{folder}/{fileName}";
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            // Listing + manifest fetches are tiny. A short timeout avoids
            // making the user wait if GitHub is having a bad day.
            Timeout = TimeSpan.FromSeconds(15),
        };
        // GitHub requires a User-Agent on API requests; without one the
        // response is a 403 with a confusing message.
        client.DefaultRequestHeaders.Add("User-Agent", "WarsOfLibertyLauncher");
        // Avoid the new "tarball" media type GitHub now sends by default
        // for some endpoints; we want plain JSON.
        client.DefaultRequestHeaders.Add(
            "Accept", "application/vnd.github+json");
        return client;
    }

    // GitHub /repos/.../contents response: one item per file/dir.
    private class GitHubContent
    {
        [JsonPropertyName("name")]
        public string Name { get; set; } = "";

        [JsonPropertyName("type")]
        public string Type { get; set; } = "";

        [JsonPropertyName("path")]
        public string Path { get; set; } = "";
    }
}

/// <summary>
/// One mod entry as returned by <see cref="ModCatalogService.FetchAsync"/>:
/// the parsed manifest plus the resolved asset URLs. Kept as a separate
/// type from <see cref="ModCatalogManifest"/> because the URLs are
/// derived (not part of the JSON) and live next to the manifest in
/// memory rather than serialised back out.
/// </summary>
public class ModCatalogEntry
{
    public ModCatalogManifest Manifest { get; set; } = new();

    /// <summary>
    /// Absolute path of the local <c>mod.json</c> this entry came from, or empty for a
    /// catalog entry. Carried through <c>ProjectToProfile</c> into
    /// <see cref="Models.ModProfile.LocalManifestPath"/> so the Workshop can mark it and
    /// removing it knows which path to forget.
    /// </summary>
    public string LocalPath { get; set; } = "";

    /// <summary>Absolute URL of the icon, or null if the manifest didn't ship one.</summary>
    public string? IconUrl { get; set; }

    /// <summary>Absolute URL of the banner, or null if the manifest didn't ship one.</summary>
    public string? BannerUrl { get; set; }

    /// <summary>
    /// Absolute URL of the dashboard hero image, or null if the manifest
    /// didn't ship one. When non-null, the launcher prefers this over
    /// <see cref="BannerUrl"/> for the dashboard background — the banner
    /// is meant for the Workshop card thumbnail, the hero for the
    /// full-bleed dashboard.
    /// </summary>
    public string? HeroImageUrl { get; set; }

    /// <summary>
    /// Absolute URLs of the ROTATING dashboard heroes, in declaration order.
    /// Empty when the manifest ships none. When 2+, the dashboard cycles them
    /// with a crossfade (precedence over <see cref="HeroImageUrl"/>).
    /// </summary>
    public List<string> HeroImageUrls { get; set; } = new();

    /// <summary>
    /// Absolute URLs of the gallery screenshots/GIFs, in declaration order.
    /// Empty when the manifest ships none. Path-traversal-unsafe filenames are
    /// dropped by <see cref="ModCatalogService"/> during resolution.
    /// </summary>
    public List<string> ScreenshotUrls { get; set; } = new();
}
