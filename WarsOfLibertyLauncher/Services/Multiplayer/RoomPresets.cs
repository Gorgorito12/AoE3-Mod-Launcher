using System;
using System.Collections.Generic;
using WarsOfLibertyLauncher.Models;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

internal enum RoomPresetKind
{
    Ranked,
    Casual,
    Last,
}

/// <summary>A room opened with one click (design 150): everything the server needs but the mod.</summary>
/// <param name="Title">What the player typed last time. Null for the launcher's own proposal, which is
/// written for the mod the room is opened in.</param>
internal sealed record RoomPreset(RoomPresetKind Kind, RoomFormat Format, int Seats, int Rules = LanAutoStartArgs.Standard, string? Title = null)
{
    internal bool Competitive => Format != RoomFormat.Casual;
}

/// <summary>The one-click rooms of "Create room" and of the empty page. Pure.</summary>
internal static class RoomPresets
{
    /// <summary>The casual room for four: the one that invites somebody from the empty page, too.</summary>
    internal static readonly RoomPreset Casual = new(RoomPresetKind.Casual, RoomFormat.Casual, 4);

    /// <param name="config">Null offers no "like last time", and neither does a player who never created a
    /// room: it would promise something that never happened.</param>
    internal static IReadOnlyList<RoomPreset> Of(LauncherConfig? config)
    {
        var all = new List<RoomPreset> { new(RoomPresetKind.Ranked, RoomFormat.OneVOne, RoomFormats.OneVOnePlayers), Casual };
        if (config?.LastRoomPlayers is int seats and >= 2 and <= 8)
        {
            var format = RoomFormats.FromKindToken(config.LastRoomKind);
            var title = string.IsNullOrWhiteSpace(config.LastRoomTitle) ? null : config.LastRoomTitle!.Trim();
            // A rated room has the seats of its format, whatever was saved.
            all.Add(new(RoomPresetKind.Last, format, format == RoomFormat.Casual ? seats : RoomFormats.PlayersFor(format), config.LastRoomGameRules, title));
        }
        return all;
    }
}
