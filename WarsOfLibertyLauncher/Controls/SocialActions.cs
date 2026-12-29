using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>What the friends need from the launcher around them: the rooms, what is known of each
/// player, and the ways to a room, a match and a profile. Everything has an answer that draws nothing,
/// so a part that is missing is not there instead of wrong.</summary>
internal sealed record SocialHost
{
    /// <summary>The room this player is in, or null.</summary>
    internal Func<OwnRoom?> Mine { get; init; } = () => null;
    /// <summary>A room by its id, when the rooms list has it.</summary>
    internal Func<string, FriendRoom?> RoomOf { get; init; } = _ => null;
    /// <summary>A player's badge, rating and record against this one.</summary>
    internal Func<string, PersonFacts> FactsOf { get; init; } = _ => new PersonFacts();
    internal Func<ShownBadge, string?> BadgeTip { get; init; } = _ => null;
    internal Func<SocialPerson?> Me { get; init; } = () => null;
    /// <summary>Everybody connected, but this player.</summary>
    internal Func<IReadOnlyList<SocialPerson>> Online { get; init; } = Array.Empty<SocialPerson>;
    internal Func<string, Task<IReadOnlyList<PickCandidate>>>? Search { get; init; }
    /// <summary>Whom this player played with, the latest first, and how many times.</summary>
    internal Func<IReadOnlyList<(SocialPerson Person, int Games)>> PlayedWith { get; init; } = Array.Empty<(SocialPerson, int)>;
    internal Func<string, ImageBrush?> ModIcon { get; init; } = _ => null;
    internal Func<string, ImageBrush?> ModPicture { get; init; } = _ => null;
    internal LauncherConfig? Config { get; init; }

    internal Action<SocialPerson>? OpenProfile { get; init; }
    internal Action<SocialPerson>? Invite { get; init; }
    /// <summary>Already called to the room this player is in now.</summary>
    internal Func<string, bool> Invited { get; init; } = _ => false;
    /// <summary>Milliseconds since they were last invited, to any room, or null.</summary>
    internal Func<string, long?> SinceInvited { get; init; } = _ => null;
    internal Action<string>? JoinRoom { get; init; }
    /// <summary>Tell the player when that match ends or that room has a seat, or no longer: the rooms list's
    /// own bell.</summary>
    internal Action<FriendRoom>? TellMe { get; init; }
    /// <summary>Whether that room was asked about.</summary>
    internal Func<string, bool> Told { get; init; } = _ => false;
    /// <summary>Tell the player, once, when a friend connects, or no longer.</summary>
    internal Action<SocialPerson>? TellOnline { get; init; }
    internal Func<string, bool> ToldOnline { get; init; } = _ => false;
    /// <summary>"Create room" for friends only, with the size that fits these and an invitation to each once
    /// it is made; with nobody, open to all the friends. Answers whether the room was made.</summary>
    internal Func<IReadOnlyList<SocialPerson>, Task<bool>>? OpenRoom { get; init; }
    /// <summary>A quick match is being looked for: no room can be opened meanwhile.</summary>
    internal Func<bool> Searching { get; init; } = () => false;

    /// <summary>The player's own matches, when they are known.</summary>
    internal Func<IReadOnlyList<MatchHistoryRow>?> History { get; init; } = () => null;
    /// <summary>Ask for them when they are missing or old; the window is told when they come.</summary>
    internal Action? AskHistory { get; init; }
    /// <summary>Whether a rematch of that match can be opened: its mod is on this PC.</summary>
    internal Func<MatchHistoryRow, bool> CanRematch { get; init; } = _ => false;
    /// <summary>The same room again, with an invitation to that person.</summary>
    internal Func<SocialPerson, MatchHistoryRow, Task>? Rematch { get; init; }

    /// <summary>A match under way, read from the server.</summary>
    internal Func<string, Task<LobbyLiveResponse>>? Live { get; init; }
    /// <summary>The badge somebody wears in a match of that kind; null for a casual one.</summary>
    internal Func<string, RoomFormat?, ShownBadge?> MatchBadge { get; init; } = (_, _) => null;
    /// <summary>How a friend's last match ended, while it is news.</summary>
    internal Func<string, FriendResult?> Ended { get; init; } = _ => null;
    /// <summary>The rank guide, on a ladder and over a window.</summary>
    internal Action<BadgeKind, Grid>? RankGuide { get; init; }

    internal Action? LeaveRoom { get; init; }
    /// <summary>Keep the rooms list fresh; true asks for it now.</summary>
    internal Action<bool>? RefreshRooms { get; init; }

    /// <summary>This player can open a room now.</summary>
    internal bool MayOpen => OpenRoom != null && Mine() == null && !Searching();

    /// <summary>The room or match somebody connected is in, when it is known.</summary>
    internal FriendRoom? RoomAt(PlayerPresence? presence)
        => presence?.LobbyId is { Length: > 0 } id ? RoomOf(id) : null;
}

/// <summary>
/// The actions on a person, in one place: the Friends window, the players panel, the chat and the
/// profile offer the same menu and do the same thing. The rules are <see cref="FriendsView"/>'s.
/// </summary>
internal static class SocialActions
{
    /// <summary>Two people: the Friends button beside the bell and the mark of a friend.</summary>
    internal const string PeopleIcon = "M16 11c1.66 0 2.99-1.34 2.99-3S17.66 5 16 5c-1.66 0-3 1.34-3 3s1.34 3 3 3zm-8 0c1.66 0 2.99-1.34 2.99-3S9.66 5 8 5C6.34 5 5 6.34 5 8s1.34 3 3 3zm0 2c-2.33 0-7 1.17-7 3.5V19h14v-2.5c0-2.33-4.67-3.5-7-3.5zm8 0c-.29 0-.62.02-.97.05 1.16.84 1.97 1.97 1.97 3.45V19h6v-2.5c0-2.33-4.67-3.5-7-3.5z";

    internal static List<PersonAction> For(SocialPerson person, SocialHub hub, SocialHost host)
    {
        var presence = hub.PresenceOf(person.UserId);
        var actions = FriendsView.Actions(hub.StateOf(person.UserId), hub.IsBlocked(person.UserId), presence, host.Mine()?.Room, host.RoomAt(presence), host.MayOpen);
        if (host.OpenProfile == null) actions.Remove(PersonAction.Profile);
        return actions;
    }

    /// <summary>Fills a person's menu, with the actions that undo or shut out apart from the rest. An
    /// invitation that cannot be sent is there too, switched off and saying why (design 163).</summary>
    /// <param name="except">What the window already offers beside the menu.</param>
    internal static void Fill(ContextMenu menu, SocialPerson person, SocialHub hub, SocialHost host, Action<PersonAction> run, PersonAction? except = null)
    {
        menu.Items.Clear();
        var invite = FriendsView.InviteInMenu(hub.PresenceOf(person.UserId), host.Mine()?.Room, host.SinceInvited(person.UserId));
        var apart = false;
        foreach (var action in FriendsView.MenuActions(For(person, hub, host), invite))
        {
            if (action == except) continue;
            var ends = action is PersonAction.RemoveFriend or PersonAction.CancelRequest or PersonAction.Block;
            if (ends && !apart && menu.Items.Count > 0)
            {
                apart = true;
                var line = new Separator();
                line.SetResourceReference(FrameworkElement.StyleProperty, "LibraryMenuSeparator");
                menu.Items.Add(line);
            }
            var item = new MenuItem { Header = Strings.Get(FriendsView.ActionKey(action)) };
            item.SetResourceReference(FrameworkElement.StyleProperty, "LibraryMenuItem");
            if (action == PersonAction.Block) item.Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xA6, 0xA6));
            if (action == PersonAction.Invite && invite != MenuInvite.Send)
            {
                item.IsEnabled = false;
                if (invite == MenuInvite.Sent) item.Header = Strings.Get("FrInviteSent");
                // Words where a shortcut goes, so in the menu's own letter (LibraryMenuItem).
                else (item.InputGestureText, item.Tag) = (Strings.Get("FrInvitePlaying"), "words");
            }
            item.Click += (_, _) => run(action);
            menu.Items.Add(item);
        }
    }

    /// <summary>
    /// Do it, asking first when it cannot be taken back with a click. Returns what to tell the player
    /// when it did not go, or null.
    /// </summary>
    /// <param name="write">Opens the conversation with them, with a message begun when there is one.</param>
    internal static async Task<string?> RunAsync(PersonAction action, SocialPerson person, SocialHub hub, SocialHost host,
        Window? owner, Action<SocialPerson, string?> write)
    {
        var name = MessagesView.NameOf(person);
        switch (action)
        {
            case PersonAction.Write: write(person, null); return null;
            case PersonAction.Cheer: write(person, Strings.Get("FrCheerDraft")); return null;
            case PersonAction.Profile: host.OpenProfile?.Invoke(person); return null;
            case PersonAction.Invite: host.Invite?.Invoke(person); return null;
            case PersonAction.Play:
                if (host.OpenRoom is { } open) await open(new[] { person });
                return null;
            case PersonAction.JoinRoom:
                if (hub.PresenceOf(person.UserId)?.LobbyId is { Length: > 0 } room) host.JoinRoom?.Invoke(room);
                return null;
            case PersonAction.TellMe:
                if (hub.PresenceOf(person.UserId) is not { } there) host.TellOnline?.Invoke(person);
                else if (host.RoomAt(there) is { } room2) host.TellMe?.Invoke(room2);
                return null;
            case PersonAction.RemoveFriend when !Ask(owner, "FrRemoveTitle", "FrRemoveBody", "FrRemoveOk", name): return null;
            case PersonAction.Block when !Ask(owner, "DmBlockTitle", "DmBlockBody", "DmBlock", name): return null;
        }
        try
        {
            await (action switch
            {
                PersonAction.Accept or PersonAction.AddFriend => hub.AddFriendAsync(person),
                PersonAction.Block => hub.BlockAsync(person),
                PersonAction.Unblock => hub.UnblockAsync(person),
                _ => hub.RemoveFriendAsync(person),
            });
            return null;
        }
        catch (LobbyApiException ex)
        {
            DiagnosticLog.Write($"Friends: {action} was refused ({ex.Code}).");
            return Strings.Get(FriendsView.RefusalKey(ex.Code));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            DiagnosticLog.Write($"Friends: {action} did not go: {ex.Message}");
            return Strings.Get("DmActionFailed");
        }
    }

    private static bool Ask(Window? owner, string title, string body, string ok, string name)
        => ThemedConfirmDialog.Ask(owner, Strings.Format(title, name), Strings.Get(body), Strings.Get(ok), Strings.Get("BtnCancel"));
}
