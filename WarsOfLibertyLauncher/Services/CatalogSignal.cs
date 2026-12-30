using System;

namespace WarsOfLibertyLauncher.Services;

/// <summary>How the last read of the catalog over the network went.</summary>
/// <param name="StartedUtc">When it STARTED: what it read is at least as new as this.</param>
/// <param name="Complete">Every mod's file answered. One that did not is missing from the list.</param>
public sealed record CatalogFetch(DateTime StartedUtc, bool Complete);

/// <summary>
/// When to read the catalog again, from what the central feed says about it.
///
/// <para>The feed names the commit the catalog is at, so the launcher can tell that nothing changed
/// without asking GitHub: it used to re-read all of it (one request per mod) every quarter of an hour
/// and each time the window came to the front. <b>The commit is only a signal.</b> The catalog says
/// where every mod is downloaded from, so it is always read from GitHub, by its own address; the feed
/// cannot make the launcher read another one.</para>
///
/// <para>GitHub hands out the files of a branch from copies up to five minutes old. A change is
/// therefore read at once, and again when those copies have gone.</para>
/// </summary>
public sealed class CatalogSignal
{
    /// <summary>How long after a change GitHub may still hand out the files from before it.</summary>
    internal static readonly TimeSpan Settles = TimeSpan.FromMinutes(6);

    /// <summary>Between tries when one did not go well.</summary>
    internal static readonly TimeSpan Retry = TimeSpan.FromMinutes(5);

    /// <summary>What the feed said counts for this long: it is asked every five minutes.</summary>
    internal static readonly TimeSpan Lasts = TimeSpan.FromMinutes(12);

    private string? _commit;
    private DateTime _firstSeenUtc;
    private DateTime _heardUtc;

    /// <summary>What the feed says now. Nothing (an older server, no answer), or another catalog than
    /// the one in use, and the launcher goes on asking GitHub as it always did.</summary>
    public void Hear(NotificationFeedCatalog? said, string? repoInUse, DateTime nowUtc)
    {
        if (said == null || !IsCommit(said.Commit)
            || !string.Equals(said.Repo, repoInUse, StringComparison.OrdinalIgnoreCase))
        {
            _commit = null;
            return;
        }
        if (!string.Equals(_commit, said.Commit, StringComparison.Ordinal)) _firstSeenUtc = nowUtc;
        (_commit, _heardUtc) = (said.Commit, nowUtc);
    }

    /// <summary>Whether <see cref="ShouldRead"/> can be believed.</summary>
    public bool Knows(DateTime nowUtc) => _commit != null && nowUtc - _heardUtc <= Lasts;

    /// <param name="have">The commit of the catalog the launcher holds, or empty.</param>
    /// <param name="last">The last read of this session, or null.</param>
    public bool ShouldRead(string? have, CatalogFetch? last, DateTime nowUtc)
    {
        if (_commit == null || Settled(last)) return false;
        bool behind = !string.Equals(_commit, have, StringComparison.Ordinal);
        if (behind && (last == null || last.StartedUtc < _firstSeenUtc)) return true;
        // Read too soon to be sure, or not all of it.
        if (!behind && last is not { Complete: false }) return false;
        return nowUtc - _firstSeenUtc >= Settles && (last!.Complete || nowUtc - last.StartedUtc >= Retry);
    }

    /// <summary>The commit whose files the launcher surely holds after <paramref name="last"/>, or null.</summary>
    public string? HeldAfter(CatalogFetch? last) => Settled(last) ? _commit : null;

    private bool Settled(CatalogFetch? last)
        => _commit != null && last is { Complete: true } && last.StartedUtc - _firstSeenUtc >= Settles;

    private static bool IsCommit(string? s)
    {
        if (s is not { Length: 40 }) return false;
        foreach (var c in s)
            if (c is not ((>= '0' and <= '9') or (>= 'a' and <= 'f'))) return false;
        return true;
    }
}
