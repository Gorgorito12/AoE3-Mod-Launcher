using System.IO;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Repair;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>Leaving a test version: the base-game files it wrote over come back from the player's own game.</summary>
public class BaseFilesRestoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "bfr-" + Guid.NewGuid().ToString("N"));
    private string Mod => Path.Combine(_root, "mod");
    private string Game => Path.Combine(_root, "game");
    private string Backup => Path.Combine(_root, "backup");

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, true); }

    private static void Put(string root, string rel, string text)
    {
        var f = Path.Combine(root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllText(f, text);
    }

    private string Read(string rel) => File.ReadAllText(Path.Combine(Mod, rel));

    private static InstallManifest Of(string[] files, params string[] added)
        => new() { OverlayFiles = files.ToList(), OverlayNetNew = added.ToList() };

    private IReadOnlyList<EngineRestoreItem> Run(InstallManifest before, InstallManifest after, string[]? never = null, string[]? copies = null)
        => BaseFilesRestore.Restore(Mod, before, after, new HashSet<string>(never ?? [], StringComparer.OrdinalIgnoreCase), [Game], copies ?? [], Backup);

    [Fact]
    public void WhatOnlyTheTestVersionCoveredComesBackAndTheRestIsLeftAlone()
    {
        foreach (var f in new[] { "data/techtree.xml", "data/proto.xml", "art/ship.gr2" }) Put(Game, f, "game " + f);
        Put(Mod, "data/techtree.xml", "test"); Put(Mod, "data/proto.xml", "stable"); Put(Mod, "art/ship.gr2", "addon");
        var before = Of(["data/techtree.xml", "data/proto.xml", "art/ship.gr2", "data/new.xml"], "data/new.xml");
        var after = Of(["data/proto.xml"]);
        after.EngineFileHashes["data/techtree.xml"] = new() { Size = 1, Sha256 = "of the test version" };

        var done = Run(before, after, never: ["art/ship.gr2"]);

        Assert.Equal("game data/techtree.xml", Read("data/techtree.xml"));
        Assert.Equal("stable", Read("data/proto.xml"));
        Assert.Equal("addon", Read("art/ship.gr2"));
        Assert.Equal("test", File.ReadAllText(Path.Combine(Backup, "data/techtree.xml")));
        Assert.Equal(new FileInfo(Path.Combine(Game, "data/techtree.xml")).Length, after.EngineFileHashes["data/techtree.xml"].Size);
        Assert.Equal(EngineRestoreResult.Restored, Assert.Single(done).Result);
        Assert.False(File.Exists(Path.Combine(Mod, "data/new.xml")));
    }

    /// <summary>Said to the player: Verify calls those bytes the game's own from then on.</summary>
    [Fact]
    public void WhatCouldNotBePutBackIsCounted()
    {
        Put(Game, "data/a.xml", "game a");
        Put(Mod, "data/a.xml", "test a"); Put(Mod, "data/b.xml", "test b");
        Assert.Equal(1, BaseFilesRestore.Left(Run(Of(["data/a.xml", "data/b.xml"]), Of([]))));
        Assert.Equal("test b", Read("data/b.xml"));
    }

    [Fact]
    public void TheCompiledTwinOfADroppedXmlComesBackOnlyWhereItIsMissing()
    {
        Put(Game, "data/a.xml.XMB", "game a"); Put(Game, "data/b.xml.XMB", "game b");
        Put(Mod, "data/b.xml.XMB", "mine");
        Run(Of(["data/a.xml", "data/b.xml"], "data/a.xml", "data/b.xml"), Of([]));
        Assert.Equal("game a", Read("data/a.xml.XMB"));
        Assert.Equal("mine", Read("data/b.xml.XMB"));
    }

    [Fact]
    public void ATwinNeverComesFromAnotherCopyOfTheGame()
    {
        var other = Path.Combine(_root, "other game");
        Put(Game, "data/a.xml", "game a"); Put(Mod, "data/a.xml", "test");
        Put(other, "data/a.xml", "other a"); Put(other, "data/a.xml.XMB", "other twin");
        BaseFilesRestore.Restore(Mod, Of(["data/a.xml"]), Of([]), new HashSet<string>(), [Game, other], [], Backup);
        Assert.Equal("game a", Read("data/a.xml"));
        Assert.False(File.Exists(Path.Combine(Mod, "data/a.xml.XMB")));
    }

    [Fact]
    public void ItNeverReadsAnotherModsCopyNorWritesOutside()
    {
        Put(Game, "data/x.xml", "game"); Put(Mod, "data/x.xml", "test"); Put(_root, "out.txt", "mine");
        Put(Game, "../out.txt", "mine");
        var items = Run(Of(["data/x.xml", "../out.txt"]), Of([]), copies: [Game]);
        Assert.Equal("test", Read("data/x.xml"));
        Assert.Equal(EngineRestoreResult.NoSource, Assert.Single(items).Result);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(_root, "out.txt")));
    }

    /// <summary>With no engine fingerprints the first refusal is about them, and the one that matters came after.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_ThePlayersOwnGameIsNeverWritten()
    {
        var mod = TestChannelTests.Mod();
        var manifest = new InstallManifest { ModId = mod.Id, InstallPath = Mod };
        Assert.Equal(EngineRestoreRefusal.None, BaseFilesRestore.Eligibility(mod, Mod, manifest, [Game]));
        Assert.Equal(EngineRestoreRefusal.Aoe3Folder, BaseFilesRestore.Eligibility(mod, Mod, manifest, [Mod]));
        Assert.Equal(EngineRestoreRefusal.Aoe3Folder, BaseFilesRestore.Eligibility(mod, Mod, manifest, [Path.Combine(Mod, "bin")]));
        Assert.Equal(EngineRestoreRefusal.StockGame, BaseFilesRestore.Eligibility(ModRegistry.Find("aoe3-tad")!, Mod, manifest, [Game]));
    }

    [Fact]
    public void AFileAlreadyLikeTheGamesIsNotWrittenAgain()
    {
        Put(Game, "bin/data/x.xml", "same"); Put(Mod, "data/x.xml", "same");
        Assert.Equal(EngineRestoreResult.AlreadyGood, Assert.Single(Run(Of(["data/x.xml"]), Of([]))).Result);
        Assert.False(Directory.Exists(Backup));
    }
}
