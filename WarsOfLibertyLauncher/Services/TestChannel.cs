using WarsOfLibertyLauncher.Models;

namespace WarsOfLibertyLauncher.Services;

/// <summary>
/// "Receive test versions" of one mod (off by default, per installed copy): the releases its author marks as
/// pre-release on GitHub are offered as they come out, and the final one when it does. The only thing the
/// author does is tick that box. Pure, pinned by <c>TestChannelTests</c>.
///
/// <para><b>Which one is newer is the day it was published, never its name.</b> See <see cref="UpdateVerdict"/>:
/// a tag is whatever the author typed.</para>
///
/// <para><b>It never uses the version picker's way.</b> A version picked by hand is pinned, and a pinned copy
/// is told about nothing: somebody trying test 1 would never hear of test 2, nor of the final version.</para>
///
/// <para><see cref="ModState.LastKnownLatestVersion"/> stays the STABLE one always. The notification server,
/// the version picker's "recommended" and every copy without the switch read it.</para>
/// </summary>
internal static class TestChannel
{
    /// <summary>Whether a mod can have it: its author's latest release is followed, and the launcher can check
    /// what it downloads (an external host's fingerprint covers the approved version alone).</summary>
    internal static bool Available(ModProfile? profile)
        => profile is { IsStockGame: false, UpdateMechanism: ModUpdateMechanism.GitHubReleases, GitHubReleases: { FollowLatest: true } gh }
           && !string.IsNullOrWhiteSpace(gh.SourceRepo) && string.IsNullOrEmpty(gh.ExternalAssetUrlTemplate);

    internal static bool On(ModProfile? profile, ModState? state) => state is { TestVersions: true } && Available(profile);

    /// <summary>The newest test version when it came out after <paramref name="stable"/>; empty when the stable
    /// one is the last thing published.</summary>
    internal static string Newest(IReadOnlyList<GitHubReleaseDownloader.ReleaseInfo> releases, string stable)
    {
        // GitHub lists the newest first: the order says it where a date is missing.
        var dated = releases.Select((r, i) => (Release: r, At: r.PublishedAt ?? DateTimeOffset.MinValue, Order: -i)).ToList();
        var test = dated.Where(r => r.Release.Prerelease).OrderByDescending(r => (r.At, r.Order)).FirstOrDefault();
        if (test.Release == null) return "";
        var last = dated.FirstOrDefault(r => Same(r.Release.Tag, stable));
        // A stable one that is not among the last hundred came out before all of them.
        if (last.Release == null || (test.At, test.Order).CompareTo((last.At, last.Order)) > 0) return test.Release.Tag;
        return "";
    }

    /// <summary>Keeps what the list of releases says. <paramref name="etag"/> null = it was read for something else.</summary>
    internal static void Learn(ModState state, string repo, IReadOnlyList<GitHubReleaseDownloader.ReleaseInfo> releases, string stable, string? etag = null)
    {
        state.TestReleases = releases.Where(r => r.Prerelease).Select(r => r.Tag).ToList();
        state.LatestTestVersion = Newest(releases, stable);
        state.TestReleasesRepo = repo;
        state.TestReleasesFor = stable;
        state.TestReleasesETag = etag ?? "";
    }

    /// <summary>A mod that moved to another repository keeps nothing of the old one's.</summary>
    internal static void ForgetIfMoved(ModState state, string repo)
    {
        if (state.TestReleasesRepo.Length == 0 || Same(state.TestReleasesRepo, repo)) return;
        (state.TestReleases, state.LatestTestVersion, state.TestReleasesRepo, state.TestReleasesFor, state.TestReleasesETag)
            = (new(), "", "", "", "");
    }

    internal static bool IsTest(ModState? state, string? tag)
        => !string.IsNullOrEmpty(tag) && state?.TestReleases.Contains(tag, StringComparer.OrdinalIgnoreCase) == true;

    /// <summary>What this copy goes to: the newest test version with the switch on, or the stable one.</summary>
    internal static string Target(ModProfile? profile, ModState? state, string stable)
        => On(profile, state) && Same(state!.TestReleasesRepo, profile!.GitHubReleases!.SourceRepo) && state.LatestTestVersion.Length > 0
            ? state.LatestTestVersion : stable;

    /// <summary>The offer is to leave a test version for the stable one. It is a question, asked once.</summary>
    internal static bool Leaves(ModState? state, string? installed, string? target)
        => IsTest(state, installed) && !string.IsNullOrEmpty(target) && !IsTest(state, target) && !Same(installed, target);

    /// <summary>That question was answered "stay" for this same version: nothing is offered until something
    /// else comes out.</summary>
    internal static bool Declined(ModState? state, string? installed, string? target)
        => Leaves(state, installed, target) && Same(state!.DeclinedStableVersion, target);

    /// <summary>An update into or out of a test version is never made by itself: it is always a choice.</summary>
    internal static bool AsksFirst(ModState? state, string? installed, string? target)
        => IsTest(state, installed) || IsTest(state, target);

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
