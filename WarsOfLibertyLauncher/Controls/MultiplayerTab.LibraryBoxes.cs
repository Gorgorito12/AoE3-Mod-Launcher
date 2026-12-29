using System;
using System.Collections.Generic;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>What the Library says of a mod's multiplayer, and where it leads (design 168 H).</summary>
public partial class MultiplayerTab
{
    /// <summary>Something those boxes are drawn from arrived, or somebody signed in or out.</summary>
    internal event Action? LibraryBoxesChanged;

    internal IReadOnlyList<LibraryBox> LibraryBoxesOf(string modId)
    {
        if (!LinksWork || _session?.CurrentUser?.Id is not { } me) return Array.Empty<LibraryBox>();
        // The samples' rooms and tournaments lead nowhere.
        return LibraryBoxesView.For(modId, _demoRooms ? null : _lastBrowserList, _demoTournaments ? null : _tournaments,
            _achv.Unsupported ? null : _achv.Last(me), _achv.Peek(me, modId), DateTimeOffset.Now);
    }

    /// <summary>A mod's page was opened: the rooms are asked for once when what there is is older than a
    /// minute. Nothing asks again while the page stays open.</summary>
    internal void AskRoomsForLibrary()
    {
        if (!LinksWork || IsHostWindowMinimized() || Services.ConnectivityState.IsOffline) return;
        if (DateTime.UtcNow - _roomsAskedUtc > TimeSpan.FromMinutes(1)) _ = RefreshRoomsListAsync(quiet: true);
    }

    internal void OpenLibraryBox(LibraryBox box, ModProfile mod)
    {
        switch (box.Kind)
        {
            case LibraryBoxKind.Tournament when box.Target is { } id:
                _ = OpenTournamentPage(id);
                break;
            case LibraryBoxKind.Medals:
                ShowAchievements(mod.Id);
                break;
            case LibraryBoxKind.Rooms:
                Jump(() =>
                {
                    _roomFilter = RoomFilter.All;
                    // The search finds rooms by the name of their mod. Its own handler draws the list.
                    RoomSearchBox.Text = ResolveModDisplayName(mod.Id);
                    ShowRooms();
                });
                break;
        }
    }

    /// <summary>Told once whatever arrived in the same moment: the Library looks at all of it.</summary>
    private void TellLibraryBoxes() => LibraryBoxesChanged?.Invoke();
}
