using System;
using System.Collections.Generic;
using System.Linq;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>Who may enter a room.</summary>
public enum RoomAccess { Everyone, Friends, Password }

/// <summary>A room as the "Room settings" window opens it, and as the host leaves it.</summary>
/// <param name="PlayingSeats">The seats that are played in: the format's, or a casual room's own.</param>
/// <param name="Password">What was typed. Empty in the room itself: nobody knows the current one.</param>
public sealed record RoomSettingsState(string Title, RoomFormat Kind, int PlayingSeats, int SpectatorSlots,
    int GameRules, RoomAccess Access, string Password = "")
{
    public bool Competitive => Kind != RoomFormat.Casual;
    public int MaxPlayers => PlayingSeats + SpectatorSlots;
}

/// <summary>One sentence of the "When you save" list, by its key and what fills it.</summary>
/// <param name="RulesArg">The Game Rules entry the caller names, for a sentence about them.</param>
/// <param name="KindArg">The room the sentence names, for one about its kind.</param>
public sealed record RoomSettingsLine(string Key, int? RulesArg = null, RoomSettingsState? KindArg = null);

/// <summary>What <c>room_settings</c> carries. A field that did not change is null and does not travel.</summary>
public sealed record RoomSettingsRequest(string? Title, bool? Competitive, int? MaxPlayers, int? SpectatorSlots,
    int? GameRules, bool? FriendsOnly, string? Password);

/// <summary>
/// Changing a room without closing it (design 162, F): what a set of choices sends, what will happen
/// when it is saved, and which choices are off. The server judges all of it again and answers with
/// the values it kept; this is what the window shows before that. Pure, for
/// <c>RoomSettingsPlanTests</c>.
/// </summary>
public sealed class RoomSettingsPlan
{
    public RoomSettingsState Before { get; }
    public RoomSettingsState After { get; }

    private readonly int _inside;
    private readonly bool _anyTeam;
    private readonly int _team1, _team2;

    /// <param name="inside">Everybody in the room, watchers included.</param>
    /// <param name="team1">How many are on team 1 now.</param>
    /// <param name="team2">How many are on team 2 now.</param>
    public RoomSettingsPlan(RoomSettingsState before, RoomSettingsState after, int inside, int team1, int team2)
    {
        Before = before with { Title = before.Title.Trim() };
        // A rated room plays Standard, whatever the casual choice was.
        After = after with
        {
            Title = after.Title.Trim(),
            GameRules = after.Competitive ? LanAutoStartArgs.Standard : after.GameRules,
        };
        _inside = inside;
        _team1 = team1;
        _team2 = team2;
        _anyTeam = team1 + team2 > 0;
    }

    /// <summary>The kind or the number of seats.</summary>
    public bool KindChanged => Before.Kind != After.Kind || Before.PlayingSeats != After.PlayingSeats
                                                         || Before.SpectatorSlots != After.SpectatorSlots;

    public bool RulesChanged => Before.GameRules != After.GameRules;

    /// <summary>What everybody has to accept again: it takes "ready" off the whole room.</summary>
    public bool NeedsReadyAgain => KindChanged || RulesChanged;

    /// <summary>A new password counts only once it is typed: the current one is not known, so an empty
    /// field over a room that has one means "leave it".</summary>
    public bool AccessChanged => Before.Access != After.Access
                                 || (After.Access == RoomAccess.Password && After.Password.Length > 0);

    public bool TitleChanged => Before.Title != After.Title;

    public bool Changed => NeedsReadyAgain || AccessChanged || TitleChanged;

    /// <summary>A room that opens to a password needs one.</summary>
    public bool PasswordMissing => After.Access == RoomAccess.Password && Before.Access != RoomAccess.Password
                                                                       && After.Password.Length == 0;

    /// <summary>Whether the room has teams once saved, in a rated room. A casual one keeps no side
    /// anybody has to respect.</summary>
    private bool AfterHasTeams => RoomFormats.IsTeam(After.Kind);

    /// <summary>The two teams as they are fit the new size, so the server keeps them.</summary>
    public bool TeamsKept => AfterHasTeams && _anyTeam
                             && _team1 <= After.PlayingSeats / 2 && _team2 <= After.PlayingSeats / 2;

    /// <summary>The "When you save" list, in the order it reads.</summary>
    public IReadOnlyList<RoomSettingsLine> Lines()
    {
        var lines = new List<RoomSettingsLine>();
        var others = _inside > 1;
        if (KindChanged)
            lines.Add(new(After.Competitive == Before.Competitive ? "RoomSetToKind"
                : After.Competitive ? "RoomSetToKindRated" : "RoomSetToKindCasual", KindArg: After));
        if (RulesChanged)
            lines.Add(After.Competitive
                ? new("RoomSetRulesBack")
                : new("RoomSetRulesTo", RulesArg: After.GameRules));
        if (KindChanged && AfterHasTeams && others)
            lines.Add(new(!_anyTeam ? "RoomSetTeamsPick" : TeamsKept ? "RoomSetTeamsKept" : "RoomSetTeamsAgain"));
        if (NeedsReadyAgain && others) lines.Add(new("RoomSetReadyAgain"));
        if (AccessChanged)
        {
            lines.Add(new(After.Access switch
            {
                RoomAccess.Friends => "RoomSetAccessFriends",
                RoomAccess.Password => "RoomSetAccessPassword",
                _ => "RoomAccessEveryoneHint",
            }));
            if (others && After.Access != RoomAccess.Everyone) lines.Add(new("RoomSetAccessStay"));
        }
        if (TitleChanged) lines.Add(new("RoomSetTitle"));
        return lines;
    }

    /// <summary>What travels: only what changed, so an old launcher inside does not stop a new name.</summary>
    public RoomSettingsRequest Request()
    {
        var shape = KindChanged;
        return new RoomSettingsRequest(
            TitleChanged ? After.Title : null,
            shape ? After.Competitive : null,
            shape ? After.MaxPlayers : null,
            shape ? After.SpectatorSlots : null,
            RulesChanged ? After.GameRules : null,
            Before.Access != After.Access ? After.Access == RoomAccess.Friends : null,
            After.Access == RoomAccess.Password
                ? After.Password.Length > 0 ? After.Password : null
                : Before.Access == RoomAccess.Password ? "" : null);
    }

    // ---------------------------------------------------------------- what is off

    /// <summary>Whether the people inside fit in a room of this many seats.</summary>
    public static bool Fits(int seats, int inside) => inside <= seats;

    /// <summary>The kinds that hold fewer people than are inside, for the amber line under the kind.</summary>
    public static IReadOnlyList<RoomFormat> TooSmall(int inside, int maxSeats)
        => new[] { RoomFormat.Casual, RoomFormat.OneVOne, RoomFormat.TwoVTwo, RoomFormat.ThreeVThree }
            .Where(k => !Fits(k == RoomFormat.Casual ? maxSeats : RoomFormats.PlayersFor(k), inside))
            .ToList();
}
