namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// When the Rooms page's background work may run: the 5-s list poll and the 3-s cell tick (ping,
/// ages).
///
/// <para>Neither used to look at the room window. The list poll re-renders every row whenever the
/// player's own room changes players or status, and all of it ran BEHIND the room window — the
/// window the player is actually looking at. So both pause while a room window is open and the
/// launcher's main window is not the one in front; activating the launcher resumes them, and
/// closing the room window refreshes the list at once. The "updated X ago" label keeps ticking,
/// so it tells the truth meanwhile.</para>
///
/// <para><b>Nothing here runs for a MINIMIZED window (2026-11-13).</b> A minimized window keeps its
/// content's <c>IsVisible</c>, so a launcher minimized on the Rooms page went on asking for the list
/// every 5-15 s, asked again for every room somebody opened, and counted all of it against the
/// server's per-IP and daily budgets while nobody looked - reported as "people open rooms and play,
/// and my minimized launcher calls the server". Restoring the window catches up at once.</para>
///
/// <para><b>The Friends window shows rooms too</b> (whose, how many are in it, the button to join), so
/// while it is open and not minimized the list is kept fresh whatever the launcher itself is showing
/// (<see cref="ShouldPollForFriends"/>): that window is what the player is looking at.</para>
/// </summary>
public static class RoomsPageRefresh
{
    public static bool ShouldPollList(bool signedIn, bool onRooms, bool roomWindowOpen, bool launcherActive,
        bool windowMinimized = false)
        => signedIn && onRooms && !windowMinimized && (!roomWindowOpen || launcherActive);

    /// <summary>
    /// The Friends window's own tick, every 5 s while it is open. It asks at the list poll's pace, and
    /// never beside that poll: with the Rooms page on screen the list is already being asked for.
    /// </summary>
    public static bool ShouldPollForFriends(bool signedIn, bool friendsShowing, bool pagePolls, TimeSpan sinceLast, bool liveChangesSeen,
        bool launcherInFront = true)
        => signedIn && friendsShowing && !pagePolls && sinceLast >= PollInterval(liveChangesSeen, launcherInFront);

    public static bool ShouldTickCells(bool onRooms, bool roomWindowOpen, bool launcherActive,
        bool windowMinimized = false)
        => onRooms && !windowMinimized && (!roomWindowOpen || launcherActive);

    /// <summary>
    /// Whether the 90-s "a new room opened" poll (<c>MainWindow.PollNewRoomsAsync</c>) needs to ask
    /// the server. It is the FALLBACK for the live channel's <c>lobby_created</c>: while that channel
    /// is up and the server has shown it announces changes (<c>lobbies_changed</c>), every new room
    /// already arrives as a push, and the poll was ~960 requests a day per launcher - tray included -
    /// for rooms it had already been told about. The channel dropping clears the flag and the poll
    /// comes back.
    /// </summary>
    public static bool ShouldPollForNewRooms(bool livePushActive) => !livePushActive;

    /// <summary>
    /// A room was announced on the live channel (<c>lobby_created</c>, or <c>lobbies_changed</c> from a
    /// server that sends it): the list is asked for at once instead of on the next 5-s poll, when the
    /// list is on screen and the poll itself would run. A burst of announcements is one request more
    /// (<see cref="AnnouncementWait"/>). A room's bell is the one thing that reads it with nobody
    /// looking: the player asked to be told, and nothing is asked for until the server says something changed.
    /// </summary>
    public static bool ShouldRefreshOnAnnouncement(bool signedIn, bool onRooms, bool tabVisible, bool roomWindowOpen, bool launcherActive,
        bool windowMinimized = false, bool friendsShowing = false, bool bellSet = false)
        => (signedIn && (friendsShowing || bellSet)) || (tabVisible && ShouldPollList(signedIn, onRooms, roomWindowOpen, launcherActive, windowMinimized));

    /// <summary>The least time between two requests that announcements cause.</summary>
    public const int AnnouncementGapMs = 300;

    /// <summary>
    /// How long an announcement waits before the list is asked for: nothing, unless it was asked for a
    /// moment ago. It used to wait the whole gap every time, which every room paid for the burst that
    /// seldom comes. The ones that arrive during the wait join it.
    /// </summary>
    public static TimeSpan AnnouncementWait(TimeSpan sinceAsked)
    {
        var gap = TimeSpan.FromMilliseconds(AnnouncementGapMs);
        return sinceAsked < TimeSpan.Zero || sinceAsked >= gap ? TimeSpan.Zero : gap - sinceAsked;
    }

    /// <summary>
    /// The list poll's interval: 5 s, or 15 s once the server has shown it sends
    /// <c>lobbies_changed</c> on a live channel that is still connected - every change then arrives
    /// as an announcement and the poll is only the fallback, so it costs a third of the requests.
    /// A dropped channel goes back to 5 s until the frame is seen again.
    /// </summary>
    public static TimeSpan PollInterval(bool liveChangesSeen)
        => TimeSpan.FromSeconds(liveChangesSeen ? 15 : 5);

    /// <summary>
    /// The same, for a launcher that is on screen with another program in front: a minute, or 15 s
    /// with no live channel. Left open beside a browser all day it asked for the list 5,760 times,
    /// against the 2,000 a day the server allows one address, to find what the channel had already
    /// announced. Coming back to the front asks at once (<c>OnHostWindowActivated</c>).
    /// </summary>
    public static TimeSpan PollInterval(bool liveChangesSeen, bool launcherInFront)
        => launcherInFront ? PollInterval(liveChangesSeen) : TimeSpan.FromSeconds(liveChangesSeen ? 60 : 15);

    /// <summary>The page's own cells (this PC's ping, each room's age): every tick in front, and every
    /// 15 s behind another program, where they were a ping every 3 s for nobody.</summary>
    public static bool AreCellsDue(TimeSpan sinceTicked, bool launcherInFront)
        => launcherInFront || sinceTicked >= TimeSpan.FromSeconds(14.5);

    /// <summary>
    /// Whether to ask for the hosts' addresses and ping them: 10 s apart in front, a minute behind
    /// another program. With no room listed there is no host to reach, so the server is asked only
    /// once, to know whether the column exists.
    /// </summary>
    public static bool AreHostPingsDue(TimeSpan sinceAsked, bool launcherInFront, bool columnKnown, int roomsListed)
        => sinceAsked >= TimeSpan.FromSeconds(launcherInFront ? 10 : 60) && (!columnKnown || roomsListed > 0);

    /// <summary>Whether the list is old enough to ask again. The timer ticks at its own pace and lands
    /// a little early or late, so half a second short of the interval counts as due.</summary>
    /// <param name="missedChange">The server announced a change while nobody could see the list, so it is
    /// known to be old whatever its age.</param>
    public static bool IsListDue(TimeSpan sinceAsked, bool liveChangesSeen, bool launcherInFront, bool missedChange = false)
        => missedChange || sinceAsked >= PollInterval(liveChangesSeen, launcherInFront) - TimeSpan.FromMilliseconds(500);
}
