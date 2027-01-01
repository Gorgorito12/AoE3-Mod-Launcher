using System;
using WarsOfLibertyLauncher.Models;

namespace WarsOfLibertyLauncher.Services;

/// <summary>
/// The one place that answers "does this mod have an update waiting?".
///
/// <para><b>Why this exists.</b> Three screens asked that question and two of them got it
/// wrong, in the same way. The dashboard compared the installed tag against the latest one;
/// the Properties dialog and the Workshop row both read
/// <see cref="UpdateService.CheckResult.PendingDownloads"/> instead — and that list is a
/// WolPatcher concept. <see cref="UpdateService"/> returns it EMPTY by construction for
/// <see cref="ModUpdateMechanism.GitHubReleases"/>, <see cref="ModUpdateMechanism.Manual"/>
/// and <see cref="ModUpdateMechanism.DelegatedExternal"/>, so for those mods the verdict could
/// never be anything but "up to date" — a green panel over a mod with three newer releases
/// published, and a Workshop badge and an "Updates" filter that were blind to the same mods.
/// One judge, so the three cannot drift apart again.</para>
///
/// <para><b>Equality, never ordering.</b> A tag is whatever the modder typed. Improvement Mod
/// names its releases <c>25.07.2026</c>; parsing that as a version number sorts it by DAY and
/// decides that <c>06.09.2026</c> is older. So nothing here tries to rank two tags: the source
/// declares which release is the latest one, and this only asks whether the installed tag is
/// that one. Different means there is something to offer.</para>
/// </summary>
internal static class UpdateVerdict
{
    /// <summary>What the launcher should say about a mod's update state.</summary>
    internal enum UpdateOffer
    {
        /// <summary>No valid install to compare against.</summary>
        NotInstalled,

        /// <summary>Installed, but the launcher never stamped which version — the ordinary
        /// state of a DETECTED GitHubReleases mod. Still offerable: the re-overlay stamps it.</summary>
        VersionUnknown,

        /// <summary>The installed tag is the one the source calls latest.</summary>
        UpToDate,

        /// <summary>There is something newer to install.</summary>
        UpdateAvailable,

        /// <summary>There is, but the user pinned this version and asked not to be prompted.</summary>
        PausedByPin,

        /// <summary>The check itself did not produce a usable answer.</summary>
        Failed,
    }

    /// <summary>
    /// The verdict for one mod.
    /// </summary>
    /// <param name="result">The check result, or null when the check failed outright.</param>
    /// <param name="profile">The mod, for its <see cref="ModProfile.UpdateMechanism"/>.</param>
    /// <param name="state">That mod's persisted state, for <see cref="ModState.PinnedVersion"/>.</param>
    internal static UpdateOffer Evaluate(
        UpdateService.CheckResult? result, ModProfile? profile, ModState? state)
    {
        if (result == null || profile == null) return UpdateOffer.Failed;
        if (!result.IsValidInstall) return UpdateOffer.NotInstalled;

        var current = result.CurrentVersion?.Ver;
        var latest = result.LatestVersion?.Ver;

        bool offer;
        if (profile.UpdateMechanism == ModUpdateMechanism.WolPatcher)
        {
            // A valid install whose key files match NO entry in UpdateInfo.xml (e.g. modified
            // XMLs, an unrecognised submod, or a stale mirror). UpdateService populates
            // PendingDownloads with the entire patch chain as a fallback when CurrentVersion
            // is null, which MainWindow deliberately refuses to apply — keeping Play instead
            // of pushing a full-chain reinstall. Check CurrentVersion BEFORE PendingDownloads
            // so the Library badge, the "Updates" filter, the context menu and Mod Properties
            // all agree with the primary button.
            if (string.IsNullOrEmpty(current)) return UpdateOffer.VersionUnknown;
            offer = result.PendingDownloads.Count > 0;
        }
        else
        {
            // Nothing published to compare against: the check produced no answer rather than
            // an answer of "up to date". Saying "you're current" off a failed fetch is the
            // lie this class was written to remove.
            if (string.IsNullOrEmpty(latest)) return UpdateOffer.Failed;

            // A valid install whose version was never stamped. Offer the re-overlay: it is an
            // update in place, and its tail stamps LastKnownVersion, so one click self-heals.
            if (string.IsNullOrEmpty(current)) return UpdateOffer.VersionUnknown;

            // On a test version and staying on it: the stable one was already offered.
            offer = !string.Equals(current, latest, StringComparison.OrdinalIgnoreCase)
                && !TestChannel.Declined(state, current, latest);
        }

        if (!offer) return UpdateOffer.UpToDate;

        // The user opted to keep playing this version. Nothing is auto-updated either way —
        // the pin only decides whether they are prompted.
        var pinned = state?.PinnedVersion;
        if (!string.IsNullOrEmpty(pinned)
            && !string.IsNullOrEmpty(current)
            && string.Equals(pinned, current, StringComparison.OrdinalIgnoreCase))
        {
            return UpdateOffer.PausedByPin;
        }

        return UpdateOffer.UpdateAvailable;
    }

    /// <summary>
    /// What the LAST check already learned, for a mod not checked yet this session: the Library
    /// drew every mod as up to date until the network answered, although the installed tag and
    /// the latest one were both on disk from the session before. GitHubReleases only, and only
    /// when both tags are known: the patcher's answer is a list nothing persists, and an
    /// unknown version is left for the real check to say. The cached latest is trusted only for
    /// the repository it came from (a mod moved to another repo must not keep the old one's).
    /// The check that follows replaces this answer either way.
    /// </summary>
    internal static bool HasUpdateFromLastKnown(ModProfile? profile, ModState? state)
    {
        if (profile?.UpdateMechanism != ModUpdateMechanism.GitHubReleases || state == null) return false;
        var gh = profile.GitHubReleases;
        var current = state.LastKnownVersion;
        if (gh == null || string.IsNullOrEmpty(current)) return false;

        var cached = string.Equals(state.LatestReleaseRepo, gh.SourceRepo, StringComparison.OrdinalIgnoreCase)
            ? state.LastKnownLatestVersion
            : null;
        // A mod that follows its author's latest release: only what a check actually learned.
        // Falling back to the catalog's approved tag here called a player on a NEWER release
        // out of date (Improvement Mod installed 24.07, approved 19.07): the approved tag is an
        // offline seed, not "the latest".
        bool followsLatest = gh.FollowLatest && string.IsNullOrEmpty(gh.ExternalAssetUrlTemplate);
        if (followsLatest && string.IsNullOrWhiteSpace(cached)) return false;
        var latest = TestChannel.Target(profile, state, UpdateService.ResolveEffectiveGitHubTag(gh, cached));
        if (string.IsNullOrEmpty(latest) || string.Equals(current, latest, StringComparison.OrdinalIgnoreCase)
            || TestChannel.Declined(state, current, latest))
            return false;

        var pinned = state.PinnedVersion;
        return string.IsNullOrEmpty(pinned) || !string.Equals(pinned, current, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Whether there is an update worth showing a badge for. <see cref="UpdateOffer.VersionUnknown"/>
    /// counts ONLY for <see cref="ModUpdateMechanism.GitHubReleases"/>, where the launcher offers
    /// an in-place re-overlay that stamps the version. For <see cref="ModUpdateMechanism.WolPatcher"/>
    /// an unrecognised install deliberately stays on Play (no reinstall offered), so it must not
    /// wear an Update badge or expose an Update menu item that would just launch the game.
    /// </summary>
    internal static bool HasUpdate(
        UpdateService.CheckResult? result, ModProfile? profile, ModState? state)
    {
        var offer = Evaluate(result, profile, state);
        if (offer == UpdateOffer.UpdateAvailable) return true;
        return offer == UpdateOffer.VersionUnknown
            && profile?.UpdateMechanism == ModUpdateMechanism.GitHubReleases;
    }
}
