using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// Tests for the optional GitHubReleases incremental delta-patch feature
/// (<see cref="DeltaPatchService"/>): the pure diff/select/eligibility/pre-verify logic and a
/// generator round-trip. The download/apply path is integration (Windows smoke) — these pin the
/// robustness guards that must never regress: pre-verify rejects a diverged/mislabeled base, the
/// diff is exact, and the external-hosted gate holds.
/// </summary>
public class DeltaPatchTests : IDisposable
{
    private readonly List<string> _temp = new();

    private string NewTempDir()
    {
        var dir = Directory.CreateTempSubdirectory("delta-test-").FullName;
        _temp.Add(dir);
        return dir;
    }

    public void Dispose()
    {
        foreach (var d in _temp)
            try { Directory.Delete(d, recursive: true); } catch { }
    }

    // ---------------------------------------------------------------- ComputeDiff

    [Fact]
    public void ComputeDiff_ClassifiesAddedChangedDeleted()
    {
        var oldH = new Dictionary<string, string>
        {
            ["data/keep.xml"] = "aaaa",
            ["data/change.xml"] = "bbbb",
            ["data/gone.xml"] = "cccc",
        };
        var newH = new Dictionary<string, string>
        {
            ["data/keep.xml"] = "aaaa",       // unchanged → not in patch
            ["data/change.xml"] = "b2b2",      // changed
            ["data/new.xml"] = "dddd",         // added
        };

        var (changed, deleted) = DeltaPatchService.ComputeDiff(oldH, newH);

        Assert.Equal(new[] { "data/change.xml", "data/new.xml" }, changed.Select(c => c.Path).ToArray());
        Assert.Equal(new[] { "data/gone.xml" }, deleted.ToArray());

        var chg = changed.Single(c => c.Path == "data/change.xml");
        Assert.Equal("bbbb", chg.FromSha256);
        Assert.Equal("b2b2", chg.Sha256);

        var add = changed.Single(c => c.Path == "data/new.xml");
        Assert.Null(add.FromSha256);          // an addition has no prior hash
        Assert.Equal("dddd", add.Sha256);
    }

    // ---------------------------------------------------------------- SelectPatch

    [Fact]
    public void SelectPatch_MatchesFromAndToTag_ElseNull()
    {
        var a = new DeltaPatchService.DeltaPatchDescriptor { FromTag = "v1.0", ToTag = "v1.1" };
        var b = new DeltaPatchService.DeltaPatchDescriptor { FromTag = "v0.9", ToTag = "v1.1" };
        var set = new[] { a, b };

        Assert.Same(a, DeltaPatchService.SelectPatch(set, "v1.0", "v1.1"));
        Assert.Same(b, DeltaPatchService.SelectPatch(set, "v0.9", "v1.1"));
        Assert.Same(a, DeltaPatchService.SelectPatch(set, "V1.0", "V1.1"));   // case-insensitive
        Assert.Null(DeltaPatchService.SelectPatch(set, "v0.5", "v1.1"));       // version skip → full
        Assert.Null(DeltaPatchService.SelectPatch(set, "v1.0", "v2.0"));       // wrong target
        Assert.Null(DeltaPatchService.SelectPatch(set, "", "v1.1"));
    }

    // ---------------------------------------------------------------- IsEligible

    [Fact]
    public void IsEligible_RequiresGitHubReleasesOptInAndNotExternal()
    {
        ModProfile Gh(bool delta, string external = "") => new()
        {
            Id = "m",
            UpdateMechanism = ModUpdateMechanism.GitHubReleases,
            GitHubReleases = new GitHubReleasesSettings
            {
                SourceRepo = "o/r",
                ApprovedReleaseTag = "v1",
                DeltaPatches = delta,
                ExternalAssetUrlTemplate = external,
            },
        };

        Assert.True(DeltaPatchService.IsEligible(Gh(delta: true)));
        Assert.False(DeltaPatchService.IsEligible(Gh(delta: false)));                        // opt-in off
        Assert.False(DeltaPatchService.IsEligible(Gh(delta: true, external: "https://x/{tag}.zip"))); // external-hosted
        Assert.False(DeltaPatchService.IsEligible(new ModProfile { Id = "m", UpdateMechanism = ModUpdateMechanism.WolPatcher }));
        Assert.False(DeltaPatchService.IsEligible(null));
    }

    /// <summary>
    /// Which tag a delta route may aim at, per OPERATION — the half of the rule that used to be a
    /// bare condition inside RepairInstallAsync and was therefore pinned by nothing.
    ///
    /// <para>The REPAIR case is the one that matters: a repair runs because the install is damaged,
    /// so patching it is the single situation where a patch could make things worse rather than
    /// faster. The version-pick case is the one that changed — it used to be refused, which also
    /// left the patch-only rescue unreachable from the picker.</para>
    /// </summary>
    [Fact]
    public void ResolveDeltaTarget_RefusesARepairAndPrefersThePickedVersion()
    {
        var mod = new ModProfile
        {
            Id = "m",
            UpdateMechanism = ModUpdateMechanism.GitHubReleases,
            GitHubReleases = new GitHubReleasesSettings
            {
                SourceRepo = "o/r", ApprovedReleaseTag = "v1", DeltaPatches = true,
            },
        };

        // A plain repair never patches, whatever else is true.
        Assert.Null(DeltaPatchService.ResolveDeltaTarget(mod, asUpdate: false, null, "v3"));
        Assert.Null(DeltaPatchService.ResolveDeltaTarget(mod, asUpdate: false, "v2", "v3"));

        // Ordinary update → the effective tag (approved, or the resolved latest).
        Assert.Equal("v3", DeltaPatchService.ResolveDeltaTarget(mod, asUpdate: true, null, "v3"));

        // Version picker → the tag the player clicked, forward or backward. Backward simply finds
        // no route later (patches are directional), which is the planner's business, not this one's.
        Assert.Equal("v2", DeltaPatchService.ResolveDeltaTarget(mod, asUpdate: true, "v2", "v3"));

        // Nothing to aim at is not a route.
        Assert.Null(DeltaPatchService.ResolveDeltaTarget(mod, asUpdate: true, "", ""));
        Assert.Null(DeltaPatchService.ResolveDeltaTarget(mod, asUpdate: true, null, null));

        // Eligibility still gates everything — a mod that never opted in is refused both ways.
        var optedOut = new ModProfile
        {
            Id = "m",
            UpdateMechanism = ModUpdateMechanism.GitHubReleases,
            GitHubReleases = new GitHubReleasesSettings
            {
                SourceRepo = "o/r", ApprovedReleaseTag = "v1", DeltaPatches = false,
            },
        };
        Assert.Null(DeltaPatchService.ResolveDeltaTarget(optedOut, asUpdate: true, null, "v3"));
        Assert.Null(DeltaPatchService.ResolveDeltaTarget(optedOut, asUpdate: true, "v2", "v3"));
    }

    // ---------------------------------------------------------------- PreVerify

    private static InstallManifest ManifestWith(params (string path, string sha)[] files)
    {
        var m = new InstallManifest();
        foreach (var (p, s) in files)
            m.FileHashes[p] = new FileFingerprint(1, s);
        return m;
    }

    [Fact]
    public void PreVerify_StrongPath_AcceptsMatchingFromHash_RejectsMismatch()
    {
        var manifest = ManifestWith(("data/protoy.xml", "aaaa"));

        var ok = new DeltaPatchService.DeltaPatchDescriptor
        {
            FromTag = "v1", ToTag = "v2",
            Changed = { new() { Path = "data/protoy.xml", FromSha256 = "aaaa", Sha256 = "bbbb" } },
        };
        Assert.True(DeltaPatchService.PreVerify(@"C:\nope", manifest, ok, null));

        var diverged = new DeltaPatchService.DeltaPatchDescriptor
        {
            FromTag = "v1", ToTag = "v2",
            Changed = { new() { Path = "data/protoy.xml", FromSha256 = "ZZZZ", Sha256 = "bbbb" } },
        };
        Assert.False(DeltaPatchService.PreVerify(@"C:\nope", manifest, diverged, null));
    }

    [Fact]
    public void PreVerify_Addition_OkWhenAbsentFromManifest_RejectsInconsistentFromHash()
    {
        var manifest = ManifestWith(("data/protoy.xml", "aaaa"));

        // A genuine addition: blank fromSha256, path not in the manifest → allowed.
        var addition = new DeltaPatchService.DeltaPatchDescriptor
        {
            FromTag = "v1", ToTag = "v2",
            Changed = { new() { Path = "data/new.xml", FromSha256 = null, Sha256 = "dddd" } },
        };
        Assert.True(DeltaPatchService.PreVerify(@"C:\nope", manifest, addition, null));

        // Inconsistent: a non-blank fromSha256 for a file the manifest doesn't know → reject.
        var inconsistent = new DeltaPatchService.DeltaPatchDescriptor
        {
            FromTag = "v1", ToTag = "v2",
            Changed = { new() { Path = "data/new.xml", FromSha256 = "eeee", Sha256 = "dddd" } },
        };
        Assert.False(DeltaPatchService.PreVerify(@"C:\nope", manifest, inconsistent, null));
    }

    [Fact]
    public void PreVerify_DegradedPath_VerifiesLiveFileAgainstManifest()
    {
        var install = NewTempDir();
        var rel = "data/live.xml";
        var full = Path.Combine(install, "data", "live.xml");
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, "hello");
        var liveHash = VerifyService.ComputeFingerprintOf(full).Sha256;

        // No fromSha256 in the descriptor → PreVerify hashes the live file vs the manifest.
        var manifestOk = ManifestWith((rel, liveHash));
        var desc = new DeltaPatchService.DeltaPatchDescriptor
        {
            FromTag = "v1", ToTag = "v2",
            Changed = { new() { Path = rel, FromSha256 = null, Sha256 = "newhash" } },
        };
        Assert.True(DeltaPatchService.PreVerify(install, manifestOk, desc, null));

        // Manifest records a different hash than what's on disk (diverged install) → reject.
        var manifestBad = ManifestWith((rel, "somethingelse"));
        Assert.False(DeltaPatchService.PreVerify(install, manifestBad, desc, null));
    }

    // ---------------------------------------------------------------- generator round-trip

    [Fact]
    public async Task GeneratePatchAsync_ACancelLeavesNothingInTheOutputFolder()
    {
        var root = Path.Combine(Path.GetTempPath(), "patchgen-cancel-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var oldZip = Path.Combine(root, "old.zip");
            var newZip = Path.Combine(root, "new.zip");
            foreach (var zipPath in new[] { oldZip, newZip })
            {
                using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
                using var writer = new StreamWriter(zip.CreateEntry("data/a.txt").Open());
                writer.Write(zipPath);
            }
            var output = Path.Combine(root, "out");
            using var cts = new CancellationTokenSource();
            var report = new Progress<DeltaPatchService.PatchGenerationProgress>();
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                DeltaPatchService.GeneratePatchAsync(oldZip, newZip, "v1", "v2", output, cts.Token, report));

            Assert.Empty(Directory.GetFiles(output));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public async Task GeneratePatchAsync_ReportsEachStageAndRefusesAnEntryOutsideTheFolder()
    {
        var root = Path.Combine(Path.GetTempPath(), "patchgen-slip-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var good = Path.Combine(root, "good.zip");
            var bad = Path.Combine(root, "bad.zip");
            using (var zip = ZipFile.Open(good, ZipArchiveMode.Create))
            using (var writer = new StreamWriter(zip.CreateEntry("a.txt").Open())) writer.Write("x");
            using (var zip = ZipFile.Open(bad, ZipArchiveMode.Create))
            using (var writer = new StreamWriter(zip.CreateEntry("../evil.txt").Open())) writer.Write("x");

            await Assert.ThrowsAsync<IOException>(() =>
                DeltaPatchService.GeneratePatchAsync(bad, good, "v1", "v2", Path.Combine(root, "out")));
            Assert.False(File.Exists(Path.Combine(root, "evil.txt")));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Theory]
    [InlineData(DeltaPatchService.PatchGenerationPhase.ComparingOld, 0, 10, 0, 1, 0.0)]
    [InlineData(DeltaPatchService.PatchGenerationPhase.Writing, 10, 10, 0, 1, 1.0)]
    [InlineData(DeltaPatchService.PatchGenerationPhase.Writing, 10, 10, 0, 2, 0.5)]
    [InlineData(DeltaPatchService.PatchGenerationPhase.ComparingOld, 0, 10, 1, 2, 0.5)]
    public void ProgressRunsAcrossBothPatches(
        DeltaPatchService.PatchGenerationPhase phase, int done, int total, int index, int patches, double expected)
        => Assert.Equal(expected, new DeltaPatchService.PatchGenerationProgress(phase, done, total).Overall(index, patches), 3);

    [Fact]
    public void AStageWithNothingToDoCountsAsDone()
        => Assert.Equal(1.0, new DeltaPatchService.PatchGenerationProgress(
            DeltaPatchService.PatchGenerationPhase.Writing, 0, 0).Overall(0, 1), 3);

    [Fact]
    public async Task GeneratePatchAsync_ProducesPatchWithOnlyChangedFiles_AndDescriptor()
    {
        var oldDir = NewTempDir();
        var newDir = NewTempDir();
        var outDir = NewTempDir();

        // OLD overlay: keep, change, gone.
        Write(oldDir, "data/keep.xml", "same");
        Write(oldDir, "data/change.xml", "old-bytes");
        Write(oldDir, "data/gone.xml", "removed");
        Write(oldDir, "art/keep.ddt", "same");
        // NEW overlay: keep (identical), change (new bytes), new (added). gone is dropped.
        Write(newDir, "data/keep.xml", "same");
        Write(newDir, "data/change.xml", "new-bytes");
        Write(newDir, "data/new.xml", "added");
        Write(newDir, "art/keep.ddt", "same");

        var oldZip = Path.Combine(outDir, "old.zip");
        var newZip = Path.Combine(outDir, "new.zip");
        ZipFile.CreateFromDirectory(oldDir, oldZip);
        ZipFile.CreateFromDirectory(newDir, newZip);

        var result = await DeltaPatchService.GeneratePatchAsync(oldZip, newZip, "v1.0", "v1.1", outDir);

        Assert.Equal(2, result.ChangedCount);     // change.xml + new.xml
        Assert.Equal(1, result.DeletedCount);      // gone.xml
        Assert.True(File.Exists(result.PatchZipPath));
        Assert.True(File.Exists(result.PatchJsonPath));

        // The generator dialog previews these names BEFORE anything is written, so the modder
        // can see what they will be uploading. That preview asks StemFor; so does the writer
        // above. Pinning them together is what stops the screen naming one thing and the disk
        // holding another — a disagreement the modder could only catch by comparing a folder
        // against a screen they had already believed.
        var stem = DeltaPatchService.PatchAssetNaming.StemFor("v1.0", "v1.1");
        Assert.Equal(stem + ".zip", Path.GetFileName(result.PatchZipPath));
        Assert.Equal(stem + ".json", Path.GetFileName(result.PatchJsonPath));

        // The patch zip carries ONLY the changed/added files, not the unchanged one.
        using var zip = ZipFile.OpenRead(result.PatchZipPath);
        var names = zip.Entries.Select(e => e.FullName.Replace('\\', '/')).OrderBy(x => x).ToArray();
        Assert.Equal(new[] { "data/change.xml", "data/new.xml" }, names);
    }

    /// <summary>
    /// A zip with everything inside one folder is installed without that folder, and the patch kept it: its
    /// paths began in "MyMod/", so no launcher could use it. Each zip is read by the installer's rule.
    /// </summary>
    [Theory]
    [InlineData("", "")]
    [InlineData("MyMod/", "MyMod/")]
    [InlineData("MyMod v1/", "MyMod v2/")]
    [InlineData("MyMod/", "")]
    [InlineData("", "outer/MyMod/")]
    public async Task THE_ONE_THAT_MATTERS_APatchSaysThePathsOfTheInstall(string oldFolder, string newFolder)
    {
        var (oldDir, newDir, outDir) = (NewTempDir(), NewTempDir(), NewTempDir());
        Write(oldDir, oldFolder + "data/change.xml", "old-bytes");
        Write(oldDir, oldFolder + "data/gone.xml", "removed");
        Write(oldDir, oldFolder + "art/keep.ddt", "same");
        Write(newDir, newFolder + "data/change.xml", "new-bytes");
        Write(newDir, newFolder + "data/new.xml", "added");
        Write(newDir, newFolder + "art/keep.ddt", "same");
        var (oldZip, newZip) = (Path.Combine(outDir, "old.zip"), Path.Combine(outDir, "new.zip"));
        ZipFile.CreateFromDirectory(oldDir, oldZip);
        ZipFile.CreateFromDirectory(newDir, newZip);

        var result = await DeltaPatchService.GeneratePatchAsync(oldZip, newZip, "v1.0", "v1.1", outDir);

        var patch = System.Text.Json.JsonSerializer.Deserialize<DeltaPatchService.DeltaPatchDescriptor>(await File.ReadAllTextAsync(result.PatchJsonPath))!;
        Assert.Equal(new[] { "data/change.xml", "data/new.xml" }, patch.Changed.Select(c => c.Path));
        Assert.Equal(new[] { "data/gone.xml" }, patch.Deleted);
        using var zip = ZipFile.OpenRead(result.PatchZipPath);
        Assert.Equal(new[] { "data/change.xml", "data/new.xml" }, zip.Entries.Select(e => e.FullName).OrderBy(n => n));
        using var read = new StreamReader(zip.GetEntry("data/change.xml")!.Open());
        Assert.Equal("new-bytes", read.ReadToEnd());
    }

    /// <summary>It wrote an empty zip and said "Patch ready". Every launcher refuses a patch like that.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("MyMod/")]
    public async Task TwoZipsWithTheSameFilesWriteNothing(string folder)
    {
        var (oldDir, newDir, zips, output) = (NewTempDir(), NewTempDir(), NewTempDir(), NewTempDir());
        foreach (var (dir, into) in new[] { (oldDir, ""), (newDir, folder) })
        {
            Write(dir, into + "data/a.xml", "same");
            Write(dir, into + "art/b.ddt", "same too");
        }
        ZipFile.CreateFromDirectory(oldDir, Path.Combine(zips, "old.zip"));
        ZipFile.CreateFromDirectory(newDir, Path.Combine(zips, "new.zip"));

        var result = await DeltaPatchService.GeneratePatchAsync(Path.Combine(zips, "old.zip"), Path.Combine(zips, "new.zip"), "v1", "v2", output);

        Assert.True(result.NothingChanged);
        Assert.Empty(Directory.GetFileSystemEntries(output));
    }

    /// <summary>Patches made before that are already published: what they would do to an install.</summary>
    [Theory]
    // Only new files, in the folder of the zip: they would be put where the game never looks.
    [InlineData("MyMod/data/new.xml", "", false)]
    [InlineData("MyMod/data/new.xml,MyMod/art/new.ddt", "", false)]
    // From a flat zip to a wrapped one: the whole mod gone.
    [InlineData("MyMod/data/protoy.xml,MyMod/art/a.ddt", "data/protoy.xml,art/a.ddt", false)]
    // And back: what was dropped from the mod would stay.
    [InlineData("data/protoy.xml,art/a.ddt", "MyMod/data/protoy.xml,MyMod/data/gone.xml", false)]
    // True ones: beside what there is, in a folder the game has though the mod did not, and at the root.
    [InlineData("data/new.xml", "", true)]
    [InlineData("sound/new.wav", "", true)]
    [InlineData("readme.txt", "", true)]
    [InlineData("data/protoy.xml,NewFolder/new.xml", "art/a.ddt", true)]
    [InlineData("data/new.xml,NewFolder/new.xml", "", true)]
    [InlineData("", "art/a.ddt", true)]
    public void THE_ONE_THAT_MATTERS_APatchWithTheFolderOfTheZipIsRefused(string changed, string deleted, bool fits)
    {
        var install = NewTempDir();
        Write(install, "data/protoy.xml", "v1");
        Write(install, "art/a.ddt", "v1");
        Directory.CreateDirectory(Path.Combine(install, "Sound"));
        var manifest = ManifestWith(("data/protoy.xml", ShaOf("v1")), ("art/a.ddt", ShaOf("v1")));
        string[] Of(string list) => list.Split(',', StringSplitOptions.RemoveEmptyEntries);

        var patch = new DeltaPatchService.DeltaPatchDescriptor
        {
            FromTag = "v1", ToTag = "v2",
            Changed = Of(changed).Select(p => new DeltaPatchService.DeltaChangedFile { Path = p, Sha256 = "dddd" }).ToList(),
            Deleted = Of(deleted).ToList(),
        };
        Assert.Equal(fits, DeltaPatchService.PreVerify(install, manifest, patch, null));
    }

    private static void Write(string root, string rel, string content)
    {
        var full = Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    // ---------------------------------------------------------------- apply (integration)

    private string ShaOf(string content)
    {
        var t = Path.Combine(NewTempDir(), "c.bin");
        File.WriteAllText(t, content);
        return VerifyService.ComputeFingerprintOf(t).Sha256;
    }

    /// <summary>
    /// End-to-end apply: lay down a v1.0 install (with an ACTIVE translation on a covered file),
    /// generate a real patch to v1.1, apply it, and assert the file tree + manifest are what a full
    /// update would produce — AND that the <c>_originals</c> snapshot for an UNCHANGED covered file
    /// stays canonical English (the exact regression that would break version detection + the
    /// multiplayer fingerprint for translated users). This is the path build/smoke never exercise.
    /// </summary>
    [Fact]
    public async Task ApplyGitHubDelta_MatchesFullResult_AndKeepsOriginalsCanonicalForTranslatedUser()
    {
        var install = NewTempDir();

        // v1.0 overlay on disk (canonical bytes).
        Write(install, "data/protoy.xml", "proto-v1");          // non-covered, will change
        Write(install, "data/stringtabley.xml", "EN-strings");  // covered, UNCHANGED across versions
        Write(install, "art/old.ddt", "old-art");               // net-new, dropped in v1.1

        // Active translation: _originals holds canonical, live covered file is TRANSLATED.
        var originals = Path.Combine(install, "translations", "_originals");
        Directory.CreateDirectory(originals);
        File.Copy(Path.Combine(install, "data", "stringtabley.xml"),
                  Path.Combine(originals, "stringtabley.xml"));
        File.WriteAllText(Path.Combine(install, "data", "stringtabley.xml"), "ES-strings");

        // v1.0 manifest (FileHashes are canonical / pre-translation).
        new InstallManifest
        {
            ModId = "m", Version = "v1.0", InstallPath = install,
            OverlayFiles = new() { "data/protoy.xml", "data/stringtabley.xml", "art/old.ddt" },
            OverlayNetNew = new() { "art/old.ddt" },
            FileHashes = new()
            {
                ["data/protoy.xml"] = new FileFingerprint(8, ShaOf("proto-v1")),
                ["data/stringtabley.xml"] = new FileFingerprint(10, ShaOf("EN-strings")),
                ["art/old.ddt"] = new FileFingerprint(7, ShaOf("old-art")),
            },
        }.Save();

        // Build a real patch from two canonical overlay zips (v1.0 -> v1.1).
        var oldOverlay = NewTempDir();
        Write(oldOverlay, "data/protoy.xml", "proto-v1");
        Write(oldOverlay, "data/stringtabley.xml", "EN-strings");
        Write(oldOverlay, "art/old.ddt", "old-art");
        var newOverlay = NewTempDir();
        Write(newOverlay, "data/protoy.xml", "proto-v2");         // changed
        Write(newOverlay, "data/stringtabley.xml", "EN-strings"); // unchanged (covered)
        Write(newOverlay, "art/new.ddt", "new-art");             // added

        var work = NewTempDir();
        var oldZip = Path.Combine(work, "old.zip");
        var newZip = Path.Combine(work, "new.zip");
        ZipFile.CreateFromDirectory(oldOverlay, oldZip);
        ZipFile.CreateFromDirectory(newOverlay, newZip);
        var gen = await DeltaPatchService.GeneratePatchAsync(oldZip, newZip, "v1.0", "v1.1", work);

        var descriptor = System.Text.Json.JsonSerializer.Deserialize<DeltaPatchService.DeltaPatchDescriptor>(
            await File.ReadAllTextAsync(gen.PatchJsonPath))!;
        var prepared = new DeltaPatchService.PreparedPatch(descriptor, gen.PatchZipPath);

        var profile = new ModProfile
        {
            Id = "m",
            UpdateMechanism = ModUpdateMechanism.GitHubReleases,
            Translations = new TranslationsSettings { CoveredFiles = { "data\\stringtabley.xml" } },
        };

        var ok = await new NativeInstallService().ApplyGitHubDeltaAsync(
            profile, "v1.1", prepared, install, null, null, default);
        Assert.True(ok);

        // Files match a full v1.1 install.
        Assert.Equal("proto-v2", File.ReadAllText(Path.Combine(install, "data", "protoy.xml")));
        Assert.Equal("new-art", File.ReadAllText(Path.Combine(install, "art", "new.ddt")));
        Assert.False(File.Exists(Path.Combine(install, "art", "old.ddt")));   // net-new, auto-deleted

        // Manifest re-stamped correctly.
        var m2 = InstallManifest.TryLoad(install)!;
        Assert.Equal("v1.1", m2.Version);
        Assert.Contains("data/protoy.xml", m2.OverlayFiles);
        Assert.Contains("art/new.ddt", m2.OverlayFiles);
        Assert.DoesNotContain("art/old.ddt", m2.OverlayFiles);
        Assert.Equal(ShaOf("proto-v2"), m2.FileHashes["data/protoy.xml"].Sha256);
        Assert.Equal(ShaOf("new-art"), m2.FileHashes["art/new.ddt"].Sha256);
        Assert.Equal(ShaOf("EN-strings"), m2.FileHashes["data/stringtabley.xml"].Sha256);  // canonical

        // THE regression guard: the snapshot for the unchanged covered file must be canonical
        // English, NOT the translated bytes (else version detection + MP fingerprint break).
        Assert.Equal("EN-strings", File.ReadAllText(Path.Combine(originals, "stringtabley.xml")));
        // The delta restored canonical on disk too (the update tail re-applies the translation).
        Assert.Equal("EN-strings", File.ReadAllText(Path.Combine(install, "data", "stringtabley.xml")));
    }
}
