---
description: Runtime paths, Windows account checks, logging/crash capture, game launching/re-parenting, AppCompat UAC, translations, UserData/redirects, local stats/decks/card art, offline mode, auto-start/tray, self-install, sounds, deep links, and localization.
paths:
  - WarsOfLibertyLauncher/Services/AppPaths.cs
  - WarsOfLibertyLauncher/Services/RunningAccount.cs
  - WarsOfLibertyLauncher/Services/DiagnosticLog.cs
  - WarsOfLibertyLauncher/Services/GameLauncher.cs
  - WarsOfLibertyLauncher/Services/DetachedProcessLauncher.cs
  - WarsOfLibertyLauncher/Services/GameProcessCloser.cs
  - WarsOfLibertyLauncher/Services/GameExitWatcher.cs
  - WarsOfLibertyLauncher/Services/GameRecordingPurge.cs
  - WarsOfLibertyLauncher/Services/AppCompatLayerService.cs
  - WarsOfLibertyLauncher/Services/ElevationService.cs
  - WarsOfLibertyLauncher/Services/ConnectivityState.cs
  - WarsOfLibertyLauncher/Services/StartupRegistrationService.cs
  - WarsOfLibertyLauncher/Services/SelfInstallService.cs
  - WarsOfLibertyLauncher/Services/DeepLinkService.cs
  - WarsOfLibertyLauncher/Services/SoundService.cs
  - WarsOfLibertyLauncher/Services/SafeUrl.cs
  - WarsOfLibertyLauncher/Services/Translation*.cs
  - WarsOfLibertyLauncher/Services/ShareLinkResolver.cs
  - WarsOfLibertyLauncher/Services/UserDataService.cs
  - WarsOfLibertyLauncher/Services/AoE3UserDataRedirect.cs
  - WarsOfLibertyLauncher/Services/AoE3SetupPathRedirect.cs
  - WarsOfLibertyLauncher/Services/GameSettings*.cs
  - WarsOfLibertyLauncher/Services/AiGameStats*.cs
  - WarsOfLibertyLauncher/Services/LocalGames.cs
  - WarsOfLibertyLauncher/Services/DeckSnapshotStore.cs
  - WarsOfLibertyLauncher/Services/HomeCityDeckService.cs
  - WarsOfLibertyLauncher/Services/DdtImage.cs
  - WarsOfLibertyLauncher/Services/BarArchive.cs
  - WarsOfLibertyLauncher/Services/Card*.cs
  - WarsOfLibertyLauncher/Services/ProtoNameResolver.cs
  - WarsOfLibertyLauncher/Services/ModStringTable.cs
  - WarsOfLibertyLauncher/Localization/**
  - WarsOfLibertyLauncher/Translation*Dialog.*
  - WarsOfLibertyLauncher/UserData*Dialog.*
---

# Runtime, Game Launch, Translations & UserData Rules

## Paths, account safety, logging & crashes

- **Per-user data lives in `%LocalAppData%\AoE3ModLauncher\` (`Services/AppPaths.cs`), never next to the `.exe`.** Shared across copies on the same machine.
- **Cross-account detection (`Services/RunningAccount.cs`):** Elevating as a *different* Windows account splits AppData and Documents silently; detect and warn (`CrossUserAccountDialog`).
- **Global crash net (`App.OnStartup`):** Hooks `DispatcherUnhandledException` (survives UI-thread exceptions), `AppDomain.UnhandledException`, and `UnobservedTaskException`, persisting details to the log.
- **`DiagnosticLog`:** Non-blocking queued logger rotating 5 generations (`launcher-debug.prev.log` .. `prev5.log`). `ExportBundle` includes `*.log`, `*snapshot*`, `replay-index.txt`, `settings-summary.txt` (redacted), and **deliberately excludes `launcher-config.json`** (holds Discord JWT) — pinned by `DiagnosticLogTests`.

## Game launching, process lifecycle & AppCompat

- **Clear `config.GameExecutable` on mod switch:** Legacy global exe cache shared across profiles; must be cleared on `LoadModProfile` so another mod's exe is never launched.
- **Track launched game by PID, never process name:** Both WoL and `aoe3-tad` run `age3y.exe`.
- **Re-parent under `explorer.exe` (`DetachedProcessLauncher.StartReparented`):** Uses `PROC_THREAD_ATTRIBUTE_PARENT_PROCESS` so killing the launcher in Task Manager never kills an active game. Do not simplify back to plain `Process.Start`.
- **Stopping kills outright (`GameProcessCloser.Stop`):** Kills and confirms with short `WaitForExit`. Do not re-add polite `CloseMainWindow` waits.
- **Instant-exit failure (`GameInstantExitSeconds = 8`):** A game exiting within 8 s of launch is reported as a failed start.
- **Declined UAC (`ERROR_CANCELLED`) is a user decision (`GameLaunchCancelledException`), not a crash.** Log why `StartReparented` failed.
- **Windows AppCompat layers (`AppCompatLayerService`):** Read-only detection of `~`-marked OS-applied compatibility layers that force UAC on `age3y.exe`; offer removal only on explicit click (`CompatibilityLayerDialog`), never write `AppCompatFlags` silently (`AppCompatLayerTests`).

## Community translations

- **Untrusted pack gate (`Services/TranslationPathPolicy.cs`):** Single policy checking safe pack IDs and clamping writes strictly to the mod's covered files.
- **Profile-scoped & multi-source (`TranslationSources` + `TranslationRegistryService`):** Re-fetched on mod switch; one card per translator (never merged across translators). Supports custom HTTPS `translations-index.json` sources + share-link resolution (`ShareLinkResolver` for Drive/Dropbox/GitHub).
- **Stage -> verify SHA-256 -> apply -> promote (`TranslationStagingTests`):** `translations\<id>\` always holds the last successfully applied pack.
- **Stale "in use" & `.XMB` shadowing:** `TranslationService.AssessApplied` verifies against disk and clears stale active state rather than re-applying. `TranslationService.CheckLive` / `FindShadowingCompiled` warns when a compiled `.XMB` twin overrides the translated `.xml`.
- **Version mismatch warns, never blocks** (`TranslationCompat.IsVersionBlocked`).
- **Bell rings per version** (`TranslationNotificationPlanner`), seeded on first run (`TranslationVersionBaselineSeeded`).
- **Packager (`TranslationPackagerDialog` + `TranslationIndexWriter`):** Lives in Settings -> Developer (7-tap unlock on version line, `DeveloperUnlockTests`), global across mods, defaults to `<modVer>-r<N>`.
- **Localization-invariant MP fingerprint (`ModHashService`):** Always hashes `_originals\stringtabley.xml` (via `TranslationService.ResolveHashableFile`) so translated clients match English lobbies; runs off the UI thread (`Task.Run`). Probe files are per-profile (`ModProfile.MultiplayerProbeFiles`, defaulting to `protoy`/`techtreey`/`stringtabley`).

## UserData, redirects, game settings & local stats/decks

- **Never delete user data.** At most rename `Documents\My Games\<Mod>\` to a timestamped backup.
- **Single folder resolver (`UserDataService.ResolveFolderName(profile, config)`):** Never read `ModProfile.UserDataFolder` raw.
- **Dual-root Documents (`UserDataRootTests`):** Checks both standard and OneDrive/redirected Documents roots.
- **Launch-time junction redirects (`AoE3UserDataRedirect`, `AoE3SetupPathRedirect`):** Move real folder aside once, create/remove only the junction (`mklink /J`), bail if an "aside" already exists, auto-heal on next launch.
- **Game settings sync (`GameSettingsSync` + `GameSettingsStore`):** Grafts XML sections between mods. Game recording seeding (`PlanGameRecording`, per-mod marker) asks once and never re-arms after opt-out (`GameRecordingPlanTests`). `GameRecordingPurge` never deletes player-renamed recordings (`GameRecordingPurgeTests`).
- **Local stats, decks & card art:**
  - `AiGameStats` + `AiGameStatsStore` capture end-of-match AI stats before next launch overwrites them.
  - `LocalGames.ReadHumanMatches` reads local `.age3Yrec` files.
  - `DeckSnapshotStore` snapshots mutable `sp_<City>_homecity.xml` files at match end.
  - `HomeCityDeckService`, `DdtDecoder`, `BarArchive`, `CardArtService`, `CardEffectText`/`CardEffectRenderer`, and shared `ModStringTable` decode game decks, `.ddt`/`.bar` art, and unit/civ/card effects directly from the mod's own files.

## Offline mode, auto-start, tray, self-install, sounds & deep links

- **Global offline mode (`ConnectivityState`):** Connectivity is **observed from real requests, never probed**. Update checks degrade gracefully to local `Play` without throwing; online controls re-enable cleanly when back online.
- **Un-elevated (`asInvoker`) prerequisite:** Required so HKCU `Run` auto-start actually fires at Windows logon. Elevate on demand via `ElevationService` (`--update-now` / `--repair-now` carry context across UAC relaunch via `UpdateNowArg` / `RepairResume`).
- **Background startup (`StartupRegistrationService.PlanStartup`/`PlanAnswer`):** Asked ONCE on first launch (`BackgroundConsentDialog`), writes nothing before an answer, never re-arms after opt-out (`BackgroundStartupPlanTests`), starts to tray via `--minimized`.
- **Close-to-tray (`CloseToTray`, default true):** Every intentional `Application.Current.Shutdown()` sets `MainWindow.HardExitRequested = true` first, or `OnClosing` hides the window to the tray instead of quitting (`ExitRoutingTests`).
- **Self-install (`SelfInstallService`):** Opt-in move of portable `.exe` to a stable path; uninstall explicitly never touches installed mods.
- **Feedback sounds (`SoundService`):** Embedded WAVs (`SoundPlayer`), gated by `EnableSounds`, never plays on history load or own messages. One sound per kind of news, told apart by ear (`SoundServiceTests`): private messages have theirs, and the bell a small bell (the maintainer, 2026-12-25). They are as loud as Windows' own notices, by the loudest 400 ms of EBU R128: chat and connections -23 LUFS, the rest -20, a rival found -16. Bring a new one to its level instead of to full scale; taunts stay at -16 or under in the file, and the player halves them.
- **Single-instance & deep links (`DeepLinkService`):** Custom `wol-launcher://` scheme (`join/<id>` strict `^[A-Za-z0-9]{1,32}$`; `add-source?url=...|repo=...` validated as untrusted with confirmation). Single-instance mutex forwards links to the running instance.
- **Localization guard (`Localization/Strings*.cs`):** Every visible XAML text element must carry an `x:Name` (`LocalizationGuardTests.NoVisibleTextIsStrandedOnAnUnnamedElement`) and both `en`/`es` entries.
- **A phrase with a count goes through `Strings.Counted(key, count, …)`**, which reads `<key>One` for 1 ("1 wins" was on ten screens). Every key it is given has its `One` (`LocalizationGuardTests.EveryCountedPhraseHasItsWordsForOne`).
- **Everything the launcher deletes lives under `DataDir` in the harness, the temporary folder included** (`AppPaths.TempRootFor`): a sweep that presses "Delete temporary files" emptied the player's own.
