using System;
using System.IO;
using System.Linq;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// Whether a copy of the game carries the observer maps, told by the maps themselves: they ask
/// <c>rmIsObserverMode()</c> where the original has a condition that is never true. Read only, and told
/// by what is in the folder rather than by which mod it is.
/// </summary>
internal static class ObserverMaps
{
    private static ReadOnlySpan<byte> Asks => "if (rmIsObserverMode() == true) {"u8;
    private static ReadOnlySpan<byte> NeverAsks => "if (false == true) {"u8;

    /// <summary>True or false for a mod whose maps know of observers; null for any other.</summary>
    internal static bool? In(string? installPath)
    {
        if (string.IsNullOrWhiteSpace(installPath)) return null;
        var folder = Path.Combine(installPath, "RM4");
        bool? found = null;
        try
        {
            if (!Directory.Exists(folder)) return null;
            foreach (var map in Directory.EnumerateFiles(folder, "*.xs"))
            {
                ReadOnlySpan<byte> text = File.ReadAllBytes(map);
                if (text.IndexOf(Asks) >= 0) return true;
                if (found == null && text.IndexOf(NeverAsks) >= 0) found = false;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DiagnosticLog.Write($"ObserverMaps: could not read '{folder}': {ex.Message}");
            return null;
        }
        return found;
    }
}
