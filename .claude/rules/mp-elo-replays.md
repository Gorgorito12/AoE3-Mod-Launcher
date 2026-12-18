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
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.StatsPage.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.BadgeMode.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Refunds.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Stake.cs
  - WarsOfLibertyLauncher/Controls/RankBadge*.cs
  - WarsOfLibertyLauncher/Controls/RankGuide*.cs
  - WarsOfLibertyLauncher/Controls/MatchResultCard.cs
  - WarsOfLibertyLauncher/Controls/AchievementUnlockOverlay.cs
  - WarsOfLibertyLauncher/ProfileWindow.*
  - WarsOfLibertyLauncher/MainWindow.Achievements.cs
---

# ELO v3, Replays, Badges, Statistics & Achievements Rules

## ELO v3 (Glicko) — supersedes all older rating/season rules

- **Two continuous ladders, NO seasons:** `player_ratings (user_id, mode)` for `default` (1v1) and `team` (2v2 + 3v3 shared). Seasons were removed completely (both server and client). Every mod — including stock `aoe3-tad` — shares the ladder (`RANKED_MOD_IDS=*`).
- **Competitive opt-in per room (`lobbies.competitive`):** Set once at creation, immutable. Casual rooms store history and score nothing.
- **Placement (`PLACEMENT_REQUIRED` = 10 in 1v1, 5 in Teams):**
  - Placing players carry `ladder_rank = 0` (Discovery), sit in separate wire arrays (`leaderboard_placement` / `leaderboard_team_placement` for old-launcher compatibility), and **their numeric rating/RD/odds are shown ONLY to themselves** (`docs/DISENO-ELO-POSICIONAMIENTO.md`). Everyone else sees `"In placement 3/10"` / `"3/10"`.
- **Active table only (2026-11-18):** Ordered by `rating DESC` (no `rating - 2*rd`). Placed players with no rated match in `LADDER_INACTIVE_DAYS` (30 days) drop off the public table while keeping their rating and return on their next rated match.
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
  - Age comes from server's `ladder_rank` + `ladder_size` (cumulative share cuts 10 / 25 / 45 / 70 % — identical literal table in launcher and server `src/elo/ages.ts`). `0` = Discovery; `null` = draw NO badge.
  - `RankBadgeChoice` picks 1v1 vs Team badge (two shields): room mode overrides player choice; casual defers; Highest compares age with 1v1 tie-break (`RankBadgeChoiceTests`).
  - **Performance:** List badges (players panel, rooms, roster) are built STILL; only own badge and top 3 places animate; clocks stop via `Controller.Stop()`, since detaching leaves them ticking (`ui-layout.md`); `AvatarBrush` decodes each Discord avatar ONCE at display size (`ScreenAndAvatarTests`).
- **Ranking page (designs 93, 107, 118, 119):**
  - Podium for top 3 + "Your position" card + "Progress to next badge" (`next_badge`).
  - **Ranking -> Highlights** (`RankingMode.Highlights`, designs 118/119): 4-column/2-column `BentoPanel` mosaic with each player's rank badge (`MinMonthMatches = 10` on Rooms strip).
- **Profiles (`ProfileWindow`, `MultiplayerTab.OtherProfile.cs`):**
  - Own profile opens in its own window; clicking almost any player opens their profile (`ProfileCache`, 12 players, 60 s TTL) with head-to-head record (`VersusView`).
  - Respects `"Show my ELO"` privacy (`RatingDisplay.IsPrivateRating` -> `"Hidden"`). History is the bottom section of Profile (not a separate subtab).
- **Statistics (`MultiplayerTab`, design 109):**
  - Community-only single-column layout (`StatsLeftColumn`, `BalanceColumns`), zero holes.
  - Matchups show 8 rows (`MatchupListView`); `rating_mode IS NULL` is 1v1 ONLY (never fold into teams); `b.team <> a.team` applies to team mode only; `/stats/decks` denominator uses per-civ deck count, never mod-wide `Contributors`.
  - **Civ resolution (`CivNameResolver.ResolvePlayableCivs`):** Server sends *display* names — match display name first, then internal name, never against native allies: WoL has a playable "Mapuche" and a native ally of the same name, and the ally drew the wrong flag (`PlayableCivTests`).
  - `DeckCardNames` extends its cached `Vocabulary` incrementally as screens request flags/cards/civs.
- **Achievements / Logros (design 121, `docs/design_logros`, 2026-11-22):**
  - Server-authoritative (`player_achievements`, `achievement_unlocked` WS frame); launcher only renders.
  - Display rule is ONE pure function (`AchievementCelebration.Decide`): centered card (`121b`) only when viewing window, idle (no room/search/match), and 1 medal; small notice (`121d`) otherwise; nothing during match.
  - A medal is said once per player and PC, bell AND celebration: `AchievementCelebration.OnlyUnsaid` filters by `NotifiedAchievementKeys` (`user|mod|id|tier`), because the server repeats it as "unseen" until it is marked seen (`AchievementsTests`).
  - Card's looping clocks (rays/sparks) stop via controller (`AchievementUnlockOverlay.LiveClocks`), 30 fps cap, disabled under Reduced Effects.
  - Rating tiles with withheld/placing rating show `"Locked"` (never `"0 / 1600"`). Platinum metal (`feats` group, 9 feats per game) sits above gold. Previews: `--demo-elo=profile:achievements*`, `--preview-dialog=achievement:*`.
