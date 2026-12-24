using System;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>How the Rooms page shows the community block (designs 57b, 60 and 61).</summary>
public enum RoomsActivityMode
{
    /// <summary>No community data: nothing under the list.</summary>
    None,
    /// <summary>The block folded to its header line: title, the facts and "Show ▴".</summary>
    Folded,
    /// <summary>The block open, anchored at the bottom of the column: header line and the three cards (61).</summary>
    Fixed,
    /// <summary>
    /// The three cards laid OVER the page, right above the block, for as long as the player is
    /// looking at them: they asked for them and they do not fit under the list. The block stays
    /// folded in its row, offering to hide them again. Never a state the page opens in.
    /// </summary>
    Overlay,
}

/// <summary>What <see cref="RoomsActivityLayout.Plan"/> decides for the left column.</summary>
/// <param name="Mode">How the community block is drawn.</param>
/// <param name="CardsHeight">The three cards' height, open or laid over the list; 0 folded.</param>
public readonly record struct RoomsSpacePlan(RoomsActivityMode Mode, double CardsHeight);

/// <summary>
/// The community block's sizes, MEASURED (design 61): what the open block adds to its cards
/// (header line, padding, the gap and the rim), the cards' height — the Ranking card with its five
/// rows, the maintainer's limit — and the block folded to its header line.
/// </summary>
public readonly record struct ActivitySizes(double Chrome, double MinCards, double Folded)
{
    /// <summary>The design's own sizes (61a, at the reference text size), until something is measured.</summary>
    public static ActivitySizes Reference => new(
        RoomsActivityLayout.ExpandedChrome,
        RoomsActivityLayout.MinCardsHeight,
        RoomsActivityLayout.FoldedHeight);
}

/// <summary>
/// The sizes of the community block that follow the page (design 61), each a CSS
/// <c>clamp(min, k·cqw, max)</c> with <c>cqw</c> a hundredth of the page's width — the same
/// device as Ranking's <see cref="RankingFluid"/>. Type sizes already carry the launcher's text
/// size; heights are minimums.
/// </summary>
public readonly record struct ActivityFluid(
    double TitleSize,
    double FactLabelSize,
    double FactValueSize,
    double PeakBarsMin,
    double PeakGap,
    double PeakLineSize,
    double PeakSubSize,
    double MatchRowPadding,
    double MatchNameSize,
    double MatchSubSize,
    double RankRowHeight,
    double RankNameSize,
    double RankEloSize,
    double RankAvatarSize);

/// <summary>
/// The Rooms page's layout decisions (design handoff turns 38-40, then 57, 60 and 61). Pure, so
/// the rules — which are the whole point of the change — are tested rather than read off a
/// screenshot.
///
/// <para><b>The community block is ANCHORED AT THE BOTTOM of the column (61, and the maintainer:
/// "always at the bottom").</b> The rooms take everything above it — their row is always the
/// star, and an empty list centres its notice in the space rather than shrinking to it (which is
/// what left a huge gap under the block on a big screen).</para>
///
/// <para><b>The cards END AT THE FIFTH PLAYER</b> (the maintainer: "the limit should be the 5th best
/// player"): they are exactly as tall as the Ranking card with its five rows, whatever the
/// column's height, and the rooms take everything above. The peak card's bars and the matches
/// card fit inside that — the bars fill it, the matches card shows the whole rows it holds. It
/// replaced a third of the column, which on a tall screen left a band of nothing under the 5th
/// player. When that height does not fit beside the rooms' minimum (four rows, all of them when
/// fewer, or the notice), the block folds.</para>
///
/// <para><b>Folding is the player's choice, and it is remembered — where the cards fit.</b> Hidden:
/// folded. Shown, or not chosen: open when they fit, folded when they do not.</para>
///
/// <para><b>Where they do not fit, "Show" opens a PEEK</b>: the cards over the page until the player
/// hides them, clicks elsewhere or presses Esc, and nothing is saved. 57a laid them over the list
/// and the saved choice brought them back there on every start, so on a laptop they covered rooms
/// that no scroll could reach; and over an empty list the link did nothing at all.</para>
/// </summary>
public static class RoomsActivityLayout
{
    /// <summary>
    /// What the open block adds to its cards: its 16-px padding top and bottom, the 28-px header
    /// line, the gap under it (at most <see cref="PageSpacing.Wide"/>) and the rim. Stands in
    /// until it is measured.
    /// </summary>
    public const double ExpandedChrome = 2 * PageSpacing.PanelPadding + 28 + PageSpacing.Wide + 2;

    /// <summary>
    /// The cards' height (61a): the ranking card's five 26-px rows, its title and padding
    /// (<see cref="EstimateMinCards"/> at the laptop's sizes). Stands in until it is measured.
    /// </summary>
    public const double MinCardsHeight = 186;

    /// <summary>The ranking card around its rows: padding 10 + 10, the rim, the title line and the 6 px under it.</summary>
    public const double RankingCardChrome = 40;

    /// <summary>The space between two ranking rows.</summary>
    public const double RankRowSpacing = 4;

    /// <summary>
    /// The cards' height before anything is measured: the ranking card with its five rows at the
    /// page's row height — the fifth player is the limit. Never below <see cref="MinCardsHeight"/>.
    /// </summary>
    public static double EstimateMinCards(ActivityFluid fluid)
        => Math.Max(MinCardsHeight, Math.Ceiling(RankingCardChrome + 5 * fluid.RankRowHeight + 4 * RankRowSpacing));

    /// <summary>The block folded to its header line: its 16-px padding top and bottom, the line and the rim.</summary>
    public const double FoldedHeight = 2 * PageSpacing.PanelPadding + 28 + 2;

    /// <summary>
    /// The space between the rooms and the block when none is given: the tab's narrow G
    /// (<see cref="PageSpacing"/>). The tab passes its own, 12 or 16 by the page's width; 61's 10
    /// gave way to the maintainer's one-gap rule.
    /// </summary>
    public const double Gap = PageSpacing.Narrow;

    /// <summary>The fewest room rows the list keeps before anything below it is drawn (57b).</summary>
    public const int MinRoomRows = 4;

    /// <summary>The space under each room row (the row style's bottom margin).</summary>
    public const double RowSpacing = 6;

    /// <summary>
    /// The least height the rooms block keeps: its own chrome (title, column headings, the
    /// list's padding) and <see cref="MinRoomRows"/> rows — all of them when there are fewer.
    /// </summary>
    /// <summary>
    /// How far a new measurement of the block must move before it replaces the one in use. Layout
    /// rounding at a fractional display scale moves an element by up to a pixel between passes.
    /// </summary>
    public const double MeasurementTolerance = 2;

    /// <summary>
    /// The block's sizes are measured from the layout they then change, so a measurement that
    /// moves with rounding answers itself: measured at 75 the cards came out 74, at 74 they came
    /// out 75 (75 lays out at 75.2 and 74 at 73.6 on a 125 % screen), and the Rooms page ran that
    /// loop 1000 times a second for as long as one community match and an empty ladder were on
    /// screen. Found by the two-account rig, on every launcher of the server at once. A change
    /// within <see cref="MeasurementTolerance"/> keeps the old value; a real change (the text
    /// size, a new row) is far larger.
    /// </summary>
    public static double Settle(double? current, double measured)
        => current is { } kept && Math.Abs(measured - kept) <= MeasurementTolerance ? kept : measured;

    public static double RoomsMinHeight(double chrome, int rows, double rowHeight)
        => Math.Max(0, chrome) + Math.Min(MinRoomRows, Math.Max(0, rows)) * (rowHeight + RowSpacing);

    /// <summary>
    /// Share the column (57b, 61).
    /// </summary>
    /// <param name="columnHeight">The left column's height; 0 or less when not laid out yet.</param>
    /// <param name="roomsMinHeight">What the rooms keep (<see cref="RoomsMinHeight"/>), or the
    /// empty notice's height when there are no rooms.</param>
    /// <param name="hasActivity">Whether the block has anything to show at all.</param>
    /// <param name="choice">The player's saved choice: true shown, false hidden, null not chosen.</param>
    /// <param name="sizes">The block's measured sizes; <see cref="ActivitySizes.Reference"/> when null.</param>
    /// <param name="gap">The space between the rooms and the block.</param>
    /// <param name="windowTall">Whether the window reaches <see cref="CardsWindowHeight"/>.</param>
    /// <param name="peek">The player has the cards open over the page right now.</param>
    /// <param name="aboveRooms">The height above the rooms the peek may also use: the quick match card's.</param>
    public static RoomsSpacePlan Plan(
        double columnHeight, double roomsMinHeight,
        bool hasActivity, bool? choice, ActivitySizes? sizes = null, double gap = Gap, bool windowTall = true,
        bool peek = false, double aboveRooms = 0)
    {
        var s = Sane(sizes ?? ActivitySizes.Reference);
        if (!hasActivity) return new RoomsSpacePlan(RoomsActivityMode.None, 0);
        if (peek) return new RoomsSpacePlan(RoomsActivityMode.Overlay, PeekHeight(columnHeight + Math.Max(0, aboveRooms), s, gap));
        if (choice == false) return new RoomsSpacePlan(RoomsActivityMode.Folded, 0);
        // Design 86: below a 1000-px window the activity stays the compact bar unless the player
        // opened it — "the cards only come out when height is left over" — even over an empty list.
        if (!windowTall && choice != true) return new RoomsSpacePlan(RoomsActivityMode.Folded, 0);
        // Not laid out yet: draw the block at its height and let the first real pass decide.
        if (!(columnHeight > 0)) return new RoomsSpacePlan(RoomsActivityMode.Fixed, s.MinCards);

        // The cards end at the fifth player, whatever the column: the rooms keep the rest.
        var room = columnHeight - Math.Max(0, roomsMinHeight) - gap - s.Chrome;
        if (room >= s.MinCards) return new RoomsSpacePlan(RoomsActivityMode.Fixed, s.MinCards);
        return new RoomsSpacePlan(RoomsActivityMode.Folded, 0);
    }

    /// <summary>The window height from which the activity cards may open by themselves (design 86).</summary>
    public const double CardsWindowHeight = 1000;

    /// <summary>
    /// What the peek adds to the cards themselves: its padding (16 + 16), its rim (1 + 1) and the
    /// 16 px it keeps off the Rooms panel's bottom edge — inside that panel's own padding.
    /// </summary>
    public const double OverlayChrome = 2 * PageSpacing.PanelPadding + 2 + PageSpacing.PanelPadding;

    /// <summary>
    /// The cards' height in the peek: down to the fifth player, or what the page has above the
    /// folded block when that is less. Never "it does not fit, so nothing": the player pressed
    /// "Show", and the lists already draw only the rows that fit whole.
    /// </summary>
    private static double PeekHeight(double pageHeight, ActivitySizes s, double gap)
        => !(pageHeight > 0) ? s.MinCards
            : Math.Clamp(pageHeight - (gap + s.Folded) - OverlayChrome, Math.Min(PeekFloor, s.MinCards), s.MinCards);

    /// <summary>The least the peek is drawn at: a card's title and three ranking rows.</summary>
    public const double PeekFloor = 126;

    /// <summary>A measurement is only taken when it is one; anything else is the reference.</summary>
    private static ActivitySizes Sane(ActivitySizes s)
    {
        static double Or(double v, double fallback) => double.IsFinite(v) && v > 0 ? v : fallback;
        return new ActivitySizes(
            Or(s.Chrome, ExpandedChrome),
            Or(s.MinCards, MinCardsHeight),
            Or(s.Folded, FoldedHeight));
    }

    /// <summary>
    /// 61's sizes for a page <paramref name="pageWidth"/> wide. Up to ~1300 px every value sits at
    /// its minimum (the laptop frame); they reach their maximums near 2700. Rounded on purpose —
    /// heights to whole pixels, the type to half a point — so a resize rebuilds the cards only
    /// when something visible changes. <paramref name="textFactor"/> is the launcher's text size.
    /// </summary>
    public static ActivityFluid Fluid(double pageWidth, double textFactor = 1.0)
    {
        var cqw = pageWidth > 0 && !double.IsNaN(pageWidth) && !double.IsInfinity(pageWidth)
            ? pageWidth / 100.0
            : 0;
        var f = textFactor > 0 ? textFactor : 1.0;
        double Type(double k, double min, double max) => HalfPoint(Math.Clamp(cqw * k, min, max) * f);
        double Px(double k, double min, double max) => Math.Round(Math.Clamp(cqw * k, min, max));
        return new ActivityFluid(
            TitleSize: Type(0.62, 14, 17),
            FactLabelSize: Type(0.42, 10, 12),
            FactValueSize: Type(0.55, 12.5, 15),
            // A fixed 44 (61a): the bars are a star row and fill whatever the card has; a minimum
            // that grew with the page only made the card taller than the fifth player's row.
            PeakBarsMin: 44,
            PeakGap: Px(0.3, 5, 8),
            PeakLineSize: Type(0.62, 12.5, 16),
            PeakSubSize: Type(0.48, 11, 12.5),
            // The space above a two-line match row: 6 on a laptop, up to 9 on a big screen (the
            // maintainer's correction to 61, whose rows were one line at a fixed height).
            MatchRowPadding: Px(0.35, 6, 9),
            MatchNameSize: Type(0.55, 12.5, 15),
            MatchSubSize: Type(0.48, 11, 13),
            RankRowHeight: Px(1.35, 26, 40),
            RankNameSize: Type(0.55, 12.5, 15),
            RankEloSize: Type(0.52, 12, 14),
            // The player's face, back beside the badge at the maintainer's request (61 had dropped
            // it). Always at least 6 px under RankRowHeight, so the row's height — and with it the
            // card's five-row height — is exactly 61's.
            RankAvatarSize: Px(1.0, 20, 28));
    }

    private static double HalfPoint(double size)
        => Math.Round(size * 2, MidpointRounding.AwayFromZero) / 2;

    // ------------------------------------------------------------------ the chat column (57)

    /// <summary>The chat column below <see cref="ChatWideFrom"/> px of page width (design 57).</summary>
    public const double ChatNarrow = 280;

    /// <summary>The chat column from <see cref="ChatWideFrom"/> px on.</summary>
    public const double ChatWide = 320;

    /// <summary>The folded chat: a 44-px rail (design 57c).</summary>
    public const double ChatRail = 44;

    /// <summary>The page width from which the chat takes <see cref="ChatWide"/>.</summary>
    public const double ChatWideFrom = 1600;

    /// <summary>
    /// The chat column's width (design 57): a fixed 280 below 1600 px of page width and 320 from
    /// there, or the 44-px rail when folded. It used to be a share of the width, so it measured
    /// ~390 px on a laptop and 12 % of a maximised window. An unmeasured page reads as narrow.
    /// Larger text widens the narrow one, up to 320: at 125 % "Jugadores" lost its last letter.
    /// </summary>
    public static double ChatWidth(double pageWidth, bool folded, double textScale = 1)
        => folded ? ChatRail
            : pageWidth >= ChatWideFrom ? ChatWide
            : Math.Min(ChatWide, Math.Round(ChatNarrow * Math.Max(1, textScale)));
}
