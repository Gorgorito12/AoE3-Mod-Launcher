using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// The Achievements section's sample data. <c>--demo-elo=profile:achievements</c> and
/// <c>profile:achievements-tad</c> are design 121a/121c, and <c>-more</c> what a server from before design 169
/// sends; <c>-general</c>, <c>-many</c> and <c>-none</c> are design 169. The designs' own values and dates.
/// Nobody's real medals: the profile preview says so above the page.
/// </summary>
public static class AchievementsDemoData
{
    /// <summary>The design's 121a sample: wol, 14 of 40 medals.</summary>
    public static AchievementsResponse Wol() => new()
    {
        Mod = "wol",
        Total = 40,
        Earned = 15,
        Mods = new()
        {
            new() { Mod = "wol", Earned = 15, Total = 40 },
            new() { Mod = "aoe3-tad", Earned = 8, Total = 41 },
        },
        Latest = new()
        {
            new() { Id = "team_debut", Tier = 0, Metal = "b", Icon = "people", Enamel = 3, Name = "Team Debut", Condition = "Play your first competitive team match", EarnedAt = "2026-11-02T18:00:00Z" },
            new() { Id = "organiser", Tier = 0, Metal = "s", Icon = "bracket", Enamel = 6, Name = "Organiser", Condition = "Organise a tournament that reaches the end", EarnedAt = "2026-10-27T18:00:00Z" },
            new() { Id = "endless_siege", Tier = 0, Metal = "b", Icon = "clock", Enamel = 5, Name = "Endless Siege", Condition = "Win a match longer than 60 minutes", EarnedAt = "2026-10-08T18:00:00Z" }
        },
        Groups = new()
        {
            new() { Id = "first_steps", Enamel = 0, Items = new()
            {
                new() { Id = "baptism_of_fire", Icon = "sword", Metal = "b", Name = "Baptism of Fire", Condition = "Play your first multiplayer match", EarnedAt = "2026-03-02T18:00:00Z" },
                new() { Id = "first_blood", Icon = "check", Metal = "b", Name = "First Blood", Condition = "Win your first match", EarnedAt = "2026-03-03T18:00:00Z" },
                new() { Id = "veteran", Icon = "shield", Metal = "s", Name = "Veteran", Condition = "Play 100 matches", Goal = 100, Value = 26 },
                new() { Id = "conqueror", Icon = "trophy", Metal = "s", Name = "Conqueror", Condition = "Win 50 matches", Goal = 50, Value = 15 }
            } },
            new() { Id = "streaks_ranking", Enamel = 1, Items = new()
            {
                new() { Id = "unstoppable", Icon = "flame", Metal = "s", Name = "Unstoppable", Condition = "Win 5 matches in a row", EarnedAt = "2026-08-12T18:00:00Z" },
                new() { Id = "phoenix", Icon = "phoenix", Metal = "b", Name = "Phoenix", Condition = "Win after losing 3 in a row" },
                new() { Id = "giant_slayer", Icon = "climb", Metal = "g", Name = "Giant Slayer", Condition = "Beat someone with 200 more ELO" },
                new() { Id = "graduate", Icon = "cap", Metal = "b", Name = "Graduate", Condition = "Finish your placement matches", EarnedAt = "2026-03-09T18:00:00Z" },
                new() { Id = "promotion", Icon = "promotion", Metal = "s", Name = "Promotion", Condition = "Reach an age of the ranking: one medal per age", Tiers = new() { new() { Tier = 1, Key = "colonial", EarnedAt = "2026-08-13T18:00:00Z" }, new() { Tier = 2, Key = "fortress", EarnedAt = "2026-08-13T18:00:00Z" }, new() { Tier = 3, Key = "industrial", EarnedAt = "2026-08-13T18:00:00Z" }, new() { Tier = 4, Key = "imperial", EarnedAt = null }, new() { Tier = 5, Key = "sovereign", EarnedAt = null } }, TierReached = 3 },
                new() { Id = "on_top", Icon = "crown", Metal = "g", Name = "On Top", Condition = "Enter the podium (top 3)" }
            } },
            new() { Id = "competitive_1v1", Enamel = 2, Items = new()
            {
                new() { Id = "ranked_debut", Icon = "target", Metal = "b", Name = "Ranked Debut", Condition = "Play your first competitive 1v1", EarnedAt = "2026-03-04T18:00:00Z" },
                new() { Id = "ladder_regular", Icon = "shield", Metal = "s", Name = "Ladder Regular", Condition = "Play 25 competitive 1v1 matches", Goal = 25, Value = 26, EarnedAt = "2026-09-20T18:00:00Z" },
                new() { Id = "duelist", Icon = "sword", Metal = "b", Name = "Duelist", Condition = "Win 10 competitive 1v1 matches", Goal = 10, Value = 15, EarnedAt = "2026-06-21T18:00:00Z" },
                new() { Id = "gladiator", Icon = "trophy", Metal = "g", Name = "Gladiator", Condition = "Win 50 competitive 1v1 matches", Goal = 50, Value = 15 },
                new() { Id = "elite", Icon = "climb", Metal = "b", Name = "Industrial in 1v1", Condition = "Reach the Industrial rank in 1v1 (1400 ELO)", Ladder = "default", Goal = 1400, Value = 1612, EarnedAt = "2026-04-18T18:00:00Z" },
                new() { Id = "contender", Icon = "climb", Metal = "s", Name = "Imperial in 1v1", Condition = "Reach the Imperial rank in 1v1 (1600 ELO)", Ladder = "default", Goal = 1600, Value = 1612, EarnedAt = "2026-07-30T18:00:00Z" },
                new() { Id = "legend", Icon = "climb", Metal = "g", Name = "Sovereign in 1v1", Condition = "Reach the Sovereign rank in 1v1 (1800 ELO)", Ladder = "default", Goal = 1800, Value = 1612 }
            } },
            new() { Id = "competitive_teams", Enamel = 3, Items = new()
            {
                new() { Id = "team_debut", Icon = "people", Metal = "b", Name = "Team Debut", Condition = "Play your first competitive team match", EarnedAt = "2026-11-02T18:00:00Z" },
                new() { Id = "team_graduate", Icon = "cap", Metal = "b", Name = "Team Graduate", Condition = "Finish your placement matches in Teams" },
                new() { Id = "squadmate", Icon = "shield", Metal = "s", Name = "Squadmate", Condition = "Play 25 competitive team matches", Goal = 25, Value = 2 },
                new() { Id = "coalition", Icon = "flag", Metal = "s", Name = "Coalition", Condition = "Win 10 competitive team matches", Goal = 10, Value = 1 },
                new() { Id = "grand_alliance", Icon = "crown", Metal = "g", Name = "Grand Alliance", Condition = "Win 50 competitive team matches", Goal = 50, Value = 1 },
                new() { Id = "old_guard", Icon = "climb", Metal = "b", Name = "Industrial in Teams", Condition = "Reach the Industrial rank in Teams (1400 ELO)", Ladder = "team", Goal = 1400, LockedReason = "placement" },
                new() { Id = "vanguard", Icon = "climb", Metal = "s", Name = "Imperial in Teams", Condition = "Reach the Imperial rank in Teams (1600 ELO)", Ladder = "team", Goal = 1600, LockedReason = "placement" },
                new() { Id = "high_command", Icon = "climb", Metal = "g", Name = "Sovereign in Teams", Condition = "Reach the Sovereign rank in Teams (1800 ELO)", Ladder = "team", Goal = 1800, LockedReason = "placement" }
            } },
            new() { Id = "civs_maps", Enamel = 4, Items = new()
            {
                new() { Id = "ambassador", Icon = "flag", Metal = "s", Name = "Ambassador", Condition = "Win with 10 different civilizations", Goal = 10, Value = 4 },
                new() { Id = "citizen_of_the_world", Icon = "globe", Metal = "g", Name = "Citizen of the World", Condition = "Win with every civilization of the mod" },
                new() { Id = "specialist", Icon = "star", Metal = "s", Name = "Specialist", Condition = "Win 25 matches with the same civilization", Goal = 25, Value = 9 },
                new() { Id = "cartographer", Icon = "compass", Metal = "s", Name = "Cartographer", Condition = "Play on 20 different maps", Goal = 20, Value = 11 }
            } },
            new() { Id = "formats", Enamel = 5, Items = new()
            {
                new() { Id = "brothers_in_arms", Icon = "people", Metal = "b", Name = "Brothers in Arms", Condition = "Win 10 team matches", Goal = 10, Value = 1 },
                new() { Id = "lightning_war", Icon = "bolt", Metal = "s", Name = "Lightning War", Condition = "Win a match shorter than 15 minutes" },
                new() { Id = "endless_siege", Icon = "clock", Metal = "b", Name = "Endless Siege", Condition = "Win a match longer than 60 minutes", EarnedAt = "2026-10-08T18:00:00Z" }
            } },
            new() { Id = "community", Enamel = 6, Items = new()
            {
                new() { Id = "diplomat", Icon = "people", Metal = "b", Name = "Diplomat", Condition = "Play against 25 different players", Goal = 25, Value = 12 },
                new() { Id = "host", Icon = "host", Metal = "s", Name = "Host", Condition = "Create 20 rooms that get played", Goal = 20, Value = 7 },
                new() { Id = "champion", Icon = "trophy", Metal = "g", Name = "Champion", Condition = "Win a tournament" },
                new() { Id = "organiser", Icon = "bracket", Metal = "s", Name = "Organiser", Condition = "Organise a tournament that reaches the end", EarnedAt = "2026-10-27T18:00:00Z" }
            } }
        },
    };

    /// <summary>The design's 121c sample: aoe3-tad, 7 of 41 medals.</summary>
    public static AchievementsResponse Tad() => new()
    {
        Mod = "aoe3-tad",
        Total = 41,
        Earned = 8,
        Mods = new()
        {
            new() { Mod = "aoe3-tad", Earned = 8, Total = 41 },
            new() { Mod = "wol", Earned = 15, Total = 40 },
        },
        Latest = new()
        {
            new() { Id = "promotion", Tier = 1, Metal = "s", Icon = "promotion", Enamel = 6, Name = "Promotion", Condition = "Reach an age of the ranking: one medal per age", EarnedAt = "2026-11-16T18:00:00Z" },
            new() { Id = "clash_of_civilizations", Tier = 0, Metal = "b", Icon = "sword", Enamel = 1, Name = "Clash of Civilizations", Condition = "Win with an Asian civilization against a European one", EarnedAt = "2026-11-15T18:00:00Z" },
            new() { Id = "non_aggression_pact", Tier = 0, Metal = "b", Icon = "check", Enamel = 5, Name = "Non-Aggression Pact", Condition = "Win a match with treaty rules", EarnedAt = "2026-11-12T18:00:00Z" }
        },
        Groups = new()
        {
            new() { Id = "expansions", Enamel = 0, Items = new()
            {
                new() { Id = "old_world", Icon = "crown", Metal = "s", Name = "Old World", Condition = "Win with the 8 European civilizations", Goal = 8, Value = 3 },
                new() { Id = "war_chiefs", Icon = "feather", Metal = "b", Name = "War Chiefs", Condition = "Win with the 3 native civilizations", Goal = 3 },
                new() { Id = "asian_dynasties", Icon = "star", Metal = "b", Name = "Asian Dynasties", Condition = "Win with the 3 Asian civilizations", Goal = 3, Value = 1 },
                new() { Id = "complete_empire", Icon = "globe", Metal = "g", Name = "The Complete Empire", Condition = "Win with all 14 civilizations", Goal = 14, Value = 4 }
            } },
            new() { Id = "rivalries", Enamel = 1, Items = new()
            {
                new() { Id = "clash_of_civilizations", Icon = "sword", Metal = "b", Name = "Clash of Civilizations", Condition = "Win with an Asian civilization against a European one", EarnedAt = "2026-11-15T18:00:00Z" },
                new() { Id = "native_resistance", Icon = "feather", Metal = "b", Name = "Native Resistance", Condition = "Win with a native civilization against a European one" },
                new() { Id = "duel_of_dynasties", Icon = "flag", Metal = "s", Name = "Duel of Dynasties", Condition = "Win with Chinese against Japanese, or the other way round" },
                new() { Id = "mirror", Icon = "people", Metal = "b", Name = "Mirror", Condition = "Win with the same civilization as your rival", EarnedAt = "2026-11-09T18:00:00Z" }
            } },
            new() { Id = "maps", Enamel = 4, Items = new()
            {
                new() { Id = "silk_road", Icon = "compass", Metal = "g", Name = "Silk Road", Condition = "Win on every Asian map of the expansion" },
                new() { Id = "new_world", Icon = "flag", Metal = "s", Name = "New World", Condition = "Win on 10 maps of the Americas", Goal = 10, Value = 2 },
                new() { Id = "globetrotter", Icon = "globe", Metal = "s", Name = "Globetrotter", Condition = "Play on 20 different maps", Goal = 20, Value = 6 }
            } },
            new() { Id = "room_rules", Enamel = 5, Items = new()
            {
                new() { Id = "non_aggression_pact", Icon = "check", Metal = "b", Name = "Non-Aggression Pact", Condition = "Win a match with treaty rules", EarnedAt = "2026-11-12T18:00:00Z" },
                new() { Id = "long_treaty", Icon = "clock", Metal = "s", Name = "Long Treaty", Condition = "Win a 40-minute treaty match" },
                new() { Id = "king_of_the_hill", Icon = "crown", Metal = "s", Name = "King of the Hill", Condition = "Win a match with that rule" },
                new() { Id = "classic", Icon = "shield", Metal = "b", Name = "Classic", Condition = "Win a match with classic rules", EarnedAt = "2026-11-08T18:00:00Z" }
            } },
            new() { Id = "competitive_1v1", Enamel = 2, Items = new()
            {
                new() { Id = "ranked_debut", Icon = "target", Metal = "b", Name = "Ranked Debut", Condition = "Play your first competitive 1v1", EarnedAt = "2026-11-06T18:00:00Z" },
                new() { Id = "ladder_regular", Icon = "shield", Metal = "s", Name = "Ladder Regular", Condition = "Play 25 competitive 1v1 matches", Goal = 25, Value = 12 },
                new() { Id = "duelist", Icon = "sword", Metal = "b", Name = "Duelist", Condition = "Win 10 competitive 1v1 matches", Goal = 10, Value = 8 },
                new() { Id = "gladiator", Icon = "trophy", Metal = "g", Name = "Gladiator", Condition = "Win 50 competitive 1v1 matches", Goal = 50, Value = 8 },
                new() { Id = "elite", Icon = "climb", Metal = "b", Name = "Industrial in 1v1", Condition = "Reach the Industrial rank in 1v1 (1400 ELO)", Ladder = "default", Goal = 1400, Value = 1548, EarnedAt = "2026-11-20T18:00:00Z" },
                new() { Id = "contender", Icon = "climb", Metal = "s", Name = "Imperial in 1v1", Condition = "Reach the Imperial rank in 1v1 (1600 ELO)", Ladder = "default", Goal = 1600, Value = 1548 },
                new() { Id = "legend", Icon = "climb", Metal = "g", Name = "Sovereign in 1v1", Condition = "Reach the Sovereign rank in 1v1 (1800 ELO)", Ladder = "default", Goal = 1800, Value = 1548 }
            } },
            new() { Id = "competitive_teams", Enamel = 3, Items = new()
            {
                new() { Id = "team_debut", Icon = "people", Metal = "b", Name = "Team Debut", Condition = "Play your first competitive team match" },
                new() { Id = "team_graduate", Icon = "cap", Metal = "b", Name = "Team Graduate", Condition = "Finish your placement matches in Teams" },
                new() { Id = "squadmate", Icon = "shield", Metal = "s", Name = "Squadmate", Condition = "Play 25 competitive team matches", Goal = 25 },
                new() { Id = "coalition", Icon = "flag", Metal = "s", Name = "Coalition", Condition = "Win 10 competitive team matches", Goal = 10 },
                new() { Id = "grand_alliance", Icon = "crown", Metal = "g", Name = "Grand Alliance", Condition = "Win 50 competitive team matches", Goal = 50 },
                new() { Id = "old_guard", Icon = "climb", Metal = "b", Name = "Industrial in Teams", Condition = "Reach the Industrial rank in Teams (1400 ELO)", Ladder = "team", Goal = 1400, LockedReason = "placement" },
                new() { Id = "vanguard", Icon = "climb", Metal = "s", Name = "Imperial in Teams", Condition = "Reach the Imperial rank in Teams (1600 ELO)", Ladder = "team", Goal = 1600, LockedReason = "placement" },
                new() { Id = "high_command", Icon = "climb", Metal = "g", Name = "Sovereign in Teams", Condition = "Reach the Sovereign rank in Teams (1800 ELO)", Ladder = "team", Goal = 1800, LockedReason = "placement" }
            } },
            new() { Id = "general", Enamel = 6, Items = new()
            {
                new() { Id = "first_blood", Icon = "check", Metal = "b", Name = "First Blood", Condition = "Win your first match", EarnedAt = "2026-11-07T18:00:00Z" },
                new() { Id = "conqueror", Icon = "trophy", Metal = "s", Name = "Conqueror", Condition = "Win 50 matches", Goal = 50, Value = 8 },
                new() { Id = "unstoppable", Icon = "flame", Metal = "s", Name = "Unstoppable", Condition = "Win 5 matches in a row" },
                new() { Id = "giant_slayer", Icon = "climb", Metal = "g", Name = "Giant Slayer", Condition = "Beat someone with 200 more ELO" },
                new() { Id = "promotion", Icon = "promotion", Metal = "s", Name = "Promotion", Condition = "Reach an age of the ranking: one medal per age", Tiers = new() { new() { Tier = 1, Key = "colonial", EarnedAt = "2026-11-16T18:00:00Z" }, new() { Tier = 2, Key = "fortress", EarnedAt = null }, new() { Tier = 3, Key = "industrial", EarnedAt = null }, new() { Tier = 4, Key = "imperial", EarnedAt = null }, new() { Tier = 5, Key = "sovereign", EarnedAt = null } }, TierReached = 1 },
                new() { Id = "diplomat", Icon = "people", Metal = "b", Name = "Diplomat", Condition = "Play against 25 different players", Goal = 25, Value = 5 },
                new() { Id = "champion", Icon = "trophy", Metal = "g", Name = "Champion", Condition = "Win a tournament" }
            } }
        },
    };

    /// <summary>
    /// The catalogue as the server has it since 2026-12-21 (<c>--demo-elo=profile:achievements-more</c>):
    /// design 121's Wars of Liberty sample with the medals added after it, in the server's groups and
    /// order. The layout and the new items are printed from the server's <c>catalog.ts</c>, so the ids,
    /// icons and metals are the ones a player will receive.
    /// </summary>
    public static AchievementsResponse WolExtended()
    {
        var known = Wol().Groups!.SelectMany(g => g.Items).Concat(AddedItems).ToDictionary(i => i.Id);
        var groups = ExtendedLayout.Select(g => new AchievementGroup
        {
            Id = g.Id, Enamel = g.Enamel, Name = g.Name, Items = g.Items.Select(id => known[id]).ToList(),
        }).ToList();
        int total = groups.Sum(g => g.Items.Sum(i => i.Tiers is { Count: > 0 } t ? t.Count : 1));
        int earned = groups.Sum(g => g.Items.Sum(i => i.Tiers is { Count: > 0 } t
            ? t.Count(x => x.EarnedAt != null)
            : i.EarnedAt != null ? 1 : 0));
        var r = Wol();
        r.Total = total;
        r.Earned = earned;
        r.Groups = groups;
        r.Mods = new()
        {
            new() { Mod = "wol", Earned = earned, Total = total },
            new() { Mod = "aoe3-tad", Earned = Tad().Earned ?? 0, Total = Tad().Total },
            new() { Mod = Remake, Earned = 1, Total = Another(Remake, 1).Total },
        };
        return r;
    }

    private const string Remake = "age-of-dynasties-remake";

    /// <summary>Design 169's sample player, on the general list: 24 of 67, and three mods with their own.</summary>
    public static AchievementsResponse General() => Player("wol", "aoe3-tad", Remake);

    /// <summary>The same with seven games: more than the row of chips holds.</summary>
    public static AchievementsResponse ManyGames()
        => Player("wol", "aoe3-tad", "improvement-mod", "hundred-days", Remake, "napoleonic-era", "kings-return");

    /// <summary>A player who has won none, with The Asian Dynasties in the Library.</summary>
    public static AchievementsResponse NoMedals()
    {
        var r = ListOf(ProfileMedalsView.General, held: false);
        r.Mods = new() { CountOf(r), CountOf(ListOf("aoe3-tad", held: false)) };
        return r;
    }

    private static AchievementsResponse Player(params string[] mods)
    {
        var r = ListOf(ProfileMedalsView.General, held: true);
        r.Mods = mods.Select(m => CountOf(ListOf(m, held: true))).Prepend(CountOf(r)).ToList();
        return r;
    }

    private static AchievementModCount CountOf(AchievementsResponse r) => new() { Mod = r.Mod, Earned = r.Earned ?? 0, Total = r.Total };

    /// <summary>The same sample player in another list (designs 157 and 169): what a chip or the menu leads to.</summary>
    /// <param name="opening">The sample the preview opened on, whose counts are the ones shown.</param>
    public static AchievementsResponse Of(AchievementsResponse opening, string mod)
    {
        if (mod.Length == 0 || string.Equals(opening.Mod, mod, StringComparison.OrdinalIgnoreCase)) return opening;
        int held = opening.Mods?.FirstOrDefault(m => string.Equals(m.Mod, mod, StringComparison.OrdinalIgnoreCase))?.Earned ?? 0;
        if (ProfileMedalsView.IsGeneral(opening.Mod))
        {
            var list = ListOf(mod, held: held > 0);
            list.Mods = opening.Mods;
            return list;
        }
        var r = mod switch
        {
            "aoe3-tad" when held > 0 => Tad(),
            "wol" when held > 0 => Wol(),
            _ => Another(mod, held),
        };
        r.Mods = opening.Mods;
        return r;
    }

    /// <summary>A game of the catalogue: the groups every game has, with this many of the first ones won.</summary>
    private static AchievementsResponse Another(string mod, int held)
    {
        var shared = new[] { "first_steps", "streaks_ranking", "competitive_1v1", "competitive_teams", "rivalries", "formats", "community", "feats" };
        var known = Wol().Groups!.SelectMany(g => g.Items).Concat(AddedItems).ToDictionary(i => i.Id);
        int left = held;
        var groups = ExtendedLayout.Where(g => shared.Contains(g.Id)).Select(g => new AchievementGroup
        {
            Id = g.Id, Enamel = g.Enamel, Name = g.Name,
            Items = g.Items.Select(id => known[id]).Where(i => i.Tiers is not { Count: > 0 }).Select(i => new AchievementItem
            {
                Id = i.Id, Icon = i.Icon, Metal = i.Metal, Name = i.Name, Condition = i.Condition, Goal = i.Goal, Ladder = i.Ladder,
                EarnedAt = left-- > 0 ? "2026-12-19T18:00:00Z" : null,
            }).ToList(),
        }).ToList();
        return new AchievementsResponse { Mod = mod, Total = groups.Sum(g => g.Items.Count), Earned = held, Groups = groups };
    }

    // ---------------------------------------------------------------- the lists of design 169

    /// <summary>One list as the server sends it since design 169, with the design's own player in it.</summary>
    /// <param name="held">False for a list where nothing is won yet.</param>
    private static AchievementsResponse ListOf(string list, bool held)
    {
        var known = Wol().Groups!.Concat(Tad().Groups!).SelectMany(g => g.Items).Concat(AddedItems).Concat(ItemsOfAMod)
            .DistinctBy(i => i.Id).ToDictionary(i => i.Id);
        var sample = (list switch { ProfileMedalsView.General => GeneralSample, "wol" => WolSample, "aoe3-tad" => TadSample, _ => OtherSample })
            .Split(' ').Select(x => x.Split('=')).ToDictionary(x => x[0], x => x[1]);
        var groups = LayoutOf(list).Select(g => new AchievementGroup
        {
            Id = g.Id, Enamel = g.Enamel, Name = g.Name,
            Items = g.Items.Select(id => Shown(known[id], held ? sample.GetValueOrDefault(id) : known[id].Goal > 1 ? "0" : null)).ToList(),
        }).ToList();
        int all = groups.Sum(g => g.Items.Sum(i => i.Tiers?.Count ?? 1));
        // Three goals depend on the list the medal is in.
        foreach (var item in groups.SelectMany(g => g.Items))
            item.Goal = item.Id switch { "living_legend" => 50, "polymath" => groups.Count - 1, "mod_complete" => all - 1, _ => item.Goal };
        return new AchievementsResponse
        {
            Mod = list, Total = all, Groups = groups,
            Earned = groups.Sum(g => g.Items.Sum(i => i.Tiers?.Count(t => t.EarnedAt != null) ?? (i.EarnedAt != null ? 1 : 0))),
        };

        // "2026-03-04" is won that day, "85" is how far it is, and five dates are Promotion's ages.
        static AchievementItem Shown(AchievementItem i, string? said)
        {
            static string? Day(string? text) => string.IsNullOrEmpty(text) || !text.Contains('-') ? null : text + "T18:00:00Z";
            var ages = said?.Split('/');
            return new AchievementItem
            {
                Id = i.Id, Icon = i.Icon, Metal = i.Metal, Name = i.Name, Condition = i.Condition, Goal = i.Goal, Ladder = i.Ladder,
                EarnedAt = i.Tiers == null ? Day(said) : null,
                Match = i.Tiers == null && Day(said) != null ? MatchOf(i.Id) : null,
                Value = int.TryParse(said, out int reached) ? reached : null,
                Tiers = i.Tiers?.Select((t, n) => new AchievementTier { Tier = t.Tier, Key = t.Key, EarnedAt = Day(ages?.ElementAtOrDefault(n)) }).ToList(),
            };
        }
    }

    /// <summary>The match a sample medal was won in; none for the ones no single match gives.</summary>
    private static MedalMatch? MatchOf(string id)
    {
        if (MedalRecording.NoteKey(id) == null || id is "graduate" or "team_graduate" or "on_top" or "player_of_the_month" or "organiser" or "patron" or "host") return null;
        string[] rivals = { "Kaiser", "Valkiria", "Lautaro", "Tordo", "Halcón" }, maps = { "Amazonia", "Texas", "Pampas", "Bayou" };
        int n = id.Sum(c => c);
        var match = new MedalMatch { Id = "sample-" + id, Map = maps[n % 4], Against = new() { rivals[n % 5] } };
        if (!id.StartsWith("team_", StringComparison.Ordinal) && id != "brothers_in_arms") return match;
        match.With = new() { rivals[(n + 1) % 5] };
        match.Against.Add(rivals[(n + 2) % 5]);
        return match;
    }

    /// <summary>The groups of a list and the ids in each, as <c>catalogFor</c> of the server has them: what asks
    /// for a civilization, a map or a rule of the room is its mod's, and the rest is general.</summary>
    internal static IReadOnlyList<(string Id, int Enamel, string Name, string[] Items)> LayoutOf(string list)
    {
        var tad = Tad().Groups!.Where(g => g.Id is "expansions" or "rivalries" or "maps" or "room_rules")
            .Select(g => (g.Id, g.Enamel, g.Name, g.Items.Select(i => i.Id).ToArray()));
        if (ProfileMedalsView.IsGeneral(list))
            return ExtendedLayout.Where(g => g.Id is not ("civs_maps" or "historical_wars" or "rivalries" or "room_rules")).Select(g => g.Id switch
            {
                "community" => (g.Id, g.Enamel, g.Name, g.Items.SelectMany(i => i == "cosmopolitan" ? new[] { i, "old_acquaintances" } : new[] { i }).ToArray()),
                "feats" => (g.Id, g.Enamel, g.Name, g.Items.Where(i => i != "virtuoso").ToArray()),
                _ => g,
            }).ToList();
        var own = list switch
        {
            "wol" => ExtendedLayout.Where(g => g.Id is "civs_maps" or "historical_wars" or "rivalries" or "room_rules")
                .Select(g => (g.Id, g.Enamel, g.Name, g.Items.Where(i => i != "old_acquaintances").ToArray())),
            "aoe3-tad" => tad,
            _ => new[] { ("civs_maps", 4, "Civilizations and maps", new[] { "ambassador", "specialist", "cartographer" }) },
        };
        return own.Prepend(("this_mod", 0, "In this mod", new[] { "mod_first", "mod_regular", "mod_banner", "mod_soul" }))
            .Append(("feats", 7, "Feats", new[] { "virtuoso", "mod_complete" })).ToList();
    }

    private static readonly AchievementItem[] ItemsOfAMod =
    {
            new() { Id = "mod_first", Icon = "flag", Metal = "b", Name = "Newcomer", Condition = "Play your first match in this mod" },
            new() { Id = "mod_regular", Icon = "shield", Metal = "b", Name = "House Regular", Condition = "Play 25 matches in this mod", Goal = 25 },
            new() { Id = "mod_banner", Icon = "sword", Metal = "s", Name = "A Banner of Your Own", Condition = "Win 25 matches in this mod", Goal = 25 },
            new() { Id = "mod_soul", Icon = "star", Metal = "g", Name = "Soul of the Mod", Condition = "Play 100 matches in this mod", Goal = 100 },
            new() { Id = "mod_complete", Icon = "crown", Metal = "p", Name = "Complete Collection", Condition = "Earn every other medal of this mod" },
    };

    // The design's own values: the day each was won, or how far it is.
    private const string GeneralSample =
        "baptism_of_fire=2026-03-04 first_blood=2026-03-07 veteran=85 conqueror=46 field_marshal=85 steadfast=2026-06-27 marathon=2 year_of_service=8 " +
        "unstoppable=2026-06-28 invincible=2026-07-20 phoenix=2026-06-09 revenge=2026-03-12 graduate=2026-04-01 " +
        "promotion=2026-04-01/2026-04-01/2026-04-01/2026-10-05/ ranked_debut=2026-03-04 ladder_regular=2026-06-10 duelist=2026-05-12 gladiator=41 " +
        "elite=2026-04-01 contender=2026-10-05 legend=1612 team_debut=2026-10-22 squadmate=2 coalition=1 grand_alliance=1 brothers_in_arms=1 all_rounder=2 " +
        "endless_siege=2026-10-08 ready_for_battle=2026-10-05 skirmisher=4 minuteman=4 diplomat=9 cosmopolitan=9 old_acquaintances=2026-07-25 host=12 " +
        "in_the_bracket=2026-06-07 organiser=2026-10-27 welcome_party=2 patron=1 grandmaster=1612 iron_streak=2026-07-20 centurion=41 legion=1 emperor=46 " +
        "polymath=5 living_legend=24";
    private const string WolSample =
        "mod_first=2026-03-04 mod_regular=2026-05-17 mod_banner=2026-08-02 mod_soul=75 ambassador=5 africa_oceania=0 eastern_empires=0 old_continent=4 " +
        "the_americas=1 citizen_of_the_world=5 specialist=21 cartographer=11 explorer=2026-10-16 war_triple_alliance=2026-09-12 war_crimean=2026-04-03 " +
        "war_franco_prussian=2026-08-30 war_napoleonic=2026-04-27 historian=4 mirror=2026-03-09 triple_threat=2 home_turf=2026-10-10 virtuoso=21 " +
        "mod_complete=10";
    private const string TadSample =
        "mod_first=2026-09-14 mod_regular=9 mod_banner=4 mod_soul=9 mirror=2026-10-19 mod_complete=2";
    private const string OtherSample =
        "mod_first=2026-09-14 mod_regular=1 mod_banner=0 mod_soul=1 mod_complete=1";

    /// <summary>The server's Wars of Liberty groups before design 169, in order, and the medal ids in each.</summary>
    private static readonly (string Id, int Enamel, string Name, string[] Items)[] ExtendedLayout =
    {
            ("first_steps", 0, "First steps", new[] { "baptism_of_fire", "first_blood", "veteran", "conqueror", "field_marshal", "steadfast", "marathon", "year_of_service" }),
            ("streaks_ranking", 1, "Streaks and ranking", new[] { "unstoppable", "invincible", "phoenix", "revenge", "giant_slayer", "graduate", "promotion", "on_top", "perfect_placement", "the_return" }),
            ("competitive_1v1", 2, "Competitive 1v1", new[] { "ranked_debut", "ladder_regular", "duelist", "gladiator", "elite", "contender", "legend" }),
            ("competitive_teams", 3, "Competitive teams", new[] { "team_debut", "team_graduate", "squadmate", "coalition", "grand_alliance", "old_guard", "vanguard", "high_command" }),
            ("civs_maps", 4, "Civilizations and maps", new[] { "ambassador", "africa_oceania", "eastern_empires", "old_continent", "the_americas", "citizen_of_the_world", "specialist", "cartographer", "explorer" }),
            ("historical_wars", 1, "Historical wars", new[] { "war_triple_alliance", "war_pacific", "war_independence", "war_crimean", "war_mexican_american", "war_franco_prussian", "war_anglo_zulu", "war_russo_japanese",
                "war_napoleonic", "war_haitian_revolution", "war_1812", "war_cisplatine", "war_opium", "war_french_intervention", "war_sino_japanese", "war_spanish_american", "historian" }),
            ("rivalries", 0, "Rivalries", new[] { "mirror", "old_acquaintances", "triple_threat", "home_turf" }),
            ("formats", 5, "Formats", new[] { "brothers_in_arms", "all_rounder", "lightning_war", "endless_siege", "ready_for_battle", "skirmisher", "minuteman" }),
            ("room_rules", 5, "Room rules", new[] { "non_aggression_pact", "long_treaty", "no_blockade", "king_of_the_hill" }),
            ("community", 6, "Community", new[] { "diplomat", "cosmopolitan", "host", "in_the_bracket", "finalist", "champion", "organiser", "welcome_party", "big_stage", "flawless", "patron", "player_of_the_month" }),
            ("feats", 7, "Feats", new[] { "grandmaster", "number_one", "iron_streak", "centurion", "legion", "emperor", "virtuoso", "triple_crown", "back_to_back", "polymath", "living_legend" }),
    };

    /// <summary>The medals design 121 does not draw, with sample progress.</summary>
    private static readonly AchievementItem[] AddedItems =
    {
            new() { Id = "field_marshal", Icon = "star", Metal = "g", Name = "Field Marshal", Condition = "Play 500 matches", Goal = 500, Value = 26 },
            new() { Id = "steadfast", Icon = "clock", Metal = "s", Name = "Steadfast", Condition = "Play on 30 different days", Goal = 30, Value = 19 },
            new() { Id = "invincible", Icon = "flame", Metal = "g", Name = "Invincible", Condition = "Win 10 matches in a row", Goal = 10, Value = 6 },
            new() { Id = "revenge", Icon = "sword", Metal = "b", Name = "Revenge", Condition = "Win a 1v1 against the player who beat you the last time you met", EarnedAt = "2026-09-14T18:00:00Z" },
            new() { Id = "africa_oceania", Icon = "compass", Metal = "b", Name = "Africa and Oceania", Condition = "Win with each civilization of Africa and Oceania", Goal = 5, Value = 2 },
            new() { Id = "eastern_empires", Icon = "star", Metal = "s", Name = "Eastern Empires", Condition = "Win with each civilization of Asia", Goal = 8, Value = 1 },
            new() { Id = "old_continent", Icon = "crown", Metal = "s", Name = "Old Continent", Condition = "Win with each civilization of Europe", Goal = 17, Value = 3 },
            new() { Id = "the_americas", Icon = "flag", Metal = "s", Name = "The Americas", Condition = "Win with each civilization of the Americas", Goal = 18, Value = 1 },
            new() { Id = "war_triple_alliance", Icon = "people", Metal = "b", Name = "Triple Alliance", Condition = "Win Paraguayans vs Argentines, Brazilians or Uruguayans, either side", EarnedAt = "2026-07-04T18:00:00Z" },
            new() { Id = "war_pacific", Icon = "compass", Metal = "b", Name = "War of the Pacific", Condition = "Win Chileans vs Peruvians or Bolivians, either side" },
            new() { Id = "war_independence", Icon = "flag", Metal = "b", Name = "Independence", Condition = "Win a former Spanish colony vs Spain, either side" },
            new() { Id = "war_crimean", Icon = "shield", Metal = "b", Name = "Crimean War", Condition = "Win Russians vs Ottomans, British or French, either side" },
            new() { Id = "war_mexican_american", Icon = "target", Metal = "s", Name = "Mexican-American War", Condition = "Win Mexicans vs the United States, either side" },
            new() { Id = "war_franco_prussian", Icon = "crown", Metal = "s", Name = "Franco-Prussian War", Condition = "Win French vs Germans, either side", EarnedAt = "2026-08-02T18:00:00Z" },
            new() { Id = "war_anglo_zulu", Icon = "sword", Metal = "s", Name = "Anglo-Zulu War", Condition = "Win British vs Zulu, either side" },
            new() { Id = "war_russo_japanese", Icon = "star", Metal = "s", Name = "Russo-Japanese War", Condition = "Win Russians vs Japanese, either side" },
            new() { Id = "all_rounder", Icon = "star", Metal = "s", Name = "All-Rounder", Condition = "Win a 1v1, a 2v2 and a 3v3", Goal = 3, Value = 2 },
            new() { Id = "ready_for_battle", Icon = "bolt", Metal = "b", Name = "Ready for Battle", Condition = "Win a quick match", EarnedAt = "2026-11-12T18:00:00Z" },
            new() { Id = "skirmisher", Icon = "bolt", Metal = "s", Name = "Skirmisher", Condition = "Win 10 quick matches", Goal = 10, Value = 3 },
            new() { Id = "minuteman", Icon = "target", Metal = "g", Name = "Minuteman", Condition = "Win 50 quick matches", Goal = 50, Value = 3 },
            new() { Id = "cosmopolitan", Icon = "globe", Metal = "g", Name = "Cosmopolitan", Condition = "Play against 100 different players", Goal = 100, Value = 12 },
            new() { Id = "in_the_bracket", Icon = "bracket", Metal = "b", Name = "In the Bracket", Condition = "Play a tournament match", EarnedAt = "2026-10-20T18:00:00Z" },
            new() { Id = "finalist", Icon = "trophy", Metal = "s", Name = "Finalist", Condition = "Play the final of a tournament" },
            new() { Id = "grandmaster", Icon = "climb", Metal = "p", Name = "Grandmaster", Condition = "Reach 1900 ELO in 1v1", Ladder = "default", Goal = 1900, Value = 1612 },
            new() { Id = "number_one", Icon = "crown", Metal = "p", Name = "Number One", Condition = "Be first on a ranking of 10 or more" },
            new() { Id = "iron_streak", Icon = "flame", Metal = "p", Name = "Iron Streak", Condition = "Win 10 competitive 1v1 matches in a row", Goal = 10, Value = 10, EarnedAt = "2026-11-20T18:00:00Z" },
            new() { Id = "centurion", Icon = "sword", Metal = "p", Name = "Centurion", Condition = "Win 100 competitive 1v1 matches", Goal = 100, Value = 15 },
            new() { Id = "legion", Icon = "people", Metal = "p", Name = "Legion", Condition = "Win 100 competitive team matches", Goal = 100, Value = 1 },
            new() { Id = "emperor", Icon = "shield", Metal = "p", Name = "Emperor", Condition = "Win 250 matches", Goal = 250, Value = 15 },
            new() { Id = "virtuoso", Icon = "flag", Metal = "p", Name = "Virtuoso", Condition = "Win 100 matches with the same civilization", Goal = 100, Value = 9 },
            new() { Id = "triple_crown", Icon = "trophy", Metal = "p", Name = "Triple Crown", Condition = "Win 3 tournaments", Goal = 3, Value = 0 },
            new() { Id = "living_legend", Icon = "star", Metal = "p", Name = "Living Legend", Condition = "Earn three in four of this game's medals", Goal = 75, Value = 26 },

            // Added on 2026-12-21 («Logros nuevos», docs/design/design_medallas).
            new() { Id = "war_napoleonic", Icon = "sword", Metal = "s", Name = "Napoleonic Wars", Condition = "Win French vs British or Spanish, either side", EarnedAt = "2026-12-05T18:00:00Z" },
            new() { Id = "war_haitian_revolution", Icon = "flame", Metal = "b", Name = "Haitian Revolution", Condition = "Win Haitians vs French, either side", EarnedAt = "2026-12-02T18:00:00Z" },
            new() { Id = "war_1812", Icon = "flag", Metal = "b", Name = "War of 1812", Condition = "Win United States vs British or Canadians, either side" },
            new() { Id = "war_cisplatine", Icon = "compass", Metal = "b", Name = "Cisplatine War", Condition = "Win Argentines vs Brazilians, either side" },
            new() { Id = "war_opium", Icon = "target", Metal = "s", Name = "Opium Wars", Condition = "Win British or French vs Chinese, either side" },
            new() { Id = "war_french_intervention", Icon = "shield", Metal = "b", Name = "French Intervention", Condition = "Win French vs Mexicans, either side" },
            new() { Id = "war_sino_japanese", Icon = "star", Metal = "s", Name = "Sino-Japanese War", Condition = "Win Chinese vs Japanese, either side" },
            new() { Id = "war_spanish_american", Icon = "crown", Metal = "s", Name = "Spanish-American War", Condition = "Win Spanish vs the United States, either side" },
            new() { Id = "historian", Icon = "cap", Metal = "g", Name = "Historian", Condition = "Win every historical war", Goal = 16, Value = 4 },
            new() { Id = "non_aggression_pact", Icon = "check", Metal = "b", Name = "Non-Aggression Pact", Condition = "Win a match with treaty rules", EarnedAt = "2026-11-28T18:00:00Z" },
            new() { Id = "long_treaty", Icon = "clock", Metal = "s", Name = "Long Treaty", Condition = "Win a 40-minute treaty match" },
            new() { Id = "no_blockade", Icon = "shield", Metal = "s", Name = "No Blockade", Condition = "Win a treaty match with no blockade" },
            new() { Id = "king_of_the_hill", Icon = "crown", Metal = "s", Name = "King of the Hill", Condition = "Win a match with that rule" },
            new() { Id = "mirror", Icon = "people", Metal = "b", Name = "Mirror", Condition = "Win with the same civilization as your rival", EarnedAt = "2026-10-11T18:00:00Z" },
            new() { Id = "old_acquaintances", Icon = "people", Metal = "b", Name = "Old Acquaintances", Condition = "Play 10 matches against the same player", Goal = 10, Value = 7 },
            new() { Id = "triple_threat", Icon = "star", Metal = "s", Name = "Triple Threat", Condition = "Win 10 matches with each of three civilizations", Goal = 3, Value = 0 },
            new() { Id = "home_turf", Icon = "flag", Metal = "s", Name = "Home Turf", Condition = "Win 10 matches on the same map", Goal = 10, Value = 4 },
            new() { Id = "marathon", Icon = "bolt", Metal = "b", Name = "Marathon", Condition = "Play 5 matches in one day", EarnedAt = "2026-09-20T18:00:00Z" },
            new() { Id = "year_of_service", Icon = "clock", Metal = "g", Name = "Year of Service", Condition = "Play in 12 different months", Goal = 12, Value = 9 },
            new() { Id = "perfect_placement", Icon = "check", Metal = "g", Name = "Perfect Placement", Condition = "Win every one of your placement matches" },
            new() { Id = "the_return", Icon = "phoenix", Metal = "b", Name = "The Return", Condition = "Win a competitive match after 30 days without playing" },
            new() { Id = "explorer", Icon = "compass", Metal = "s", Name = "Explorer", Condition = "Win on 10 different maps", Goal = 10, Value = 8 },
            new() { Id = "welcome_party", Icon = "people", Metal = "s", Name = "Welcome Party", Condition = "Play competitive matches against 5 players who are in placement", Goal = 5, Value = 2 },
            new() { Id = "big_stage", Icon = "bracket", Metal = "b", Name = "Big Stage", Condition = "Play in a tournament of 16 players or more" },
            new() { Id = "flawless", Icon = "trophy", Metal = "g", Name = "Flawless", Condition = "Win a tournament by playing and winning every round" },
            new() { Id = "patron", Icon = "host", Metal = "g", Name = "Patron", Condition = "Organise 3 tournaments that reach the end", Goal = 3, Value = 1 },
            new() { Id = "player_of_the_month", Icon = "crown", Metal = "g", Name = "Player of the Month", Condition = "Appear in the highlights of a month" },
            new() { Id = "back_to_back", Icon = "trophy", Metal = "p", Name = "Back to Back", Condition = "Win two tournaments in a row" },
            new() { Id = "polymath", Icon = "globe", Metal = "p", Name = "Polymath", Condition = "Hold a medal in every group", Goal = 10, Value = 8 },
    };
}
