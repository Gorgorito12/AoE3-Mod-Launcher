using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using WarsOfLibertyLauncher.Services;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>A server that answers what the test says, and remembers what it was asked.</summary>
internal sealed class FakeServer : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _answer;
    public System.Collections.Concurrent.ConcurrentQueue<HttpRequestMessage> Asked { get; } = new();
    public FakeServer(Func<HttpRequestMessage, HttpResponseMessage> answer) => _answer = answer;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Asked.Enqueue(request);
        return Task.FromResult(_answer(request));
    }
    public static HttpResponseMessage Say(string body, HttpStatusCode status = HttpStatusCode.OK, string? etag = null)
    {
        var r = new HttpResponseMessage(status) { Content = new StringContent(body) };
        if (etag != null) r.Headers.TryAddWithoutValidation("ETag", etag);
        return r;
    }
}

/// <summary>Whether the launcher knows that it holds ALL of the catalog.</summary>
public sealed class CatalogFetchTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("aoe3ml-catalog-").FullName;
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private const string Listing = """[{"name":"one","type":"dir"},{"name":"two","type":"dir"},{"name":"README.md","type":"file"}]""";

    private async Task<(int? Mods, bool Complete)> Read(Func<string, HttpResponseMessage> two, string? cache = null)
    {
        var server = new FakeServer(q => q.RequestUri!.AbsolutePath switch
        {
            var p when p.EndsWith("/contents/mods") => FakeServer.Say(Listing),
            var p when p.EndsWith("/one/mod.json") => FakeServer.Say("""{"id":"one","displayName":"One"}"""),
            var p => two(p),
        });
        var service = new ModCatalogService(new HttpClient(server), cache ?? Path.Combine(_dir, "catalog.json"));
        var entries = await service.FetchAsync("owner/repo");
        return (entries?.Count, service.LastWasComplete);
    }

    [Fact]
    public async Task EveryModAnswered()
        => Assert.Equal((2, true), await Read(_ => FakeServer.Say("""{"id":"two","displayName":"Two"}""")));

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task OneThatDidNotAnswerIsAskedForAgain(HttpStatusCode status)
        => Assert.Equal((1, false), await Read(_ => FakeServer.Say("", status)));

    [Fact]
    public async Task OneThatTimedOutIsAskedForAgain()
        => Assert.Equal((1, false), await Read(_ => throw new TaskCanceledException()));

    /// <summary>A folder with no mod.json, or a broken one, says the same however often it is asked.</summary>
    [Fact]
    public async Task OneThatWillNeverBeRightIsNot()
    {
        Assert.Equal((1, true), await Read(_ => FakeServer.Say("", HttpStatusCode.NotFound)));
        Assert.Equal((1, true), await Read(_ => FakeServer.Say("{ broken")));
    }

    [Fact]
    public async Task WhatCouldNotBeKeptIsNotHeld()
    {
        var file = Path.Combine(_dir, "a-file");
        File.WriteAllText(file, "");
        Assert.Equal((2, false), await Read(_ => FakeServer.Say("""{"id":"two","displayName":"Two"}"""), Path.Combine(file, "catalog.json")));
    }

    [Fact]
    public async Task NoListIsNoCatalog()
    {
        var service = new ModCatalogService(new HttpClient(new FakeServer(_ => FakeServer.Say("", HttpStatusCode.Forbidden))), Path.Combine(_dir, "c.json"));
        Assert.Null(await service.FetchAsync("owner/repo"));
        Assert.False(service.LastWasComplete);
        Assert.Empty(Directory.GetFiles(_dir));
    }
}
