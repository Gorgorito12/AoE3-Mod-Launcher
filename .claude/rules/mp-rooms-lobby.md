---
description: Multiplayer auth/JWT, rooms browser, LobbyWindow, CreateLobbyDialog, Radmin VPN, LanHelper avifil32.dll, OverrideAddress, global chat, friends, private messages and blocks, taunts, Discord webhooks, host migration, and match lifecycle rules.
paths:
  - WarsOfLibertyLauncher/LobbyWindow.*
  - WarsOfLibertyLauncher/CreateLobbyDialog.*
  - WarsOfLibertyLauncher/RenameRoomDialog.*
  - WarsOfLibertyLauncher/RadminAssistantWindow.*
  - WarsOfLibertyLauncher/MatchWatchWindow.*
  - WarsOfLibertyLauncher/LanHelperSetupDialog.*
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Room*
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.HostPing.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.MatchWatch.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.PeerPing.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.LanHelper.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Compact.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.DetachedLeave.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Freshness.cs
  - WarsOfLibertyLauncher/Controls/KeyedPanel.cs
  - WarsOfLibertyLauncher/Controls/ChatText.cs
  - WarsOfLibertyLauncher/Controls/ChatSelection*.cs
  - WarsOfLibertyLauncher/Controls/ChatNewest.cs
  - WarsOfLibertyLauncher/Controls/ChatWho.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.PersonLinks.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Links.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Return.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.ActivityLoad.cs
  - WarsOfLibertyLauncher/Controls/InlineLinks.cs
  - WarsOfLibertyLauncher/Controls/Return*.cs
  - WarsOfLibertyLauncher/MainWindow.Return.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/ReturnTrail.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/Activity*.cs
  - WarsOfLibertyLauncher/Controls/ChatReply.cs
  - WarsOfLibertyLauncher/Controls/FlexPanel.cs
  - WarsOfLibertyLauncher/Controls/RoomsFlowPanel.cs
  - WarsOfLibertyLauncher/Services/RoomsTableLayout.cs
  - WarsOfLibertyLauncher/Services/RoomSearchFilter.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/LobbyApiClient.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/LobbyWebSocket.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/ModHashService.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/LanHelper*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/LanAutoStartArgs.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/HostPing.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/PeerPingView.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/StartGate.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/Room*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/JoinPrecheck.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/MatchContext.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/HomeCityPresence.cs
  - WarsOfLibertyLauncher/Services/Radmin*.cs
  - WarsOfLibertyLauncher/SocialWindow.*
  - WarsOfLibertyLauncher/Controls/InviteList.cs
  - WarsOfLibertyLauncher/Controls/Social*.cs
  - WarsOfLibertyLauncher/MainWindow.Social.cs
  - WarsOfLibertyLauncher/LauncherSettingsDialog.Social.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Social*.cs
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.Mentions.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/SocialHub.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/ISocialApi.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/PreviewSocial*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/Friend*.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/PlayPicks.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/OnlineWaits.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/TalkMatches.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/MessagesView.cs
  - WarsOfLibertyLauncher/Models/Multiplayer/SocialDtos.cs
  - WarsOfLibertyLauncher/Services/TauntService.cs
---

# Multiplayer Rooms, Lobby, Auth & Radmin/LAN Rules

## Auth, sessions & version gates

- **Session rejection signs the player out with a reason (`SessionTokenInfoTests`, `SessionRefreshTests`):** Distinguish expired vs clock-skew vs rotated `JWT_SIGNING_KEY`. Silently refresh near expiry (`EnsureSessionOutlastsMatchAsync`); log tokens ONLY by fingerprint, never raw JWT/`sub`/`du`.
- **Everybody says hello to the room with the session JWT, guests too (`RoomSocketCloseTests`):** never with `/join`'s `join_token`, which older servers spend at the first hello, so a guest lost the room at the first dropped connection. `tools/testbed/scenario_server_down.py [--match]` stops and starts the server under two people.
- **Mandatory update gate (`LauncherUpdateGate`):** When a newer launcher release exists (`UpdateAvailable`), multiplayer is closed until updated (exempt on dev builds / `--no-update-gate`). Backend can also enforce `MIN_LAUNCHER_VERSION` (refuses room create/join/WS `4010 launcher_too_old`, keeps stats open).
- **Room socket isolation (`RoomSocketEvents.Route`):** Every room WS event handler checks `ReferenceEquals(sender, _session.RoomSocket)` so stale close frames (`4006`/`4404`) from a prior room never abort a newly opened room's socket. Attach handlers BEFORE `Start()`, never reconnect after own `/leave`, and always reset `MultiplayerSession.Lobby` back to `Idle` on every exit/failure path.

## Radmin VPN, OverrideAddress & LanHelper (`avifil32.dll`)

- **Real transport is user-managed Radmin VPN (`26.0.0.0/8`), never P2P/WinDivert.** The launcher only assists (detect/install/launch GUI, copy network name) — it cannot join a Radmin network programmatically.
- **Membership detection (`RadminLogService`):** Parse `%PROGRAMDATA%\Famatech\Radmin VPN\service.log` **PLUS** all rotated `service (N).log` backups (Radmin rotates at ~1 MB, leaving live `service.log` empty while still connected). Run probes off the UI thread.
- **Radmin Assistant (`RadminAssistantWindow`, design 78):** Three steps; auto-closes at `InAoE3Network` ONLY when `autoOpened == true` (launcher opened it, not user via "Help connecting"). Step 1 installs Radmin only after verifying `AuthenticodeCheck.TrustedSigner`.
- **`OverrideAddress` injection (`BuildMultiplayerLaunchArgs`):** Bind to the Radmin **adapter IP**, NOT the readiness-gated `RadminStatus.AdapterIp`, and warn in room chat if missing instead of failing silently.
- **`LanHelper` (`Assets/LanHelper/avifil32.dll`, `Services/Multiplayer/LanHelperService.cs`):**
  - AoE3 CLI `+name` sets config vars only and cannot invoke `doMPSetup(false)`. `avifil32.dll` (built from `Gorgorito12/things-new`, target `LanHelper`, SHA-256 pinned in `CurrentSha256` and verified by `LanHelperServiceTests.TheEmbeddedDllIsTheOneTheHashNames`) forwards all system `AVIFIL32.dll` calls, reads `+uhcLanHost` / `uhcLanJoin="<ip>"` / `uhcLanRules=N` / `uhcLanTeam=1|2`, and presses LAN buttons automatically.
  - **`uhcLanTeam` is only ever the player's own team** (`MyGameTeam`: the one frozen at Start, else their own mark in a casual room), and never goes without an action. The DLL writes it over "?" and nothing else: a team picked by hand stays. The room promises it (`lanTeam`) only for our current build (`LanHelperServiceTests.OnlyOurOwnCurrentHelperIsSaidToPlaceTheTeam`).
  - **What makes a team match count is who played with whom, never the number** (server `teamsMismatch`, launcher `ReplayParserService.LobbyContradictsGame`). So the notices give the number as what to pick and name the teammates as what must come out (`RoomTeamNotice.Mates`, `NoticeText`): "if it doesn't match" was read as the number (the maintainer, 2026-12-31). `RoomTeamNoticeWordsTests` pins the sentences.
  - **The host's lobby opens with what the profile says, no DLL needed (`HostedGameSettings`):** `gamenumplayers` is the room's seats, the observers' too; the recording is ticked in a competitive room; "Free for All" is unticked when anybody has a team, because it takes the teams away. Measured in Wars of Liberty and in the stock game on 2026-12-26.
  - The helper stops for good when the player goes on by hand, so it never throws anybody out of a game they made. Its source is the only place to change that: things-new `src/features/lanautostart.cpp`. When you replace the DLL, keep the old hash in `KnownSha256`, or installed copies count as somebody else's file and are never updated (`THE_ONE_THAT_MATTERS_AnInstalledOlderHelperIsUpdated`).
  - Opt-in (asks once before copying), reversible (`--remove-lan-helper` / Settings -> Games), inert when launched manually without CLI flags, never replaces an unknown third-party `avifil32.dll`, and cleans up legacy `dinput8.dll` + marked `engine-ext.cfg` lines only when matching `LegacySha256`.
  - **Always on in a competitive room, with no switch** (`RoomLanEntryView.IsOn`; the maintainer, 2026-12-25): one player entering by hand kept the rest waiting. The player's switch is for casual rooms. A game that is not set up, or has no home city, still goes in by hand and says so.
  - **No Home City guard (`HomeCityPresence`):** Never auto-drive a player with no home city into the LAN screen (`RoomLanEntryView.MayAutoEnter`).
- **Record Game in a casual room is the HOST's to tick** (the maintainer, 2026-12-25; the launcher ticks it in a competitive one). The amber warning above the players says what is lost without it, and a guest is told whom to ask (`MedalNoticeTests.ACasualRoomWarnsAboveThePlayers`). It stays small, because it pushes the players down: one sentence, the rest in its tooltip, and both its answers are `RoomSmallButton` (2026-12-31; it departs from design 159h).
  - Note: `tasklist /m` from 64-bit Windows cannot enumerate 32-bit `age3y.exe` modules (use `listdlls.exe` when diagnosing).

## Rooms browser & global chat

- **Rooms page (designs 150 and 151, `docs/design/design_24dic`; the community block is still 57, 60, 61):**
  - Rows (`Controls/MultiplayerTab.RoomRows.cs`) are tinted by group (`RoomActionRule`: joinable / in-game / unavailable), 47 px high and 58 from 1300 px of window, with a 34 px icon, how long the room has been open, the host with their rank badge, a face per player and a dashed circle per free seat ("1/2 · 1 to go"), and the 4-bar ICMP ping to the host over Radmin (`HostPing`). One rule for bars and colour everywhere: `PeerPingView.LitBars` (up to 60 ms 4, 120 ms 3, both green; 200 ms 2, yellow; above 1, red). No row carries an `Effect`.
  - **The width picks the SIZE of the row, not which columns survive** (`RoomsTableLayout`, steps at 780 / 940 / 1300 of the list, with slack on the way down). The host and the ping are there in the smallest window, and there are two columns of rooms from 2100. A column is given up only when a larger text leaves the name under 170 px: the ping, then the host. "Stop searching" on my own search is wider than its column on purpose and grows left over the ping, which that row never has (`StopReach`).
  - **A row opens in place** (`MultiplayerTab.RoomOpen.cs`): who is in, your record against them, the last matches, the password and the bell. A double click, or the button, goes in, but on a match under way a double click only looks inside. One room is open at a time. A match under way is split into Team 1 and Team 2 only when `members[].team` places everybody (`RoomPeople.Sides`); otherwise the crew is one line.
  - **The list is redrawn by key (`KeyedPanel`, `RowKey`, `OpenRoomKey`):** a poll never takes from the player the open room, the scroll, the focus or a half-typed password. Put everything a row shows in its key, but its minutes, which are written in place (`RoomTick`). The password field and its hint live outside the panel (`_passwordField`).
  - **The viewer's own room is drawn from its own roster** (`RoomPeople.WithRoster`, `SyncMyRoomRow`): the list is not read behind the room's window, and it kept offering "Join" to whoever was already inside.
  - Filters with their counts (`RoomFilterRule`): "With friends" exists only where the server keeps friends, and always keeps the viewer's own room. A filter or a search that keeps nothing offers the whole list back.
  - **The list of rooms never says who would win** (the maintainer, 2026-12-24; Friends does, once the match began), neither in a row nor in an open room: the chance is said inside the room, beside the points (`StakeView`, `RoomOpenTests`). An open team room says the average of who is in it (`RoomGroupElo`), and nothing when somebody is in placement, hides their rating or cannot be named: the figure would give the hidden rating away.
  - `members[]` (`GET /lobbies`) and `rd` (searchers) are optional. Without them `RoomPeople` names the host and whoever the presence list places in the room, and counts the rest with a grey face, never as a free seat.
  - **"Tell me" (`RoomAlerts`)** is the row's button on a match under way (`RoomAction.TellMe`), and a bell inside the row of a full room. Told once, kept in memory only; it is part of `RowKey`, or the pressed button would not repaint. The notice names who won and in how long (`RoomEnding`, read from `GET /lobbies/:id/live`): the result is stored before the room closes, but that answer is kept 3 s, so a closed room with none is asked once more. A draw, or no result, names nobody. With a bell set, a minimized launcher reads the list when the server says it changed, and only then: the poll stays off.
  - "+ Create room" is solid blue and opens the dialog with everything. The one-click rooms (`RoomPresets`: Ranked 1v1, Casual, Like last time) are only on the empty page, with the free players to invite.
  - The Radmin notice is the first row of the rooms' column, not a band over the whole page.
  - Community block (designs 60/61) is compact and anchored at bottom; chat column is 280/320 px and foldable (`RoomsChatFolded`); compact layout (`CompactLayout.IsCompact`) adjusts geometry only, never hides features.
  - "Show" always opens the community cards. Where they do not fit under the list they open over the page as a peek (`OpenActivityPeek`) that closes by itself and is never saved: a saved one covered the rooms on every start of a small launcher (`ASavedShowNeverCoversTheRooms`).
  - Rooms auto-refresh on quiet diff (`_roomsListTimer`, paused behind open `LobbyWindow` or minimized window) + real-time WS push (`lobbies_changed`).
  - **A room comes and goes as it happens:** the server announces a change 0.1 s later (once a second at most: `src/global/lobbiesChanged.ts`) and the list is asked for at once (`RoomsPageRefresh.AnnouncementWait`). No announcement may be dropped (`RoomsPageRefreshTests.NoAnnouncementIsLost`): one that comes with an answer on its way asks again after it, and one nobody can see is kept for the return to the page. On the server, every path that ends a room calls `finalizeRoom`.
  - **The activity at start (design 164, `MultiplayerTab.ActivityLoad.cs`):** the last good answer is kept on disk (`ActivityStore`) and drawn at once; a failure takes nothing off the screen and asks again at 5, 15, 30 and 60 s (`ActivityRetry`). With nothing to show it says so, with the seconds left and "Try now" (`ActivityLoadTests`, `--demo-rooms=activity-loading|activity-failed`).
  - **Global chat (`/global/ws`):** Persistent presence while signed in; server anti-spam (20/min + slow-mode + auto-timeout). The chat carries no "X opened a room" cards, on purpose.
- **Going from one room to another (`Services/Multiplayer/JoinPrecheck.cs`, `Controls/MultiplayerTab.RoomSwitch.cs`):** a room whose match has not begun is changed at once (`Move`). It asks only when somebody else would notice (`LossOf`: a host with people inside, a tournament's or a quick match's room, a match the others still play), and refuses from the countdown until the result is sent.
  - **The old room is left last** (`LeaveOnceAcceptedAsync`): the new one is asked first from inside the old one, so a full room or a wrong password never leaves the player in none. "Yes" is the server's `already_in_lobby`, because that check comes after every other one; `joinGuard.test.ts` pins the order. The mod is switched and `_currentLobby*` stamped only after that yes.
  - Every way in shares it: the list, a code, a link, an invitation, Friends. Whatever opens a room of its own calls `MayChangeRoomAsync` or `EnsureNotInAnotherRoomAsync` first, because the server closes the room a creator still hosts, with everybody inside; leaving it before (`LeaveOwnRoomBeforeCreatingAsync`) hands it to the next player.
  - Backend `ALREADY_IN_LOBBY_SQL` counts only live lobbies. A room this launcher knows nothing about (another PC) is always asked about.
- **`MatchWatchWindow`:** Real read-only window backed by `GET /lobbies/:id/live`, with organiser supervision and awarding. Opened only from a tournament's bracket: the rooms rows and the friends offer "Tell me" instead.

## Friends, private messages & blocks

- **The server keeps all of it** (`GET /social`, `POST|DELETE /friends/:id`, `/messages/:id`, `POST|DELETE /blocks/:id`). `LobbyApiClient` implements `ISocialApi`, and `PreviewSocialApi` serves the previews. The tab reads its `SocialHub` at every `global_state` and drops it at sign-out (`Controls/MultiplayerTab.SocialLive.cs`). A 404 means a server without friends: `Social` stays null, and the friends icon, the account menu's "Appear offline" and the settings row stay hidden. Never an error.
- **The window (`SocialWindow`, design 141)** is one list in groups, with requests on top, beside "Right now" (nobody chosen) or a conversation. The player's own state, who may write or invite, and the two notices are on the card under their name (`SocialWindow.Account.cs`, design 152g); Settings has only a row that opens the window.
  - **That card is a layer of the window, not a `Popup`:** the rest of the window goes dark under it, all but the band with the gear it hangs from. It closes with the gear, a click on the dark or Escape, and is never open over a list that did not load.
  - **It is redrawn by key (`SocialWindow.Redraw`):** a piece whose facts did not change keeps its element, so a poll never loses the scroll, the focus or a half-written message. Put everything a piece shows in its key.
  - What it shows of rooms, badges, ping and records comes from `SocialHost`, which the tab fills (`MultiplayerTab.SocialHost.cs`). A fact the launcher does not have is not drawn. A friend's room offers to join only where `RoomActionRule` says so, and a rating still being placed is not shown.
  - The list of rooms is kept fresh while the window is open and not minimized (`RoomsPageRefresh.ShouldPollForFriends`).
  - **A friend's match offers "Tell me" (design 152), never a way to watch it.** It is the rooms list's own bell (`RoomAlerts`, `MultiplayerTab.DressTellMe`): whoever changes it calls `RoomAlertsChanged`, which redraws the two places, and its state is in both keys.
  - **There is always one thing to do with each friend (design 168):** the strip over a conversation is `FriendsView.StripOf`, the first that applies of: a request, their room (join), how their match ended (congratulate, play or invite), my room (invite), their match (tell me), their full room (tell me if there is room), online (play), offline (tell me when they come).
  - **"Play" is `SocialHost.OpenRoom`:** Create room with those people, who are invited once it exists. The marks of "Right now" (`PlayPicks`, five at most, the smallest room where everybody fits) stay when the dialog is cancelled, and are taken by `Checked`, not `Click`, which a screen reader never raises.
  - **Their match under way** (`FriendMatch`, `SocialWindow.Match.cs`) comes from `GET /lobbies/:id/live`, asked for only while it is unfolded and the window is seen. The chance is the server's, frozen at the start, and always goes with "before it started". An older server sends none: who plays and for how long still show. A tournament match shows nothing, because the server does not say its room.
  - **How it ended** (`FriendResults`) is asked for once, when they leave the match, and again only when the server announces it (`matches_changed`). No timer. Told for 15 minutes, and never the player's own match.
  - **The matches of the two stand between their messages** (`TalkMatches`), from the player's own history: one older than the first message shown waits for the older messages. "Rematch" is on the last one only, for 15 minutes, with the rules and the mod of that match.
  - **"Tell me when they come"** (`OnlineWaits`) is kept per account in `launcher-config.json`, told once, and also with `NotifyFriendOnline` off: it was asked for.
  - A button that holds a badge uses `Controls/UnclippedPresenter`: a plain `ContentPresenter` cuts the crown at 125 %. The states are `--preview-dialog=friends:a..w`, the rules in `FriendsPlayTests`.
  - Inviting is a list under the room's button (`Controls/InviteList.cs`) that stays open after each invitation.
- **The players list has one button a row (design 163):** three dots (`BuildPersonMenuButton`) for the menu of the right click, in a room or out of it. While either is open the dots stay blue, the row is marked, and `RenderPlayersPanel` waits: the rows are rebuilt when it closes, only the count changes at once. With a server without friends the row keeps `BuildInviteIconButton`.
  - A person's menu is filled by `SocialActions.Fill` everywhere. An invitation that cannot be sent stays in it, switched off with the reason (`FriendsView.InviteInMenu`: playing, or invited less than `InviteAgainMs` ago). `Actions` and `CanInvite` never offer it, or it could become a profile's big button.
- **Frames reach only a launcher that names `direct_messages` and `friends` in its hello** (`LobbyWebSocket.HelloFeatures`, `FriendsLiveTests`).
  - `direct_message` raises a card and its own sound (`SoundKind.Message`) unless that conversation is on screen (`MessagesView.ForMessage`). It is answered on the card (`ReplyFromCardAsync`), and the next message from the same person goes into that card.
  - `friend_update` raises a card only for a new request or an acceptance, never for an ending. A request is accepted or declined on its card.
- **A friend connecting:** a card with no sound, at most once per 10 minutes (`FriendArrivals`). Never for whoever was already online when the list was first read. Gated by `NotifyFriendOnline`. A friend's room is announced even with room notifications off, while `NotifyFriendRooms` is on.
- **Blocking hides the person's global chat lines, live and history, and their mentions.** A line that is not drawn makes no sound and is not counted as unread (`MessagesView.ForChatLine`). The chat is redrawn from the lines it kept (`RedrawGlobalChatIfSocialChanged`), and once more when the friends arrive: the first messages come before them, and until then a photo opens the profile instead of its menu. A blocked player can still join the player's rooms, play, and talk in room chat.
- **Friends-only rooms:** the server refuses a join with `friends_only` unless the joiner is the host's friend or was invited. An invite frame records its room (`_invitedRooms`), so that room's row offers to join. `QuickMatchPlanner` skips these rooms.
- **Invitations are filtered by the server (`invites_from`).** The old local `ReceiveInvites` switch is moved there once, as "nobody", and hidden while friends exist.

## Lobby window, Create room & match lifecycle

- **`CreateLobbyDialog` (design 88):** One kind row (`LauncherConfig.LastRoomKind`: Casual/Ranked), format row, game rules (Standard/Classic/treaties/KotH; rated rooms always Standard). **Room title is a network value** — never localized (`RoomTitleProposal.IsOurs` recognizes `{mod} · Ranked 2v2` etc.).
- **`LobbyWindow` (design 87):** Independent top-level window (`ShowInTaskbar="True"`, no `Owner`). Buttons come from ONE pure rule: **`Services/Multiplayer/RoomFooterState.Evaluate`**. Left column scrolls cards only, never action buttons.
- **Roster & live ping:** Host-first stable sort + open-slot rows showing room code directly. `RefreshRosterLiveCells` walks the row structure (`Tag`) — keep nesting intact. `MpReadyButton` turns green via `Tag="ready"` trigger. Per-peer ping uses real ICMP over Radmin IPs exchanged via `member_net`; traffic delta reads Radmin adapter bytes.
- **Auto-start:** Requires a **FULL** room with everyone (including host) ready (`MaybeAutoStartOnAllReady`); casual hosts can "Start without waiting".
- **The competitive team room (design 162) is `MultiplayerTab.RoomTeams.cs` and `RoomMoves.cs`:** both teams side by side, the odds in the header. The server decides every move and the draw; the launcher asks (`set_teams`, `shuffle_teams`, `swap_teams`) and draws what comes back (`teams_set`). The rules without a screen are `TeamDraft`, `RoomSwapRule` and `RoomTeamNotice`.
  - The room says who will be put in their team and who has to pick it by hand, by name, from the `lanTeam` each member sent. Whoever has no helper, or an older one, picks by hand.
  - Team 1 is `MpTeam1`, never `MpAction`, which takes the mod's accent and is red in Wars of Liberty.
  - A casual room for four or six lets each player mark 1 or 2 on their own row. It never blocks the start and nobody changes another's.
- **"Room settings" is `CreateLobbyDialog` editing (`CreateLobbyDialog.Edit.cs`, `RoomSettingsPlan`):** it sends only what changed, and says before saving what the change undoes (the ready marks, the teams). A server that does not send `room_edit` keeps the old rename (`RenameRoomDialog`).
- **The host's game opens when the countdown STARTS** (`RoomMatchState.HostOpensDuringCountdown`), everybody else's when it ends, so his LAN room is up before they look for it. Never in a team room, whose countdown shows the line-ups to set. A cancel closes that game; the host closing it cancels the countdown for everybody and nothing reopens it (`EarlyHostLaunchTests`).
- **Chat text is `Controls/ChatText`** (room, global, private messages, match watch): selectable, with Reply / Copy / Copy message / Translate. Translate opens Google Translate in the browser and is the only thing that sends a message there (`PRIVACY.md`).
  - **One selection for a whole chat is `Controls/ChatSelection`**, attached to its panel: a selection cannot leave a text box, so the panel takes the mouse, the keys and the focus, and paints the marks itself (a box that never had the focus paints none). A chat that draws all its rows again calls `Keep` and `Restore`, with a `key` on each line (`ChatSelectionTests`, `ChatDragTests`).
  - **A chat follows its last line only for whoever is reading it** (design 164, `ChatSelection.Follow.cs`): a new line calls `Arrived`, one's own `ScrollToEnd`, another conversation `StartOver`, and old lines go through `DropOldest`, which keeps what is being read in its place. Never `ScrollViewer.ScrollToEnd`: from then on the viewer sticks to the end by itself. Whoever is up is told by `ChatNewest`.
- **The photo and the name of a chat line are one button** (`ChatWho`) that opens that person's menu, also when they have gone: the server names the authors of the lines it sends (`authors`, `author`), and their badge comes from there.
- **Every player, match, tournament, civilization and map leads to its place (design 168):**
  - One method for each place: `OpenProfileOf`, `OpenMatchOf`, `OpenTournamentPage`, `OpenCivCard`, and for the Library `GoToLibrary`. What is not known or not there is plain text (`MayOpenProfile`, `MayOpenTournament`, `MayOpenCiv`), never a link that does nothing.
  - A whole piece goes through `LinkTo`, a photo with its name through `LinkPerson`, a word inside a line through `InlineLinks.Wrap`. All answer to Tab and Enter. **Code that walks the inlines of a line uses `InlineLinks.Pieces`:** a flag inside a link is not among `TextBlock.Inlines`.
  - **Every link goes through `Jump`**, which leaves a stop in `ReturnTrail` (eight at most) with a page's filters, what was open and the scroll; "Back", Alt + Left and the mouse's back button take it. A tab pressed by hand, a room, a match and signing out forget them (`ReturnTrailTests`, `LinksTests`).
- **Observers (design 170, only the roles):** whoever joins `as_spectator` holds an observer's seat, not a player's. The server's `roster_at_start` is players only, and everything that counts people (ready, format, teams, result, abandonment, host migration) counts players. An observer never reports, confirms or inherits the room, and leaving breaks nothing; a room with no player left closes. The row says "Observe" when only those seats are free. There is no changing role inside, and the launcher does not carry an observer mode: `CreateLobbyDialog` says everybody needs the mod's own. The match they watch has no result of theirs to wait for: when it is reported, or its room goes, `EndWatching` closes the room, says so, and leaves their game open.
- **With an observer in the room nobody's game is given a team** (`MyGameTeam` null, `GamePutsOnTeam` false): with "Observer mode" ticked, WoL's lobby deals the teams by row again on every arrival, over the helper's. Everybody picks by hand once all are in, and a chat line at the countdown says which (`PickTeamWithObservers`, `ObserverTeams`: observers 3, and in a 1v1 the second one 4, or the map plays it as a 2v2). Rooms without observers are as they were.
- **Match context & exit detection (`MatchContext.cs`, `GameExitWatcher`):**
  - Capture all match facts (participants, sides, competitive flag, start time) at launch in `MatchContext`; post-match code never queries live room state (the room may close mid-match — `AClosedRoomCannotChangeTheAnswer`).
  - Exit detection uses BOTH `Process.Exited` AND a polling backstop (`GameExitWatcher`).
- **Host migration, kick, rejoin & abort window:**
  - Host leaving/crashing migrates room to next live member by join order (skipping ghosts).
  - First **~60 s** after launch: any member can abort for everyone. After that, `game_cancelled` never closes a player's running AoE3: the host's own exit also sends it, and it used to shut finished matches on everyone else (`RoomMatchState.ShouldKillOnRemoteCancel`).
  - Guest whose AoE3 crashes mid-match gets "Open game" (`RoomMatchState.ShouldOfferRejoin` — **never offered to host**).
  - Leaving a room mid-match confirms in `LobbyWindow.OnClosing` (`MpAlertOverlay.ConfirmAsync`), never `Closed`.
  - Match ending enters `MatchPhase.Result` (survives socket close `4007 match_reported`); guests survive the host-report gap via `_pendingResultContext`.
- **"Reply" is on every message of the three chats that are written in (`Controls/ChatReply.cs`)**, always visible and the same word in both languages, by the maintainer's choice, and in the right-click menu. The launcher sends only the id (`reply_to`); the quote is the server's, never text the launcher claims. No "Reply" is drawn until the server says it takes one (`chat_reply` in `global_state` and `room_state`, `can_reply` in a page of messages). In the global chat the server adds the person answered to `mentions`, which is what rings, so blocks need nothing more; the quote of somebody blocked is left out. A room line drawn before the server named it gets its id from the echo (`ChatSaid.Id`). The match window only shows quotes (`ChatReplyTests`).
- **Taunts (`Services/TauntService.cs`):** Room chat messages containing only `1..33` play embedded localized `Assets/Taunts/{en|es}/NNN.mp3` locally (fallback to blip on Windows N without WMP).
- **Discord room webhooks:** Server-side (`wol-launcher-lobby-node`), persisted across restarts (`0002_lobby_discord_targets.sql`), with `wol-launcher://join/<id>` deep link.
