---
description: Cross-cutting multiplayer rules and index pointing to the modular multiplayer rule files (rooms/lobby, ELO/replays/stats, tournaments/quick-match).
paths:
  - WarsOfLibertyLauncher/Controls/MultiplayerTab.xaml*
  - WarsOfLibertyLauncher/Services/Multiplayer/MultiplayerSession.cs
  - WarsOfLibertyLauncher/Services/Multiplayer/PageSpacing.cs
---

# Multiplayer Rules (Index)

Multiplayer invariants are split into three focused rule files under `.claude/rules/`:

| File | Covers |
| --- | --- |
| `.claude/rules/mp-rooms-lobby.md` | Auth/JWT refresh, update gate, rooms browser, `LobbyWindow`, `CreateLobbyDialog`, Radmin VPN, `LanHelper` (`avifil32.dll`), `OverrideAddress`, global chat, taunts, Discord webhooks, host migration & abort window |
| `.claude/rules/mp-elo-replays.md` | ELO v3 (Glicko), placement privacy, `.age3Yrec` parser, match reporting/confirmation/abandonment, S3 replay upload/download, rank badges, profiles, statistics, highlights, achievements/logros |
| `.claude/rules/mp-tournaments-qm.md` | Tournaments (brackets, teams, permissions, demo/simulator) and Quick Match (hybrid server queue + phase 0 fallback + Rival Found) |

## Cross-cutting multiplayer invariants

- **Adding a mod is a DATA change, never a code change:** Every multiplayer surface resolves mod names, icons, executables, and probes from `ModRegistry` (`ResolveModDisplayName`, `ResolveRoomModIcon`). Server stats group by `matches.mod_id` and surface mods automatically via `GET /stats/mods` (`StatsModOptions` + `StatsModOrder`, Wars of Liberty always first; mod chip names never trim so `RevealText` doesn't arm on chips).
- **Minimized launcher asks the server for nothing:** WPF keeps minimized controls `IsVisible == true`, so polling/refresh gates (`RoomsPageRefresh.ShouldPollList`, `ShouldTickCells`, `MainWindow.PollNewRoomsAsync`, `CatchUpAfterRestore`) must check real minimized/hidden state. Only the lightweight `/global/ws` presence socket stays open while signed in. One exception: with a room's bell set (`RoomAlerts`), a `lobbies_changed` frame reads the list once.
- **With another program in front the room list slows down** (`RoomsPageRefresh.PollInterval`: 60 s with the live channel, 15 s without) and is asked for at once on coming back. A server that answers `/social` is taken at once as one that sends `lobbies_changed` (`LoadSocialAsync`): waiting for the first frame kept a quiet evening polling every 5 s. With the game in front, the match panel leaves the pings to the room's own 2.5 s tick. The hosts' pings and the page's own cells slow down with it (`AreHostPingsDue`, `AreCellsDue`), and with no room listed nobody is pinged. The question is `ForegroundApp.IsThisLauncher()`, not `Window.IsActive`, which a window that opened behind another program keeps answering yes to.
- **A server out of reach shows, and loses nothing written:** the chip says "Reconnecting" in amber when the live channel is down AND the list failed (`RoomSocketEvents.ServerLooksGone`; either alone is a blip). `LobbyWebSocket` drops a frame in silence while closed, so both chats check `IsOpen` before clearing their box and say `MpChatNotSent` (`ServerOutOfReachTests`).
- **Signed-out gate belongs to the tab (`SignInPanel`):** Direct child of `TabRootGrid`, declared last; `ShowSubtabView` is its ONE writer (`SignInGateTests`).
- **Tab background is transparent:** `TabRootGrid` has no background; `MainWindow.NeutralBackdrop` paints `MpAppBg` + glows.
- **One page margin/gap (`Services/Multiplayer/PageSpacing.cs`):** Child controls must not add extra outer margins.
- **Language changes repaint all subtabs without network fetches (`RefreshActiveSubtabStrings`).**
- **Two-account local testbed rig (`tools/testbed`, `scenario_two_accounts.py`):** Local Node 20 backend + `DEV_AUTH_BYPASS=true` + `AOE3ML_LOBBY_URL` + `Services/HarnessFakeGame`.
- **Every new server DTO field is nullable** so older launchers don't crash and new launchers gracefully hide unsupported features on older backends (404 -> hide, never error).
