using System;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// What the Tournaments page gives each of its parts, by the size of the window (design 155a-155f).
/// Pure, so the six sizes of the design are tested without a window.
///
/// <para>Two widths, on purpose. The title and the list follow the WINDOW, as they always did; what
/// fits beside what is decided by the width of the DETAIL, in the page's own units: a small window
/// shrinks the whole page (<see cref="UiScale"/>), and there a 900 px window holds 1098.</para>
/// </summary>
/// <param name="Wide">The head beside the card of what there is to do. Under it the card is a low
/// strip below the name, and the chips and the facts share one line.</param>
/// <param name="Low">A short window: no steps, no subtitle on the card, and the legend behind "?"
/// instead of along the bottom, so the bracket keeps its height.</param>
public readonly record struct TournamentPageLayout(bool Wide, bool Low, double TitleSize)
{
    /// <summary>The narrowest detail that holds the name and the card side by side.</summary>
    public const double WideFrom = 1100;

    /// <summary>A window under this gives up the steps and the legend (it was the page's rule before).</summary>
    public const double LowUnder = 900;

    /// <summary>The list folded to its icons.</summary>
    public const double FoldedList = 72;

    /// <summary>What the page keeps on both sides of the list and the detail.</summary>
    public const double SideMargins = 56;

    /// <summary>Between the head, the tool row and the bracket.</summary>
    public double Gap => Wide ? 14 : 11;

    public static TournamentPageLayout For(double windowWidth, double windowHeight, double detail)
    {
        bool low = windowHeight < LowUnder;
        return new(detail >= WideFrom, low,
            low ? Math.Clamp(windowWidth * .018, 24, 34) : Math.Clamp(windowWidth * .021, 28, 44));
    }

    public static double ListWidth(double windowWidth, bool open)
        => open ? Math.Clamp(windowWidth * .21, 300, 420) : FoldedList;

    /// <summary>The detail's width, in the page's units, for a content as wide as <paramref name="content"/>.</summary>
    public static double DetailWidth(double content, double windowWidth, bool open)
        => Math.Max(0, content - SideMargins - ListWidth(windowWidth, open));
}

/// <summary>
/// The page's ONE row of tools (design 155): which of them have room. In order, what gives way is the
/// chips of the rounds (they become a menu), then the search box (an icon that opens it), and with
/// the box open, for as long as it is, the zoom and "Go to my match".
/// </summary>
/// <param name="RoundChips">A chip per round; false is the menu.</param>
/// <param name="SearchBox">The search written out; false is its icon.</param>
/// <param name="Zoom">The zoom box.</param>
/// <param name="GoMine">"Go to my match" as a button.</param>
/// <param name="GoMineInMenu">The same, as the first line of the rounds' menu.</param>
public readonly record struct TournamentToolRow(bool RoundChips, bool SearchBox, bool Zoom, bool GoMine, bool GoMineInMenu)
{
    /// <summary>What the tabs take in the design: two of them, or three for who organises.</summary>
    private const double Tabs = 200, TabsOrganising = 285;

    /// <summary>An organiser's row has no room for the button under this width: it goes in the menu.
    /// The caller leaves the button out of what it measures there.</summary>
    public const double MineInMenuUnder = 860;

    /// <param name="detail">The detail's width.</param>
    /// <param name="organises">The Organise tab is there.</param>
    /// <param name="hasMine">The viewer has a match to go to.</param>
    /// <param name="onBracket">The Bracket tab is open; the others have only the search.</param>
    /// <param name="searching">The box was opened, or something is written in it.</param>
    /// <param name="withChips">What the row takes with the chips and the search as an icon, measured:
    /// in English, with six rounds or with larger text the design's own numbers are not enough.</param>
    /// <param name="withMenu">The same with the menu.</param>
    /// <param name="boxExtra">What the written-out box adds over the icon.</param>
    public static TournamentToolRow For(double detail, bool organises, bool hasMine, bool onBracket, bool searching,
        double withChips, double withMenu, double boxExtra)
    {
        double tabs = organises ? TabsOrganising : Tabs;
        bool chips = detail >= 815 + tabs && detail >= withChips;
        bool roomy = detail >= (chips ? 1001 : 738) + tabs && detail >= (chips ? withChips : withMenu) + boxExtra;
        bool tight = onBracket && !roomy && searching;
        // Or whoever it is, when what was measured with the button does not fit: large text in English.
        bool inMenu = hasMine && !chips && ((organises && detail < MineInMenuUnder) || detail < withMenu);
        return new(chips, roomy || !onBracket || searching, onBracket && !tight,
            onBracket && hasMine && !tight && !inMenu, inMenu && !chips);
    }
}
