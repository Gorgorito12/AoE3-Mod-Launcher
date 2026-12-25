using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>What the next step up is, for the guide's second line.</summary>
public enum RankGuideStepKind
{
    /// <summary>Nothing to say: the viewer's place is unknown.</summary>
    Unknown,
    /// <summary>Not on the ladder yet: play a first competitive match.</summary>
    PlayFirst,
    /// <summary>Being placed: <see cref="RankGuideStep.Points"/> rated matches to go.</summary>
    FinishPlacement,
    /// <summary>Already Sovereign: the only thing left is to keep it.</summary>
    Defend,
    /// <summary>Gain <see cref="RankGuideStep.Points"/> ELO to reach the next age.</summary>
    Climb,
}

/// <param name="Points">ELO between the viewer and the next age, or the matches left to be placed.</param>
/// <param name="NextAge">The age reached by gaining it.</param>
public sealed record RankGuideStep(RankGuideStepKind Kind, int Points, RankAge? NextAge);

/// <param name="Holders">Who holds it now, in ladder order — as far as the loaded page names them.</param>
/// <param name="Count">How many players hold it; null when the loaded page cannot tell (it stops
/// before the age does) and for Nomad and Discovery, who are not on it.</param>
/// <param name="IsMine">The viewer's own age.</param>
public sealed record RankGuideAge(RankAge Age, IReadOnlyList<string> Holders, int? Count, bool IsMine);

/// <summary>
/// The guide's content (docs/design/design_insignias_pantallas_guia, 46a), with no WPF in it: the
/// viewer's age and place, the next step, and every age with its ELO and who holds it.
///
/// <para><b>One rule, shared with every badge</b>: <see cref="RankAges"/>, the fixed ELO cuts that
/// paint the badges, so the guide cannot tell a player they are Imperial while their badge says
/// Industrial. The next step is therefore counted in ELO.</para>
/// </summary>
public sealed class RankGuideView
{
    public required RankAge? MyAge { get; init; }

    /// <summary>Which ladder this view describes: the 1v1 table, or the team table that 2v2 and
    /// 3v3 share (docs/design/design_guia_rangos_equipos, 53a). The cuts are the same on
    /// either; only what the card says about them differs.</summary>
    public BadgeKind Ladder { get; init; } = BadgeKind.Solo;
    public required int? MyPosition { get; init; }
    public required int LadderSize { get; init; }

    /// <summary>The viewer's rated matches on this ladder, or null when unknown.</summary>
    public int? MyGames { get; init; }
    public required RankGuideStep Next { get; init; }
    public required IReadOnlyList<RankGuideAge> Ages { get; init; }

    /// <param name="myPosition">The viewer's place as the server numbered it; 0 = not on the
    /// ladder; null = unknown.</param>
    /// <param name="myRating">The viewer's ELO on this ladder; null = unknown.</param>
    /// <param name="ladderSize">How many are on the ladder; 0 or less = unknown.</param>
    /// <param name="rows">The loaded ladder page, best first. May be only the top of the ladder.</param>
    /// <param name="ladder">Which table the numbers describe. On the TEAM table a viewer with no
    /// decided team match is Nomad or Discovery and NO row is theirs (53b): the age list is the same
    /// seven ages for everybody, and lighting one of those there would read as a place they hold. The 1v1 guide
    /// keeps lighting it, as it always has.</param>
    /// <param name="myGames">The viewer's rated matches on this ladder, which tell Nomad from
    /// Discovery; null = unknown.</param>
    /// <param name="placementRequired">The matches this ladder's placement takes; 0 = the server did
    /// not say.</param>
    public static RankGuideView Build(int? myPosition, double? myRating, int ladderSize,
        IReadOnlyList<LeaderboardRow> rows, BadgeKind ladder = BadgeKind.Solo, int? myGames = null,
        int placementRequired = 0)
    {
        var n = ladderSize > 0 ? ladderSize : rows.Count;
        var myAge = RankAges.OfPlayer(myPosition, myRating, myGames);
        // The page is the top of the ladder, so an age is counted whole once somebody BELOW it is on
        // the page, or when the page is the whole ladder.
        var whole = rows.Count > 0 && rows.Count >= n;
        var lowest = rows.Count > 0 ? RankAges.ForElo(rows[^1].Rating) : (RankAge?)null;

        var ages = new List<RankGuideAge>();
        foreach (var age in RankAges.TopDown)
        {
            var holders = rows.Where(r => RankAges.ForElo(r.Rating) == age).Select(NameOf).ToList();
            ages.Add(new RankGuideAge(age, holders, whole || lowest < age ? holders.Count : null, myAge == age));
        }
        foreach (var age in new[] { RankAge.Discovery, RankAge.Nomad })
            ages.Add(new RankGuideAge(age, Array.Empty<string>(), null, myAge == age && ladder == BadgeKind.Solo));

        return new RankGuideView
        {
            Ladder = ladder,
            MyAge = myAge,
            MyPosition = myPosition,
            LadderSize = n,
            MyGames = myGames,
            Next = NextStep(myAge, myRating, placementRequired - (myGames is > 0 and var g ? g : placementRequired)),
            Ages = ages,
        };
    }

    private static string NameOf(LeaderboardRow r)
        => string.IsNullOrEmpty(r.DisplayName) ? r.DiscordUsername : r.DisplayName;

    private static RankGuideStep NextStep(RankAge? age, double? rating, int placementLeft) => age switch
    {
        null => new(RankGuideStepKind.Unknown, 0, null),
        RankAge.Discovery when placementLeft > 0 => new(RankGuideStepKind.FinishPlacement, placementLeft, null),
        RankAge.Nomad or RankAge.Discovery => new(RankGuideStepKind.PlayFirst, 0, null),
        _ when RankAges.NextFor(rating!.Value) is { } next => new(RankGuideStepKind.Climb, next.Points, next.Age),
        _ => new(RankGuideStepKind.Defend, 0, null),
    };

    /// <summary>
    /// A place written the way each language writes it: English "1st, 2nd, 3rd, 11th, 21st",
    /// Spanish "1.º". Pure, so it is tested rather than trusted.
    /// </summary>
    public static string Ordinal(int n, string language)
    {
        if (language == Localization.Strings.LangEs) return $"{n}.º";
        var lastTwo = n % 100;
        var suffix = lastTwo is >= 11 and <= 13 ? "th" : (n % 10) switch
        {
            1 => "st",
            2 => "nd",
            3 => "rd",
            _ => "th",
        };
        return n + suffix;
    }
}
