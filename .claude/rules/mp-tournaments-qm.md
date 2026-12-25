---
description: Tournaments (brackets, teams, permissions, demo/simulator) and Quick Match (hybrid server queue, Rival Found, and phase 0 fallback) rules.
paths:
  - WarsOfLibertyLauncher/CreateTournamentDialog.*
  - WarsOfLibertyLauncher/TournamentWhenDialog.cs
  - WarsOfLibertyLauncher/Controls/TournamentFields.cs
  - WarsOfLibertyLauncher/EnrollDialog.*
  - WarsOfLibertyLauncher/JoinTournamentCodeDialog.*
  - WarsOfLibertyLauncher/MyTeamsWindow.*
  - WarsOfLibertyLauncher/PlayerPickerDialog.*
  - WarsOfLibertyLauncher/Controls/MatchFoundDialog.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Tournament*
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Teams.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Quick*.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Matchmaking.cs
  - WarsOfLibertyLauncher/MainWindow.QuickMatch.cs
  - WarsOfLibertyLauncher/MainWindow.TournamentBackdrop.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/Tournament*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/ITournamentApi.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/Bracket*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/Enroll*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/QuickMatch*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/QueueSearcher*.cs
---

# Tournaments & Quick Match Rules

## Tournaments (designs 80, 81, 82, 85, 106, 108, 154, 155)

- **Ownership & permissions:** `tournaments.owner_user_id` is immutable; owners/managers control registration, seeding, walkovers/DQs, and private codes (`TournamentPermissions`). Undoing a played match (`tournament:void`) is CLI-only and separate from `match:void`.
- **Entrants & frozen rosters:** A bracket slot holds an **entrant** (1 player in 1v1, full team in 2v2/3v3) whose roster is frozen at registration (`tournament_entrant_members`). Teams are soft-deleted (past brackets still render names); team invitations persist in a DB table (not transient WS frames).
- **Single entry window (`EnrollDialog`, design 82):** `OpenEnrollAsync` + `EnrollView.ModeOf` handles entering (solo, registered team, ad-hoc) AND viewing/withdrawing an existing entry.
- **Two-step creation (design 81):** `TournamentCreate_Click` creates the tournament then calls `OpenTournamentRegistrationAsync` if "Open registration" is checked; handle failure of step 2 gracefully.
- **Bracket & room invariants:**
  - Binding is server-side `lobbies.tournament_match_id` (client never supplies it in `POST /matches`). Server composes the room title (up to 160 chars, never truncating entrant names).
  - Tournament rooms seat each player on their entrant's side with `teams_locked` (`LobbyRoom` refuses `set_team`/`move_player`), skip Discord announcements (`announce: false`), and are protected from `closePreviousRooms` only while `pending`.
  - Seeding/starting refuse if any entrant's roster is incomplete (`tournament_roster_incomplete`). Capacity is claimed atomically (`claimSeat`), never read-then-written.
  - Report advancement goes through ONE pure server decision (`decideReport`: advance/wait/never/ignore) and idempotent `claimMatchResult`.
  - **Bracket display (`BracketLayout`):** Show `1` / `0` ONLY when a game actually played; walkovers/DQs show `W.O.` / `Descal.`, never fake scores (`THE_ONE_THAT_MATTERS_NobodyPlayedSoNobodyGetsAFigure`). Cap `TournamentDetailPanel` at viewport width (`ScrollViewer.ViewportWidth`).
  - **Tournament performance (`TournamentPerformanceView`):** Shown after an entrant's run ends (eliminated, DQ, withdrawn, or finished).
  - **Tournaments page (design 80):** Collapsible 72 px rail (`PLAYING` / `ORGANISING` / `OTHER`), zoom/pan bracket (`BracketZoom`: 25–300 %, plain wheel zooms at the pointer, Shift+wheel scrolls sideways, the percentage can be typed), private tournament code join, organiser match watch/award (`MatchWatchWindow`).
  - **What each window holds (design 155a-155f) is `TournamentPageLayout` and `TournamentToolRow`, pure:** the bracket has ONE row of tools; the round chips give way to a menu, the search to its icon, the legend to "?". The title and the list follow the WINDOW, what fits beside what follows the DETAIL in the page's own units (a small window is scaled). Real widths are measured, and never before a part is loaded (`ToolWidth`): text measured by hand first kept a wrong width and lost its right edge.
  - **Badges:** on the edge of the photo everywhere (`EntrantFace`, `MemberBadge`, `RankedFace`), the double shield for teams, whose players wear theirs in the call card and in Participants; in the bracket a team shows only its photos. In the bracket they go, with their room, under 70 % zoom (`CellBadgesFrom`). A finished tournament shows the badge of that day (`final_badges`, server migration 0040), and its hover says so ONLY then: one that ended before the migration shows today's, without the words.
- **Sides are the bracket's:** entrant 1 is Team 1 in the room, whoever reads. Any text that numbers the teams takes the order from the match, never "mine first" (`TheSidesAreTheBracketsWhoeverReads`).
- **"It's your turn" (design 155g-155h, `MultiplayerTab.TournamentNotices.cs`):** `TournamentPage.Turns` counts tournaments with a match waiting, from the list, which is also asked for at sign-in. TOURNAMENTS always carries the number; MULTIPLAYER carries it instead of the new rooms' (`MainWindow.MultiplayerCount`), and none while it is open. The notice has two buttons and one key per match, so "the room is open" replaces "it's your turn". No rival in the frame (older server): the old words, no face. A room somebody of the player's own team opened never wears the rival's face. **Whatever ends a wait has to be told**, or the number stays: a walkover and a disqualification send `match_done` to both sides (not to whoever decided), and cancelling sends `tournament_changed`, which only rereads.
- **Date and note (`TournamentWhen`, `TournamentFields`, `TournamentWhenDialog`, design 155j-155l):** both optional, and offered ONLY when the server says `schedule: true` in its list; an older one would drop them without a word. The date is an instant, read on each player's clock, and starts nothing. `PATCH` sends only what changed, and a null IS the change (it takes the date or the note away). Once it is running only the note can change, and when it is over neither. Days past 366 ahead cannot be picked, because the server refuses them.
- **"Write" (design 155m)** opens Friends on the rival, or on the captain of the rival team, with the message started: never sent by itself, never over what the player was writing (`SocialWindow.OpenAsync`).
- **Questions that destroy nothing ask in blue** (`danger: false`, design 155n): visibility both ways, a new code, a replay. Cancelling, awarding and disqualifying stay red.
- **Swappable API & demo (`ITournamentApi`):** Every tournament and team call goes through `ITournamentApi` (`NoTournamentCallGoesAroundTheSwappableServer`) so `--demo-tournaments[=teams|big32|...]` (`TournamentDemoData`) never hits the live server.
- **Toast routing:** Tournament `match_ready` and rival-joined notices use `ToastCause.Request` (bypass "Do not disturb"); general updates use `ToastCause.News`.

## Quick Match — Hybrid Server Queue (2026-11-12, `docs/DISENO-PARTIDA-RAPIDA.md`)

- **Hybrid model:**
  - Server queue (`mm_join`, `mm_ping`) holds tickets by `(mod, version hash, kind: rated|casual|either)`; no room exists until two match. Rating window starts at `150 + 100 per 30 s` and goes unlimited at 2 min.
  - **Every queued searcher ALSO appears as a row in the Rooms list** (`QueueSearcherRow` as a 1-player `LobbySummary`), so anyone can click "Play" to send a direct `mm_challenge` (no ELO window).
  - After 30 s alone, server posts `"X is looking for a 1v1"` to Discord webhooks and deletes it on exit (`announceSearching` / `withdrawSearching`).
  - Optional launcher notice (`LauncherConfig.NotifyQuickMatchSearchers`, off by default, `ToastCause.News`, `QueueSearchers.WorthNotifying`): only for installed mods with matching version.
- **"Rival found!" (`Controls/MatchFoundDialog.cs`, design 117):**
  - 20 s to accept for both sides; **non-modal, unowned** (so it opens from tray and closing never minimizes MainWindow); comes forward with `SoundKind.MatchFound` (`found.wav`).
  - Shows mod backdrop strip, both tiles face-to-face (neutral -> green on accept, `"YOU"` tag), server stake card, and countdown turning amber at 5 s. Who accepted is deduced from server accept count.
  - Declining or timing out adds a **strike** (`matchmaking_penalties`: warn -> 2 / 10 / 30 min cooldown; 1 forgiven every 6 h). The player who accepted returns to queue keeping their wait time.
  - When both accept, server opens a private room (`matchmaking_match_id`, `not_match_participant` guard) and both clients auto-mark ready (`MarkReadyWhenInAsync`). Opening/joining any room manually leaves the queue.
  - Preview: `--preview-dialog=matchfound[:host|guest|placing|challenge|casual]`.
- **Phase 0 fallback (when server lacks queue / 404):**
  - Join-or-create over standard rooms (`RoomTitleProposal.QuickMatch` = `"{mod} · Quick match 1v1"`).
  - **Convergence by age:** A waiting host keeps polling and migrates to an *older* matching candidate room (`PickToMoveTo`, `CompareAge`) so two simultaneous searchers converge.
  - Rating orders candidates (`RoomsToJoin`), never excludes; lost races (`lobby_full`/`conflict`/`not_found`) are silent (`quietOnRaceLoss: true`).
  - While searching a mod, suppress "new room" toasts for that mod (`IsQuickMatchSearchingMod`).
- **UI & offline integration:**
  - **The quick match card (`QuickCardView`, `MultiplayerTab.QuickCard.cs`, design 150) follows the player's state:** idle (who waits, with their face, or nobody), searching, in their own room (its clock, its seats, Announce, Close) and in somebody else's room. A room with other people says "Leave the room", never "Close": it passes to one of them. Its room clock ticks only while the card is visible and the window is not minimized.
  - Title-bar pill (`QuickMatchPill`, `MainWindow.QuickMatch.cs`) sits in the caption region — both buttons carry `IsHitTestVisibleInChrome="True"`, or a click there drags the window instead of pressing them.
  - `"Find another"` on `MatchResultCard` appears ONLY after a ranked 1v1 (`OffersFindAnother`) and waits <= 5 s for previous room leave before re-queuing.
  - Radmin check is informational (base stage off UI thread, toast with assistant link; search continues).
  - `SetOfflineMode(false, ...)` re-enables the Quick Match button (`RefreshQuickMatchUi`), which otherwise stays disabled after coming back online; cancelling a search still works offline.
