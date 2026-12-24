---
description: ELO v3 (Glicko), placement privacy, .age3Yrec replay parsing, match reporting/confirmation/abandonment, S3 replay upload/download, rank badges, profiles, statistics, highlights, and achievements/logros rules.
paths:
  - WarsOfLibertyLauncher/Services/Multiplayer/Replay*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/Match*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/Elo*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/Rank*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/Achievement*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/Rating*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/AntiFarm*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/Streak*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/WinOdds*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/Stats*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/Highlight*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/Profile*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/CivStats*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/DeckStats*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/CivBoardView.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/CivMatrixView.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/MatchupListView.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/TypicalDeckView.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/LocalMatchView.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/RecordingIndicator.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/CivNameResolver.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/DeckCardNames.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/ResultWhyView.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/VersusView.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/PlacementView.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/RefundView.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/StakeView.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Elo*.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Ranking*.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Highlights.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.OtherProfile.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Profile*.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.PlacementPrivacy.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Replay*.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Stats*.cs
  - WarsOfLibertyLauncher/Controls/Stats*.cs
  - WarsOfLibertyLauncher/Controls/MatrixCell.cs
  - WarsOfLibertyLauncher/Localization/Strings.Statistics.cs
  - WarsOfLibertyLauncher/Localization/Strings.Profile.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/OwnDeckView.cs
  - WarsOfLibertyLauncher/Controls/RatingCurveChart.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.BadgeMode.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Refunds.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Stake.cs
  - WarsOfLibertyLauncher/Controls/RankBadge*.cs
  - WarsOfLibertyLauncher/Controls/RankGuide*.cs
  - WarsOfLibertyLauncher/Controls/MatchResultCard.cs
  - WarsOfLibertyLauncher/Controls/AchievementUnlockOverlay.cs
  - WarsOfLibertyLauncher/Controls/AchievementPictures.cs
  - WarsOfLibertyLauncher/Controls/Medal.cs
  - WarsOfLibertyLauncher/ProfileWindow.*
  - WarsOfLibertyLauncher/MainWindow.Achievements.cs
---

# ELO v3, Replays, Badges, Statistics & Achievements Rules

## ELO v3 (Glicko)

- **Two continuous ladders, NO seasons:** `player_ratings (user_id, mode)` for `default` (1v1) and `team` (2v2 + 3v3 shared). Every mod — including stock `aoe3-tad` — shares the ladder (`RANKED_MOD_IDS=*`).
- **Competitive opt-in per room (`lobbies.competitive`):** Set once at creation, immutable. Casual rooms store history and score nothing.
- **Placement (`PLACEMENT_REQUIRED` = 10 in 1v1, 5 in Teams):**
  - Placing players carry `ladder_rank = 0` (Discovery, or Nomad with no rated match yet), sit in separate wire arrays (`leaderboard_placement` / `leaderboard_team_placement` for old-launcher compatibility), and **their numeric rating/RD/odds are shown ONLY to themselves** (`docs/DISENO-ELO-POSICIONAMIENTO.md`). Everyone else sees `"In placement 3/10"` / `"3/10"`.
- **Active table only (2026-11-18):** Ordered by `rating DESC` (no `rating - 2*rd`). Placed players with no rated match in `LADDER_INACTIVE_DAYS` (60 days, 1v1 and teams; the "inactive" label uses the same number) drop off the public table while keeping their rating and return on their next rated match.
- **Points at stake & win odds (design 116):** Win probability and real win/loss deltas (anti-farm included) are **computed by the server** (`room_odds` / `room_stake`) — the launcher only formats (`WinOddsView`, `CurrentStakeView`). **No server odds -> no card** (`EloPreviewTests.WithoutTheServersOddsThereIsNoCard`). Shown as a header card beside Invite in competitive 1v1 rooms.
- **Anti-farm & new accounts:** Server-computed (`elo_factor`, `farm_streak`: 100% wins 1–2, then 90%..20%, resets when opponent wins). Short matches (`< 600 s`) by `< 7`-day accounts sharing opponent IP HMAC stay `new_account_short` (unrated).
- **Abandonment (1v1 ONLY, after 5 min):** `RoomFormats.AbandonmentApplies` is 1v1 only (never team matches).
- **Result card & explanation (`MatchResultCard`, `ResultWhyView`):** Explains why points moved from server's `match_participants.win_expected` (owner only); unrated matches name the real `LocalReadFailure` reason instead of generic "tick Record Game". Rebuilt in place when late confirmation upgrades an unrated match.
- **Refunds (55n):** Ban `--refund` returns lost points via `refunds[]` in owner's `/matches/elo` (never names banned user) + bell notification (`NotificationKind.RatingRefund`).
- **Strings & previews:** Strings in `Localization/Strings.Rating.cs` and `Strings.Placement.cs`; preview via `--demo-elo=<scene>`.

## `.age3Yrec` replay parsing, reporting & S3 upload

- **Local player slot comes from AoE3 profile NAME, never from the outcome trailer:** In multiplayer, the trailer's second field is the *loser*, so reading local slot from it broke scoring whenever the host won (`ReplayParserTests.EachPlayerScoresTheOppositeFromTheSameBytes`, `AcceptsTheRecordingOfWhoeverWon_NotOnlyTheLosers`). See `docs/REPLAY-DATA.md` (field inventory) and `docs/reference/forensic-notes-multiplayer.md` (binary `.age3Yrec` container/command-stream spec).
- **Team matches:** Read sides from map-setup string and losers from resign records; competitive team matches require confirming readings from both sides (or matching room teams locked at start: `set_team`/`move_player`, `StartGate` blocks start if teams unbalanced/unassigned).
- **Recording names are NOT identities:** AoE3 renumbers `Record Game 1..N` every match. `FindMatchReplay` uses time-window ordering (`gamehosttime`, ceiling `preferBeforeUtc`) + participant/size verification (`LooksLikeThisMatch`).
- **Host-only reporting & late confirmation:**
  - Host calls `AnalyseMatchReplayAsync` BEFORE `TryReportMatchAsync` (casual never waits; competitive uses split retry ladder `ReplayRetryLadder`).
  - `TryEarlyReplayReadAsync` attempts reading without waiting for AoE3 to close (may only improve state).
  - Guests send `POST /matches/confirm` (carrying civs + `home_city` too!); server `canUpgradeFromConfirmation` can upgrade a previously unrated match and broadcasts `matches_changed` so every open launcher refreshes (`MultiplayerTab.Freshness.cs`).
- **In-match RECORDING indicator (`RecordingIndicator.Classify`):** Says `"requested"`, never `"active"` (launcher cannot verify the in-game checkbox).
- **Competitive S3 replay upload & download (`ReplayUploadService`, `ReplayUploadQueue`):**
  - Competitive rooms only, opt-out in Settings -> Games.
  - Server signs short-lived S3 PUT/GET URLs (Oracle Object Storage); bytes go straight to S3 — **PUT carries NO `Authorization` header and exact signed content length** (`ReplayStoragePutTests`).
  - Failed uploads keep a local copy (surviving AoE3's renumbering) and retry with backoff up to 7 days / 30 entries; turning sharing off clears the queue (`ReplayUploadQueueRuleTests`, `ReplayUploadQueueDiskTests`).
  - Ranking -> Matches view (designs 63, 64b): tile rows, infinite scroll paging, period/kind/sort/winner filters (`MatchBrowseQueryTests`), download button only when `has_replay == true`.

## Rank badges, Ranking, Profiles, Statistics & Achievements

- **Rank badges (`RankAges`, `RankBadge`, `RankBadgeChoice`):**
  - Age comes from the RATING, rounded as shown: Sovereign 1800, Imperial 1600, Industrial 1400, Fortress 1200, Colonial below — identical literal table in launcher and server `src/elo/ages.ts` (`RankAgeTests.THE_ONE_THAT_MATTERS_TheAgeCutsMatchTheServers`). The number in the shield is `ladder_rank`; `null` = draw NO badge; `0` = Discovery, or Nomad when the server says he has 0 rated matches on that ladder (an unknown count stays Discovery).
  - A placed player whose rating is withheld wears no badge: the age would give their range away.
  - `RankBadgeChoice` picks 1v1 vs Team badge (two shields): room mode overrides player choice; casual defers; Highest compares age with 1v1 tie-break (`RankBadgeChoiceTests`).
  - **One picture per age** (`docs/design_insignias_imagenes`, `RankBadgeArt`, `RankBadgeImages`): the badge's box is the SHIELD's (width × 7/6) and the crown, laurel and rays are painted past it, so nothing that contains a badge may clip. A fixed slot is as wide as the TEAM badge (`RankBadge.FootprintWidth`), text beside a badge keeps `RankBadgeArt.GapToText`, and stacked rows are as tall as a Sovereign (`RoomBadgesTests`; look at every rank with `--demo-rooms=teams`). The shield carries its age's mark (I-V, a star for Sovereign: `RankGuideCard.NumeralOf`), never the place, which is written beside it where it matters and is always in the hover text (`RankBadge.BuildFor`). The numeral stays live text, never under 7 px; sparks and glints only from 34 px.
  - **Performance:** List badges (players panel, rooms, roster, chat) are built STILL, with the Ranking table's glow, and their row lights one while the pointer is on it (`BuildListBadge`, `LightBadgeOnHover`); only own badge and top 3 places animate; clocks stop via `Controller.Stop()`, since detaching leaves them ticking (`ui-layout.md`); `AvatarBrush` decodes each Discord avatar ONCE at display size (`ScreenAndAvatarTests`).
- **Ranking page (designs 93, 107, 118, 119):**
  - Podium for top 3 + "Your position" card + "Progress to next badge" (`BadgeProgressView`, from the cuts; the server sends no `next_badge`).
  - **Ranking -> Highlights** (`RankingMode.Highlights`, designs 118/119): 4-column/2-column `BentoPanel` mosaic with each player's rank badge (`MinMonthMatches = 10` on Rooms strip).
- **Profiles (`ProfileWindow`, `MultiplayerTab.Profile*.cs`, `MultiplayerTab.OtherProfile.cs`, design 140):** a header with the cover, the badge and the way to the next one, over tabs: Summary, History, Civilizations, Decks (own only) and Achievements.
  - Own profile opens in its own window; clicking almost any player opens their profile (`ProfileCache`, 12 players, 60 s TTL) with head-to-head record (`VersusView`).
  - Respects `"Show my ELO"` privacy (`RatingDisplay.IsPrivateRating` -> `"Hidden"`).
  - **What it says is decided by pure files:** `ProfileHeroView` (rank, place, next badge), `ProfileCoverView`, `ProfileHistoryView` (chips, picks, days and months), `ProfileCivsView`, `ProfileMedalsView`, `ProfileStreakView`, `ProfileCurveView`; every size and step is in `ProfileLayout`.
  - **The page is rebuilt whole on every datum; the header is not** (`HeroKey`): put everything the header shows in its key, or it goes stale, and nothing else, or its animation starts again.
  - **Off the table for not playing the server sends NO place** and `off_table: "inactive"`. The ELO still names the rank (`ProfileModeView.AgeOf`); with neither a place nor that reason there is no badge.
  - **The cover** (`POST /me/profile-cover`, server migration 0039) is the painting of a war the player won. The server says which (`profile_cover_shown`) and leaves it out when the rating is private, because it names a medal: never guess it then (`ProfileViewsTests.THE_ONE_THAT_MATTERS_AWithheldCoverIsNotGuessed`). With an older server it is the last war won, and "Customize" has only the badge.
  - A list of matches that failed says so with "Try again" (`AskHistoryAgain`), which also skips the wait of `ProfileCache`.
  - The community's cards wait for their names (`CommunityCardsNamed`); only one the mod does not name shows its code.
- **Statistics (`MultiplayerTab.Stats*.cs`, design 144):** the month over the mod's picture, the balance, who beats whom, maps and cards; any flag opens that civilization's card in the same place.
  - **What may be said is decided by pure files, never by the drawing:** `CivBoardView` (one row per civilization by the name a player READS, versions added up; a lane only from `MinDecidedToJudge = 10` decided and when a 90 % Wilson interval leaves one in two out), `CivMatrixView` (a pair read from either side; at most 10, 12 or 14 civilizations), `TypicalDeckView`, `StatsMonthView`, `StatsWords` (every sentence), `StatsPageLayout` (steps, so dragging the window rebuilds nothing between them).
  - `rating_mode IS NULL` is 1v1 ONLY (never fold into teams); `b.team <> a.team` applies to team mode only; the share of a card is of that civilization's own decks, never of the mod-wide `Contributors` (`DeckStatsView`).
  - **A part that failed says so on its card, with a retry** (`StatsPartFailed`); it never reads as "no data yet". Every request carries the scope it was asked at, and an answer for another mod or ladder is dropped (`StatsAnswerIsFor`).
  - **Names and flags land after the figures** (`StatsNamesPending`): until then flags are blank tiles and the deck card is a skeleton, never letters or "nobody".
  - The "Matches to watch" card needs a server that names `civ` in `filters` (`MatchBrowseQuery.ServerFiltersByCiv`); otherwise there is no card.
  - Only the launcher's own mods put their picture behind the head (`ModRegistry.IsBuiltIn`). The accent is overridden in `StatsView.Resources` alone.
  - **Civ resolution (`CivNameResolver.ResolvePlayableCivs`):** Server sends *display* names — match display name first, then internal name, never against native allies: WoL has a playable "Mapuche" and a native ally of the same name, and the ally drew the wrong flag (`PlayableCivTests`).
  - `DeckCardNames` extends its cached `Vocabulary` incrementally as screens request flags/cards/civs.
- **Achievements / Logros (design 121, `docs/design_logros`; the medals themselves, `docs/design_medallas`):**
  - **The shape says the metal** (`Controls/Medal.cs`): bronze plain, silver laurel, gold cross, platinum star and crown. The laurel is a picture (`Assets/Achievements/Laurels`, `Medal.LaurelOf`): grey until won, then its age's or silver. Everything that does not change is one shared bitmap; pictogram, progress and years stay live, so no text is part of a picture.
  - **A war's painting is `AchievementArt`, by id;** an id not listed there is drawn with its pictogram. Every painting must be in the public domain, with its credit in `AchvArt_<id>` and its source in `docs/design_medallas/README.md`.
  - Wars of Liberty has 97 achievements / 101 medals. `AchievementsDemoData.WolExtended()` copies the ids and the order of the server's `catalog.ts`, and every id needs `Achv_`/`AchvCond_` strings in both languages.
  - Server-authoritative (`player_achievements`, `achievement_unlocked` WS frame); launcher only renders.
  - Display rule is ONE pure function (`AchievementCelebration.Decide`): centered card (`121b`) only when viewing window, idle (no room/search/match), and 1 medal; small notice (`121d`) otherwise; nothing during match.
  - A medal is said once per player and PC, bell AND celebration: `AchievementCelebration.OnlyUnsaid` filters by `NotifiedAchievementKeys` (`user|mod|id|tier`), because the server repeats it as "unseen" until it is marked seen (`AchievementsTests`).
  - Card's looping clocks (rays/sparks) stop via controller (`AchievementUnlockOverlay.LiveClocks`), 30 fps cap, disabled under Reduced Effects.
  - Rating tiles with withheld/placing rating show `"Locked"` (never `"0 / 1600"`). Platinum metal (`feats` group, 9 feats per game) sits above gold. The medals for reaching a rank (`RankMedals`: Industrial 1400, Imperial 1600, Sovereign 1800, in 1v1 and Teams) ARE the badge (`Medal.BuildRank`: its picture with the rank's roman number, two shields in Teams, grey when not won, no coin, no ribbon, no progress ring) and have its name and ELO: move a rank cut and they move with it, in the server's `catalog.ts` too. Their ids (`elite`, `contender`...) are stored and never change. "Grandmaster" (1900 in 1v1) is a feat above the last rank. Previews: `--demo-elo=profile:achievements*`, `--demo-elo=guide*` (badges), `--preview-dialog=achievement:*`.
