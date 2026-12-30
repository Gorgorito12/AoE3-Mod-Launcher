using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using WarsOfLibertyLauncher.Services;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// The central notification feed: how its JSON is read (<see cref="NotificationFeedService.ParseFeed"/>),
/// and what counts as an answer (<see cref="NotificationFeedService.FetchAsync"/>).
/// </summary>
public sealed class NotificationFeedServiceTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("aoe3ml-feed-").FullName;
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Cache => Path.Combine(_dir, "feed.json");
    private const string Url = "https://example.org/manifest";

    private (NotificationFeedService Service, FakeServer Server) With(Func<HttpRequestMessage, HttpResponseMessage> answer, string? cache = null)
    {
        var server = new FakeServer(answer);
        return (new NotificationFeedService(new HttpClient(server), cache ?? Cache), server);
    }

    private static HttpResponseMessage As(HttpRequestMessage q, string etag)
        => q.Headers.TryGetValues("If-None-Match", out var sent) && sent.Contains(etag)
            ? FakeServer.Say("", HttpStatusCode.NotModified, etag)
            : FakeServer.Say(SampleJson, etag: etag);

    [Fact]
    public async Task AskedAgain_ItSaysWhetherItIsTheSame()
    {
        var (service, _) = With(q => As(q, "\"one\""));
        var first = await service.FetchAsync(Url, "");
        Assert.False(first.Failed);
        Assert.False(first.Unchanged);
        Assert.Equal("\"one\"", first.ETag);
        var again = await service.FetchAsync(Url, first.ETag);
        Assert.True(again.Unchanged);
        Assert.Equal(2, again.Feed!.Mods.Count);
    }

    /// <summary>The copy on disk was lost and its ETag kept: it failed every time from then on, until
    /// something was published.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("{ broken")]
    [InlineData("""{ "version": 1, "mods": {} }""")]
    public async Task WithTheCopyGoneItIsAskedForWhole(string? onDisk)
    {
        if (onDisk != null) File.WriteAllText(Cache, onDisk);
        var (service, server) = With(q => As(q, "\"one\""));
        var fetch = await service.FetchAsync(Url, "\"one\"");
        Assert.False(fetch.Failed);
        Assert.False(fetch.Unchanged);
        Assert.Equal(2, fetch.Feed!.Mods.Count);
        Assert.Equal(2, server.Asked.Count);
        Assert.True((await service.FetchAsync(Url, fetch.ETag)).Unchanged);
    }

    [Fact]
    public async Task AServerThatAlwaysSaysTheSameIsNotAskedForEver()
    {
        var (service, server) = With(_ => FakeServer.Say("", HttpStatusCode.NotModified));
        Assert.True((await service.FetchAsync(Url, "\"one\"")).Failed);
        Assert.Equal(2, server.Asked.Count);
    }

    /// <summary>A server that could not read the catalog publishes a list with no mods. Taken for an
    /// answer, it said that nothing had an update and kept the launcher from asking GitHub.</summary>
    [Theory]
    [InlineData("""{ "version": 1, "mods": {}, "announcements": [] }""")]
    [InlineData("""{ "version": 1 }""")]
    [InlineData("<html>log in to the wifi</html>")]
    public async Task AListWithNoModsIsAFailure_AndTheGoodCopyStays(string body)
    {
        File.WriteAllText(Cache, SampleJson);
        var (service, _) = With(_ => FakeServer.Say(body, etag: "\"two\""));
        var fetch = await service.FetchAsync(Url, "\"one\"");
        Assert.True(fetch.Failed);
        Assert.Null(fetch.Feed);
        Assert.Null(fetch.ETag);
        Assert.Equal(SampleJson, File.ReadAllText(Cache));
    }

    [Fact]
    public async Task WithNoCopyKeptItsETagIsNotKeptEither()
    {
        var file = Path.Combine(_dir, "a-file");
        File.WriteAllText(file, "");
        var (service, _) = With(q => As(q, "\"one\""), Path.Combine(file, "feed.json"));
        var fetch = await service.FetchAsync(Url, "");
        Assert.Equal(2, fetch.Feed!.Mods.Count);
        Assert.Null(fetch.ETag);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task AnErrorIsAFailure(HttpStatusCode status)
        => Assert.True((await With(_ => FakeServer.Say(SampleJson, status)).Service.FetchAsync(Url, "")).Failed);

    /// <summary>What the server added in December 2026. A launcher that reads an older one finds nothing
    /// there, and nothing is missing.</summary>
    [Fact]
    public void ParseFeed_WhatIsNewIsReadAndMayBeMissing()
    {
        var feed = NotificationFeedService.ParseFeed("""
        {
          "version": 1,
          "launcher": { "tag": "v1.2.0i", "version": "1.2.0i", "publishedAt": "2026-12-29T17:21:07Z", "url": "https://example.org" },
          "catalog": { "repo": "a/b", "commit": "0123456789012345678901234567890123456789" },
          "mods": { "wol": { "latestVersion": "1", "translations": ["t"],
            "translationsInfo": [ { "key": "es@1", "tag": "t", "id": "es", "name": "Español", "language": "Spanish", "version": "2", "author": "Papillo" } ] } },
          "announcements": [ { "id": "v120i", "title": "Out", "body": "B", "titleEs": "Ya está", "bodyEs": "C", "launcherVersion": "1.2.0i", "url": "u" } ]
        }
        """)!;
        Assert.Equal("1.2.0i", feed.Launcher!.Version);
        Assert.Equal(("a/b", 40), (feed.Catalog!.Repo, feed.Catalog.Commit.Length));
        var pack = Assert.Single(feed.Mods["wol"].TranslationsInfo);
        Assert.Equal(("es@1", "t", "es", "Español", "Spanish", "2", "Papillo"),
            (pack.Key, pack.Tag, pack.Id, pack.Name, pack.Language, pack.Version, pack.Author));
        var news = Assert.Single(feed.Announcements);
        Assert.Equal(("Ya está", "C", "1.2.0i"), (news.TitleEs, news.BodyEs, news.LauncherVersion));

        var old = NotificationFeedService.ParseFeed(SampleJson)!;
        Assert.Null(old.Launcher);
        Assert.Null(old.Catalog);
        Assert.Empty(old.Mods["wol"].TranslationsInfo);
    }

    private const string SampleJson = """
    {
      "version": 1,
      "generatedAt": "2026-06-17T12:00:00Z",
      "mods": {
        "wol": { "latestVersion": "1.0.18", "translations": ["v1.0.18-es", "v1.0.17-pt"] },
        "improvement-mod": { "latestVersion": "9.0.4", "translations": [] }
      }
    }
    """;

    [Fact]
    public void ParseFeed_ValidManifest_MapsModsAndFields()
    {
        var feed = NotificationFeedService.ParseFeed(SampleJson);

        Assert.NotNull(feed);
        Assert.Equal(1, feed!.Version);
        Assert.Equal(2, feed.Mods.Count);

        var wol = feed.Mods["wol"];
        Assert.Equal("1.0.18", wol.LatestVersion);
        Assert.Equal(new[] { "v1.0.18-es", "v1.0.17-pt" }, wol.Translations.ToArray());

        Assert.Empty(feed.Mods["improvement-mod"].Translations);
    }

    [Fact]
    public void ParseFeed_ModIds_MatchCaseInsensitively()
    {
        // The manifest uses "WoL" but the launcher matches profile ids OrdinalIgnoreCase.
        var feed = NotificationFeedService.ParseFeed(
            """{ "version": 1, "mods": { "WoL": { "latestVersion": "2.0" } } }""");

        Assert.NotNull(feed);
        Assert.True(feed!.Mods.TryGetValue("wol", out var entry));
        Assert.Equal("2.0", entry!.LatestVersion);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not json at all")]
    [InlineData("{ unterminated")]
    public void ParseFeed_InvalidOrEmpty_ReturnsNull(string? json)
    {
        Assert.Null(NotificationFeedService.ParseFeed(json));
    }

    [Fact]
    public void ParseFeed_MissingModsKey_YieldsEmptyDictionary()
    {
        var feed = NotificationFeedService.ParseFeed("""{ "version": 1 }""");

        Assert.NotNull(feed);
        Assert.Empty(feed!.Mods);
    }
}
