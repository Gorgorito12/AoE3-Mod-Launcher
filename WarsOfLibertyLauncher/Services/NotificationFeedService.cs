using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace WarsOfLibertyLauncher.Services;

/// <summary>
/// Reads the central NOTIFICATION FEED — a tiny JSON manifest published by the
/// self-hosted notifier service (a second, separate Oracle VM that polls GitHub
/// once for everyone) describing each mod's latest available version and the set
/// of published translation keys. One cheap REST call here replaces the per-mod
/// <c>UpdateService.CheckAsync</c> + translation-release listing that
/// <c>MainWindow.SweepInstalledModsForNotificationsAsync</c> otherwise fires
/// against GitHub for EACH installed mod — which quickly burns the unauthenticated
/// 60 req/h-per-IP budget behind shared NAT / Radmin.
///
/// The launcher still owns the DIFF and the dedup: it compares the feed's
/// <c>latestVersion</c> against the locally-cached installed version
/// (<c>ModState.LastKnownVersion</c>) and the feed's translation keys against
/// <c>ModState.NotifiedTranslationKeys</c>. The feed only changes the data
/// SOURCE, never the notification logic.
///
/// Modelled on <see cref="ModCatalogService"/>: shared static <see cref="HttpClient"/>,
/// defensive parsing (never throws from <see cref="FetchAsync"/>), an on-disk cache
/// so a <c>304 Not Modified</c> can still be served without the network, and
/// <see cref="DiagnosticLog"/> breadcrumbs. A failed fetch returns
/// <see cref="NotificationFeedFetch.Failed"/> so the caller falls back to the
/// direct-GitHub checks — the notifier is never a single point of failure.
/// </summary>
public sealed class NotificationFeedService
{
    private static readonly HttpClient Shared = CreateHttpClient();

    private readonly HttpClient _http;
    private readonly string _cachePath;

    public NotificationFeedService() : this(Shared, CacheFilePath) { }

    /// <summary>For the tests: another server, another folder.</summary>
    internal NotificationFeedService(HttpClient http, string cachePath) => (_http, _cachePath) = (http, cachePath);

    /// <summary>
    /// On-disk cache of the last successfully-fetched feed, so a <c>304</c> (the
    /// feed is unchanged) can be applied against the CURRENT local install state
    /// without re-downloading. Lives under the per-user data dir, beside the
    /// catalog/asset caches. With no usable copy on a 304 the feed is asked for again, whole.
    /// </summary>
    public static string CacheFilePath { get; } =
        Path.Combine(AppPaths.DataDir, "notification-feed-cache.json");

    /// <summary>
    /// Fetches the feed at <paramref name="url"/>, sending <paramref name="etag"/>
    /// as <c>If-None-Match</c>. Never throws.
    /// <list type="bullet">
    ///   <item><b>200</b> → fresh <see cref="NotificationFeed"/> + its new ETag
    ///     (also written to the on-disk cache).</item>
    ///   <item><b>304</b> → the cached feed + the same ETag (nothing changed).</item>
    ///   <item><b>failure</b> (network / bad JSON / non-success status / a list with
    ///     no mods) → <see cref="NotificationFeedFetch.Failed"/> = true.</item>
    /// </list>
    /// </summary>
    public async Task<NotificationFeedFetch> FetchAsync(
        string? url, string? etag, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(url))
            return new NotificationFeedFetch { Failed = true };

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            if (!string.IsNullOrEmpty(etag))
                req.Headers.TryAddWithoutValidation("If-None-Match", etag);

            using var resp = await _http.SendAsync(
                req, HttpCompletionOption.ResponseContentRead, ct);

            if (resp.StatusCode == HttpStatusCode.NotModified)
            {
                var cached = LoadCache();
                if (IsUsable(cached))
                {
                    ConnectivityState.ReportSuccess();
                    return new NotificationFeedFetch { Feed = cached, ETag = etag, Unchanged = true };
                }
                // The copy is gone or broken. It used to give up here, and would again every time
                // until the feed itself changed; asked without the ETag it is sent whole.
                if (string.IsNullOrEmpty(etag)) return new NotificationFeedFetch { Failed = true };
                DiagnosticLog.Write("NotificationFeed: 304 but no usable copy on disk — asking for it whole.");
                return await FetchAsync(url, etag: null, ct);
            }

            if (!resp.IsSuccessStatusCode)
            {
                DiagnosticLog.Write(
                    $"NotificationFeed: HTTP {(int)resp.StatusCode} — falling back to GitHub.");
                return new NotificationFeedFetch { Failed = true };
            }

            var json = await resp.Content.ReadAsStringAsync(ct);
            var feed = ParseFeed(json);
            // A list with no mods is a server that could not read the catalog. Taken for an answer it
            // says that nothing has an update, and keeps the launcher from asking GitHub.
            if (!IsUsable(feed))
            {
                DiagnosticLog.Write("NotificationFeed: invalid JSON or no mods in it — falling back to GitHub.");
                return new NotificationFeedFetch { Failed = true };
            }

            // This is what is asked most often, so it is what takes the "offline" away. Only the good
            // answer is reported: this server being down does not leave the player offline.
            ConnectivityState.ReportSuccess();

            // ETag header value (e.g. W/"abc" or "abc"); echoed verbatim next time.
            var newEtag = resp.Headers.ETag?.ToString();
            try { SaveCache(json); }
            catch (Exception ex)
            {
                // Without the copy its ETag is worth nothing: the 304 it brings would have nothing to show.
                DiagnosticLog.Write($"NotificationFeed: cache save failed (non-fatal): {ex.Message}");
                newEtag = null;
            }

            DiagnosticLog.Write(
                $"NotificationFeed: loaded {feed!.Mods.Count} mod entries (etag={newEtag ?? "none"}).");
            return new NotificationFeedFetch { Feed = feed, ETag = newEtag };
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"NotificationFeed: fetch failed: {ex.Message}");
            return new NotificationFeedFetch { Failed = true };
        }
    }

    private static bool IsUsable([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] NotificationFeed? feed)
        => feed is { Mods.Count: > 0 };

    /// <summary>
    /// Parses a feed JSON string into a <see cref="NotificationFeed"/>, or null on
    /// invalid/empty JSON. Pure (no I/O) so it can be unit-tested directly.
    /// </summary>
    public static NotificationFeed? ParseFeed(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var feed = JsonSerializer.Deserialize<NotificationFeed>(json);
            if (feed == null) return null;
            feed.Mods ??= new(StringComparer.OrdinalIgnoreCase);
            // Re-key case-insensitively so a manifest using a different id casing
            // still matches a profile id (mod ids are matched OrdinalIgnoreCase
            // everywhere else in the launcher).
            if (feed.Mods.Comparer != StringComparer.OrdinalIgnoreCase)
            {
                var ci = new Dictionary<string, NotificationFeedMod>(StringComparer.OrdinalIgnoreCase);
                foreach (var kvp in feed.Mods)
                    if (!string.IsNullOrEmpty(kvp.Key) && kvp.Value != null)
                        ci[kvp.Key] = kvp.Value;
                feed.Mods = ci;
            }
            return feed;
        }
        catch
        {
            return null;
        }
    }

    private NotificationFeed? LoadCache()
    {
        try
        {
            if (!File.Exists(_cachePath)) return null;
            return ParseFeed(File.ReadAllText(_cachePath));
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"NotificationFeed: cache load failed: {ex.Message}");
            return null;
        }
    }

    private void SaveCache(string json)
    {
        var dir = Path.GetDirectoryName(_cachePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        // Temp-file + atomic move so a crash mid-write can't leave half a file
        // the next session chokes on (same idiom as ModCatalogService.SaveCache).
        var tmp = _cachePath + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, _cachePath, overwrite: true);
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient
        {
            // Tiny payload; a short timeout keeps the startup WhenAll snappy when
            // the notifier VM is slow/down (we fall back to GitHub anyway).
            Timeout = TimeSpan.FromSeconds(15),
            // It is some 15 KB. Read into memory whole, so not without an end.
            MaxResponseContentBufferSize = 4 * 1024 * 1024,
        };
        client.DefaultRequestHeaders.Add("User-Agent", "WarsOfLibertyLauncher");
        return client;
    }
}

/// <summary>Result of <see cref="NotificationFeedService.FetchAsync"/>.</summary>
public sealed class NotificationFeedFetch
{
    /// <summary>
    /// The feed when the server answered (200 fresh, or 304 served from cache);
    /// null on failure. When non-null the caller applies it to every installed
    /// mod; when null the caller falls back to the per-mod GitHub checks.
    /// </summary>
    public NotificationFeed? Feed { get; init; }

    /// <summary>
    /// The ETag to persist for the next <c>If-None-Match</c>: the new one on 200,
    /// the echoed one on 304, null on failure. The caller writes it to config
    /// only when it actually changed.
    /// </summary>
    public string? ETag { get; init; }

    /// <summary>
    /// True when the fetch could not produce a usable feed (network error, bad
    /// JSON, non-success status, or a list with no mods). The caller falls
    /// back to the direct-GitHub checks.
    /// </summary>
    public bool Failed { get; init; }

    /// <summary>The server answered that it is the one read last time.</summary>
    public bool Unchanged { get; init; }
}

/// <summary>
/// The notification-feed manifest. Deliberately tiny: per mod, the LATEST
/// available version and the set of published translation keys. The launcher
/// diffs these against its local state — the feed carries no per-user data.
/// </summary>
public sealed class NotificationFeed
{
    /// <summary>Schema version, for forward-compatible evolution.</summary>
    [JsonPropertyName("version")]
    public int Version { get; set; }

    /// <summary>ISO-8601 timestamp the manifest was generated (informational).</summary>
    [JsonPropertyName("generatedAt")]
    public string GeneratedAt { get; set; } = "";

    /// <summary>Per-mod entries keyed by mod id (matched case-insensitively).</summary>
    [JsonPropertyName("mods")]
    public Dictionary<string, NotificationFeedMod> Mods { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The maintainer's own announcements — news about the launcher rather than about any mod.
    ///
    /// <para>This is what turns "join the Discord to see my announcements" around: the launcher
    /// tells the player, and Discord carries the detail. A link they have to remember to click
    /// only reaches the people who were already going to look.</para>
    ///
    /// <para>Absent on an older feed, which deserialises to an empty list — the same
    /// forward-compatibility the schema's <see cref="Version"/> field was added for.</para>
    /// </summary>
    [JsonPropertyName("announcements")]
    public List<NotificationFeedAnnouncement> Announcements { get; set; } = new();

    /// <summary>The newest launcher the server knows of. A reason to ask GitHub, nothing more
    /// (<see cref="FeedNews.NewerLauncher"/>). Null on an older server.</summary>
    [JsonPropertyName("launcher")]
    public NotificationFeedLauncher? Launcher { get; set; }

    /// <summary>Where the mods catalog is at (<see cref="CatalogSignal"/>). Null on an older server.</summary>
    [JsonPropertyName("catalog")]
    public NotificationFeedCatalog? Catalog { get; set; }
}

/// <summary>The launcher's latest release, as the server saw it. It carries no download address on
/// purpose.</summary>
public sealed class NotificationFeedLauncher
{
    /// <summary>"1.2.0i".</summary>
    [JsonPropertyName("version")]
    public string Version { get; set; } = "";
}

/// <summary>The commit the mods catalog is at.</summary>
public sealed class NotificationFeedCatalog
{
    [JsonPropertyName("repo")]
    public string Repo { get; set; } = "";

    [JsonPropertyName("commit")]
    public string Commit { get; set; } = "";
}

/// <summary>One published announcement.</summary>
public sealed class NotificationFeedAnnouncement
{
    /// <summary>
    /// The dedup key, chosen by whoever wrote the announcement. Without one the same item would
    /// bell on every poll forever, so the server drops entries that lack it rather than passing
    /// them on.
    /// </summary>
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("title")]
    public string Title { get; set; } = "";

    [JsonPropertyName("body")]
    public string Body { get; set; } = "";

    /// <summary>The same in Spanish. Empty when it was only written in English.</summary>
    [JsonPropertyName("titleEs")]
    public string TitleEs { get; set; } = "";

    [JsonPropertyName("bodyEs")]
    public string BodyEs { get; set; } = "";

    /// <summary>The launcher version it is the news OF, or empty. A launcher older than it waits
    /// (<see cref="FeedNews.ForThisVersion"/>).</summary>
    [JsonPropertyName("launcherVersion")]
    public string LauncherVersion { get; set; } = "";

    /// <summary>
    /// Where "read more" goes. Empty falls back to the project's Discord, which is the point of
    /// the whole thing — the bell is the notice, the conversation is over there.
    /// </summary>
    [JsonPropertyName("url")]
    public string Url { get; set; } = "";
}

/// <summary>One mod's entry in the <see cref="NotificationFeed"/>.</summary>
public sealed class NotificationFeedMod
{
    /// <summary>
    /// The LATEST available version (NOT the installed one — the server can't know
    /// what each user has). The launcher compares this against its cached
    /// <c>ModState.LastKnownVersion</c> to decide whether to bell "update available".
    /// </summary>
    [JsonPropertyName("latestVersion")]
    public string LatestVersion { get; set; } = "";

    /// <summary>
    /// The published translations of this mod, each by its dedup key: the tag of a pack published
    /// as a release, <c>id@contentHash</c> for one published as a folder.
    /// </summary>
    [JsonPropertyName("translations")]
    public List<string> Translations { get; set; } = new();

    /// <summary>The same ones with their details. Empty on an older server.</summary>
    [JsonPropertyName("translationsInfo")]
    public List<NotificationFeedTranslation> TranslationsInfo { get; set; } = new();
}

/// <summary>One published translation.</summary>
public sealed class NotificationFeedTranslation
{
    /// <summary><c>id@contentHash</c>, always: what <c>TranslationCompat.KeyOfVersion</c> calls it
    /// when the launcher reads the source itself.</summary>
    [JsonPropertyName("key")]
    public string Key { get; set; } = "";

    /// <summary>The release's tag, when it is one: its key in <see cref="NotificationFeedMod.Translations"/>.</summary>
    [JsonPropertyName("tag")]
    public string? Tag { get; set; }

    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("language")]
    public string Language { get; set; } = "";

    [JsonPropertyName("version")]
    public string Version { get; set; } = "";

    [JsonPropertyName("author")]
    public string Author { get; set; } = "";
}
