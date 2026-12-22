namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// The visible rank a player wears, named after AoE3's ages. Ordered lowest to highest so a
/// comparison reads the way the ladder does.
/// </summary>
public enum RankAge
{
    /// <summary>No rated match on this ladder yet. The launcher's own: the server's table starts at
    /// the first match, and sends the place 0 for this one and for Discovery alike.</summary>
    Nomad,
    /// <summary>Being placed: some rated matches, fewer than the server's entry bar. No number and
    /// no light on purpose — if the first steps already glowed, climbing would not show.</summary>
    Discovery,
    Colonial,
    Fortress,
    Industrial,
    Imperial,
    /// <summary>The highest: 1800 ELO or more. Anybody who gets there wears it, and nobody may.</summary>
    Sovereign,
}

/// <summary>
/// Which age a player wears. The one rule every badge shares, so it lives here, with no WPF, and
/// nowhere else.
///
/// <para><b>By FIXED ELO since 2026-12-21</b> (the maintainer's call): steps of 200 around the
/// 1500 everybody starts from. It used to be a share of the table (top 10 % Sovereign, and so on),
/// so a badge changed because somebody ELSE played. Now it moves only with the player's own
/// number, and an age may be empty.</para>
///
/// <para><b>The place still decides WHETHER there is a badge.</b> Place 0 is "not on the table":
/// Nomad before the first rated match, Discovery while being placed, whatever the number says. An
/// unknown place, or a place with no known rating, is no badge at all. The numeral inside the
/// shield is the place too.</para>
///
/// <para><b>The same table is pinned on the server</b> (<c>src/elo/ages.ts</c>, which gives the
/// Promotion medal by it): change a cut in one and the other must change with it.</para>
/// </summary>
public static class RankAges
{
    /// <summary>The ages of the ladder, top down.</summary>
    public static readonly IReadOnlyList<RankAge> TopDown =
        new[] { RankAge.Sovereign, RankAge.Imperial, RankAge.Industrial, RankAge.Fortress, RankAge.Colonial };

    /// <summary>How wide every age between the lowest and the highest is.</summary>
    public const int Step = 200;

    /// <summary>The lowest ELO that wears an age, or null for the two that have none: Colonial is
    /// everything under Fortress; Nomad and Discovery are not an ELO.</summary>
    public static int? FloorOf(RankAge age) => age switch
    {
        RankAge.Sovereign => 1800,
        RankAge.Imperial => 1600,
        RankAge.Industrial => 1400,
        RankAge.Fortress => 1200,
        _ => null,
    };

    /// <summary>
    /// The age an ELO wears. Judged on the WHOLE number, the one every screen prints: 1599.6 reads
    /// "1600", and a badge that said Industrial beside it would look like a fault.
    /// </summary>
    public static RankAge ForElo(double rating)
    {
        var printed = Printed(rating);
        foreach (var age in TopDown)
            if (FloorOf(age) is { } floor && printed >= floor) return age;
        return RankAge.Colonial;
    }

    /// <summary>
    /// The age a player wears, from the place the SERVER gave him and his rating on that ladder.
    /// Null in, null out: a server that sent no place says nothing, and nothing must never be drawn
    /// as Discovery, which would tell a player on the table that he is not on it.
    ///
    /// <para><paramref name="gamesPlayed"/> tells Nomad from Discovery. Unknown (an older server, or a
    /// surface whose payload does not carry it) is Discovery: "has never played" is a claim, and
    /// silence does not make it (<see cref="RatingDisplay.IsUnrated"/>).</para>
    /// </summary>
    public static RankAge? OfPlayer(int? ladderPlace, double? rating, int? gamesPlayed = null)
        => ladderPlace is not { } place ? null
         : place <= 0 ? RatingDisplay.IsUnrated(rd: null, gamesPlayed) ? RankAge.Nomad : RankAge.Discovery
         : rating is { } r ? ForElo(r)
         : null;

    /// <summary>Whether an age means a place on the ladder. Nomad and Discovery do not: they carry no
    /// number and no team badge can be chosen with them.</summary>
    public static bool IsPlaced(RankAge age) => age > RankAge.Discovery;

    /// <summary>The age above an ELO and the points still missing to wear it; null at the top.</summary>
    public static (RankAge Age, int Points)? NextFor(double rating)
    {
        var age = ForElo(rating);
        if (age == RankAge.Sovereign) return null;
        var next = age + 1;
        return (next, FloorOf(next)!.Value - Printed(rating));
    }

    /// <summary>The ELO an age covers, in words: "1400–1599 ELO", "1800 ELO or more". Null for
    /// Nomad and Discovery, which are not an ELO.</summary>
    public static string? RangeText(RankAge age) => age switch
    {
        RankAge.Nomad or RankAge.Discovery => null,
        RankAge.Sovereign => Localization.Strings.Format("MpAgeRangeTop", FloorOf(age)!.Value),
        RankAge.Colonial => Localization.Strings.Format("MpAgeRangeBottom", FloorOf(RankAge.Fortress)!.Value),
        _ => Localization.Strings.Format("MpAgeRange", FloorOf(age)!.Value, FloorOf(age + 1)!.Value - 1),
    };

    private static int Printed(double rating) => (int)Math.Round(rating);

    /// <summary>The <c>Strings</c> key naming an age.</summary>
    public static string NameKey(RankAge age) => age switch
    {
        RankAge.Sovereign => "MpAgeSovereign",
        RankAge.Imperial => "MpAgeImperial",
        RankAge.Industrial => "MpAgeIndustrial",
        RankAge.Fortress => "MpAgeFortress",
        RankAge.Colonial => "MpAgeColonial",
        RankAge.Nomad => "MpAgeNomad",
        _ => "MpAgeDiscovery",
    };
}
