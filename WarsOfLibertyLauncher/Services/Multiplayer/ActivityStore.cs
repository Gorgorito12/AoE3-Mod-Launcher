using System;
using System.IO;
using System.Text.Json;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// The last good answer about the community's activity, on disk (design 164): it is drawn when the
/// launcher opens, while the new one comes. Nothing in it is private (the server gives it to everybody
/// who is signed in), but it goes with the session all the same.
/// </summary>
internal static class ActivityStore
{
    internal const string FileName = "community-activity.json";

    private static string FilePath => Path.Combine(AppPaths.DataDir, FileName);

    internal static void Save(CommunityStats stats) => Save(stats, FilePath);

    internal static void Save(CommunityStats stats, string path)
    {
        try
        {
            // The text the pages already compare answers by: serialized once an answer.
            if (ActivityPaintKey.ContentOf(stats) is not { } content) return;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, content);
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"ActivityStore: could not save — {ex.Message}");
        }
    }

    internal static CommunityStats? Load() => Load(FilePath);

    /// <summary>The saved answer, or null when there is none or it cannot be read.</summary>
    internal static CommunityStats? Load(string path)
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<CommunityStats>(File.ReadAllText(path)) : null;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"ActivityStore: unreadable, ignored — {ex.Message}");
            return null;
        }
    }

    internal static void Clear() => Clear(FilePath);

    internal static void Clear(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) { DiagnosticLog.Write($"ActivityStore: could not clear — {ex.Message}"); }
    }
}
