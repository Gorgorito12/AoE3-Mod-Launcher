using System.IO;
using System.Threading;
using WarsOfLibertyLauncher.Models;

namespace WarsOfLibertyLauncher.Services.Repair;

/// <summary>
/// Puts back the base-game files a test version had replaced and the version after it does not bring.
///
/// <para><b>Why.</b> An update deletes what the mod had ADDED and stopped shipping, but a file of Age of
/// Empires III it had written over is left as it was: deleting it would leave a hole. So a copy that went back
/// from a test version kept part of it, which nobody else in a room has. The player's own game still holds the
/// original, and a clean install of the version they went to would have it.</para>
///
/// <para>Same refusals as <see cref="EngineRestore"/>, whose rules it uses: only the launcher's own clone is
/// written to, never from another mod's copy, and what is replaced goes to a backup first. There is no
/// fingerprint to prove the original with, because the manifest never recorded the base files a mod covers;
/// the folder the clone was made from is asked first for that reason.</para>
/// </summary>
internal static class BaseFilesRestore
{
    /// <summary><see cref="EngineRestore.Eligibility"/>, for an install that may have no engine fingerprints:
    /// they prove an engine file, and nothing here is checked against them.</summary>
    internal static EngineRestoreRefusal Eligibility(ModProfile profile, string installPath, InstallManifest after, IReadOnlyCollection<string> aoe3Roots)
        => EngineRestore.Eligibility(profile, installPath, after, aoe3Roots) switch
        {
            EngineRestoreRefusal.NoFingerprints when EngineRestore.HoldsAoe3(installPath, aoe3Roots) => EngineRestoreRefusal.Aoe3Folder,
            EngineRestoreRefusal.NoFingerprints => EngineRestoreRefusal.None,
            var other => other,
        };

    /// <summary>Base files <paramref name="before"/> covered and <paramref name="after"/> leaves alone, plus the
    /// compiled twin of every .xml it no longer ships: the twin was taken out so the mod's .xml would be read.</summary>
    internal static IReadOnlyList<string> Candidates(InstallManifest before, InstallManifest after, ISet<string> never)
    {
        var now = new HashSet<string>(after.OverlayFiles.Select(Slash), StringComparer.OrdinalIgnoreCase);
        var added = new HashSet<string>(before.OverlayNetNew.Select(Slash), StringComparer.OrdinalIgnoreCase);
        var dropped = before.OverlayFiles.Select(Slash).Where(f => !now.Contains(f)).ToList();
        return dropped.Where(f => !added.Contains(f))
            .Concat(dropped.Where(f => f.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)).Select(f => f + ".XMB"))
            .Where(f => !now.Contains(f) && !never.Contains(f))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>How many were left as the test version had them. Verify cannot tell afterwards: the update has
    /// just recorded those bytes as the game's own, so this is the one moment to say it.</summary>
    internal static int Left(IEnumerable<EngineRestoreItem> items)
        => items.Count(i => i.Result is not (EngineRestoreResult.Restored or EngineRestoreResult.AlreadyGood));

    /// <summary>Restores each one it finds; <paramref name="after"/> then records what is on disk. A twin is
    /// only put back where it is missing.</summary>
    internal static IReadOnlyList<EngineRestoreItem> Restore(string installPath, InstallManifest before, InstallManifest after,
        ISet<string> never, IReadOnlyList<string> sourceRoots, IReadOnlyCollection<string> registeredInstalls, string backupRoot,
        CancellationToken ct = default)
    {
        var results = new List<EngineRestoreItem>();
        foreach (var rel in Candidates(before, after, never))
        {
            ct.ThrowIfCancellationRequested();
            if (!EngineRestore.TryPlace(installPath, rel, out var dest)) continue;
            bool there = File.Exists(dest);
            bool twin = !before.OverlayFiles.Any(f => string.Equals(Slash(f), rel, StringComparison.OrdinalIgnoreCase));
            if (twin && there) continue;
            var source = twin ? TwinSource(rel, dest, sourceRoots, registeredInstalls)
                : EngineRestore.SourcesOf(rel, dest, sourceRoots, registeredInstalls).FirstOrDefault();
            // The game itself has no such twin: nothing is missing.
            if (source == null && twin) continue;
            results.Add(source == null ? new EngineRestoreItem(rel, EngineRestoreResult.NoSource) : PutBack(rel, dest, source, there, after, backupRoot));
        }
        return results;
    }

    /// <summary>The twin of the folder the .xml is taken from, or none: the game reads the twin first, and one
    /// from another copy of the game would speak for a file that is not there.</summary>
    private static string? TwinSource(string rel, string dest, IReadOnlyList<string> roots, IReadOnlyCollection<string> registeredInstalls)
    {
        const string ext = ".XMB";
        foreach (var root in roots)
        {
            if (EngineRestore.SourcesOf(rel, dest, [root], registeredInstalls).FirstOrDefault() is { } twin) return twin;
            if (EngineRestore.SourcesOf(rel[..^ext.Length], dest[..^ext.Length], [root], registeredInstalls).Any()) return null;
        }
        return null;
    }

    private static EngineRestoreItem PutBack(string rel, string dest, string source, bool there, InstallManifest after, string backupRoot)
    {
        var staged = dest + EngineRestore.StagingSuffix;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
            File.Copy(source, staged, overwrite: true);
            var print = VerifyService.ComputeFingerprintOf(staged);
            bool same = there && VerifyService.ComputeFingerprintOf(dest) is { } old && old.Size == print.Size
                && string.Equals(old.Sha256, print.Sha256, StringComparison.OrdinalIgnoreCase);
            if (!same)
            {
                if (there)
                {
                    var backup = Path.Combine(backupRoot, rel.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(backup)!);
                    File.Copy(dest, backup, overwrite: true);
                }
                File.Move(staged, dest, overwrite: true);
            }
            // The update has just recorded the test version's bytes as the game's own.
            var key = after.EngineFileHashes.Keys.FirstOrDefault(k => string.Equals(Slash(k), rel, StringComparison.OrdinalIgnoreCase));
            if (key != null) after.EngineFileHashes[key] = print;
            return new EngineRestoreItem(rel, same ? EngineRestoreResult.AlreadyGood : EngineRestoreResult.Restored, source);
        }
        catch (IOException ex) when (VerifyService.ClassifyReadFailure(ex) == VerifyService.FileProblem.Unreadable)
        {
            return new EngineRestoreItem(rel, EngineRestoreResult.InUse, source);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Base file restore: '{rel}' failed: {ex.Message}");
            return new EngineRestoreItem(rel, EngineRestoreResult.Failed, source);
        }
        finally
        {
            try { if (File.Exists(staged)) File.Delete(staged); } catch { }
        }
    }

    private static string Slash(string rel) => rel.Replace('\\', '/');
}
