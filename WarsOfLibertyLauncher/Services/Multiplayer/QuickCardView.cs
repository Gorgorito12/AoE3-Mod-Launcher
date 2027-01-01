using System.Collections.Generic;
using WarsOfLibertyLauncher.Localization;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>Which of the quick match bar's states the page is in.</summary>
internal enum QuickCardState
{
    /// <summary>Nothing running: the bar says what a click would do.</summary>
    Ready,
    /// <summary>Reading the list, joining or opening a room.</summary>
    Looking,
    /// <summary>Alone in its own room, waiting for a rival.</summary>
    Waiting,
    /// <summary>A rival is in the search's room.</summary>
    Found,
    /// <summary>The launcher must update before it can play online.</summary>
    Outdated,
    /// <summary>The chosen mod is not installed.</summary>
    NoMod,
    /// <summary>
    /// The chosen mod has no ranked ladder. Only the server knows that, and only when a competitive
    /// room is created: the launcher learns it from the first refusal and remembers it for the
    /// session. It is no longer a dead end: the search goes casual.
    /// </summary>
    NotRanked,
    /// <summary>In a room of the player's own, which the card then speaks of (design 150).</summary>
    MyRoom,
    /// <summary>In somebody else's room.</summary>
    Inside,
    /// <summary>In the server's queue: no room until a rival is matched.</summary>
    Queued,
}

/// <summary>What the list says about a rival before searching, in the Ready state.</summary>
internal enum QuickCardWait
{
    /// <summary>A room of this mod and version waits for a 1v1 rival.</summary>
    Room,
    /// <summary>Nobody waits.</summary>
    Nobody,
    /// <summary>Only rooms with another version of the mod wait.</summary>
    OtherVersion,
    /// <summary>The list or my copy's fingerprint is not known yet.</summary>
    Unknown,
    /// <summary>Somebody of this mod, version and kind is searching in the server's queue right
    /// now: a search is matched with him at once.</summary>
    Searcher,
}

/// <summary>What the bar's buttons do. <see cref="SwitchMod"/> is the "Change" link of the notice
/// about somebody waiting in another installed mod.</summary>
internal enum QuickCardAction { Search, Cancel, ViewRoom, Stop, Update, Library, Announce, Leave, SwitchMod }

/// <summary>The small mark beside the title: a spinner while looking, a pulse while waiting, a green dot when found.</summary>
internal enum QuickCardMark { None, Spinner, Pulse, Found }

internal sealed record QuickCardButton(QuickCardAction Action, string Caption, bool Primary, bool Enabled = true);

/// <summary>Everything the card shows.</summary>
/// <param name="ShowClock">How long the search has run, after the title.</param>
/// <param name="Bold">What the second line starts with, in white: what is happening. The rest of the line
/// says what comes of it.</param>
/// <param name="ShowPickers">The mod picker and the kind segment: only while nothing is under way,
/// since a running search has fixed both.</param>
/// <param name="Elsewhere">"Somebody is waiting in Hundred Days", with its "Change" link; null when
/// there is nothing to say.</param>
/// <param name="RoomClock">The line ends with how long the room has been open.</param>
/// <param name="ShowRival">Somebody waits: their face and badge stand before the line.</param>
/// <param name="ShowSeats">The seats of the player's own room, before the buttons.</param>
/// <param name="Watching">The viewer only observes: an eye on the mod's icon, and the bar's rim in blue.</param>
/// <param name="MatchClock">How long the observed match has run, after the title.</param>
internal sealed record QuickCardModel(
    QuickCardMark Mark, string Title, bool ShowClock, string Line,
    IReadOnlyList<QuickCardButton> Buttons, bool ShowPickers, string? Elsewhere,
    string? Bold = null, bool RoomClock = false, bool ShowRival = false, bool ShowSeats = false,
    bool Watching = false, bool MatchClock = false);

/// <param name="Host">The host of the room the search would enter (Wait = Room).</param>
/// <param name="Minutes">How long that room has waited.</param>
/// <param name="RoomCasual">The room the search would enter is a casual one.</param>
/// <param name="OtherRooms">How many rooms wait with another version (Wait = OtherVersion).</param>
/// <param name="Peak">"17:00 y 20:00", when the community payload knows the busy hours.</param>
/// <param name="Hosting">In the Found state: I host, so I create the game in AoE3.</param>
/// <param name="ElsewhereMod">Another installed mod with somebody waiting, by name.</param>
/// <param name="Seated">Players in the room the viewer is in, of <paramref name="Seats"/>.</param>
/// <param name="Playing">The match of that room is being played.</param>
/// <param name="CanAnnounce">The global chat is there to say it in.</param>
/// <param name="Announced">The room was announced a moment ago.</param>
/// <param name="Watching">The viewer is in that room to observe.</param>
/// <param name="StartsItself">That room is competitive: it starts when everybody is ready.</param>
/// <param name="OpensIn">Seconds until the observer's own game opens; null without a countdown.</param>
/// <param name="GameOpen">The observer's game is running.</param>
internal sealed record QuickCardFacts(
    QuickCardState State, QuickCardWait Wait, string Mod,
    QuickMatchKind Kind = QuickMatchKind.Ranked,
    string? Host = null, int Minutes = 0, bool RoomCasual = false, int OtherRooms = 0, string? Peak = null,
    string? Rival = null, bool Hosting = false, string? RoomName = null, string? ElsewhereMod = null,
    int Searching = 0, int Seated = 0, int Seats = 0, bool Playing = false, bool CanAnnounce = false, bool Announced = false,
    bool Watching = false, bool StartsItself = false, int? OpensIn = null, bool GameOpen = false);

/// <summary>
/// The quick match card's words and buttons, one state at a time (design 150): a search to start, a search
/// under way, or the room the player is in. Pure, so every state is pinned by a test and the page code only
/// paints.
/// </summary>
internal static class QuickCardView
{
    /// <summary>"rated", "casual", "rated or casual": the kind said inside a sentence.</summary>
    internal static string KindText(QuickMatchKind kind) => Strings.Get(kind switch
    {
        QuickMatchKind.Casual => "QcKindCasual",
        QuickMatchKind.Either => "QcKindEither",
        _ => "QcKindRanked",
    });

    internal static QuickCardModel Of(QuickCardFacts f)
    {
        var mark = QuickCardMark.None;
        var title = Strings.Get("QcBarTitle");
        var clock = false;
        string line;
        var pickers = false;
        string? elsewhere = null;
        string? bold = null;
        bool roomClock = false, rival = false, seats = false;
        var buttons = new List<QuickCardButton>();
        QuickCardButton B(QuickCardAction a, string key, bool primary) => new(a, Strings.Get(key), primary);

        switch (f.State)
        {
            case QuickCardState.Looking:
                mark = QuickCardMark.Spinner;
                title = Strings.Format("QcLookingBar", f.Mod, KindText(f.Kind));
                line = Strings.Get("QcLookingLine");
                buttons.Add(B(QuickCardAction.Cancel, "QcCancel", false));
                break;
            case QuickCardState.Waiting:
                mark = QuickCardMark.Pulse;
                title = Strings.Get("QcWaitingTitle");
                clock = true;
                line = Strings.Format("QcWaitingBarLine", f.Mod, KindText(f.Kind));
                buttons.Add(B(QuickCardAction.ViewRoom, "QcViewRoom", false));
                buttons.Add(B(QuickCardAction.Stop, "QcStop", false));
                break;
            case QuickCardState.Queued:
                mark = QuickCardMark.Pulse;
                title = Strings.Get("QcQueuedTitle");
                clock = true;
                bold = f.Searching switch
                {
                    0 => Strings.Get("QcQueuedAloneBold"),
                    1 when !string.IsNullOrEmpty(f.Host) => Strings.Format("QcQueuedOneBold", f.Host),
                    _ => Strings.Format("QcQueuedManyBold", f.Searching),
                };
                rival = f.Searching > 0;
                line = Strings.Format("QcQueuedSub", f.Mod, KindText(f.Kind));
                buttons.Add(B(QuickCardAction.Stop, "QcStop", false));
                break;
            case QuickCardState.Found:
                mark = QuickCardMark.Found;
                title = Strings.Format("QcFoundTitle", f.Rival ?? "");
                line = Strings.Get("QcFoundReady") + " " + (f.Hosting
                    ? Strings.Format("QcFoundYouHost", f.Rival ?? "")
                    : Strings.Format("QcFoundTheyHost", f.Rival ?? ""));
                buttons.Add(B(QuickCardAction.ViewRoom, "QcViewRoom", true));
                break;
            case QuickCardState.Outdated:
                line = Strings.Get("QcOutdatedLine");
                buttons.Add(B(QuickCardAction.Update, "QcUpdate", true));
                break;
            case QuickCardState.NoMod:
                pickers = true;
                line = Strings.Format("QcNoModBarLine", f.Mod);
                buttons.Add(B(QuickCardAction.Library, "QcLibrary", false));
                break;
            case QuickCardState.MyRoom:
                mark = QuickCardMark.Found;
                title = f.RoomName ?? "";
                line = f.Playing ? Strings.Get("QcPlayingLine") : Strings.Format("QcMineLine", f.Seated, f.Seats);
                roomClock = !f.Playing;
                seats = true;
                buttons.Add(B(QuickCardAction.ViewRoom, "QcViewRoom", true));
                if (f.CanAnnounce && !f.Playing && f.Seated < f.Seats)
                    buttons.Add(B(QuickCardAction.Announce, f.Announced ? "QcAnnounced" : "QcAnnounce", false) with { Enabled = !f.Announced });
                // With other people in it, it is not closed: it passes to one of them.
                buttons.Add(B(QuickCardAction.Leave, f.Seated > 1 ? "QcLeaveRoom" : "QcCloseRoom", false));
                break;
            case QuickCardState.Inside when f.Watching:
                mark = QuickCardMark.Found;
                title = string.IsNullOrEmpty(f.Host) ? f.RoomName ?? "" : Strings.Format(f.Playing ? "QcWatchMatchTitle" : "QcWatchTitle", f.Host);
                line = f.Playing ? Strings.Get(f.GameOpen ? "QcWatchMatchLine" : "QcWatchMatchClosed")
                    : f.OpensIn is { } seconds ? WatchSoon(seconds)
                    : f.StartsItself || string.IsNullOrEmpty(f.Host) ? Strings.Get("QcWatchLineAuto")
                    : Strings.Format("QcWatchLine", f.Host);
                buttons.Add(B(QuickCardAction.ViewRoom, "QcViewRoom", true));
                buttons.Add(B(QuickCardAction.Leave, "QcLeave", false));
                break;
            case QuickCardState.Inside:
                mark = QuickCardMark.Found;
                title = string.IsNullOrEmpty(f.Host) ? f.RoomName ?? "" : Strings.Format("QcInsideTitle", f.Host);
                line = Strings.Get(f.Playing ? "QcPlayingLine" : "QcInsideLine");
                buttons.Add(B(QuickCardAction.ViewRoom, "QcViewRoom", true));
                buttons.Add(B(QuickCardAction.Leave, "QcLeave", false));
                break;
            default:
                // Ready, and NotRanked: a mod with no ladder searches casual instead of offering nothing.
                pickers = true;
                (bold, line) = f.Wait switch
                {
                    QuickCardWait.Searcher => (f.Searching > 1
                        ? Strings.Format("QcSearcherManyBold", f.Host ?? "", f.Searching - 1)
                        : Strings.Format("QcSearcherBold", f.Host ?? ""), Strings.Get("QcSearcherSub")),
                    QuickCardWait.Room => (Strings.Format("QcRoomBold", f.Host ?? "", f.Minutes), Strings.Get(f.RoomCasual ? "QcRoomSubCasual" : "QcRoomSub")),
                    QuickCardWait.OtherVersion => (null, Strings.Format(f.OtherRooms == 1 ? "QcWaitOtherVersionOne" : "QcWaitOtherVersionMany", f.OtherRooms, f.Mod)),
                    QuickCardWait.Unknown => (null, Strings.Get("QcWaitUnknown")),
                    _ => ((string?)Strings.Get("QcNobodyBold"), Strings.Get("QcNobodySub") + (string.IsNullOrEmpty(f.Peak) ? "" : " " + Strings.Format("QcPeak", f.Peak))),
                };
                rival = f.Wait is QuickCardWait.Room or QuickCardWait.Searcher;
                if (f.State == QuickCardState.NotRanked && f.Wait != QuickCardWait.Room)
                    line = line + " " + Strings.Format("QcNotRankedCasualLine", f.Mod);
                if (f.Wait is QuickCardWait.Nobody or QuickCardWait.OtherVersion && !string.IsNullOrEmpty(f.ElsewhereMod))
                {
                    bold = Strings.Format("QcNobodyIn", f.Mod);
                    line = "";
                    elsewhere = Strings.Format("QcElsewhere", f.ElsewhereMod);
                }
                buttons.Add(B(QuickCardAction.Search, "QcSearch1v1", true));
                break;
        }
        var watching = f.State == QuickCardState.Inside && f.Watching;
        return new QuickCardModel(mark, title, clock, line, buttons, pickers, elsewhere, bold, roomClock, rival, seats,
            Watching: watching, MatchClock: watching && f.Playing && f.GameOpen);
    }

    /// <summary>"About to start: your game opens in 9 seconds", written again with each second.</summary>
    internal static string WatchSoon(int seconds)
        => seconds == 1 ? Strings.Get("QcWatchSoonOne") : Strings.Format("QcWatchSoon", seconds);
}
