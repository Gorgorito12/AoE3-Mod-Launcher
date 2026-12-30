using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>What of the central feed is news for this launcher (<see cref="FeedNews"/>).</summary>
public class FeedNewsTests
{
    private static NotificationFeedAnnouncement News(string id, string version = "") =>
        new() { Id = id, Title = "News " + id, Body = "b", LauncherVersion = version };

    private static string[] Ids(IEnumerable<FeedNews.Ring> rings) => rings.Select(r => r.Item.Id + (r.Desktop ? "*" : "")).ToArray();

    /// <summary>The feed is newest first and the bell puts each one on top: rung in that order, the oldest
    /// ended on top, and each opened its own notice on the desktop.</summary>
    [Fact]
    public void SeveralTogetherEndWithTheNewestOnTop_AndOnlyItIsOnTheDesktop()
    {
        var feed = new[] { News("c"), News("b"), News("a"), News("old") };
        Assert.Equal(new[] { "a", "b", "c*" }, Ids(FeedNews.Announcements(feed, new[] { "OLD" }, "v1.2.0i")));
        Assert.Equal(new[] { "c*" }, Ids(FeedNews.Announcements(feed, new[] { "a", "b", "old" }, "v1.2.0i")));
        Assert.Empty(FeedNews.Announcements(feed, new[] { "a", "b", "c", "old" }, "v1.2.0i"));
        Assert.Empty(FeedNews.Announcements(null, Array.Empty<string>(), "v1.2.0i"));
    }

    [Theory]
    [InlineData("v1.2.0i", "1.2.0j", false)]   // not installed yet: the update notice says it
    [InlineData("v1.2.0j", "1.2.0j", true)]    // what is new in what they have
    [InlineData("v1.3.0", "1.2.0j", true)]     // jumped over it
    [InlineData("v1.2.0", "1.2.0a", false)]    // the letter counts
    [InlineData("v1.2.0i", "", true)]          // the news of no version
    [InlineData("v1.2.0i", "soon", true)]      // not a version: nothing to wait for
    public void TheNewsOfAVersionWaitsForIt(string running, string of, bool rings)
        => Assert.Equal(rings, FeedNews.Announcements(new[] { News("n", of) }, Array.Empty<string>(), running).Count == 1);

    [Fact]
    public void AnnouncementsWithNothingToShowAreLeftOut()
        => Assert.Equal(new[] { "ok*" }, Ids(FeedNews.Announcements(
            new[] { News(" "), new NotificationFeedAnnouncement { Id = "x", Title = "" }, null!, News("ok"), News("OK") },
            Array.Empty<string>(), "v1.2.0i")));

    /// <summary>The whole way, as the window does it: seeded with a launcher that is behind, updated, and
    /// what it had been waiting for is said then, once.</summary>
    [Fact]
    public void WhatWaitedIsSaidOnceTheVersionIsInstalled()
    {
        var config = new LauncherConfig();
        var bell = new NotificationCenter(config, persist: () => { });
        var feed = new[] { News("v120j", "1.2.0j"), News("v120i", "1.2.0i") };
        void Read(string running)
        {
            if (bell.SeedAnnouncementBaseline(FeedNews.ForThisVersion(feed, running).Select(a => a.Id))) return;
            foreach (var (a, desktop) in FeedNews.Announcements(feed, config.NotifiedAnnouncementIds, running))
                bell.RaiseAnnouncement(a.Id, a.Title, a.Body, a.Url, quietly: !desktop);
        }
        Read("v1.2.0i");
        Read("v1.2.0i");
        Assert.Empty(bell.Items);
        Read("v1.2.0j");
        Read("v1.2.0j");
        Assert.Equal("News v120j", Assert.Single(bell.Items).Title);
    }

    [Theory]
    [InlineData("1.2.0j", "v1.2.0i", null, true)]
    [InlineData("1.2.0i", "v1.2.0i", null, false)]
    [InlineData("1.2.0h", "v1.2.0i", null, false)]    // a release taken back
    [InlineData("1.2.0j", "v1.2.0i", "1.2.0J", false)] // GitHub was asked about it already
    [InlineData("1.2.0k", "v1.2.0i", "1.2.0j", true)]
    [InlineData("", "v1.2.0i", null, false)]
    [InlineData("https://example.org/x.exe", "v1.2.0i", null, false)]
    public void ANewerLauncherIsAReasonToAsk(string said, string running, string? asked, bool ask)
        => Assert.Equal(ask, FeedNews.NewerLauncher(new NotificationFeedLauncher { Version = said }, running, asked));

    [Fact]
    public void AnOlderServerSaysNothingOfTheLauncher() => Assert.False(FeedNews.NewerLauncher(null, "v1.2.0i", null));

    // ---- translations ------------------------------------------------------

    private static NotificationFeedMod Packs(params (string? Tag, string Key, string Version)[] packs) => new()
    {
        Translations = packs.Select(p => p.Tag ?? p.Key).ToList(),
        TranslationsInfo = packs.Select(p => new NotificationFeedTranslation
        { Tag = p.Tag, Key = p.Key, Id = p.Key.Split('@')[0], Name = "Español", Language = "Spanish", Version = p.Version, Author = "Papillo" }).ToList(),
    };

    [Fact]
    public void APackRingsOnceWhicheverNameItWasKnownBy()
    {
        var entry = Packs(("Español-1.2.0d", "ES-LA@18ca", "1.2.0d"));
        // Rung from the feed by its tag, or by the launcher itself by its hash.
        foreach (var known in new[] { "español-1.2.0D", "es-la@18CA" })
        {
            var packs = FeedNews.Translations(entry, new List<string> { "x", known }, baselineSeeded: true);
            Assert.Empty(packs.Ring);
            Assert.Single(packs.Quietly);
        }
        var both = FeedNews.Translations(entry, new List<string> { "Español-1.2.0d", "ES-LA@18ca" }, true);
        Assert.Empty(both.Ring);
        Assert.Empty(both.Quietly);

        var ring = Assert.Single(FeedNews.Translations(entry, new List<string> { "x" }, false).Ring);
        Assert.Equal(new[] { "Español-1.2.0d", "ES-LA@18ca" }, ring.Names);
        Assert.Equal("ES-LA", ring.Id);
    }

    [Fact]
    public void TheFirstLookAtAModRingsNothing_AndRemembersBothNames()
    {
        var entry = Packs(("t", "es@1", "1"), (null, "pt@2", "2"));
        var first = FeedNews.Translations(entry, new List<string>(), baselineSeeded: false);
        Assert.Empty(first.Ring);
        Assert.Equal(new[] { "t", "es@1", "pt@2" }, first.Quietly);
        // Looked at already, and it had none: its first one is news.
        Assert.Equal(2, FeedNews.Translations(entry, new List<string>(), baselineSeeded: true).Ring.Count);
    }

    /// <summary>The server of before gives names and nothing else; and nothing at all is nothing.</summary>
    [Fact]
    public void AnOlderServerStillRings()
    {
        var entry = new NotificationFeedMod { Translations = { "es@1", "Español-1.2.0d-v1.1", "es@1", " " } };
        var packs = FeedNews.Translations(entry, new List<string> { "x" }, true);
        Assert.Equal(new[] { "es", "Español-1.2.0d-v1.1" }, packs.Ring.Select(p => p.Id));
        Assert.Empty(FeedNews.Translations(new NotificationFeedMod(), new List<string> { "x" }, true).Ring);
        Assert.Empty(FeedNews.Translations(new NotificationFeedMod { Translations = null!, TranslationsInfo = null! }, new List<string>(), true).Ring);
    }

    [Fact]
    public void TheNoticeNamesTheLanguageItsVersionAndItsTranslator()
    {
        string Said(NotificationFeedMod entry) =>
            FeedNews.SayTranslation("Wars of Liberty", FeedNews.Translations(entry, new List<string> { "x" }, true).Ring[0]).SayIn("en")!;
        Assert.Equal("Español 1.2.0d by Papillo is available for Wars of Liberty.", Said(Packs(("Español-1.2.0d-v1.1", "ES-LA@18ca", "1.2.0d"))));
        // Not all of it known: the shorter sentence, never one with a hole.
        Assert.Equal("A new translation is available for Wars of Liberty: Español.", Said(Packs((null, "es@1", ""))));
        Assert.Equal("A new translation is available for Wars of Liberty: es.", Said(new NotificationFeedMod { Translations = { "es@1" } }));
    }
}

/// <summary>When the mods catalog is read again (<see cref="CatalogSignal"/>).</summary>
public class CatalogSignalTests
{
    private const string Repo = "Gorgorito12/aoe3-mods-catalog";
    private static readonly string A = new('a', 40), B = new('b', 40);
    private static readonly DateTime T0 = new(2026, 12, 29, 12, 0, 0, DateTimeKind.Utc);
    private static DateTime At(double minutes) => T0.AddMinutes(minutes);
    private static NotificationFeedCatalog Says(string commit, string repo = Repo) => new() { Repo = repo, Commit = commit };
    private static CatalogFetch Read(double minutes, bool complete = true) => new(At(minutes), complete);

    [Fact]
    public void NothingIsReadWhileItIsTheOneHeld()
    {
        var s = new CatalogSignal();
        for (var m = 0; m <= 60; m += 5)
        {
            s.Hear(Says(A), Repo, At(m));
            Assert.True(s.Knows(At(m)));
            Assert.False(s.ShouldRead(A, null, At(m)));
        }
    }

    /// <summary>GitHub may hand out the files from before the change for five minutes.</summary>
    [Fact]
    public void AChangeIsReadAtOnce_AndAgainWhenTheOldFilesAreGone()
    {
        var s = new CatalogSignal();
        s.Hear(Says(A), Repo, At(0));
        s.Hear(Says(B), Repo, At(5));
        Assert.True(s.ShouldRead(A, null, At(5)));
        Assert.True(s.ShouldRead(A, Read(1), At(5)));         // read, but before the change
        Assert.Null(s.HeldAfter(Read(5)));
        Assert.False(s.ShouldRead(A, Read(5), At(10)));       // too soon to be another
        s.Hear(Says(B), Repo, At(10));
        Assert.True(s.ShouldRead(A, Read(5), At(11)));
        Assert.Equal(B, s.HeldAfter(Read(11)));
        Assert.False(s.ShouldRead(B, Read(11), At(15)));
        // Even if what is held could not be written down.
        Assert.False(s.ShouldRead(A, Read(11), At(15)));
    }

    [Fact]
    public void AReadThatFailedIsTriedAgain_NotAtOnce()
    {
        var s = new CatalogSignal();
        s.Hear(Says(B), Repo, At(0));
        Assert.False(s.ShouldRead(A, Read(0, complete: false), At(5)));
        Assert.True(s.ShouldRead(A, Read(0, complete: false), At(6)));
        Assert.False(s.ShouldRead(A, Read(6, complete: false), At(10)));
        Assert.True(s.ShouldRead(A, Read(6, complete: false), At(11)));
        Assert.Null(s.HeldAfter(Read(6, complete: false)));
        // The one held, with a mod missing from the last read.
        Assert.True(s.ShouldRead(B, Read(6, complete: false), At(11)));
    }

    /// <summary>With nothing to go by, the launcher asks GitHub as it always did.</summary>
    [Fact]
    public void ItSaysNothingWithoutAServerThatKnows()
    {
        var s = new CatalogSignal();
        Assert.False(s.Knows(At(0)));
        s.Hear(null, Repo, At(0));                                           // a server of before
        Assert.False(s.Knows(At(0)));
        s.Hear(Says(A, "someone/else"), Repo, At(0));                        // another catalog in use
        Assert.False(s.Knows(At(0)));
        s.Hear(Says(A), null, At(0));                                        // the catalog is off
        Assert.False(s.Knows(At(0)));
        foreach (var bad in new[] { "", "main", A[1..], A + "a", "../" + A[3..], new string('A', 40) })
        {
            s.Hear(Says(bad), Repo, At(0));
            Assert.False(s.Knows(At(0)));
            Assert.False(s.ShouldRead("", null, At(0)));
        }
        s.Hear(Says(A), Repo.ToUpperInvariant(), At(0));
        Assert.True(s.Knows(At(12)));
        Assert.False(s.Knows(At(13)));                                       // it stopped answering
    }
}
