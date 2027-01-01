using System.IO;
using System.Net;
using System.Text;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;
using Xunit;
using Release = WarsOfLibertyLauncher.Services.GitHubReleaseDownloader.ReleaseInfo;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>"Receive test versions": what is offered, to whom, and that nobody else notices it exists.</summary>
public class TestChannelTests
{
    private static readonly DateTimeOffset Day0 = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    internal static ModProfile Mod(bool follow = true, string external = "", string repo = "owner/mod", string probe = "") => new()
    {
        Id = "test-channel-mod", DisplayName = "Test Mod", UpdateMechanism = ModUpdateMechanism.GitHubReleases,
        InstallType = ModInstallType.IsolatedFolder, InstallProbeFile = probe,
        GitHubReleases = new() { SourceRepo = repo, ApprovedReleaseTag = "v1", FollowLatest = follow, ExternalAssetUrlTemplate = external },
    };

    private static Release R(string tag, int day, bool test = false) => new(tag, tag, test, Day0.AddDays(day));

    private static ModState State(string installed, string stable, params Release[] releases)
    {
        var s = new ModState { InstallPath = @"C:\x", LastKnownVersion = installed, LastKnownLatestVersion = stable, LatestReleaseRepo = "owner/mod", TestVersions = true };
        TestChannel.Learn(s, "owner/mod", releases, stable);
        return s;
    }

    [Fact]
    public void NewerIsTheDayNeverTheName()
    {
        // Tags as real authors type them: a number that "goes down", a date, a word.
        Assert.Equal("2026-12-20", TestChannel.Newest([R("2026-12-20", 5, true), R("v9.9", 1)], "v9.9"));
        Assert.Equal("beta", TestChannel.Newest([R("v10", 1), R("beta", 2, true), R("v2-test", 0, true)], "v10"));
        Assert.Equal("", TestChannel.Newest([R("v1.1", 5), R("v1.1-beta", 3, true), R("v1", 0)], "v1.1"));
    }

    [Fact]
    public void WithNoDatesTheListsOwnOrderDecides()
    {
        Assert.Equal("b2", TestChannel.Newest([new("b2", "", true), new("b1", "", true), new("v1", "", false)], "v1"));
        Assert.Equal("", TestChannel.Newest([new("v1", "", false), new("b1", "", true)], "v1"));
    }

    [Fact]
    public void THE_ONE_THAT_MATTERS_ATesterHearsOfTheNextOneAndOfTheFinal()
    {
        var mod = Mod();
        var on1 = State("b1", "v1", R("b2", 2, true), R("b1", 1, true), R("v1", 0));
        Assert.Equal("b2", UpdateService.EffectiveTag(mod, on1));
        Assert.True(UpdateVerdict.HasUpdateFromLastKnown(mod, on1));

        var final = State("b2", "v2", R("v2", 3), R("b2", 2, true), R("b1", 1, true), R("v1", 0));
        Assert.Equal("v2", UpdateService.EffectiveTag(mod, final));
        Assert.True(UpdateVerdict.HasUpdateFromLastKnown(mod, final));
        Assert.True(TestChannel.Leaves(final, "b2", "v2"));
    }

    [Fact]
    public void AStableFixIsOfferedOnceAndAskedAgainOnlyWhenSomethingElseComesOut()
    {
        var mod = Mod();
        var s = State("b1", "v1.1", R("v1.1", 2), R("b1", 1, true), R("v1", 0));
        s.DeclinedStableVersion = "v1.1";
        Assert.False(UpdateVerdict.HasUpdateFromLastKnown(mod, s));

        TestChannel.Learn(s, "owner/mod", [R("b2", 3, true), R("v1.1", 2), R("b1", 1, true)], "v1.1");
        Assert.True(UpdateVerdict.HasUpdateFromLastKnown(mod, s));

        s.LastKnownLatestVersion = "v1.2";
        TestChannel.Learn(s, "owner/mod", [R("v1.2", 4), R("b2", 3, true), R("v1.1", 2), R("b1", 1, true)], "v1.2");
        Assert.True(UpdateVerdict.HasUpdateFromLastKnown(mod, s));
    }

    [Fact]
    public void TakingTheMarkOffTheSameVersionDownloadsNothing()
    {
        var s = State("v2", "v2", R("v2", 2), R("v1", 0));
        Assert.Equal("v2", UpdateService.EffectiveTag(Mod(), s));
        Assert.False(UpdateVerdict.HasUpdateFromLastKnown(Mod(), s));
    }

    [Fact]
    public void WithTheSwitchOffNothingChanges()
    {
        var s = State("v1", "v1", R("b1", 1, true), R("v1", 0));
        s.TestVersions = false;
        Assert.Equal("v1", UpdateService.EffectiveTag(Mod(), s));
        Assert.False(UpdateVerdict.HasUpdateFromLastKnown(Mod(), s));
        Assert.False(new ModState().TestVersions);
    }

    [Fact]
    public void AVersionPinnedByHandStaysPinned()
    {
        var s = State("v0", "v1", R("b1", 1, true), R("v1", 0));
        s.PinnedVersion = "v0";
        Assert.False(UpdateVerdict.HasUpdateFromLastKnown(Mod(), s));
    }

    [Fact]
    public void OnlyModsTheLauncherCanFollowAndCheckHaveIt()
    {
        Assert.True(TestChannel.Available(Mod()));
        Assert.False(TestChannel.Available(Mod(follow: false)));
        Assert.False(TestChannel.Available(Mod(external: "https://x/{tag}.zip")));
        Assert.False(TestChannel.Available(ModRegistry.Default));
        Assert.False(TestChannel.Available(null));
    }

    [Fact]
    public void AMovedRepositoryOffersNothingOfTheOldOne()
    {
        var s = State("v1", "v1", R("b1", 1, true), R("v1", 0));
        Assert.Equal("v1", UpdateService.EffectiveTag(Mod(repo: "other/mod"), s));
        TestChannel.ForgetIfMoved(s, "other/mod");
        Assert.Empty(s.TestReleases);
        Assert.Equal("", s.LatestTestVersion);
    }

    [Fact]
    public void TheSwitchBelongsToTheCopyAndLeavesWithIt()
    {
        var s = State("b1", "v1", R("b1", 1, true), R("v1", 0));
        s.DeclinedStableVersion = "v1";
        var kept = s.SnapshotActive();
        s.AdoptInstall(new ModInstall { InstallPath = @"C:\y" });
        Assert.False(s.TestVersions);
        Assert.Equal("", s.DeclinedStableVersion);
        s.AdoptInstall(kept);
        Assert.True(s.TestVersions);
        Assert.Equal("v1", s.DeclinedStableVersion);
        s.ClearInstallState();
        Assert.False(s.TestVersions);
    }

    [Fact]
    public void IntoOrOutOfATestVersionIsNeverAutomatic()
    {
        var s = State("v1", "v1", R("b1", 1, true), R("v1", 0));
        Assert.True(TestChannel.AsksFirst(s, "v1", "b1"));
        Assert.True(TestChannel.AsksFirst(s, "b1", "v1"));
        Assert.False(TestChannel.AsksFirst(s, "v0", "v1"));
    }
}

/// <summary>The same, through the real check against a GitHub of our own on this machine.</summary>
[Collection("fake-github")]
public class TestChannelCheckTests : IDisposable
{
    private readonly HttpListener _server = new();
    private readonly string _before = GitHubReleaseDownloader.Api;
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "tc-" + Guid.NewGuid().ToString("N"));
    private readonly List<string> _asked = new();
    private List<(string Tag, bool Test, int Day)> _releases = new();
    private bool _broken;

    public TestChannelCheckTests()
    {
        using (var s = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0))
        {
            s.Start();
            var url = $"http://127.0.0.1:{((IPEndPoint)s.LocalEndpoint).Port}";
            s.Stop();
            _server.Prefixes.Add(url + "/");
            GitHubReleaseDownloader.Api = url;
        }
        _server.Start();
        Directory.CreateDirectory(_folder);
        File.WriteAllText(Path.Combine(_folder, "testmod.txt"), "x");
        File.WriteAllText(Path.Combine(_folder, "RockallDLL.dll"), "x");
        _ = Task.Run(ServeAsync);
    }

    public void Dispose()
    {
        GitHubReleaseDownloader.Api = _before;
        _server.Close();
        Directory.Delete(_folder, true);
    }

    private async Task ServeAsync()
    {
        while (_server.IsListening)
        {
            HttpListenerContext c;
            try { c = await _server.GetContextAsync(); } catch { return; }
            var path = c.Request.Url!.AbsolutePath;
            string Json((string Tag, bool Test, int Day) r)
                => $$"""{"tag_name":"{{r.Tag}}","name":"{{r.Tag}}","prerelease":{{(r.Test ? "true" : "false")}},"draft":false,"published_at":"2026-12-{{r.Day:00}}T10:00:00Z","assets":[]}""";
            bool latest = path.EndsWith("/latest");
            var body = latest ? Json(_releases.Where(r => !r.Test).OrderByDescending(r => r.Day).First())
                : "[" + string.Join(",", _releases.OrderByDescending(r => r.Day).Select(Json)) + "]";
            var etag = $"\"{(uint)body.GetHashCode()}\"";
            if (_broken && !latest) c.Response.StatusCode = 403;
            else if (c.Request.Headers["If-None-Match"] == etag) c.Response.StatusCode = 304;
            else
            {
                c.Response.Headers["ETag"] = etag;
                c.Response.ContentType = "application/json";
                c.Response.OutputStream.Write(Encoding.UTF8.GetBytes(body));
            }
            lock (_asked) _asked.Add($"{(latest ? "latest" : "list")} {c.Response.StatusCode}");
            c.Response.Close();
        }
    }

    private async Task<(string? Current, string? Latest)> Check(LauncherConfig config, ModProfile mod)
    {
        lock (_asked) _asked.Clear();
        var r = await new UpdateService(config, mod).CheckAsync();
        Assert.True(r.IsValidInstall);
        return (r.CurrentVersion?.Ver, r.LatestVersion?.Ver);
    }

    [Fact]
    public async Task FromTheFirstTestVersionToTheFinalOne()
    {
        var mod = TestChannelTests.Mod(probe: "testmod.txt");
        var config = new LauncherConfig();
        var state = config.GetState(mod.Id);
        (state.InstallPath, state.LastKnownVersion) = (_folder, "v1");
        _releases = [("v1", false, 1), ("2026-12-05", true, 5)];

        // Off: the stable one, and the list is not even asked for.
        Assert.Equal(("v1", "v1"), await Check(config, mod));
        Assert.DoesNotContain(_asked, a => a.StartsWith("list"));

        state.TestVersions = true;
        Assert.Equal(("v1", "2026-12-05"), await Check(config, mod));
        Assert.Equal("v1", state.LastKnownLatestVersion);
        // Nothing new: both answers cost nothing.
        Assert.Equal(("v1", "2026-12-05"), await Check(config, mod));
        Assert.Equal(["latest 304", "list 304"], _asked);

        // On it. Its name is a real one: it is not taken for the stable version.
        state.LastKnownVersion = "2026-12-05";
        Assert.Equal(("2026-12-05", "2026-12-05"), await Check(config, mod));
        _releases.Add(("beta2", true, 7));
        Assert.Equal(("2026-12-05", "beta2"), await Check(config, mod));

        // The stable gets a fix, then the final comes out.
        state.LastKnownVersion = "beta2";
        _releases.Add(("v1.0.1", false, 9));
        Assert.Equal(("beta2", "v1.0.1"), await Check(config, mod));
        state.DeclinedStableVersion = "v1.0.1";
        var result = await new UpdateService(config, mod).CheckAsync();
        Assert.Equal(UpdateVerdict.UpdateOffer.UpToDate, UpdateVerdict.Evaluate(result, mod, state));
        _releases.Add(("v2", false, 12));
        result = await new UpdateService(config, mod).CheckAsync();
        Assert.Equal("v2", result.LatestVersion?.Ver);
        Assert.Equal(UpdateVerdict.UpdateOffer.UpdateAvailable, UpdateVerdict.Evaluate(result, mod, state));
    }

    [Fact]
    public async Task ACopyOnATestVersionIsNotStampedWithTheStableOne()
    {
        var mod = TestChannelTests.Mod(probe: "testmod.txt");
        var config = new LauncherConfig();
        var state = config.GetState(mod.Id);
        (state.InstallPath, state.LastKnownVersion) = (_folder, "b1");
        _releases = [("v1", false, 1), ("b1", true, 5)];
        // Installed by hand from the list, with the switch off: the check must leave its name alone.
        var (candidates, tags) = await new GitHubReleaseDownloader().ListReleaseCandidatesAsync("owner/mod", 5);
        Assert.Empty(candidates);
        Assert.Contains("b1", tags);
        Assert.Equal(("b1", "v1"), await Check(config, mod));
        Assert.Equal("b1", state.LastKnownVersion);
    }

    [Fact]
    public async Task AListThatCannotBeReadKeepsWhatWasKnown()
    {
        var mod = TestChannelTests.Mod(probe: "testmod.txt");
        var config = new LauncherConfig();
        var state = config.GetState(mod.Id);
        (state.InstallPath, state.LastKnownVersion, state.TestVersions) = (_folder, "v1", true);
        _releases = [("v1", false, 1), ("b1", true, 5)];
        Assert.Equal(("v1", "b1"), await Check(config, mod));
        _broken = true;
        Assert.Equal(("v1", "b1"), await Check(config, mod));
    }
}
