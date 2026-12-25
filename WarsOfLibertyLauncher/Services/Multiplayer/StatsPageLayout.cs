namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// How the Statistics page divides a given width (design 144, <c>docs/design/design_estadisticas_v5</c>).
///
/// <para>Only what changes in steps is here, so two widths of the same step are equal and the page
/// is not rebuilt between them.</para>
/// </summary>
/// <param name="Gap">Between cards, and from the page's edge to them.</param>
/// <param name="Step">0 for an ordinary window, 1 from 1900 px and 2 from 2400.</param>
/// <param name="MatrixBeside">Whether "who beats whom" stands beside the balance; under it otherwise.</param>
/// <param name="PairOfCards">Whether maps and cards share a line, and the civilization's own cards too.</param>
/// <param name="Narrow">The smallest windows: the head stacks and every card takes a line.</param>
public readonly record struct StatsPageLayout(double Gap, int Step, bool MatrixBeside, bool PairOfCards, bool Narrow, bool HeadStacked = false, int CivColumns = 3)
{
    public const double WideFrom = 1600, BigFrom = 1900, HugeFrom = 2400;

    /// <summary>From here the table fits beside the balance and leaves it room for its lanes.</summary>
    public const double MatrixBesideFrom = 1340;

    /// <summary>The least the balance keeps when the table is beside it.</summary>
    public const double BalanceLeast = 560;

    /// <summary>Under this the cards stop sharing lines.</summary>
    public const double PairFrom = 1080;

    /// <summary>Under this the head puts the best hour under the days.</summary>
    public const double NarrowUnder = 1000;

    /// <summary>One civilization's cards in a line: opponents, deck and people from here; the people under
    /// the other two from the second; each on its own line below that.</summary>
    public const double CivThreeFrom = 1240, CivTwoFrom = 820;

    /// <summary>Under this the best hour goes below the days of the month instead of beside them.</summary>
    public const double HeadStackedUnder = 800;

    /// <summary>The text's size takes room from the cards as a narrower window does.</summary>
    /// <param name="textFactor">1 at 100 %, 1.25 at 125 %.</param>
    public static StatsPageLayout For(double width, double textFactor = 1)
    {
        double seen = width / System.Math.Max(1, textFactor);
        int step = width >= HugeFrom ? 2 : width >= BigFrom ? 1 : 0;
        double gap = width >= WideFrom ? 16 : 12;
        var plain = new StatsPageLayout(gap, step, false, seen >= PairFrom, seen < NarrowUnder, seen < HeadStackedUnder,
            seen >= CivThreeFrom ? 3 : seen >= CivTwoFrom ? 2 : 1);
        bool beside = width >= MatrixBesideFrom
            && width - gap * 3 - plain.MatrixWidth(plain.MatrixMost, textFactor) >= BalanceLeast * textFactor;
        return plain with { MatrixBeside = beside };
    }

    /// <summary>The widest the thirty days get.</summary>
    public double DaysWidth => Step switch { 2 => 1060, 1 => 860, _ => 620 };

    /// <summary>The civilizations of the table, and its measures.</summary>
    public int MatrixMost => Step switch { 2 => 14, 1 => 12, _ => 10 };
    public double MatrixCell => Step switch { 2 => 58, 1 => 47, _ => 36 };
    public double MatrixCellHeight => Step switch { 2 => 28, 1 => 33, _ => MatrixBeside ? 45 : 34 };
    public double MatrixNames => Step == 0 ? 128 : 134;
    public double MatrixTotal => Step == 0 ? 44 : 54;

    /// <summary>The table's card: names, one cell each with its 2 px, the total and the card's own edges.</summary>
    public double MatrixWidth(int civs, double textFactor = 1)
        => (MatrixNames + civs * MatrixCell + MatrixTotal) * textFactor + civs * 2 + 2 + 34;

    /// <summary>The same card when it only holds a sentence.</summary>
    public const double MatrixEmptyWidth = 430;

    /// <summary>A flag with its percentage and name under it, on the board.</summary>
    public double TileWidth => Step switch { 2 => 106, 1 => 96, _ => 90 };
    public double TileFlag => Step == 0 ? 36 : 44;

    /// <summary>The civilization's page: whom it meets, and who plays it.</summary>
    public double RivalsWidth => Step switch { 2 => 760, 1 => 540, _ => 380 };
    public double PeopleWidth => Step switch { 2 => 460, 1 => 350, _ => 290 };

    public int MapsShown => Step == 0 ? 12 : 18;
    public int MapColumns => Narrow ? 2 : Step == 0 ? 2 : 3;

    public int DecksShown => Step == 2 ? 12 : 8;
    public int DeckCards => Step == 0 ? 4 : 7;
    public int DeckColumns => Step == 2 ? 3 : 2;

    /// <summary>The list's rows before "see all".</summary>
    public const int ListShown = 14;
}
