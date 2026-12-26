# Forensic & Historical Reference — Core Launcher

> **On-demand forensic & historical reference (NOT auto-loaded by AI agents).**  
> Archived verbatim from pre-refactor CLAUDE.md (2026-12-03): repair phase 0/1 bugs, UHC/setuppath deep dive, SelfInstallService edge cases, and catalog mod integration provenance.  
> Canonical, up-to-date rules live in CLAUDE.md and .claude/rules/*.md. Grep this file when you need byte-level specs, older post-mortems, SQL migration history, or provenance hashes. Where this archive disagrees with .claude/rules/*.md, .claude/rules/*.md wins.

---

# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Git synchronization requires explicit permission

- Never run `git pull` without the user's explicit permission for that synchronization.
- Do not substitute an equivalent operation, such as `git fetch` followed by
  `git merge` / `git rebase`, or otherwise advance a local branch to the remote
  state without that permission.
- The maintainer reviews incoming changes and handles synchronization in GitHub
  Desktop. Implementing a task, publishing a release or completing a PR does not
  authorize synchronizing the local checkout.

## What this is

A native Windows desktop launcher (WPF, .NET 8) for *Age of Empires III*
total-conversion mods — currently Wars of Liberty and the Improvement Mod. It
replaces the legacy Java updater + Inno Setup installer with a single
self-contained `.exe` that installs, updates, verifies, and launches the mods,
plus a multiplayer matchmaking tab.

It also exposes the **stock, unmodded Age of Empires III: The Asian Dynasties**
as a built-in *detect-only* entry (`aoe3-tad`): the launcher locates an existing
install and runs it — single-player plus the same Radmin multiplayer the mods
use — but **never installs, updates, or uninstalls the base game** (that's the
user's own legally-owned copy). See the `IsStockGame` gotcha below.

The repo also contains `aoe3-mods-catalog-template/` (a template for the
separate community mod-catalog GitHub repo, with `mod.schema.json` and PR
auto-merge Actions), `aoe3-translations-template/` (the matching template for a
community **translations** repo, with `translation.schema.json` + a README
documenting the `translations/<id>/<version>/` folder/version-history layout), and
`docs/MODDING.md` (mod-authoring guide).

## Platform constraint (read first)

This is a **Windows-only** project: `net8.0-windows` + `UseWPF`. It **cannot be
built or run on Linux/macOS** — `dotnet build` fails off-Windows. **Where you can
verify depends on where this session runs:** in a Linux cloud session you
**cannot** compile/run/smoke-test — reason about the code statically, rely on the
user to build on Windows, and say so rather than claiming a change is verified.
**On a local Windows checkout (the maintainer's setup, where this repo is usually
worked on) `dotnet build -c Release` works and you SHOULD run it to verify before
declaring done** — that's how the multiplayer global-chat client was checked
(0 errors). Never claim a verification you didn't actually run.

## Build & run

All commands run from `WarsOfLibertyLauncher/`.

| Goal | Command |
| --- | --- |
| Dev build (framework-dependent, needs .NET 8 runtime) | `dotnet build -c Release` |
| Release single-file `.exe` (publish + sign + print SHA-256) | `.\build-release.ps1` (PowerShell, Windows-only) |
| Manual publish | `dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish` |
| CI release build (unsigned → SignPath) | push a `vX.Y.Z` tag, or run `.github/workflows/release.yml` manually |

- Dev build output: `bin/Release/net8.0-windows/Aoe3ModLauncher.exe`.
- Release output: `publish/Aoe3ModLauncher.exe` (~165 MB, self-contained). The
  `publish/` folder is git-ignored — release binaries go to GitHub Releases.
  **Single-file compression is OFF on purpose** (`EnableCompressionInSingleFile=false`
  in the `.csproj`, ~line 50): the self-extracting decompression was the #1
  trigger for Defender's `Win32/Injector` packer heuristic, which quarantined the
  `.exe`. That's why the binary is this big instead of the old ~120-130 MB.
  **Re-enable compression (`true`, recovers ~70 MB) only once the binary is signed
  by a REAL trusted cert (SignPath)** — a trust-valid signature suppresses the
  packer FP; the self-signed `CN=Gorgorito` cert does not. **That is still THE size
  lever; everything below is small change.**
- **Size, measured — don't re-litigate the dead ends.** The bundle is **98 % runtime**
  (`Aoe3ModLauncher.dll` is only ~4 MB of ~165), so optimising launcher code cannot
  move the number; only removing runtime pieces can. What was actually tried:
  **`SatelliteResourceLanguages=en;es` is IN and pays ~14.7 MB** (measured
  179.9 → 165.2) — a self-contained WPF publish ships 221 `.resources.dll` for 13
  languages (~15.5 MB) belonging to the FRAMEWORK's assemblies (UIAutomationClient,
  System.Xaml, WindowsBase…). Dropping them is free: they hold no launcher string
  (our UI is `Strings.cs`, compiled into the exe — it stays bilingual), only .NET's
  own exception/accessibility text, which falls back to the neutral English already
  embedded. `es` is kept because .NET picks satellites by `CurrentUICulture` (the
  WINDOWS language, not `Strings.Language`) and the player base is mostly
  Spanish-speaking. Dead ends, all verified: **`InvariantGlobalization` gains
  NOTHING** (no `icudt.dat` in the bundle — .NET uses the OS ICU on Windows);
  **`PublishTrimmed` is unsupported for WPF** on .NET 8 (it is also what makes the
  ~21 MB of WinForms — `System.Windows.Forms` + `.Design` + `.Primitives`, pulled in
  by the WindowsDesktop runtime pack even though this is pure WPF — unremovable);
  **framework-dependent** would cut ~150 MB but forces users to install the .NET
  runtime, killing the "one .exe and done" premise. `PublishReadyToRun=false` would
  recover ~30 MB but costs 1-2 s of cold start — deliberately kept ON.
- `--update-now` is a launch argument that auto-resumes the update flow elevated
  (used after a UAC relaunch). `--write-private-key "<key>" "<folder>"` is NOT a mode to run by
  hand: it is the headless elevated helper the launcher starts to create a mod's HKLM key
  (`Services/PrivateKeyHelper.cs`), handled before anything else in `App.OnStartup`.
- **`build-release.ps1 -Version` accepts a WoL-style LETTER suffix and splits it
  across two assembly attributes — release builds MUST pass `-Version`.** The
  input is `MAJOR.MINOR.PATCH[LETTER]` validated by the regex
  `^\d+\.\d+\.\d+[A-Za-z]?$` (so `1.0.5` or a single trailing letter like `1.0.5a`;
  the `?` allows at most ONE letter, so `1.0.5abc` is rejected by validation — only the
  numeric-core *stripping* step uses `[A-Za-z]+$`).
  Because `System.Version` is integers-only, the script publishes the **numeric
  core** (`1.0.5a` → `1.0.5`) into `-p:Version` / `-p:FileVersion` /
  `-p:AssemblyVersion`, and the **full string with the letter** into
  `-p:InformationalVersion` (`1.0.5a`). The self-updater reads that informational
  attribute (`LauncherUpdateService.CurrentInformationalTag`) to recognise its own
  letter-versioned binary — see the self-update bullet. So a release with a letter
  suffix that ships only the numeric AssemblyVersion (or omits `-Version`
  entirely) breaks both the "don't update backwards" guard and self-recognition.
- Two publish scripts exist: `WarsOfLibertyLauncher/build-release.ps1` is the
  canonical one (cleans, publishes, signs, verifies the signature, prints
  SHA-256). The root `publish.ps1` is now a thin **wrapper** around it — it
  forwards `-Version`/`-Configuration`/`-Runtime` to `build-release.ps1` (single
  source of truth for the build/sign/hash pipeline) and, on a successful build,
  optionally creates the **local** `vX.Y.Z` git tag via `-Tag` (which requires
  `-Version`; it never pushes, and a pre-existing tag / non-git checkout is a
  soft warning, not a failure). Because it delegates, its output now lands at
  `WarsOfLibertyLauncher/publish/Aoe3ModLauncher.exe` (the canonical location),
  NOT a separate root `publish/`. It used to be a standalone copy that looked for
  a stale `WarsOfLibertyLauncher.exe` (the `<AssemblyName>` rename made it
  `Aoe3ModLauncher.exe`), so its success output never printed — that drift is
  the reason it was collapsed into a wrapper.
  **Every `.ps1` stays ASCII-only (or carries a BOM).** Windows PowerShell 5.1 reads a
  BOM-less script in the ANSI code page, where a UTF-8 em dash (E2 80 94) ends in 0x94 =
  U+201D, a closing curly quote PowerShell accepts as a quote — so one dash inside a
  double-quoted `Write-Host` made `build-release.ps1` fail to parse under 5.1 while it parsed
  cleanly under PowerShell 7, where it was always tried. Write `-`, `->`, `...`. Pinned by
  `PowerShellScriptsTests`, which checks bytes rather than parsing (no BOM survives here: the
  repo has no `.gitattributes`/`.editorconfig` to keep one).
- **CI release builds run in GitHub Actions, NOT locally — this is a SignPath
  requirement.** `.github/workflows/release.yml` builds the same self-contained
  single-file `Aoe3ModLauncher.exe` on a `windows-latest` runner (runs the unit
  tests first), but UNSIGNED: it passes `-p:SignOutput=false` so the `.csproj`'s
  local `CN=Gorgorito` Authenticode targets are skipped. SignPath Foundation (free
  OSS code signing) only signs binaries built in CI on GitHub-hosted runners and
  origin-verified — a locally built/signed `.exe` is not accepted — so ONCE SignPath is
  approved the release artifact must come from here. **Until then the CI artifact is for the
  SignPath review ONLY and must never be attached to a release:** every installed launcher
  verifies that an update is signed by its own publisher (`CN=Gorgorito`), so an unsigned
  asset is downloaded, refused, burns the tag in the startup gate and keeps multiplayer closed
  behind an update nobody can install. Today's release asset is the local, self-signed
  `build-release.ps1` build; switching signers needs one bridging release that accepts both. Triggers: a `v*` tag push or manual
  `workflow_dispatch` (with an optional version input; a tagged build derives the
  SemVer from the tag, same contract as `build-release.ps1 -Version`). The
  downstream `sign` job is auto-skipped (`if: vars.SIGNPATH_ORGANIZATION_ID != ''`)
  until the SignPath project is approved and the repo variables/secret it documents
  are set, so the pipeline stays green pre-approval and the `build` job alone
  produces the verifiable unsigned artifact SignPath reviews. Application
  progress: CI (the big one) ✅, privacy policy (`PRIVACY.md`) + wired telemetry
  opt-out ✅, code-signing policy (`CODE_SIGNING_POLICY.md`, linked from the README
  home page with the verbatim SignPath attribution) ✅ — the remaining gaps are
  operational, not code: enable MFA on GitHub/SignPath for all team members (the
  policy doc already asserts it), and confirm the lobby backend repo is public OSS.

### Testbed (the real launcher, on the CORSAIR)

`tools/testbed/` runs the real launcher beside the player's own: `build`, `launch`, `shot`, `record`,
`uia` (presses real controls with UI Automation, no cursor), `perf`, `compare`, `safety`. Writes that
matter run for real in its own folders: `AOE3ML_DOCUMENTS` (backups, restores, imports) and
`AOE3ML_SANDBOX` (Repair on `repair_fixture.py`'s real mod, `HarnessMode.BlockOutsideSandbox`), both
ignored outside the harness. **In the harness `EnsureGameNotRunning` answers yes without looking,**
because that check goes by name and the game on this machine may be another project's: never press
"close it". `SelfUpdateIntegrationTests` runs the real download, verification and swap on a disposable
copy with `AOE3ML_SELFUPDATE_TEST=1`; it is skipped otherwise, and it stops short of the restart. Its
`README.md` has the commands and the definition of done; read it before verifying UI. Test launches
open on the CORSAIR XENEON, found by NAME, because Windows' `DISPLAYn` does not match Display
Settings. **`Services/HarnessMode.cs` is what makes this safe and all three of its conditions are
required** (`AOE3ML_HARNESS=1`, a developer build, a data folder that is not the player's): a
published launcher ignores the variable. In that mode every process goes through
`HarnessMode.Start` and becomes a `HARNESS BLOCKED` log line, which is how a button is proved
without anything opening. **A new `Process.Start` must use that funnel**;
`HarnessModeTests.THE_ONE_THAT_MATTERS_EveryProcessGoesThroughTheFunnel` fails otherwise.
**Text a player cannot read is found by `testbed.py audit`** (`Services/LayoutAudit.cs`, harness
only, answered through a request file): a one-line text cut with no ellipsis, text past the edge of
a panel that clips it, two texts on a line over each other or closer than 8 px. `memory` reads the
managed heap after a full collection, handles and windows. `sweep_screens.py` opens every
`--demo-*`/`--preview-*`/`--open-*` screen and keeps a capture plus the probe's report for each,
`sweep_controls.py` presses every control UI Automation lists and records what it did, and
`leak_loop.py` opens and closes one window many times reading `memory` (first used in the
2026-11-19 audit).

### Tests & verification

There is now a **minimal unit-test project** — `WarsOfLibertyLauncher.Tests/`
(xUnit; a SIBLING of the main project so the main project's compile globs don't
pick it up). It targets `net8.0-windows` + `UseWPF` because the testable logic
lives in the WPF assembly (`Aoe3ModLauncher.dll`), so the test host needs the
WindowsDesktop runtime to load those types. It covers **pure logic with no UI
dependency** — the first test pins `LauncherConfig.GetSiblingInstallPaths` (the
stock-game sibling-exclusion regression in the install-gate gotcha below). Run:
`dotnet test WarsOfLibertyLauncher.Tests` (Windows-only). Coverage is
deliberately small; **add a test when you fix a pure-logic bug** rather than
chasing UI coverage. Beyond the install-gate test, the suite now pins:
`VerifyServiceTests` (per-file overlay/engine verification, covered-file
snapshot hashing, deterministic ordering — see the file-verify gotcha),
`ManifestRecognitionTests` (`UpdateService.RecognizeFromManifestData` baseline
vs migration paths + `ResolveVersionInfo` — see the manifest-recognition
gotcha), `DiagnosticLogTests` (`ExportBundle` includes `*.log`/`*snapshot*`,
**excludes the config**, overwrites a stale zip), `LauncherUpdateServiceTests`
(letter-version comparison + the informational-tag self-recognition fallback), and
`BackgroundStartupPlanTests` (`StartupRegistrationService.PlanStartup` + `PlanAnswer` —
auto-start is ASKED for on the first launch, not seeded; `NeverAsked_WritesNothingAndAsks`
guards that an unanswered config is neither registered nor cleared, and
`OptedOut_NeverReArms` guards against silently re-enabling it after the user said no), and
`DeveloperUnlockTests` (`LauncherSettingsDialog.CountUnlockTap` — the seven-click gesture
that reveals the developer block; the RESET is the case that matters, since a run that
never expired would open it for anybody who idly clicks the version line), and
`SafeUrlTests` + `ModLinkTests` (the mod-supplied-url gate and the community-links
sanitisation — the REJECTION cases are the point, see the `SafeUrl` gotcha), and
`AppCompatLayerTests` (`AppCompatLayerService.Parse` — the `~` marker separating a layer
Windows applied itself from one the user set deliberately, which is the only thing gating
whether the launcher offers to remove it), and three that guard writes the launcher makes
into the player's own files: `GameRecordingPlanTests`
(`GameSettingsStore.PlanGameRecording` — the sibling of `BackgroundStartupPlanTests` for
game recording; `OptedOut_WritesFalseOnceAndNeverReArms` is its centrepiece, and
`EveryModIsSeededSeparately_NotJustTheFirst` is the one a single launcher-wide marker would
fail), `GameRecordingPurgeTests` (**the KEPT cases are the point** — a recording the player
renamed is never deleted and never counts against the budget), and `MatchResultResolverTests`
(who gets credited with winning a multiplayer match — `TheTwoScoresAlwaysSumToOne` is what
the backend validates against) and `ReplayParserTests` /
`ReplayMatchSelectionTests` (**the local player's slot comes from his AoE3 profile NAME,
never from the recording's outcome trailer** — reading it from the trailer's second field
meant that field is the LOSER in multiplayer, so the winner's own recording was rejected
and a match could only ever be rated when the host LOST;
`EachPlayerScoresTheOppositeFromTheSameBytes` and
`AcceptsTheRecordingOfWhoeverWon_NotOnlyTheLosers` are the regressions, and the details are
in `.claude/rules/multiplayer.md`), plus the two that guard the match lifecycle around a room that
goes away underneath it: `MatchContextTests` (the facts of a match, captured at launch —
`AClosedRoomCannotChangeTheAnswer` is the regression test for a real match that was never
reported because the host closed the room mid-game) and `RoomMatchStateTests`
(**`TheHostIsNeverOfferedIt`** — who may reopen their game without disturbing anyone, and what
leaving the room mid-match has to warn about). Two more cover the network edge of the WoL
pipeline, which had none at all: `DownloadRetryTests` (which download failures are retried —
the REJECTION cases are the point: a user's Cancel and a permission error must not be) and
`UpdateInfoServiceTests` (`ParseXml` + `IsUsable` — the well-formed-but-empty manifest is
the case that matters). Four guard the competitive-recording upload (`ReplayUploadTests.cs`):
`ReplayUploadGateTests` (casual room, opted out, no file, a recording never checked against the
match, no match id — the refusals are the point), `ReplayStorageUrlTests` (a relative upload URL — the old backend's — is refused),
`ReplayFileNameTests` (a server-suggested name is still not a path) and `ReplayStoragePutTests`
(`THE_ONE_THAT_MATTERS_…`: the PUT carries NO Authorization header and exactly the signed
length); `ReplayUploadQueueTests.cs` pins the retry queue — which answers are retried and which
forgotten (`THE_ONE_THAT_MATTERS_AServerWithNoStorageIsAskedAgain`), the back-off, the week and the
30-entry cap, one request per back-off step while the server has no storage, the copy that is sent
after AoE3 renumbered the original, and sharing switched off forgetting everything; plus
`DialogXamlTests.TheHistoryCardOffersADownloadOnlyWhenThereIsARecording` and
`TheRecordingSwitchReadsAndWritesThePolicy`, and `has_replay` in `HistoryWireContractTests`.
Downloading from Ranking (design handoff 63) adds `ReplayBrowseTests` (available / expired /
none — an older server offers nothing — the " (2)" names, the 1/2/3 columns, the month groups,
when the next page is asked for, and `AppendingAPageGroupsExactlyAsTheWholeList`),
`ReplayDownloadIndexTests` (a deleted file no longer counts as downloaded),
`ReplayWireContractTests`, and `RankingMatchesTests` (`THE_ONE_THAT_MATTERS_TheMatchesButtonSwapsThePage`,
`THE_ONE_THAT_MATTERS_ScrollingToTheEndLoadsTheRestWithoutAButton` — the list loads as it scrolls,
appends instead of redrawing, stops on a failed page until Retry, and goes back to the top on a
filter change —
only recorded matches carry a button, the expired group, the empty search, the Rooms row left
alone, and a row with the button still 50 px); design 64b adds
`THE_ONE_THAT_MATTERS_EachMatchInTheMatchesViewIsATile` (the card's fill, rim and radius, no group
panel, 8 / 6 px apart — measured from where the cards land), `TheLatestMatchesPanelKeepsItsHairlineRows`
(the tile is opt-in) and `TheButtonEndsFourPixelsAboveTheRowsBottom` (the 38 px / −4 column, both
kinds of row). The period / kind / sort / "with a winner" controls add `MatchBrowseQueryTests`
(`THE_ONE_THAT_MATTERS_ADefaultQueryIsTheRequestThisViewAlwaysMade`, and a match whose room is
unknown is in neither kind), the recency headings in `ReplayBrowseTests` (TODAY / YESTERDAY / THIS
WEEK, oldest first puts the year that is gone first) and, in `RankingMatchesTests`,
`THE_ONE_THAT_MATTERS_TheNewControlsShowOnlyWhenTheServerAppliesThem`,
`EachFilterNarrowsTheListAndOldestFirstOpensOnTheOldest` and
`ANarrowedEmptyListSaysSoAndClearingKeepsTheOrder`.

Three more pin the team rank badge (design handoff 51): `RankBadgeChoiceTests` (which badge
shows where — the room overrules the player, a casual room defers, Highest compares AGE and a tie
goes to 1v1), `RankBadgeContextTests` (the same rule on the real rooms row and roster, where a call
site handing it the wrong room is the failure a player would see) and `BadgeModeCardTests` (no
selector for a server that cannot store the choice, and no clickable Teams without a team place).

Two pin what the launcher costs when nobody is looking: `RankBadgeClockTests` (stopping a badge
STOPS its animation clocks instead of detaching them — the leak that kept two players' launchers
at ~40 % CPU in the tray; it fails if `Controller.Stop()` is removed, which was checked) and
`LayoutStormDetectorTests` (the storm rule, once a minute, that badges animating on screen are
not a storm, that few-but-expensive frames are, and that a storm whose seconds mostly had no
layout pass and a flood of size changes is called `NON-CONVERGING` — even when one second did
complete — while a redraw-only one is not). See the
animation-clock gotcha below.
Three pin the v1.0.15 Rooms-page storm, a layout that never completed (see the `SizeChanged`
gotcha): `InlineFlagFitTests.THE_ONE_THAT_MATTERS_HidingAFlagNeverInvalidatesTheLine` (hiding a
flag leaves its line's measure valid — Hidden, never Collapsed),
`RoomsActivityLayoutTests.ARowThatDoesNotFitIsLaidOutAtThePanelsWidth` (no 0×0 slot) and
`CompactRoomsLayoutTests.THE_ONE_THAT_MATTERS_FlaggedMatchRowsSettleAtEveryWidth` (twelve flagged
team matches in a one-row panel, under the launcher's text settings, settle at every sixth width
from 180 to 516 px; on the old code 25 of 341 widths never did, and either fix alone passes it —
both checked). Five pin the self-update ETag pair (see the self-update bullet (4)):
`LauncherUpdateServiceTests.THE_ONE_THAT_MATTERS_TwoCopiesSharingAConfigEachGetTheTruth` and its
`ShouldSendCachedETag` theory, `BuildLatestReleaseRequest_CarriesIfNoneMatchOnlyForAReleaseThisBinaryIsNotOlderThan`
(the request CheckAsync really sends), `StartupUpdateStateTests.TheGateReadsTheReleaseETagWithItsTagAndNeverTheLegacyOne`
and `LauncherConfigMigrationTests.THE_ONE_THAT_MATTERS_TheLegacyETagIsBlankedAndThePairIsLeftAlone`.
Three more pin what it costs on a slow PC with somebody looking: `RankBadgeMotionTests` (a badge
in a list — players panel, rooms, roster — is built STILL, only the top three places of a ladder
wear a light, reduced effects stop everything and build nothing lit, and the blur is cached while
the crisp numeral is not; the list test fails when a list badge is built lit, which was checked),
`EffectsGovernorTests` (three slow seconds turn the lights off; a resize of many cheap frames and
a hidden window do not) and `StartupWorkTests` (one AoE3 probe for callers in the same moment, and
nothing invisible built while starting). `ScreenAndAvatarTests` pins the `TAB` log line (written
only on a change) and that a Discord avatar is decoded ONCE, at the size it is shown.
Six pin the folder a mod installs into (see the "A mod's NAME is not a folder name" gotcha):
`SafeFolderNameTests` (the drop rule — AoE1's colon goes, and every name already shipped comes back
unchanged), `InstallFolderRulesTests` (the refusals: both paths the maintainer typed, drive roots,
relative paths, trailing dots, a UNC path with a separator too many), `InstallFolderSuggestionTests`
(an install under the RAW name is still trusted; nothing relative is ever suggested),
`LegacyShortcutsTests` (real NTFS streams; a base file with content and a neighbouring file
survive; a locked stream stays recorded), `ShortcutNamesTests` (AoE1's shortcuts are files, not
streams; a name that already works keeps its exact bytes; the record merge) and
`InstallFolderTextTests`.
Six came with the 2026-10-28 investigation of sessions ending on their own and competitive
matches that never scored (see `.claude/rules/multiplayer.md`): `SessionTokenInfoTests` (the log
names a token by fingerprint and NEVER carries it or its `sub`/`du`; expired vs PC-clock-behind vs
signing-key-changed), `SessionRefreshPolicyTests` and `SessionRefreshTests` (a real local socket: a
server without `/auth/refresh` changes nothing and is not asked on every tick; a failed or cancelled
re-sign-in keeps a valid session), `MatchReportRetryTests` (the REFUSALS are the point — nothing the
server may have stored is retried — plus the budget against the 30-s result hold),
`GameProcessCloserTests` (a refused kill leaves no "stopped by launcher" stamp) and `ExitRoutingTests`
(source checks: a user's Exit closes the window instead of calling `Application.Shutdown`).
The same day's small-UI session added `ToastRoutingTests` + `ToastFunnelTests` ("Do not disturb":
news is silenced everywhere, answers and calls are not, and nothing but the two routers puts a
pop-up on screen), `ModDisplayNameTests` (a mod id the catalogue does not know is never shown raw),
and, for "Uninstall from this PC", `SelfUninstallTests` and `PrivateKeySweepTests` — where, again,
the refusals are the point.

**`DialogXamlTests` is the guard for every window the smoke test never opens.** The
smoke-launch below opens `MainWindow` and nothing else, so the XAML of
`CreateLobbyDialog` and `LobbyWindow` — which is only parsed once a user signs in and
enters a room — would ship with a broken `{StaticResource}` unseen. It constructs each
window on an **STA thread** with the `Styles/*.xaml` dictionaries loaded by **explicit
`pack://` URIs** (App.xaml's own `Source` values are relative and resolve against the
entry assembly, which under a test host is the runner, not the launcher) and App.xaml's
INLINE resources — the FontSize scale and the font families — recreated by hand, since
they live in no dictionary file. It also builds `MatchResultCard`, which is assembled in
code and therefore checked by nothing at compile time; that test caught two tokens that
were never added, in a card that is only built when a real match ends. **Add a case here
whenever you add a window or a code-built card** — a green build is not evidence either
one loads.
**It now also constructs `MultiplayerTab` itself**, which is the broadest and cheapest guard
in the file: that one line parses every `{StaticResource}` in the largest XAML in the
launcher and then runs `ApplyStrings` over dozens of named elements. It is the only
automated cover for a resource reached by XAML alone and by no code-built card. The tab does
live inside `MainWindow`, so the smoke-launch would catch it too — but **the smoke test
cannot run while a launcher is already open**: the single-instance guard makes the second
process exit successfully having parsed nothing, which looks exactly like a pass.

**Every STA test thread goes through `StaTestThread.Run`, which closes the thread's windows and
shuts its dispatcher down before the thread ends — never write a bare `new Thread(...)` STA helper
again.** Without it roughly one full run in three ABORTED: a shown window's HWND outlived the thread
that created it, Windows destroyed it during thread teardown, and WPF's subclassed window procedure
ran after the managed thread was gone (`NullReferenceException at Thread.get_CurrentThread()` in
`HwndSubclass.SubclassWndProc`). **The run still printed "passed", with forty or fifty fewer tests
than it has** — the same "the total is the symptom" trap the install-dialog note describes. It
always died inside `TrayStartParkingTests`, the one class that `.Show()`s real windows. The cost is
time, measured: the suite went from ~6 s to ~21 s, because tearing a dispatcher down is not free —
worth it for a run whose result can be believed. `DialogXamlTests.RunOnStaThread`,
`WorkshopAndAddonsLayoutTests.RunOnStaThread` and `RevealTextTests.RunSta` all delegate to it.
The same investigation fixed the two `TrayStartParkingTests` that failed in a full run and passed
alone: Windows puts a shown window on whole DEVICE pixels, so 474.4 DIP at 140 % came back as
474.286 once an earlier test had made the process per-monitor aware. They compare within one DIP.

Everything UI / install-pipeline still needs a **manual smoke test on Windows**.
Two cheap gates beyond a green build:
- **Smoke-launch** — a green build does NOT prove the app starts: a
  `{StaticResource}` that fails to resolve throws at *runtime*, not compile (this
  bit us once with `RadiusMd`). Run `dotnet
  bin/Release/net8.0-windows/Aoe3ModLauncher.dll` for ~10 s — it stays up
  (timeout-kill = OK) or prints the unhandled exception + stack. **The `.exe` now
  runs `asInvoker` (no UAC), so you can run it directly**; running the `.dll` via
  the dotnet host still works and keeps stdout in the current shell for capturing
  startup crashes. (Before the auto-start fix the `.exe` was
  `requireAdministrator` and needed the `.dll` route to avoid the UAC prompt — see
  the run-in-background gotcha.)
  **⚠ A dev build must never self-update, and it no longer can.** A dev build carries no
  `-Version` stamp, so its informational tag (`v1.0.14`) reads as older than the newest
  release; `StartupUpdateGate` used to apply the unattended self-update to it, downloading
  the SHIPPED `.exe` over `bin/Release/net8.0-windows/Aoe3ModLauncher.exe` and relaunching
  it — the run then reported on the released binary, not yours (measured: a 289 KB apphost
  replaced by a 178 MB release asset mid-test). **The rule now: anything running out of a
  build output is exempt, in any configuration, started any way** —
  `LauncherUpdateGate.IsDeveloperBuild` recognises it from the `*.deps.json` +
  `*.runtimeconfig.json` the published single-file build does not have — **AND, since the
  second report, from the executable being a STUB.** Both files are also what "Install on this
  PC" copies to the canonical folder from a framework-dependent build, and every self-update
  since then swapped in the single-file bundle beside them and removed nothing (measured on the
  maintainer's own `%LocalAppData%\Programs\Aoe3ModLauncher\`: a 178 MB exe next to a July
  `deps.json`/`runtimeconfig.json`/`.dll`). Read by the files alone, the auto-started copy was a
  developer build — no unattended update, no multiplayer gate, and a log line saying so that was
  false. So the gate takes the process exe's size too (`App.s_processExeLength`, read once): a
  bundle above `SelfInstallService.SelfContainedMinBytes` (50 MiB, now `internal` and shared,
  not copied) is a release whatever sits beside it, while the apphost (~0.3 MB) and
  `dotnet.exe` under the smoke test (~0.15 MB) stay "developer". An unreadable size is
  `long.MaxValue`, the player side. And `LauncherUpdateService.CleanupOldVersion` deletes those
  leftovers at every startup of a bundle (below, under `Install()`). `--no-update-gate`
  (`LauncherUpdateGate.BypassArgument`) still works and is still worth passing as a belt, but
  forgetting it is no longer destructive. Either way the log says `Startup auto-update: not
  checking - Bypassed.`, and `Multiplayer will not close for a pending update: a developer
  build.` — **if neither line is there, no way out was true**, which is the oracle that found
  this in the first place.
- **Install** — the installer can produce a broken-but-"successful" result
  (missing base game), so a real install needs an actual AoE3 + payload download;
  the integrity gate (below) is the in-process backstop.

## Design handoffs: follow the reference 100%

**When a design handoff is in play, match it exactly — colours, sizes, spacing,
weights, and what is present or absent.** Standing instruction from the maintainer,
after a first pass that kept the old bar background, kept icons the reference didn't
have, and substituted "close enough" values. The result read as a different design
and had to be redone. Assume every value in the reference is deliberate.

Two consequences worth stating, because they are what went wrong:
- **"I kept the existing X" is not a neutral choice.** Leaving the old title-bar
  background was the single biggest reason the bar didn't look like the mockup, and it
  was invisible in a diff because nothing changed.
- **Read the prototype, not only the README.** The prose spec omitted values the
  markup carries (the chip's muted `#a9cbb9` address text isn't in the token table).
  `docs/design/design_handoff_multiplayer_ui/Launcher Multiplayer.dc.html` has the real
  numbers; grep it for the element you're building.

**Deviate only where the platform makes fidelity impossible**, and then say so rather
than silently approximating. The two known cases so far: WPF's `TextBlock` has **no
letter-spacing** at all (faking it with thin spaces breaks `CharacterEllipsis` on
localized text), and a CSS `border-radius: 999px` is a clamped-to-50% idiom that WPF
renders as a distorted ellipse — a pill needs an explicit half-height radius. A house
rule was NOT such a case either — until it was, on the third asking. The type scale's
13px floor was raised against the handoff's 11.5 twice and overruled twice; the third
time it came from the OTHER direction ("still looks small", about the shipped surface)
and the multiplayer sizes went to the floor. **What survives those two refusals is the
ORDER they established:** fidelity first, and a deviation only once the reference has had
a fair run and something concrete is wrong with it. Two cheaper remedies were spent first
— the text ramp was re-coloured to clear 4.5:1 so the sizes would not have to move, and
magnifying the whole surface through `UiScale` was tried and rejected on sight.
**And then it went round a FOURTH time and back to the reference**, because a lever that did
not exist before arrived: `Services/TextScale.cs`, a launcher-wide text-size setting that
multiplies the type and nothing else. So the fidelity-first order held after all — the
deviation was a stand-in for a fix nobody had built yet, and it lasted exactly as long as that
was true.
**The fifth and sixth turns were about the DEFAULT rather than the numbers, and they cancel —
but each was right about something, so both are worth keeping.** The setting shipped defaulting
to "Automatic", which resolves to 115 % on a 32" desktop: on the very machine the complaints
came from it silently multiplied the just-restored handoff values back to where they had been,
and a default that undoes the change it exists to enable is not a default. So it went to `100`.
**That lasted one round, because the curve only ever RAISES.** With the default at 100 it is the
SMALL screens that end up on the smallest type in the launcher — 11.5 px labels, 9.5 px captions
— which is the size this very bullet calls unreadable at 125/150 %. A big monitor showing more
than the reference asks for is a smaller failure than a laptop showing less than anyone can
read, so Automatic is the default again. Its floor of 1.0 was questioned in the same argument
and kept deliberately; the machine-by-machine table that decision was taken on is in
`TextScaleTests`.
**Then the curve itself came down a step, and that is the only move in this whole argument that
was settled by LOOKING rather than by arithmetic.** 115 % was derived — it is exactly what
returns a 32" to the size it showed before the tokens were reverted. Shipped to that machine,
13.2 px read as too big. The 29-34" band is **1.10** now and the band above it **1.20**;
`MaxFactor` stays 1.25, because that is the ceiling of the SETTING (the dropdown offers an
explicit 125 %) and not of the curve. Every earlier version of these numbers was argued in the
abstract, which is worth more than the numbers.
**And moving that default reached NOBODY until a second change landed, which is the part worth
remembering: a value nobody chose is not a setting.** Every `LauncherConfig` property is
serialised on the first `Save()`, and Save runs constantly, so the 100 default was stamped into
every config that ran that one build within minutes — indistinguishable from a choice. Moving
the default back changed nothing on those machines, and the setting looked broken while doing
exactly what it said. So `TextScaleExplicitlyChosen` (set ONLY when the value in Settings
actually changes, the same rule `LanguageExplicitlyChosen` follows) now gates it: until then the
config FOLLOWS `DefaultTextScale`, and `LauncherConfig.EffectiveTextScale` is what every reader
uses — never the raw `TextScale`. `App.OnStartup` reads both keys out of the JSON and resolves
them through the SAME `LauncherConfig.ResolveTextScale`, because that method having its own
simpler copy of the rule is what caused the previous bug in this same pair. See `MpLabelSize` in `Tokens.xaml`, which carries the full history.

**There are SIX handoffs in `docs/` and they cover different screens** (indexed, with why
they are kept and why they are in Spanish, in `docs/design/design_handoff_README.md`)**.**
`design_handoff_multiplayer_ui/` is Rooms, Create-room, the lobby and the in-game surface;
`design_handoff_ranking_historial_perfil/` (options 3a/3b/3c) is Clasificación, Historial and
Perfil; `design_handoff_ajustes_y_taller/` (4a-4d, 5a-5d, 6a) is Launcher settings, Mod
settings and the Workshop; `design_handoff_dialogos/` (12a-12c, 13a-13e) is the Radmin
assistant, Create-room, New-tournament and the Discord sign-in. `design_generar_parche/` (18a-18b) is the delta-patch generator and
`design_publicar_e_instalar/` (20a-20c, 19a-19b) is the publish wizard and the
install-folder dialog, and `design_archivos_antivirus/` (49a-49d, 48a-48c) is the LOCAL FILES
tab, the uninstall window and the antivirus exclusion dialog (where it was not followed, and
why, is in the index). (The count above predates the later folders; the index lists them all.)
Read the `.html` prototype in
any of them, not only its README — the prose omits values the markup carries. Where the second one was deliberately NOT followed
(the PROVISIONAL tag in the ladder, the filter pills that filter nothing, the Revancha button),
the reasons are in `.claude/rules/multiplayer.md` rather than here.

**The third handoff contradicts ITSELF in two places, and the prototype wins both times —
which is the strongest argument yet for the "read the markup, not only the prose" rule.**
(1) `SPEC-1`'s §4b describes GRABACIÓN / LANZAMIENTO / RED (a P2P port, a ping setting, launch
arguments); the prototype's 4b shows GRABACIÓN / CLASIFICACIÓN instead. The prototype is also
the only one of the two that could be built — three of the four things the prose asks for do
not exist anywhere in `LauncherConfig`. (2) `SPEC-3` twice says the Workshop's action becomes
`Instalar` / `Actualizar` / `Jugar`, while its OWN opening rule, the prototype's 6a and this
file all say the Workshop never installs and the button is collection membership. Following the
prose there would have duplicated the install state machine. When a reference disagrees with
itself, the markup is the version somebody actually looked at.

**The FOURTH handoff is the one where the reference was overruled most, and every case is
worth keeping because none of them was a matter of taste.**
(1) **`CreateLobbyDialog`'s FORMAT block stays visible.** The spec asks for it to collapse
while "Sala competitiva" is unticked. This dialog already shipped that version and reverted
it, with the reason in the code: *"ALWAYS VISIBLE. It used to appear only once the box was
ticked, which made one decision take two steps and jumped the dialog's height."* Pressing a
format is now how a room is declared competitive, and two tests pin it. The handoff's author
could not have known; the four other points of 13a/13b were taken.
(2) **The room dialog stays `Width="596"`** against a prototype drawn at 470 — because the
spec says in its own words that it *did not check* the widths, while the Radmin window in the
same package IS drawn at its real 430. Where the author had a measurement they used it, so a
number they say they guessed is not a value to honour.
(3) **The sign-in dialog keeps the GOLD palette.** The prototype re-skins it navy; the
maintainer chose to keep it, because outside Multiplayer that is the launcher's chrome. Its
four substantive fixes were all taken. `ChromeLinkButton` exists because of this: a link in
that palette, since `MpLinkButton` is blue for the tab it belongs to.
(4) **Section labels unified at `MpLabelSize` (11.5), not `MpSectionLabelSize` (9.5)** — the
handoff contradicts itself, prose against markup, and the rule above settles it: the markup is
the version somebody looked at. So the tournament dialog came UP to the room dialog's size
rather than the reverse.

## Important gotchas

- **The Library and the Workshop are ONE tab now (design 68a, `docs/design/design_base_launcher`), and this
  SUPERSEDES several bullets below that still describe the old screens.** `TopTabMods` is hidden and
  `SwitchTopTab(TopTab.Mods)` lands on the Library, so the Workshop rules below ("the Workshop never
  installs", the 86-px row, "See in Library") describe a control nobody reaches: installing starts
  from the same button as playing, and a catalog mod is selected in the list like any other.
  `MainWindow.Library.cs` draws it; the install, update, repair and check code did not move.
  `Controls/ModRail` is the list, `Services/LibraryList` the pure rules (groups, filters,
  `LibraryMetrics` for the prototype's `clamp()`s, `HeroCover`, `LibraryStatus`), `Services/ModTheme`
  paints the selected mod's colour into `Application.Resources` (the `Mod*` brushes; menus and
  panels of the launcher itself never read them) and `Services/GlassTheme` the transparency level.
  Things worth knowing, each of which cost a round:
  (1) **The cover runs behind the title bar and the tabs**, so it lives in `LibraryBackdrop`, a child
  of the window's root grid, and `DashboardBgFill` is no longer inside `PlayView`. The hero is CSS
  `center 25%/cover` through a computed `Viewbox` (`HeroCover`): the old `Stretch.Fill`, and the
  paragraph below explaining why, are gone. The hero brushes are therefore NOT frozen.
  **What a picture costs is a decode, and it is outside the managed heap.** An image left behind
  stays in memory until a collection a launcher at rest may not run for hours, so the cover is read
  ONCE: `HeroBrushFor` keeps the last `HeroCacheSize` (4) covers with their blurred copies, so going
  back to a recent mod decodes nothing (`ForgetHeroBrush` when a revalidation replaces a file; a
  remote cover leaves the list if its download fails), and `ModAssetCacheService.PrimeHeroPaths`
  finds the file on disk before the first paint. Without those two every launch downloaded the picture it already had and
  decoded it three times, 24 MB of the 230 at idle. `TryLoadTileImage` takes the width it is drawn
  at (`IconDecodeWidth`, `StripDecodeWidth`), because that cache lives as long as the process and a
  catalog icon is often 1024 px. `BitmapScalingMode` on the cover is NOT the lever: Linear measured
  the same as HighQuality.
  (2) **The glass is one image blurred once** (`BuildBlurredCover`, 320 px wide) in
  `LibraryBlurLayer`, clipped to the panels by `UpdateLibraryBlurClip`; never a live `BlurEffect`
  behind them. The panels are SIBLINGS of the backdrop, so the clip needs `TransformToVisual`:
  `TransformToAncestor` throws, and the `catch` beside it would hide that as "no blur".
  (3) **The hero stopped being a transform:** `UiScale.Attach(HeroContentGrid, …)` is gone, the cover
  reflows, and `HeroContentGrid` is a plain StackPanel that keeps the name. Everything `Dashboard*` the
  code writes to kept its name, including elements that are now collapsed (`DashboardChangeModButton`,
  the speed/ETA labels), because the operation code still assigns them.
  (4) **The primary button and the status line:** `_statusMessage` used to live in the idle progress
  strip, which no longer exists. A message a player should read goes to `LibraryStatusLine`; the
  ones the chip above the title already says are filtered by `LibraryStatus.IsRoutine`
  (`RoutineStatusTemplates`). A new routine status must be added there or it appears under the
  buttons. `LibraryCaption` replaces the legacy text; Stop coercion in `SetPrimaryAction` still runs first.
  **Switching mods is measured (`MODSWITCH  a -> b  N ms`, click to frame; `MODSWITCH-PHASES` only
  when a switch took 200 ms or more).** What a first visit waited for was the mod's network check
  (0.3-3.4 s), so `PrefetchInstalledChecksAsync` checks every installed mod once in the background
  after the window is shown, into the same `_checkResultCache` a second visit reads; every
  invalidation goes through `ForgetCheckResult`, whose counter makes a prefetch that overlapped an
  install or update throw its answer away. Measured: 6-12 ms a switch afterwards, 40 ms when the
  cover is not in the cache yet.
  (5) **A refresh is coalesced and keyed** (`ScheduleLibraryRefresh`, `_libraryRailKey`,
  `_libraryCoverKey`): a mod switch asks for several, and rebuilding the list each time was a
  three-second LAYOUT STORM. `ModRail.UpdateOperation` is what a progress tick calls; it never rebuilds.
  **A list never drawn is drawn when the player SWITCHES to the Library, not only on a resize**
  (`SwitchTopTab` → `ApplyLibraryLayout` while `!_libraryRailEverDrawn`, 2026-11-19): a launcher
  opened on another tab refreshes the rail only while the page is hidden (width 0, so nothing is
  drawn), and the page comes back at the size it had before, which raises no `SizeChanged` — the list
  stayed EMPTY until a resize. Not an `IsVisibleChanged` hook: that also fired for the instant the
  Library shows while a launcher opens elsewhere, laying out a page nobody saw. Routine status lines are recognised in BOTH languages (`RoutineStatusTemplates`), or a
  language switch shows an old "Juego cerrado." under Play. Pinned by `LibraryLiveSwitchTests`.
  **The selected mod is NOT in the rail key**: a switch calls `ModRail.Select`, which moves the highlight
  on the rows already built; the filter pills are keyed too (`_libraryFiltersKey`) and `ModTheme.Apply`
  returns at once for the colour already applied. Together they took a repeated switch from 53-81 ms
  to 30-51 ms, click to settled frame (`MODSWITCH … settled`).
  **The rail's Updates badge comes from the LAST check before this session's has answered**
  (`UpdateVerdict.HasUpdateFromLastKnown`, the no-cache branch of `BuildModRowState`): every mod
  used to read "up to date" until the network replied, though both tags were on disk. GitHubReleases
  only, a cached latest only from the SAME repository, and a follow-latest mod with nothing learned
  says nothing — its approved tag is an offline seed, and reading it as "the latest" called a player
  on a newer release (Improvement Mod 24.07 against approved 19.07) out of date; the sweep found it.
  The real check replaces it. Pinned by `UpdateVerdictTests`. **`IsProfileInstalledLocally`
  remembers its answer for 60 s** per mod and path (`_installedMemo`): a rail repaint asked the disk
  for every mod each time. `ForgetCheckResult` forgets the entry, so installs, updates and
  uninstalls are seen at once.
  **Folded, the list still says which mods are the catalog** (`ModRail.BuildFolded`): a rule parts
  every two groups, its tooltip names the group below on a 12-px hover area (a tooltip on the 1-px
  line could never be reached), and catalog icons sit at `CatalogTileOpacity` (.55) except on the
  selected tile and under the pointer. The fold arrows are DRAWN (`ModRail.Chevrons`, a fixed 8x7
  path), not the characters `«` `»`: as text they were reported sitting high in the button until the
  window settled. Pinned in `LibraryViewTests`.
  (6) **Chrome.xaml gives every ScrollViewer `Padding="0,0,8,0"`**, and it silently crops anything laid
  out to a known width: the folded tiles lost 13 px until the padding was given back.
  (7) **Header:** title bar 40 and nav 56 in BOTH layouts; the old compact heights (34 / 42) and the
  `NavTabButtonCompact` swap below are history. The main bar carries the mod's tint (`ModTitleBar`)
  **in the Library only**: `SwitchTopTab` points it back at `GlassTitleBar` on every other tab, where
  the tint used to stay behind; secondary windows keep one uniform colour (BASE.md). The tab
  underline follows the same rule (the button's `BorderBrush`, set in `SwitchTopTab`), and the quick
  match's button is the launcher's blue (2026-11-14): outside the Library nothing follows the mod open
  there (`OutsideLibraryColourTests`). **No line between the title bar and the tabs**
  (`TitleBar.ShowBottomLine="False"`; every other window keeps its bar's line), and the
  launcher-update pill is in the title bar beside the bell (title-bar column 4, hit-testable in the
  caption region), where the maintainer wants it rather than where 77k drew it.
  (8) **`--preview-library=updating|installing|stopped`** paints the download states with nothing
  downloading, in the harness only. `tools/testbed/sweep_library.py` presses every control of the
  screen on the real launcher.
  (9) **The pictures under the buttons are `ModProfile.ResolveGallerySources`**: the screenshots, else
  the cover and the banner (as 68a draws them), never a single picture; the viewer animates a GIF.
  The hero column is a star column capped at 1000, so the progress card reaches its 660.
  (10) **The four type sizes `LibraryMetrics` computes follow the text-size setting**
  (`TextScale.CurrentFactor`); the geometry does not, as with every font token.
  (11) **The Play button is the same width in every state** (2026-11-18, a rule on top of 68a, which
  states none): `LibraryMetrics.PlayWidth = clamp(220, 11.5 % of the window, 280)`, applied as
  `DashboardPlayButton.MinWidth` in `ApplyLibraryLayout` — `MinWidth`, never `Width`, so a caption
  that outgrows it at 125 % text widens the button instead of being cut. Geometry: it does not follow
  the text size. Pinned by `LibraryViewTests.ThePlayButtonIsTheSameWidthInEveryState`.
  **MainWindow's XAML is parsed by no unit test**, so a broken value there passes the whole suite and
  dies on launch (a `Margin="11%"` did exactly that): launch it with the testbed before calling a
  change to that file done.

- **Screens 73, 74, 77, 78 and 79 of `docs/design/design_base_launcher` SUPERSEDE these claims further
  down.** `PublishModDialog` is no longer fixed at 760: it has the settings chassis, a list of steps
  on the left, and `Controls/FieldRowPanel` rows. `InstallFolderDialog` now BLOCKS Install when the
  space estimate is short instead of warning, and shows paths through `Controls/PathLinePanel` and
  `PathDisplay.SplitWhole` (`SplitForDisplay` is gone). `LauncherUpdateDialog` warns about space
  inside itself rather than through `DiskSpacePrompt`, and its "ready" state lives in
  `LauncherUpdateService.MarkStaged`, one session only because `CleanupOldVersion` sweeps the staged
  file. The Radmin assistant has THREE steps and installs Radmin itself. `--preview-dialog=` also
  takes `launcherupdate:*`, `installfolder:*`, `radmin:*`, `publish:<step>`, `updatepill:*`, `bar:*`.

- **Screen 87 of `docs/design/design_base_launcher_2` SUPERSEDES what this file says about the room window**
  (the left-column Start doubling as Cancel, `InGameOverlay` in the left column, the sub-header strip
  with its stats, `RoomInfoCard`, the "chat always reachable" layout still holds). The chassis is
  `ModDialogChrome.AttachRoom`, the buttons are `RoomFooterState`, the rest of the rules are in
  `.claude/rules/multiplayer.md`. `--demo-room=87a..87l` and `87live` open each state, and
  `testbed.py check` with `--title` now resizes that window instead of the launcher behind it.
  **Screen 85 is that same window in tournament mode** (`LobbyWindow.TournamentMode`, set when the
  room has a `TournamentRoomContext`): `--demo-room=85a..85i`. Sample rooms disconnect their
  buttons, so pressing one there proves nothing.

- **Screen 88 of `docs/design/design_base_launcher_2` SUPERSEDES what this file says about the create-room
  dialog** (`CompetitiveCheck`, the format row that is always visible, the 596 width, the eight
  seats it opened on, the summary line). The type is one row (`_kind`, Casual or a format, kept in
  `LauncherConfig.LastRoomKind`), a suggestion REPLACES the name, and the footer names what stops
  the room before the click. `Controls/SegmentRow` is the segmented row of the creation dialogs.
  `ModDialogChrome.AttachPicked` is the chassis of a window whose mod is picked inside it: it can
  run again, and `FrostCards` shows a once-blurred copy of the image under the cards.
  `TitleBar.PlainTitle` is the Segoe title of the room window; **screen 81, the new-tournament window,
  keeps the serif** and passes `topGlow: true` to `AttachPicked` (its image, fade and glow are not 88's).
  A layer of that chassis may never carry a `Height` it does not need: it spans the window, so in a
  `SizeToContent` dialog it is a floor (the glow's 580 px made 81a 85 px too tall). `SegmentRow.Raised`
  and `Controls/ModSearchPopup` are 81's. **Design 108 (docs/design/design_14nov) re-lays 81 out:** 780 wide,
  the tournament on the left and the registration on the right at one height, teams and the summary
  strip under them, and the choices with a sentence as `Controls/OptionRows` (circle, title, meaning
  inside the row). **A choice never changes weight or size when picked** — fill, rim and a blurred
  glow sibling (`ChoiceGlow.Brush`) say it — and a raised segment has `MinHeight`, never `Height`:
  bold "First come, first served" ran past its box in English. Pinned by `NewTournamentLayoutTests`.
  `--preview-dialog=newtournament:a|b|c|soi|pick`, and
  `--preview-dialog=enroll:a..l` for 82, the enrol window (`EnrollDialog` + the pure
  `Services/Multiplayer/EnrollView`), and `--preview-dialog=teams:a..m` for 83, My teams
  (`MyTeamsWindow` + the pure `Services/Multiplayer/MyTeamsView`). `teams:l` is the toast: the
  desktop card lands on the primary monitor, not the test one. The room NAME stays
  the English network value of `RoomTitleProposal`, against the prototype's Spanish samples.

- **Screen 80 of `docs/design/design_base_launcher_2` SUPERSEDES what this file says about the Tournaments
  subtab** (the action bar, the entrant table with its `⋯` column, the tournament header). The page is
  `MultiplayerTab.TournamentsPage.cs` over the pure `Services/Multiplayer/TournamentPage`, with the
  mod's cover behind it (`MainWindow.TournamentBackdrop.cs`); the rules are in
  `.claude/rules/multiplayer.md` (TOURNAMENTS). `--demo-tournaments=big32` is the 32-place draw.
  `Controls/FlexLine` is a wrapping row whose `Spring` child takes what is left of its line (CSS
  flex-wrap), and `AutoFillPanel` is `repeat(auto-fill, minmax())`.

- **Screen 86 of `docs/design/design_base_launcher_2` SUPERSEDES what this file says about the Rooms page**
  (the rooms table with its sort arrows and capacity bars, the rank badge in the host cell, design 66's
  green/blue/amber action buttons, the refresh icon, the "Find a 1v1 match" button in the list header,
  the 58/54-px rows). One row per room (`Controls/MultiplayerTab.RoomRows.cs`): icon, name over chips,
  host over "1630 ELO" or "En posicionamiento 3/10", players, the ping to the host over Radmin (only
  with a server that publishes hosts' addresses), and ONE action decided by the pure
  `Services/Multiplayer/RoomActionRule`, which also groups the list under PUEDES ENTRAR / EN PARTIDA /
  NO DISPONIBLES AHORA. The quick match is a one-line bar above the list with a mod picker and a
  Rated / Casual / Either segment (`MultiplayerTab.QuickCard.cs` over
  `Services/Multiplayer/QuickCardView`; 2026-11-10, over 86's card), and the host cell wears his photo
  and rank badge again (also 2026-11-10). The rules are in `.claude/rules/multiplayer.md` (ROOMS PAGE).
  `--demo-rooms=86a..86e` (and a Settings → Developer row) paints it with sample rooms; buttons there
  say what they would do instead of doing it. **The rows' LOOK is design 104a since 2026-11-11**
  (`docs/design/design_salas_filas`): raised cards tinted with their group's colour, the headings as a bar,
  seat dots and four signal bars; see the 104a bullet in `.claude/rules/multiplayer.md`.

- **Screen 93 of `docs/design/design_base_launcher_2` SUPERSEDES what this file and `multiplayer.md` say about
  the Clasificación page** (the pinned copy of the viewer's row, the plain hairline rows, the page title
  and its "How ranks work" button, the uppercase cards of Highlights). The first three stand on a
  podium (`Controls/MultiplayerTab.RankingPodium.cs`), the table starts at the fourth under a heading
  per age, players being placed are its last group, and "Your position" sits over "Latest matches" in
  the side column; the pure rules are `Services/Multiplayer/RankingView.cs` (`RankingGroups`,
  `YourStandingView`, `RankingPodiumFluid`, `RankAgeColors`). `--demo-elo=93a..93f` opens each block.
  Going back to the subtab draws nothing unless something moved (`RenderRankingIfChanged`), and a
  looping light that is not a badge asks `RankBadge.MayRunOn` and listens to
  `RankBadge.RunConditionsChanged`. The rules are in `.claude/rules/multiplayer.md` (RANKING PAGE).

- **Menus have real glass now: `Controls/PopupGlass`.** Over the cover a menu is painted with the
  piece of the blurred cover under it, then the SAME layers a panel has between the cover and itself
  (`LibraryOverlays()`: the side shade, the two gradients, the mod's wash, each sampled at the menu's
  place), then the panel's tint (`Spec.Panel`) and `PopupGlass.Denser` on top — the panel's glass,
  only more opaque. With the cover and its own tint alone it read lighter and warmer than the list it
  opened over (reported); `PopupGlassTests.THE_ONE_THAT_MATTERS_AMenuIsThePanelsGlassOnlyDenser`
  renders both over a warm picture at all three levels. This supersedes the "denser than the design"
  note below while a cover is on screen; with none, `Spec.Floating` stays.

- **ONE transparency logic for the whole launcher (2026-11-11) — `GlassTheme.Apply(level,
  reducedEffects)`.** Seven brushes followed the level and ~15 more surfaces of the same kind had an
  alpha of their own, so changing the level moved the list and left the tab bar, the search box and
  the chips beside it as they were. Every translucent surface that is not a panel/tile/menu/footer/
  title bar is now in `GlassTheme.Followers` (key, base navy, its alpha at Media, inset or not): at
  Media each keeps exactly the value the XAML declares (pinned), Solid lifts it to the panel's .86
  (an INSET — a dark well inside a card — keeps its own, or a search box turns black), Maximum lowers
  it as the panel is lowered. **"Effects: reduced" makes every glass opaque** (`GlassTheme.Settle`:
  the colour it would show over the page's navy, solid), as BASE.md asks; `GlassTheme.IsReduced` is
  the one rule for "reduced", read by the Library and by App before the first window. The tooltip,
  the toned toast and the alert card wear the floating glass (`GlassMenu` / `LibraryMenuBg`) — the
  tooltip was a warm grey of its own. **`GlassConsistencyTests` fails on any translucent navy fill
  written by hand in XAML** (veils behind an overlay are listed by name): that is how a surface stops
  following, and nothing on screen says so until somebody changes the level. Adding a translucent
  surface means adding its key to `Followers`.
  **Outside the Library the window has a page behind its three rows** (`NeutralBackdrop` in
  `MainWindow.xaml`: `MpAppBg` and design 86's two glows, `MpPageGlowTop`/`MpPageGlowBottom`, which
  Solid and reduced effects leave out). The window's own background is the near-black `BgBase`, and
  with the Library's cover collapsed the bars showed it through, so they read as solid. `TabRootGrid`
  is transparent and the sub-bar keeps `RmSubBarBg` with or without a tournament cover
  (`SetCoverBehind` used to switch it to solid `MpPanel`); the Multiplayer page panels (quick match,
  rooms, activity, chat, the Matches filter bar, the profile cards) wear `GlassPanel`, as design 86's
  `gBg` does.

- **A mod with no `accentColor` gets a colour of its own — `Services/ModAccentResolver`.** It used to
  be one fixed `#3a8cd9` for all of them. Declared stays declared (`ModProfile.AccentDeclared`, never
  replaced). Otherwise the colour of its icon, once the rail has decoded it (`LearnAccentFromArt`, no
  extra download): `Candidates` gives up to three peaks of the image's hues weighted by saturation, and
  `Pick` takes the first no other mod already wears — AoE3 icons are mostly GOLD, so the first peak is
  gold for nearly every mod; measured on the catalog's icons, the second one is often the mod's own
  (Age of Dynasties' teal, Hundred Days' olive, King's Return's red). It is kept in
  `AppPaths.DataDir\accent-cache.json` keyed by the image's address, so the next session opens in it.
  Until then, and for an icon with no colour, `AssignFallbackAccents` gives each such mod a hue by the
  golden angle in id order, skipping hues a declared colour holds. The *Publish my mod* wizard has
  "From an image…" beside the colour field, so the colour can reach the catalog declared. Pinned by
  `ModAccentResolverTests`, where the black-and-white and declared cases are the point. Today every
  catalog mod declares its colour, so none of this shows until one does not. `ChromePopups.Track` also gives a shadowed popup room for its shadow: Placement already
  leaves a child's Margin out, so nothing moves and no offset compensates it.

- **Design 120 (`docs/design/design_campana`) SUPERSEDES what this file says about where the bell's panel
  opens and how its rows are marked** (a `Popup` at the bell, the per-kind glyph, `ModIconConverter`
  in a `NotificationList` template: the panel is `Controls/NotificationPanel`, in the window). It
  hangs from the bell: `MainWindow.PlaceNotificationPanel` measures the bell in the host
  (`TransformToVisual`, never a fixed margin — the update pill and the caption buttons change width)
  and sets the panel's margin, its `MaxHeight` and the tip's place, on open and from the host's
  `LayoutUpdated` only while it is open, writing only what changed. The rule is the pure
  `Services/NotificationPlacement` (right edge = the bell's, never under 12 from the left, 6 under
  the bar, up to 12 from the bottom, the tip hidden when the bell is no longer over the panel). The
  panel is top-aligned with no height of its own: the list is the star row, so it is as tall as its
  notices and scrolls only at the cap. `NotificationView.IsAboutTheLauncher` (new version, news)
  gets the launcher's icon through `IconFor`; marks, gear and the empty bell are PATHS in a
  `Viewbox` (`NotificationPanel.Drawn`), never characters. `--preview-dialog=bell:b|c|d` shows the
  sheet's three panels with sample notices that never reach the history. Pinned by
  `NotificationPlacementTests` and `NotificationPanelTests`
  (`THE_ONE_THAT_MATTERS_ThePanelIsAsTallAsItsNotices`).

- **Tab lag is measured: every click that changes the page writes `SWITCH  a -> b  N ms (first
  time|repeat)`** (`ScreenTrace.Clicked` + a one-frame `CompositionTarget.Rendering`, click to the
  frame handed over). **And `SETTLE  <page>  N ms after the click, K builds (M ms, worst W ms)`**
  counts the page rebuilds that follow (`ScreenTrace.PageBuilt`, from `RenderStatsTab`,
  `RenderRanking` and `PaintMatches`), because the lag on Statistics, Ranking and Matches came AFTER
  the first frame, as server answers landed: Statistics rebuilt itself five times on opening. See
  the "answers rebuild only what moved" bullet in `.claude/rules/multiplayer.md`. `perf switches` and `perf switchesfirst` drive every tab; the goals are 100 ms
  repeated and 250 ms the first time, and `compare` fails above them. `testbed.py check <name> --ref
  <prototype> --block <id> [--title T] -- <launch args>` opens the launcher and leaves prototype,
  launcher and difference side by side, at 1.25, in `out/check`.

- **Design 105 (`docs/design/design_avisos_flotantes`) SUPERSEDES what this file says about how a floating
  notice LOOKS** (the 🎮/📨 icon, "reuses `MpAlertOverlay`'s card look", the green primary button). Every
  `AppToast` card — in the launcher and on the desktop — is one `AppToast.Build`: a `ToastTone` (Ok,
  Info, Warn, Neutral), a `ToastIcon` that is a DRAWN pictogram from `Styles/Toasts.xaml` (a character
  is drawn black by Windows' symbol font and cannot take the tone — that was the bug), and buttons of a
  `ToastButton` kind: `Action` (blue, the notice asks you to act), `Join` (green, ONLY "Join") and
  `Solid` (everything else). `AppToast.ButtonKinds` keeps ONE coloured button per notice and draws any
  other solid; the coloured one sits at the right end. `ModId` puts the mod's icon in the tile with the
  pictogram as a badge; `Crest` a team's initials; `Important` (border and halo in the tone) is set by
  the two "your rival came in" notices only — `AppToastTests` counts it. Compact by the maintainer's
  call: 360 wide, not the design's 420 (see the design index). A card that closes by itself carries a
  3-px time bar; `ToastCountdown` pauses the bar AND the close under the pointer, and its clock is
  stopped through its controller. The shadow and the halo are clipped siblings, never an Effect over
  text. The desktop card is solid (`ToastDesktopBg`) and says "AoE3 Mod Launcher" over its content.
  Routing (`ShowAppToast`, `ToastRouting`, "Do not disturb") is unchanged. `--preview-toasts[=1|2|3]`
  shows them, waiting up to 15 s for the window to be in front, since routing sends every card to the
  desktop while nobody looks at the launcher.

- **Screen 103 of `docs/design/design_base_launcher_2` SUPERSEDES what this file says about small dialogs,
  popups and menus.** Every small dialog derives from `Controls/BaseDialog` (bar of 40, a tone tile
  beside a serif headline, a footer with Cancel beside the one primary button), whose
  `[ContentProperty("Body")]` is why a derived XAML can keep its x:Names while the window's `Content`
  is already filled. Escape and the ✕ are Cancel; Enter is the primary button except on
  `DialogTone.Destructive`, which also makes it red (`Answer` closes, tolerating a non-modal window).
  A dialog about a mod calls `UseMod`, tinted by that mod and not by the Library's. **There are no
  Windows message boxes**: `ThemedConfirmDialog.Ask` / `AskThreeWay` / `Notice`, with the technical
  text in `detail`. The two in `MultiplayerTab` stay because they answer inside `MainWindow.OnClosing`,
  and `SmallDialogTests.THE_ONE_THAT_MATTERS_NoWindowsMessageBoxOutsideTheClosingPath` counts them.
  **A bare `ContextMenu` IS themed now**: `Styles/Dialogs.xaml` declares the implicit styles. Header
  popovers use `BuildSettingsRow` (32 px, no icons, a subtitle became a tooltip). Menus, popovers and
  toasts follow the glass level through `GlassTheme.FloatingKeys`, with `Spec.Floating` denser than
  the design's numbers: those assume a blur WPF cannot do behind a popup. `--preview-dialog=small:a..o`
  paints each one. The two-tone rim below is now a single 1-px rim. The dialog's two glows are in
  PIXELS (`BaseDialog.PaintGlow`, 520×340 and 420×300 as drawn), not relative to the window, which
  in a small dialog reaches far less than the design does.

- **Screen 71 of `docs/design/design_base_launcher` SUPERSEDES these claims further down.** LOCAL FILES is
  one card of copies with the copy in use first (no longer ordered by folder), and the other copies
  carry "Use this one" plus a ⋯ menu (`BuildCopyMenu`). The two-step "Something not working?" card is
  gone: Verify lives in General, and Share diagnostics, logs and Discord live only in the rail, which
  is where the search's two results now point. "Change mod folder" left the window (Choose folder
  adds a copy instead). The language cards, addon cards, decks and statistics are rows on `SetCard`,
  built with `ModRow` / `Controls/ModChips`; a whole language card is no longer a button. Deck tiles
  are number + 34-px art + name, by the maintainer's decision against the prototype, and the art loads
  only when the section opens. Flags and small card art stayed in Statistics and the Profile. After
  "Use this one" or "Choose folder" the row pulses (`PulseActiveRow`, `Pulse`), since the copy in use
  jumps to the top. `LocalGameCards.BuildHumanGameRow` / `BuildAiGameRow` are the mod
  window's; the Profile keeps the cards. `UiToggleOn` lets a window colour its switches.

- **A test class that calls `Strings.SetLanguage` must carry `[Collection("wpf-and-language")]`.**
  Without it the class races every other language test: a full run fails now and then, and the test
  passes alone. `DialogXamlTests.EnsureResources` also seals every style on the thread that parsed
  it, because an unsealed style throws on any other thread.

- **AssemblyName ≠ RootNamespace, on purpose.** The shipped binary is
  `Aoe3ModLauncher.exe` (`<AssemblyName>`), but every file's namespace and
  `using` is `WarsOfLibertyLauncher` (`<RootNamespace>`). This mismatch is
  intentional — do not "fix" it by renaming namespaces.

- **Adding a mod is a DATA change, never a code change.** A catalogue entry gives a profile
  its id, name, icon, executable and version probes, and every surface that draws a mod goes
  through `ResolveModDisplayName` / `ResolveRoomModIcon` or asks the registry by id. If you
  are about to type a mod id into a `switch`, an `if`, or a lookup table, that is the bug.
  The multiplayer half of this — `GET /stats/mods`, the statistics picker, and the card-name
  resolver that takes a mod id and nothing else — is written up in
  `.claude/rules/multiplayer.md` under "ADDING A MOD IS A DATA CHANGE", and pinned by
  `DeckCardNamesTests`, which walks the whole of `ModRegistry.All`.

- **Catalog artwork must reuse the mod's original material.** The maintainer rejected
  newly invented AI illustrations for The Ancient Age. Use supplied artwork/logos,
  ordinary cropping, resizing and restrained sharpening; do not redraw or synthesize
  scenes, people or details. Preserve source files and record the original asset used.

- **Multiplayer / lobby / Radmin / global chat / Discord-announcement gotchas live in
  `.claude/rules/multiplayer.md`.** They load automatically when you work on the
  multiplayer surface (`MultiplayerTab`, `LobbyWindow`, `Services/Multiplayer/**`,
  `Radmin*`, `TauntService`, `AppToast`, `MpAlertOverlay`) instead of costing every
  session. **Update multiplayer invariants THERE, in the same change** — the
  "document it as you change it" rule is unchanged, only the file moved. Rules that
  merely touch multiplayer but apply more broadly stayed in this file.

- **Optional community ADDON gotchas live in `.claude/rules/addons.md`.** They load
  automatically when you work on the addon surface (`Services/Addon*`,
  `HeavenDownloader`, `NsisExtractor`, `Models/AddonManifest`, the ADDONS tab in
  `ModPropertiesDialog`) instead of costing every session. **Update addon invariants
  THERE, in the same change** — the "document it as you change it" rule is unchanged,
  only the file differs. Rules that merely touch addons but apply more broadly stay in
  this file. The short version, because it constrains code you may touch from
  elsewhere: an addon may **never** write the three identity files
  (`data\protoy.xml` / `techtreey.xml` / `stringtabley.xml` — version detection and the
  MP fingerprint both read them), applying one **re-captures** the touched files'
  fingerprints into the manifest so verify stays honest, and the two flows that re-lay
  the overlay (`UpdateService.ApplyUpdatesAsync`, `MainWindow.RepairInstallAsync`)
  **re-apply addons in their tails** — best-effort, so a cosmetic overlay can never
  fail an update.

- **Single-file publish deliberately omits `IncludeAllContentForSelfExtract`.**
  Turning it on would point `AppContext.BaseDirectory` at a `%TEMP%` extract dir.
  **(Update: user data — config, log, snapshot, telemetry — now lives in
  `%LocalAppData%\AoE3ModLauncher\` via `Services/AppPaths.cs`, NOT next to the
  `.exe`, so it no longer depends on BaseDirectory; see the AppPaths bullet under
  Runtime conventions.)** The flag stays omitted anyway — it's unnecessary and the
  `%TEMP%` indirection is still undesirable. See the long comment in
  `WarsOfLibertyLauncher.csproj`.

- **Code signing is automatic but optional.** MSBuild `AfterBuild`/`AfterPublish`
  targets Authenticode-sign the binary with a self-signed `CN=Gorgorito` cert
  (thumbprint in `<SignCertThumbprint>`). They are Windows-only and silently
  no-op if the cert isn't present, so builds still succeed without it. **The
  full regenerate recipe lives in the `.csproj` comment right above
  `<SignCertThumbprint>`** — read it before touching the cert. Three gotchas it
  encodes: (1) **a stale thumbprint silently no-ops signing** (the build's
  `Get-Item Cert:\CurrentUser\My\<thumb>` finds nothing → "skipping"), so always
  repaste `$cert.Thumbprint` into the `.csproj` after regenerating — this exact
  drift shipped unsigned `.exe`s until it was caught. (2) Adding the cert to
  **`CurrentUser\Root` CANNOT be done non-interactively** — it pops a Windows
  "Security Warning" that needs a human "Yes" click (`Import-Certificate` errors
  "UI is not allowed in this operation"; the raw `X509Store.Add` just *hangs* on
  the dialog), so the Root-trust step must run in an interactive shell, never
  from CI/headless. Without Root the file is still signed (`Signer=CN=Gorgorito`,
  timestamped) but `Get-AuthenticodeSignature` reports `UnknownError` (untrusted
  chain), not `Valid`; `TrustedPublisher` + `My` add silently. (3) Keep the
  cert's **Subject = `CN=Gorgorito`** across regenerations — the launcher
  self-update's authenticity check is *same-signer by Subject*, not thumbprint
  (`LauncherUpdateService`), so a new key with the same Subject preserves
  self-update continuity. (A self-signed cert never satisfies SmartScreen on
  *other* machines — that's expected; the trust only matters on the build
  machine and for the self-update Subject match.) **CI skips this signing
  entirely:** the GitHub Actions release pipeline passes `-p:SignOutput=false`
  (added to both `Sign*` targets' `Condition`), producing an UNSIGNED `.exe` that
  SignPath signs downstream — see the CI bullet under *Build & run*. Omitting the
  flag (every local build) keeps the self-signed behaviour described above.

- **`third_party/**` and `native/**` are excluded from compile** in the
  `.csproj`. Those dirs don't currently exist; the excludes are defensive guards
  against duplicate-attribute build errors if vendored native code is re-added.

- **`NativeInstallService` is the only live install path** (download multi-part
  ZIP → clone → flatten → overlay). `InstallerService` is a **thin vestige** of a
  legacy Inno-Setup flow (run a setup `.exe` silently): its Inno-Setup methods have
  been **removed** — the class now holds only `TryCleanupTemp` (temp-dir sweep) +
  `IsPaused` (pause flag) + `TempDirectory`, which are all the UI still uses. Don't
  reintroduce the Inno methods; do install work through `NativeInstallService`. (Its
  old companion `InstallProgressMonitor` was removed once nothing referenced it.)
  **`ExtractPayloadAsync` flattens a single WRAPPER folder** via
  `NativeInstallService.NormalizePayloadRoot` (internal, unit-tested `PayloadRootTests`):
  some mods package their overlay INSIDE one folder (e.g. the zip's only top-level entry
  is `Knights and Barbarians/`, with `data\`/`art\` under it). The overlay copy is
  relative to the returned root, so without this the mod files land one level too deep
  (`…\install\Knights and Barbarians\data`) and never merge over the cloned AoE3 → broken.
  `NormalizePayloadRoot` descends while a folder has EXACTLY one subdir and NO loose files
  (bounded 4 levels), so a normal FLAT payload (WoL/Improvement Mod ship several top-level
  dirs) is an immediate no-op. **It has a TWIN that must stay in step** — `ResolvePayloadPrefix`,
  which answers the same question from the zip's entry names for the direct-install path; see the
  `DirectPayloadInstall` bullet for why they can diverge and the differential test that proves
  they don't. Don't remove it — it's what makes wrapped community zips
  installable without repackaging.
  **⚠ A PAYLOAD MUST NEVER SHIP ITS OWN `bin\` — the zip root has to be the CONTENTS of `bin\`.**
  `FlattenBinSubfolder` runs on the **clone**, at phase 3b, BEFORE the overlay, so a `bin\` inside
  the payload is never flattened: it simply lands at `<install>in\` and the mod loads nothing.
  Nor will the wrapper rule rescue it — a mod folder holds `bin\` + `directx\` + `msxml\` +
  `unins000.*`, which is three subdirs and loose files, so the descent stops immediately. This is
  the single easiest way to publish a broken payload, it fails with no error (the install
  "succeeds"), and `package-mod-payload.ps1` exists largely to get it right.

- **Every download RETRIES transient network failures and RESUMES from the `.part` file —
  the retry lives in `DownloadService.DownloadFileAsync`, deliberately NOT at the call
  sites.** The failure it closes: WoL's payload is ~4 GB across three parts fetched in a
  loop by `DownloadAndConcatenatePartsAsync`, with **no mirror** (`WolPatcherSettings` has
  `UpdateInfoUrlAlt` but no payload alt, and the part loop calls `DownloadFileAsync`
  directly, not `DownloadWithFallbackAsync`). One dropped connection threw `IOException`
  straight out of the install — and because `MainWindow.InstallAsync`'s own 3-attempt loop
  catches only `InvalidDataException` (a corrupt ZIP), it hit the generic `catch (Exception)`
  and died with a raw `Error: …` after gigabytes had been downloaded. The resume machinery
  (`.part` + HTTP Range, incl. the 416 branch) already existed and worked; nothing ever
  re-entered it. **Why per-PART matters:** the retry sits inside `DownloadFileAsync`, so a
  blip on part 3 never re-fetches parts 1-2, and within a part it picks up at the byte it
  stopped on. Three details are load-bearing: (1) **`IsTransientDownloadFailure(ex,
  userCancelled)` takes the token state, not just the exception** — an `HttpClient` TIMEOUT
  and a user pressing Cancel are BOTH `TaskCanceledException`, so the type cannot tell them
  apart (the same trap `ConnectivityState.IsNetworkError` documents); retrying a Cancel
  would make the button take four attempts and a backoff to be obeyed. (2) It walks the
  inner-exception chain **twice, and the order is the point**: a `UnauthorizedAccessException`
  ANYWHERE wins over a transport error wrapped around it, so a read-only destination fails
  once instead of four times. (3) The budget is **two counters** — `MaxAttemptsWithoutProgress`
  (4) resets whenever an attempt advanced the `.part` file, so a multi-GB download over a
  flaky link may hiccup more than a handful of times, while `MaxTotalAttempts` (12) bounds a
  server that accepts the connection and drops it after a few bytes. Those two consts plus
  `RetryDelay` (2/4/8 s) are the dials. `DownloadWithFallbackAsync` now also **LOGS the
  primary's failure** before falling over — it was a bare `catch when`, so a mirror failing
  for every user was invisible in the diagnostic bundle (the download just appeared to work,
  from the alt). Note the outer `InvalidDataException` retry still wipes the whole temp via
  `CleanupTempPayload`, which stays correct: there we don't know WHICH part is corrupt.
  Pinned by `DownloadRetryTests` (the REJECTION cases are the point); `DownloadService` had
  no test before this.

- **`NativeInstallService.RemoveStaleBuildArtifacts` is now a deliberate NO-OP — the
  launcher installs the WoL payload byte-faithfully and strips NOTHING.** It used to
  delete "dev-leftover junk" (`.bak`, stray `.rar` under `art\`, `(enhanced).wav` under
  `Sound\WoL\`, `cópia`/extensionless `data\tactics\` orphans) AND the whole
  `art\WoL\interns\` subtree AND, earlier still, every `.xml.xmb`. Every one of those
  removals turned out to be the SAME bug repeated: an on-disk diff of a launcher install
  vs a clean canonical 1.2.0d install (Inno installer + Java updater → what an
  original-installer peer actually has) showed the canonical **ships all of them**, and
  the `WolPayload.zip` snapshot **contains all of them** (e.g. 986 `interns` entries in
  the zip's central directory). So every sweep made the launcher the odd one out vs the
  community — the classic inversion. Two parts of the saga:
  (1) **`.xml.xmb`**: AoE3 hashes them for its LAN version match; the official build
  ships them and never regenerates, so deleting ours → version-mismatch / OOS.
  (2) **`art\WoL\interns\`** (~981 files, ~177 MB): the GAME REFERENCES it —
  `data\protoy.xml` 97×, `data\techtreey.xml` 50× (plus `data\abilities\powers.xml`)
  point at unit models (`.gr2`), icons/portraits (`.ddt`) there (e.g. Outlaw units
  Cuchillero/Gavillero/Malevo, zipa_dh batidor/ordenanza/aduanero) — so deleting it
  left those units with missing art.
  The remaining `.bak`/`.rar`/`(enhanced).wav`/`data\tactics` files are inert (no
  proto/techtree references them) so removing them never broke gameplay, BUT they are
  STILL present in a canonical peer's install, so stripping them still diverged the
  file set. The maintainer's explicit call: **be 100% byte-faithful — keep everything
  the payload ships.** Sim/MP was never at risk (the 209 `.xml.xmb` + 158 `data\*.xml`
  are byte-identical between launcher and canonical, no OOS); the goal is a launcher
  install that is an exact **superset** of a canonical one (canonical's full file set +
  the launcher's own 12 bookkeeping/payload extras: `install-manifest.json`, the
  `translations\_originals\` backups, `etc\*_delete.lst`, `sarna.xml`). The method is
  **kept as a documented no-op** (not deleted) because it's still invoked from three
  call sites — install (`InstallAsync` Phase 5b), post-update (`UpdateService`), and
  startup self-heal (`MainWindow`) — and is the single home for the "strip nothing"
  policy if it ever needs to change. Pinned by
  `WarsOfLibertyLauncher.Tests/InstallParityTests` (`RemoveStaleBuildArtifacts_IsNoOp_KeepsEveryFile`).
  **⚠ THE ONE SANCTIONED DELETION OF A CLONE FILE IS `RemoveSupersededCompiledXml`, AND IT IS
  OPT-IN because the payload cannot decide it.** AoE3 reads the compiled `data\<name>.xml.XMB` in
  preference to the loose `.xml`, and an `IsolatedFolder` install is a CLONE of the player's game —
  so a mod shipping modded `.xml` with no compiled twin installs with the PLAYER's tables on top of
  it. Measured on *Knights and Barbarians*: SEVEN files, `stringtable*` (Spanish menus for a Spanish
  owner, while the author's own folder runs in English) plus `protoy`/`techtreey`, which are
  SIMULATION data. Confirmed by experiment — deleting them by hand fixed it.
  **It reads like the inverse of the `.xml.xmb` lesson above and is only safe because it IS the
  inverse:** WoL is installed OVER the player's AoE3, so canonical peers keep those files and
  removing them diverges; K&B ships a COMPLETE folder whose `data\` holds one `.xmb`, so canonical
  has none and removing converges. **That distinction cannot be derived** — packaging drops
  whatever is identical to the base game, so "the author ships no such file" and "the author's file
  equals the base game's" are indistinguishable by the time the launcher sees them. A derived
  version was written first and MEASURED against a real WoL install: 156 of its 158 `data\*.xml`
  have no `.xmb`, but 2 (`randomnames`, `unithelpstrings`) carry the BASE GAME's — it would have
  deleted those. Hence `install.supersedeCompiledXml` → `ModProfile.SupersedeCompiledXml`, false for
  everything already in the catalog. The selection itself only ever considers a compiled file the
  payload did NOT ship, so a mod shipping both halves is untouched by construction. Runs at all
  three overlay-finalize sites beside `StripDeleteListArtifact`, before `WriteManifest` (which
  enumerates the folder), refuses `InPlaceOverlay` (there the install folder IS the player's game
  and uninstall would not put it back), and logs every removal BY NAME — the files are gone
  afterwards, so the log is the only evidence. Pinned by the superseded cases in
  `InstallParityTests`, where the WoL shape (ships both) and the opt-in default are the ones that
  matter.
  **The wizard ASKS it** (`PublishModDialog`, step 3: `XmbCard` / `SupersedeXmbCheck`, shown only for
  the two `IsolatedFolder` options and un-ticked on the way out, emitted by `BuildModJson` only when
  true). It shipped without one: a modder who followed the wizard end to end could not reach the
  field at all, so the only route was hand-editing the file the wizard had just written — which is
  how a mod ends up running with the player’s stringtable and proto/techtree over its own, silently.
  The question is phrased as what the mod IS ("ships as a complete game folder"), never as what the
  launcher does: nobody can answer "should the launcher delete .XMB files?" without first reading the
  paragraph above. Pinned by `BuildModJsonTests.SupersedeCompiledXml_UnderInstall_OnlyWhenTrue`,
  where the ABSENCE case is the one that matters. `install.userDataPayload` still has this same gap.
  **⚠ THE PAYLOAD'S COMPILED FILES ARE THE SIGNAL, so packaging must never drop one.** The rule
  reads "the payload did not ship this `.XMB`" as "the author has none" — so a packager that
  excludes a compiled file for being byte-identical to the base game INVERTS it, and the install
  deletes a file a canonical one HAS. Not hypothetical: the first K&B install removed EIGHT files
  where the report predicted seven, and the extra was `data\defaultkeymap.xml.XMB` — which the
  author does ship, identical to stock, so `package-mod-payload.ps1` had dropped it. The script now
  exempts `*.xml.XMB` from the identical-to-base exclusion. Harmless in that instance (the mod's
  own `.xml` is right there) but it is the divergence the opt-in exists to prevent, arriving from
  the packaging side instead of the catalog side.
  **The one sanctioned divergence from the canonical file set is an enabled community
  ADDON** — a deliberate, user-chosen overlay recorded in `<install>\addons\_owned.json`
  and reversible from it (see `.claude/rules/addons.md`). That is a user choice, not a
  strip: nothing here deletes, and the addon gate refuses any file this policy's
  reasoning protects.

- **Patch `deleteList`s are install-RELATIVE paths, NOT URLs — and the snapshot
  install bypasses them, so the payload must be pre-cleaned.** Each `<download>` in
  `UpdateInfo.xml` can carry `deleteList="etc\<name>_delete.lst"`: a path to a text
  file the patch's own `.tar.xz` extracts into the install, one relative path per line
  to delete. The original Java updater reads it locally and deletes those files.
  `UpdateService` used to treat `dl.DeleteList` as a URL (`DownloadStringAsync`), which
  silently failed (caught) for every real WoL patch, so patch deletions never applied.
  Fixed: a `http(s)://` value is still downloaded, otherwise it's read locally via
  `ArchiveService.ReadLocalDeleteList` (`Path.Combine(InstallPath, dl.DeleteList)`) and
  applied with `ApplyDeleteList`. **Caveat:** this only runs during incremental
  patching. The normal install lays down a pre-built `WolPayload.zip` snapshot already
  newer than the latest `UpdateInfo` version, so NO patch — and no delete-list — runs;
  any file the patch chain removed must already be absent from the payload. A diff of a
  launcher install vs a canonical one found ~158 such stray files (e.g.
  `data\homecityhabsburgs.xml`, `art\War of the Triple Alliance\*`, `Sound\WOLConsulate*`)
  that the official `etc\*_delete.lst` remove — so the payload must be (re)built from a
  properly-patched install. Do NOT "fix" this by blindly applying all shipped
  `etc\*_delete.lst` to the final snapshot: ~11 of those entries (e.g.
  `data\tactics\*.tactics` like `sarna`/`batidor`) were re-added by a later patch and ARE
  present in the canonical build, so a blind sweep would wrongly delete them → new OOS.
  Pinned by `WarsOfLibertyLauncher.Tests/InstallParityTests`.
  **A delete-list line ending in `\` names a FOLDER and `ApplyDeleteList` removes it whole** — it
  used to try those as files only, so every launcher WoL install kept the 133 files
  `120a_delete.lst` removes as seven folder entries (`art\War of the Triple Alliance\…`,
  `…\Mitayo\`). A folder entry is clamped like a file one and may never resolve to the install
  root (pinned in `InstallParityTests`). **A payload NEWER than the patch chain also skips the
  chain's deletions of CLONE files** — `ModProfile.CloneFilesRemovedByPatches` replays them.
  Measured on the first 1.2.0e-payload install: it kept the base game's
  `data\{proto,protox,protoy,techtree,techtreex,techtreey,stringtable,stringtablex,stringtabley,defaultkeymap}.xml.XMB`
  (deleted by patches 1.1.0/1.1.1), so AoE3 read THEM over WoL's `.xml` — the player's own AoE3
  language on screen and vanilla proto/techtree. Those ten, and only those, are what a patched
  install lacks; the list is set on the WoL built-in and applied at the same three sites as
  `RemoveSupersededCompiledXml`, never to a file the payload ships. `SupersedeCompiledXml` can't do
  this job for WoL: it would also remove `randomnames`/`unithelpstrings` `.XMB`, which patched
  installs keep. An install made before this rule is cleaned by Repair WITHOUT a download
  (`Services/Repair/LeftoverCleanup`, item 17 of the repair-hardening bullet), and Verify names
  the files as `[leftover]`. (When a patch's
  delete-list DOES remove files during incremental patching, the manifest's per-file
  hashes for them must be pruned — `PruneMissingHashes`; see the manifest-recognition
  bullet.)

- **The full-clone install has an integrity GATE — `InstallAsync` aborts loudly
  if the AoE3 clone copied 0 files, and `GetSiblingInstallPaths` MUST skip the
  stock game.** A real, nasty bug lived here: the installer clones AoE3 (then
  `FlattenBinSubfolder` moves `bin\` → the mod root) and EXCLUDES every *other*
  mod's install path so it doesn't scoop a sibling mod into the new install
  (`LauncherConfig.GetSiblingInstallPaths`). That list iterated **all**
  `ModRegistry.All` profiles — including the stock base game `aoe3-tad`
  (`IsStockGame`), whose `InstallPath` is the user's real AoE3 = `…\Age Of
  Empires 3\bin`. Excluding `bin` made the clone copy **0 base files**, so the mod
  shipped with no engine DLLs (`RockallDLL`/`binkw32`/`granny2`/`deformerdlly`) or
  `data\*.xml` and the game exited instantly on launch — yet the install reported
  *success* (the generic `VerifyInstallation` layer only checked that the mod
  payload landed, not that the base was cloned — fix (3) below closes that gap;
  non-WoL/`GitHubReleases` mods got only that layer). The bug was **latent**: it
  armed the moment the stock game got
  detected (which persists `aoe3-tad → …\bin` into the config's `mods` dict).
  Three fixes, all load-bearing: (1) `GetSiblingInstallPaths` now `continue`s on
  `p.IsStockGame` — the base game is what we CLONE, never a sibling to exclude
  (pinned by `WarsOfLibertyLauncher.Tests`); (2) `CloneAsync` returns the copied
  count and `InstallAsync` throws `InstallBaseGameMissingException` when it's 0,
  BEFORE the overlay / registry / shortcuts, so a misconfigured clone fails fast
  with a clear, localized error (`StatusInstallBaseMissing`) instead of producing
  a silent broken install; (3) `VerifyInstallation`'s GENERIC layer (not just the
  WoL-specific one) now checks the three `data\` version-key files
  (`protoy/techtreey/stringtabley.xml`) for `WolPatcher` / `GitHubReleases`
  installs, so a PARTIAL clone (copied SOME files but no `data\`, which slips
  past the 0-file gate) is reported as "incomplete" instead of a silent success —
  this is what closes the gap for non-WoL/`GitHubReleases` mods that previously
  got only the payload-landed check. Don't re-add the stock game to any cross-mod
  file/exclusion loop, don't drop the clone-count gate, and keep the base-file
  check generic (it's the backstop that protects non-WoL mods). The clone-count
  check ALSO runs as a **pre-flight** (`FolderCloneService.CountCloneableFiles`,
  a dry-run enumeration sharing the exact exclusion set via the extracted
  `BuildExcludedSubtrees`) at the very START of `InstallAsync` — BEFORE the
  multi-GB payload download — so a misconfigured source/exclusion fails fast
  instead of after a long download; the post-clone gate stays as a backstop.
  `BuildExcludedSubtrees` also **drops + warns** on any exclusion that is (or is
  a parent of) the clone source itself (it would empty the whole clone — never
  legitimate). (Unrelated: `SharpCompress` stays at the tested 0.37.2 with
  advisory `GHSA-6c8g-7p36-r338` suppressed via `NuGetAuditSuppress` in the
  `.csproj` — it's unpatched in every release incl. the latest, and the launcher
  only extracts its OWN CRC32-verified `.tar.xz`, so the malicious-archive vector
  doesn't apply; the suppress is targeted so NuGet audit still flags any future
  vuln.)

- **"Verify files" is a real per-file integrity pass (`Services/VerifyService.cs`),
  and Repair VERIFIES FIRST then re-lays the WHOLE mod overlay when anything is
  damaged (it is NOT granular — that was reverted; see "picks a path" below). Two
  rules are load-bearing: overlay-vs-engine separation, and
  covered-file snapshot hashing.** Installs from this build forward stamp per-file
  fingerprints into the manifest (see the `InstallManifest` bullet), so verify can
  name the exact damaged files instead of a blind spot-check (and decide whether a
  repair needs to run at all). `VerifyService` is static + testable (`VerifyServiceTests`) and
  **VERIFY-ONLY** — the repair lives in `MainWindow`. Its API: `VerifyAgainstManifest`
  (the overlay map, hashed in parallel ≤4 threads, **size-first then SHA-256**,
  results sorted `Ordinal` so the parallel order is deterministic) and
  `VerifyEngineFiles` (a SEPARATE list), plus shared helpers
  `HasFileHashes`/`HasEngineHashes`/`BuildCoveredSet`/`OriginalsFolderOf`/
  `ResolveHashTarget`/`ComputeFingerprintOf` (also used by
  `NativeInstallService.RecaptureHashes`). Results are records
  `VerifyResult(MissingItems, CorruptItems, TotalFilesChecked)` +
  `VerifyProgress(Done, Total, CurrentFile, BytesDone, BytesTotal)`.
  **(1) Overlay vs engine is a hard split.** Overlay files (the mod payload) are
  repairable by re-copying from the payload ZIP; base-game **engine** files (cloned
  from AoE3 — the curated `EngineCandidates`: the 3 `data\` version-key files +
  `RockallDLL.dll`/`binkw32.dll`/`granny2.dll`/`deformerdlly.dll`) are NOT — a
  corrupt engine file is **never** routed into the payload re-lay (the payload does not
  contain it); Repair puts it back from the player's own AoE3 instead, hash-proven, or
  says why it cannot (item 15 of the repair-hardening bullet). `ComputeEngineHashes` skips
  any overlay-owned file so a file is never in both maps; don't merge them, or a
  corrupt WoL data file would be mislabelled an unrepairable engine file.
  **(2) Covered files verify against the English snapshot, not the live file.**
  Translation overlays (e.g. `data\stringtabley.xml`) are hashed against the
  `translations\_originals\` snapshot via `ResolveHashTarget` — the SAME
  canonical-English read-side trick `ModHashService` and version detection use —
  so an applied translation doesn't false-flag as corrupt; with no snapshot the
  file's existence is confirmed but the hash is skipped (not counted in
  `TotalFilesChecked`). **Repair (`MainWindow.RepairInstallAsync`) picks a path
  (the maintainer's explicit model: "reinstale todo junto con las
  actualizaciones"):** a PLAIN repair (not an update, not a version switch, manifest
  `HasFileHashes`) **verifies first**, then — **(a) intact** (no damaged/missing
  files): SKIP the multi-GB download entirely (don't re-lay), show
  `StatusRepairNothing`, but **don't `return`** — fall through so the pending-update
  continuation still runs; **(b) damaged**: re-lay the **WHOLE** overlay via
  `InstallModOnlyAsync` (NOT a granular per-file copy — the old granular branch and
  `NativeInstallService.RepairFilesAsync` were REMOVED) and recheck with existence + size
  for every recorded file and a HASH only for `IntegrityService.RecheckHashSet` (what was
  damaged before, the probe, the three key files) — a full per-file hash over a multi-GB
  freshly-written install re-reads everything and looks frozen, and the old structural-only
  recheck proved too little to say "re-verified". The **full re-overlay** is also the path for
  an update, a version switch, or an old manifest with no `FileHashes`. **Because the
  re-overlay rewrites every overlay file, it also wipes any enabled community ADDON —
  so `RepairInstallAsync`'s tail re-applies them** (`ReapplyAddonsAfterOverlayAsync`),
  BEFORE the success branch reports "repaired" so the state the user is told about is
  the final one. This was a real bug, not a hypothetical: a repair silently cost the
  user their addons as a side effect of "fixing" the install. Best-effort — see
  `.claude/rules/addons.md`.
  `InstallModOnlyAsync` downloads the full ZIP (the host has no per-file URLs),
  **rewrites the manifest**, and runs `ApplyUpdateDeletions` (GitHubReleases) / the
  delete-list strip. **Updates ride along automatically:** because a plain repair
  keeps `asUpdate == false`, BOTH the intact and re-overlay paths land in the
  post-`finally` `else if (updated)` branch → `CheckAsync()` →
  `if (_pendingDownloads.Count > 0) ApplyUpdateWithElevationCheckAsync()`, so a WoL
  repair that re-laid the base snapshot (or an intact-but-behind install) continues
  straight into the pending patches — **unless the installed version is pinned**
  (`ActiveModPausedByPin`). **Scope:** Verify and Repair read ONE verdict
  (`IntegrityService.Diagnose`, item 13 of the repair-hardening bullet), engine files
  included, so an install broken ONLY by a corrupt engine file no longer "verifies intact"
  and skips: Repair restores it from the player's own AoE3 when a byte-identical copy
  exists, and otherwise says exactly that and downloads nothing. The launcher still never
  RE-CLONES AoE3. The gear "Verify files" item
  is **cancellable** with live progress (current file, bytes, speed via
  `SpeedTracker`, ETA), disabled for `IsStockGame`; an old install with no
  `FileHashes` emits no per-file ticks and degrades to the legacy structural
  spot-check. Strings: `StatusRevalidating`, `StatusRepairingFiles`,
  `StatusRepairNothing`, `VerifyEngineSuffix`.
  **Repair's progress UI MUST mirror `InstallAsync`'s — two ways it drifted and
  both froze/confused the dashboard strip.** `RepairInstallAsync` reports through
  the SAME `ProgressPanelControl` the dashboard hero strip mirrors
  (`SyncDashboardProgressFromLegacyPanel`: `OverallProgress` →
  `DashboardProgressBar`/`DashboardProgressPercent`, `SpeedText` →
  `DashboardProgressSpeed` under the static "VELOCIDAD" header). (1) It used to
  pass `extractProgress: null` + `overlayProgress: null` to the repair install
  calls and tie the download to a literal `p.Percentage * 0.6`, so
  the bar **froze at ~60 %** through extraction + overlay even though
  `ExtractPayloadAsync` / `CopyPayloadToDestinationAsync` already report progress
  (passing `null` just discarded it). Fix: define phase weights (DL 60 / Extract
  20 / Overlay 20 — a `DirectPayloadInstall` mod folds Extract into Overlay, so
  DL 60 / Overlay 40) and real `extractProgress`/`overlayProgress`/`phaseProgress`
  handlers, exactly like `InstallAsync` (~7610-7640). The `phaseProgress` (even a
  minimal one that just `speed.Reset()`s + clears Speed/Eta) is load-bearing — its
  shared `SpeedTracker` would otherwise carry the download's byte history into the
  extract speed. (2) Those handlers must set `SpeedText` with the **phase-aware**
  keys (`ProgressSpeedDownload` 📡 / `ProgressSpeedExtract` 📦 / `ProgressSpeedCopy`
  💾 — the same mapping `SpeedLabelKeyForPhase` gives install), NOT the generic
  `ProgressSpeed` ("Velocidad: X/s"); otherwise the dashboard's VELOCIDAD field
  reads a bare speed and the user can't tell it's extracting (install "says it's
  doing something" precisely because it shows "📦 Extracción: X/s"). Repair knows
  each handler's phase statically, so it hardcodes the key per handler rather than
  threading `_currentInstallPhase` (install-flow state).

- **Repair was HARDENED (phases 0 and 1 of the repair roadmap) — twelve real bugs, each now a
  rule. Read this before touching `RepairInstallAsync` or `InstallModOnlyAsync`.** The flow is
  still verify-first + whole-overlay re-lay (granular restore is a later, opt-in phase); what
  changed is that everything AROUND the re-lay stopped destroying things.
  (1) **One eligibility gate — `Services/Repair/RepairEligibility.Evaluate`**, the first
  statement of `RepairInstallAsync`. The only old check lived on a gear-menu item inside the
  collapsed legacy panel, while Mod Properties' Repair button and the Verify Retry called the
  method directly, so DelegatedExternal/Manual mods could be "repaired" and a folder whose
  manifest names ANOTHER mod had nothing stopping our payload. It reads the manifest's `modId`
  with a streaming `Utf8JsonReader` over the first 64 KB (`ReadManifestModId`) — a WoL manifest
  is tens of MB and this runs on the UI thread. Positive evidence only, like detection.
  (2) **Install identity is CARRIED on every re-overlay — `Services/InstallIdentity.cs`.**
  `InstallModOnlyAsync` used to derive `ProductGuid`/`AppName` from an install label no repair
  passes and stamp `clonedAoe3:false`/`aoe3SourcePath:null`. So repairing a COPY re-pointed the
  PRIMARY's desktop shortcut and its `{guid}_is1` Add/Remove key (the key WoL detection reads) at
  the copy — and uninstalling the copy afterwards deleted the primary's key — and after any
  repair or full GitHubReleases update, Uninstall took the overlay-only branch and left the whole
  multi-GB clone on disk. `ForReoverlay` carries the previous manifest's identity only when
  `BelongsTo` (mod id ours or in `PreviousIds`; legacy empty id → our GUID or `guid_…`), names as
  a PAIR. The delta path uses it too. **It stops the damage; it does not heal manifests an older
  build already reset** — inferring clone status would re-arm a blanket delete on a guess.
  `CreateShortcuts`/`WriteRegistryEntries`/`WriteManifest` now take the identity, never a label.
  (3) **The re-overlay REPORTS what it did — `InstallModOnlyAsync` returns
  `ReoverlayOutcome(Relaid, ManifestWritten)`.** The tail needs `Relaid` (addons, below), and
  `WriteManifest` now returns false instead of swallowing a failed write, so the repair reports
  `StatusRepairManifestNotSaved` and stamps nothing rather than "repaired".
  (4) **`InstallManifest.Save` is ATOMIC** (`install-manifest.json.<guid>.tmp`, flush, move with
  retries); a truncated manifest used to read back as NO manifest. It never creates the folder.
  `TryLoad` sets `InstallPath` to the folder it READ from and rebuilds every map
  `OrdinalIgnoreCase` (case-duplicates merge, last wins; `null` collections → empty). A leftover
  scratch file is ignored by `EnumerateInstalledItems`/`IsLauncherArtifact` and removed by the
  overlay-only uninstall (`InstallManifest.IsSaveScratch`).
  (5) **A plain GitHubReleases repair lays the INSTALLED version, never silently another —
  `RepairPolicy.PickTarget`**, equality-only (tags have no order; IM uses dd.mm.yyyy). It used to
  lay the EFFECTIVE tag: a pinned player was moved off the pin and Improvement Mod (installed
  06.09.2026 > approved 19.07.2026) could be DOWNGRADED when the follow-latest cache was empty.
  Installed = own manifest's `Version`, else `LastKnownVersion`; empty = effective (the detected-
  install self-heal). A release that no longer carries a full payload, or an external host (only
  the approved tag is pinned), asks "X → Y" first. The chosen tag travels as `repairTag`, NEVER
  through `targetReleaseTag` (that one auto-pins). The update is left to the Update CTA — no
  auto-chaining, which is how the downgrade would come back.
  (6) **An INTACT repair stamps only what describes the bytes on disk —
  `RepairPolicy.StampAfterRepair`**: GitHubReleases → own manifest's version or nothing; WolPatcher
  → the MD5-detected version or nothing. It used to stamp the effective tag, which hid the Update
  button for a player who was behind and rang a false "update finished". When it does correct the
  label it moves `NotifiedInstalledVersion` with it so the reconcile backstop stays quiet.
  (7) **Addons are re-applied ONLY where files were re-laid** (see `.claude/rules/addons.md`,
  `ReapplyRelaidAsync`) and never on the intact route — and so does the WoL PATCH chain, with the
  files its `.tar.xz` wrote; an owned file the operation DELETED drops its backup so disabling can't
  resurrect it. Only the delta chain (which does not report its files) keeps the whole-addon re-apply.
  (8) **A plain repair that re-laid the overlay re-applies the active translation**
  (`ReapplyActiveTranslationAfterRepair`, a plain `Apply`, BEFORE the addons). It used to run only
  for updates, so a repair silently dropped the player's language while the UI said it was active.
  (9) **Antivirus, corrupt downloads, Pause, temp names.** `PayloadFileBlockedException` is caught
  in repair and opens `AntivirusExclusionDialog` after the finally, with no Retry (a retry
  re-downloads and is blocked again). `InvalidDataException` gets the same 3-attempt "download
  again?" loop install has (`RelayWithRetryAsync`). Pause reaches the op's `NativeInstallService`
  (`_activeNativeInstaller`) — it used to set only legacy flags install and repair no longer read.
  Payload parts are named `NativeInstallService.PartFileName(url, i)`, not `WolPayload.zip.00N` for
  every mod, so a cancelled download of one mod can never be RESUMED with another's bytes. The
  staged overlay re-checks its DESTINATION files exist (the direct path already did).
  (10) **No truncated files on cancel**: the direct writer checks cancellation BETWEEN entries only.
  (11) **`Services/OperationJournal`** (in `DataDir\journal\`, never in the install — the in-progress
  marker there BLOCKS adoption) records that a repair/update is about to write
  (`InstallModOnlyAsync(beforeFirstWrite:)` / `UpdateService.ApplyUpdatesAsync(beforeFirstWrite:)`,
  so a cancelled download never counts) and is cleared on success — and on a cancelled WoL patch,
  which rolls itself back; at launch `MaybeWarnInterruptedOperation` toasts "didn't finish — Repair".
  (12) **Visible failures**: the dashboard strip mirrors the legacy panel's error text and has a
  `DashboardRetryButton` (the legacy Retry was inside the collapsed panel), refused if the
  displayed mod/install changed since the failure. Strings no longer claim "all files verified"
  after a structural recheck. Also: the WoL-named config overrides (`payloadZipUrls`,
  `installerZipUrl`, `updateInfoUrl[Alt]`) apply only to profiles with
  `ModProfile.AcceptsGlobalPayloadOverride` (the WoL built-in; never projected from the catalog),
  and an in-place overlay's `delete.lst` may only remove files the mod ADDED
  (`IsPlayersRealGameFolder` → `ApplyUpdateDeletions(explicitOnlyOwnFiles:)`).
  Pinned by `InstallIdentityTests`, `ManifestSaveTests`, `RepairPolicyTests`,
  `AddonRelaidReapplyTests`, `OperationJournalTests`.
  **Phases 2-3 (partly done) — read before touching Verify, Repair, or any writer of
  `EngineFileHashes`.**
  (13) **ONE verdict — `Services/IntegrityService.Diagnose` → `IntegrityReport` — read by BOTH
  "Verify files" and Repair.** They ran different checks, so Verify could say "damaged" and Repair
  "nothing to repair" on the same install. Findings are typed: `Missing` / `Damaged` (overlay),
  `Unreadable` (another program holds the file — a sharing/lock violation is NOT damage, and a 5 GB
  re-download fails on that same file), `Blocked` (the antivirus HResults), `Engine`, `Structural`.
  `IntegrityService.Route` makes one `RepairRoute` of it: `Nothing` / `Relay` / `InUse` (close the
  program, download nothing) / `Antivirus` (the exclusion dialog, no retry) / `EngineOnly`. A locked
  file is retried once after 1.5 s before it counts as `Unreadable`. The WoL-only folder checks
  became DATA (`ModProfile.StructuralChecks`), so they stop applying to every WolPatcher mod and a
  future mod gets its own by declaring them. With no translation active a covered file is hashed
  LIVE (a corrupt string table used to hide behind a healthy `_originals`); with one, through the
  snapshot as before. A manifest another mod owns contributes no hashes. Read-only, keyed on profile
  data, never a mod id. Pinned by `IntegrityServiceTests`, where locked-is-not-damaged is the point.
  (14) **Engine fingerprints are NEVER re-blessed — `Services/EngineBaseline.Merge`.** Every writer
  (re-overlay, WoL patch recapture, addon recapture) RECOMPUTED `EngineFileHashes` from disk, so a
  `RockallDLL.dll` corrupt at the next repair became the recorded truth and Verify called it healthy
  for ever. Now they merge: an entry the operation actually wrote is re-measured, an untouched one
  keeps its previous fingerprint, one the overlay now owns is dropped, one that existed before the
  operation and is gone now is dropped. `IsolatedFolder` only (`EngineBaseline.Applies`); the
  re-overlay and patch writers also require the previous manifest to `BelongsTo` the profile, and a
  first install (no previous map) still measures fresh. At all three
  writers: `NativeInstallService.WriteManifest` (`EnginePrior`), `UpdateService`'s post-patch block,
  `AddonService.RecaptureInto`. Pinned by `EngineBaselineTests`.
  (15) **Damaged engine files are restored from the PLAYER'S OWN AoE3, and only with byte-identical
  copies — `Services/Repair/EngineRestore`.** The payload does not contain them, so no re-lay can
  fix them and "reinstall the mod" was the only answer. Before routing, `RepairInstallAsync` looks
  for each one in the clean AoE3 folders on the machine (clone source, manual pin, every
  `AoE3Detector.FindAll` hit passing `IsCleanAoE3Folder`; `root\rel` then `root\bin\rel`) and writes
  it ONLY when size AND SHA-256 equal the manifest's fingerprint. **The refusals are the feature:**
  only an `IsolatedFolder` clone whose manifest is ours (`Eligibility`); never a destination that
  IS or CONTAINS an AoE3 root (one merely INSIDE the game's folder, the default Steam layout, is a
  clone of its own and stays eligible — refusing it switched the feature off for most installs); never a source inside another registered install, the
  `(AoE3 vanilla)` aside or the destination itself; never a file the mod ships, a covered file, a
  `CloneFilesRemovedByPatches` entry or an addon-owned file (`NeverRestore`); never a path absent
  from `EngineFileHashes`. It writes `<file>.aoe3ml-new` (ignored by `IsLauncherArtifact`), re-hashes
  the STAGED bytes, backs the damaged original up to
  `AppPaths.DataDir\engine-backup\<install key>\<time>` (newest 5 sets kept), then moves. A sharing
  violation is `InUse`, not a failure. Nothing is ever written into the player's real AoE3. What it
  could not restore gets its own message (`StatusEngineRestoreNoSource` / `StatusEngineRestoreInUse`)
  instead of the generic one. Pinned by `EngineRestoreTests`, where nearly every case is a refusal.
  (16) **A WolPatcher payload knows its version — `WolPatcherSettings.PayloadVersion`** (`1.2.0e`
  on the WoL built-in; `update.wol.payloadVersion` in a catalog manifest). A payload is a snapshot of
  ONE version while `UpdateInfo.xml` moves on, and `ResolveInstallVersion` guessed: the version
  DETECTED before a repair (older than the bytes, so recognition re-applied patches the snapshot
  already holds) and the LATEST UpdateInfo version for a fresh install (newer than the bytes the day
  a patch ships before a new snapshot — which then hides that patch). `PayloadResolution.Version`
  travels under the same rule as the SHA pins: only with the profile's OWN urls, never a user
  mirror. The catalog overlay (`ModRegistry.OverlayPayloadVersion`) takes a declared version, keeps
  the compiled one only when the catalog merely re-pins the compiled urls, and otherwise leaves it
  UNKNOWN — a different payload must never inherit `1.2.0e`. **Change it in the SAME edit as the
  urls**; `CatalogPayloadOverlayTests.TheWolBuiltInDeclaresTheVersionItsUrlsDownload` fails when
  they disagree. The live catalog's schema needs `payloadVersion` added before a manifest may use it
  (`additionalProperties: false`); the template schema already has it.
  (17) **Leftover base-game files are removed from installs ALREADY made, with no download —
  `Services/Repair/LeftoverCleanup`.** `CloneFilesRemovedByPatches` and the opt-in
  `SupersedeCompiledXml` run only when an overlay is laid, so an install made before them kept the
  player's compiled `.XMB` over the mod's `.xml` for ever, and an intact Repair downloaded nothing and
  changed nothing. The selection IS the install's (`NativeInstallService.SelectCloneFilesToRemove` /
  `SelectSupersededCompiledXml`) over the manifest's record of what shipped (`OverlayFiles` ∪
  `FileHashes`) — never wider: a shipped file, an addon-owned file, an `InPlaceOverlay`, a manifest
  that is not ours, one with no shipped list, or a folder that IS or HOLDS an AoE3 root are all
  refused (a clone inside the game's folder is the default layout and is not). Verify reports them as `IntegrityKind.Leftover`; alone they route to `RepairRoute.Cleanup`,
  never to a re-lay. Repair MOVES them to `AppPaths.DataDir\leftover-backup\<install key>\<time>`
  (newest 5 kept) before routing, names each in the log, and a file held open stays and is reported
  (`StatusLeftoverInUse`). No manifest write: none of these files is in `FileHashes` or
  `EngineFileHashes`. Pinned by `LeftoverCleanupTests`, where the refusals are the point.
  (18) **A re-lay asks for things in the order it can use the answers — R10a.** The plain-repair
  branch settles the version (the X→Y question) and the payload FIRST, then stops if the launcher
  already knows it is offline (`StopIfKnownOffline`, observed state only — never a probe), then
  measures the disk requirement on the real payload, asks for admin LAST, right before the first
  write, and re-checks the game (the verify above can take minutes). It used to ask for admin and
  space before knowing any of it, so an offline or declined repair still cost a UAC prompt. The
  admin prompt carries a ticket, `--repair-now=<modId>` (`:update` for a GitHubReleases update),
  that the elevated launcher resumes through `ResumeRepairAfterElevationAsync` — only for the ACTIVE,
  installed mod the ticket names. It is an ARGUMENT, not a file: an elevation may run as another
  Windows account, whose `%LocalAppData%` is not ours. `App.OnStartup` treats any ticket like
  `--update-now`, so the startup self-update never restarts out from under it. A picked version is
  not re-expressible on a command line, so that one has no ticket. Pinned by `RepairResumeTests`,
  where the malformed tickets are the point.
  (19) **One `privateSetupPath` key per INSTALL — `SetupPathPatcher.PlanKey`.** Every copy of a
  stock-exe mod shared one key derived from the display name: repairing copy 2 re-pointed it (copy 1
  then loaded copy 2's content), uninstalling a copy deleted the key the other still used (product-key
  prompt), and a catalogue rename made the next repair abort. The key is now the one the exe already
  names (`ReadPrivateKey`), else the previous manifest's, each kept only while no other LIVE install
  owns it (`IsKeyOwnedElsewhere`: its `setuppath` names another folder holding a manifest); otherwise
  the first free of `name`, `name #2` … `#9`. A copy sharing a key is MOVED with `Repatch`, which only
  rewrites a slot provably written by `Patch` (key + zero padding to 72 chars). `PlanPrivateKeyWrite`
  uses the same plan — it is the key the elevated helper writes up front, so the CLONE install path
  passes the previous manifest's key too (`NativeInstallService.InstallAsync`, as
  `InstallModOnlyAsync` always did): without it, a reinstall over a folder that used " #2" picked a
  different key at the end than the one the up-front check had asked Windows for, and failed after
  the download. Uninstall keeps a key another install still uses. Pinned by
  `PrivateKeyPerInstallTests`, where the refusals are the point.
  (20) **Results you can act on, and the cost before a big download — R14b.** A Verify that finds
  problems also raises a toast (`ShowVerifyResultToast`) with **Repair** (refused if the displayed mod
  changed since) and **Copy list** — the full `FormatLine` list, which otherwise lived only in the
  log while the status line showed ten; it is what a player pastes when asking for help. And a PLAIN
  repair whose payload is known to be ≥ 512 MB asks first (`ConfirmRepairCost`, `DlgRepairCost*`):
  the mod is published as one archive, so fixing one file downloads all of it, and doing that silently
  was the surprise. Declining is a clean cancel. Updates are not asked — downloading is what they are.
  **Found by clicking through the real UI, and each was invisible in code review:**
  (a) **the repair's RESULT was never on screen.** `ShowProgressCompleted` put it only in the hidden
  legacy subtitle, the strip showed an empty line under "Completed", and the re-check that follows
  every repair then wrote "Up to date" into `_statusMessage` — so after 4 s the player saw "Up to
  date" and nothing about what Repair did. The strip now shows the Completed subtitle, and
  `RestateRepairResult` puts the result back after the re-check unless that re-check offers
  something to act on (`RepairPolicy.KeepResultAfterRecheck`: pending patches or an update win).
  (b) **Copy list closed the card and took the Repair button with it** — see `ToastAction.KeepOpen`
  in the AppToast bullet. (c) **The cost question and the low-space warning that follows it were the
  white Windows `MessageBox`**; both are `ThemedConfirmDialog` now (below, under the dialog
  conventions). (d) **A failed Verify showed a CHECKMARK beside "Operation failed"**: the strip's
  glyph is set per operation when it starts and nothing replaced it on failure. `ShowProgressError`
  sets the error glyph and colour, and `RefreshIdleProgressPanel` restores the resting glyph.
  (21) **Granular restore, SHADOW stage — `Services/Repair/RemotePayloadIndex` +
  `GranularPlanner`.** Before a plain repair's full re-lay, `LogGranularShadowAsync` reads the
  payload's central directory over HTTP ranges (split `.zip.NNN` parts are one byte stream — every
  directory offset is into their CONCATENATION, which `PartReader` maps back; Zip64 is parsed, since
  WoL's payload is 5.28 GB / 54,162 entries — measured, read in ~1.1 s) and LOGS which damaged files a
  per-file restore could put back and what it would fetch. **It writes nothing and changes no
  decision**; 30 s bound, any failure is one log line. The verdicts are the refusals that got the
  earlier granular repair removed: `SizeDiffers` (a later patch changed the file — the payload holds
  the OLD bytes), `NotInPayload`, `NoFingerprint`, `Unsupported` method, and `Excluded` (addon-owned,
  a covered file while a translation is active, the exe patched for a private setup key). A size match
  is necessary, not sufficient: acting would also have to SHA-check the inflated bytes against the
  manifest. The wrapper rule is `ResolvePayloadPrefix`, so a one-folder payload matches as the install
  reads it. `RemoteZipIndex` (version fingerprinting) is deliberately left single-asset / non-Zip64.
  Pinned by `GranularShadowTests`.
  (22) **Granular restore, ACTING stage — developer mode only — `Services/Repair/GranularRestore`.**
  With `LauncherConfig.DeveloperMode` on and `GranularRestore.MayAct` true (EVERY damaged file
  `Coverable`, no `Structural` finding, ≤ 500 files, ≤ 1 GB, each ≤ 256 MB, and ≤ ¼ of the full
  download when its size is known) a plain repair fetches only those files' bytes over HTTP ranges
  (local header → data → inflate), and skips the cost question and the multi-GB space check.
  **Two phases, and nothing is written until the first is complete:** every file is fetched,
  size- AND SHA-256-checked against the MANIFEST (never the remote CRC) and written to
  `<file>.aoe3ml-new`; one failure deletes all staging and the ordinary full re-lay runs, WITH its
  questions. Then each original is backed up to `AppPaths.DataDir\granular-backup\<install key>\<time>`
  (5 sets kept) and swapped in; a failed swap rolls back the ones already swapped. The journal is
  opened just before the first swap. The tail treats it like a re-lay of exactly those files
  (recheck hashes them, addons re-applied only there) but stamps no new version — the bytes are the
  ones the manifest already names. Measured on this project's own WoL 1.2.0e install: 43,008 of
  43,141 recorded files coverable, and real files fetched from all three parts matched the manifest
  byte for byte. Pinned by `GranularRestoreTests`, where the SHA-mismatch, one-bad-file and
  half-failed-swap cases are the point.
  **Whether it may act is ONE predicate, `MainWindow.GranularRestoreEnabled`**, read by the repair
  AND by Verify's text: with it on, a Relay finding says "downloads only the damaged files when it
  can" (`VerifyRelayGranularBody`); with it off the old "will re-download the mod files"
  (`DlgVerifyRepairBody`) stays, because for that player it is true. Two copies of the condition is
  how the text would come to promise a download that does not happen, or the reverse.
  **It is the default now (2026-11-18), no longer developer mode**: `GranularRestoreEnabled` reads
  the player's "Download only what changed" (on by default) through the pure
  `Services/Repair/IncrementalDownloads` — off, the whole download and no shadow plan computed; a
  release that ships patches only still patches when off (it has no full download). The switch's
  hint says what it governs. Pinned by `IncrementalDownloadsTests`.

- **The install manifest now carries hashes, and `UpdateService` recognises the
  launcher's own byte-faithful payload FROM the manifest — keep the three maps in
  sync, and re-fingerprint after every patch (after the snapshot, after deletions).**
  `Models/InstallManifest.cs` gained three install-relative (forward-slash) maps
  plus a `FileFingerprint{size, sha256}` class: `KeyFileHashes` (Dict→**MD5** hex of
  the 3 `data\` version-key files), `FileHashes` (Dict→`FileFingerprint`, the overlay
  per-file SHA-256), and `EngineFileHashes` (Dict→`FileFingerprint`, the engine files
  — separate on purpose, see the verify bullet). Overlay hashes are captured **during
  the copy** in `CopyPayloadToDestinationAsync` — or, for a `DirectPayloadInstall` mod, while the
  file is written by `ExtractPayloadToDestinationAsync` — (canonical **pre-translation** bytes,
  consistent with what verify compares against the `_originals` snapshot); `WriteManifest`
  gained a `fileHashes` param, prunes it, and splits it into overlay vs engine. All
  three are empty on manifests written before this feature — verify/recognition degrade
  gracefully. **Why `KeyFileHashes` exists:** the launcher installs a byte-faithful
  copy of a canonical install, whose `data\` bytes never MD5-match any `UpdateInfo.xml`
  version, so the old MD5-vs-UpdateInfo detection couldn't identify a launcher install.
  `UpdateService.DetectCurrentVersionAsync` now falls through to `RecognizeFromManifest`
  → the pure, testable `RecognizeFromManifestData` (`ManifestRecognitionTests`): the
  **baseline path** trusts the manifest's recorded `Version` **only if the 3 live MD5s
  still match `KeyFileHashes`** (drift → returns null, don't trust it); the **migration
  path** trusts a pre-baseline manifest's `Version` outright (the next Repair re-stamps
  a real baseline). `ResolveVersionInfo` maps the recognised version to its
  `MinReqDownload`, synthesising one with `MinReqDownload=0` when the payload is newer
  than every known `UpdateInfo` entry (nothing pending). **Two invariants you must not
  break:** (a) **re-fingerprint after a patch** — `UpdateService.ApplyUpdatesAsync`
  tracks the files each `.tar.xz` touched (via `ArchiveService.ExtractTarXzWithBackupAsync`,
  which now RETURNS the created+overwritten set) and, **after** the translation snapshot
  refresh (so covered files hash `_originals`) and the delete-list, calls
  `NativeInstallService.RecaptureHashes` → merges into `FileHashes`, `PruneMissingHashes`,
  MERGES `EngineFileHashes` (never recomputes it — see item 14 of the repair-hardening bullet),
  saves. It's wrapped non-fatal (try/catch +
  `DiagnosticLog`) — a patched install is the normal WoL state and must stay verifiable.
  **That same block then re-applies the user's enabled ADDONS** (`ReapplyAddonsAsync`),
  deliberately AFTER the hash refresh — re-applying re-captures those files again with
  the addon's bytes, so the order is load-bearing; it's best-effort, so an addon can
  never fail an update (see `.claude/rules/addons.md`).
  **The same post-patch block ALSO re-stamps the version-KEY baseline** (`KeyFileHashes`
  + `manifest.Version`), which used to be a real bug: `KeyFileHashes` was written ONLY at
  install/repair, never after a patch, so a patched-to-current install kept the PRE-patch
  3-MD5 baseline → `RecognizeFromManifestData` computed `intact=false` → "live files
  drifted" → NO MATCH. So a genuine 1.2.0e install whose UpdateInfo was momentarily
  stale/unreachable read as unrecognized. The re-stamp computes the 3 MD5s the SAME way
  `DetectCurrentVersionAsync` reads them (`ComputeRecognitionKeyHashesAsync`: proto/tech
  live, stringtabley from `_originals` — NOT `NativeInstallService.ComputeKeyFileHashes`,
  which reads stringtabley LIVE and would drift under an active translation) and sets
  `KeyFileHashes` + `Version` TOGETHER to `LatestVersion.Ver` (never one without the
  other) so the baseline always matches what recognition later compares against. (Old
  drifted manifests self-heal on the next patch/Repair; the valid-install guard below
  covers them meanwhile.)
  (b) **`PruneMissingHashes` is mandatory after any deletion** (delete-list,
  `ApplyUpdateDeletions`): a fingerprint left for a deleted file makes verify report a
  false "missing" and granular Repair **resurrect** a file the pipeline intentionally
  stripped — inverting the strip. (See also the byte-faithful + delete-list bullets.)

- **A VALID install whose version can't be recognized NEVER gets offered a destructive
  from-scratch reinstall — `ApplyCheckResult` shows PLAY, not Install.** The failure it
  guards: WoL's UpdateInfo (`aoe3wol.com` over HTTP) intermittently returns a
  short/truncated body; `UpdateInfoService.FetchAsync` used the primary unless it THREW
  (a truncated body fails `LoadXml`), then fell to the ALT **without any version-count
  validation** — see the version-count bullet below, which closed that half. The old ALT
  was a SourceForge mirror **frozen at 1.0.9h**, so
  the fallback served an ancient UpdateInfo → a real 1.2.0e install matched no `<version>`
  → NO MATCH → (manifest baseline drifted, see above, so no rescue) → the install path was
  VALID but `CurrentVersion==null` with bogus pending downloads → the UI offered a **full
  reinstall** (users started a 4 GB re-download into `Wars of Liberty (2)`). Two fixes:
  (1) **`ModRegistry._builtIn` WoL UpdateInfo URLs: primary = `https://aoe3wol.com/updates/UpdateInfo.xml`,
  alt = `http://aoe3wol.com/updates/UpdateInfo.xml`.** aoe3wol's HTTP endpoint returns a
  truncated ~7 KB body (fails XML parse) — consistently — while HTTPS serves the correct
  complete file (47 versions, verified live), so HTTPS is the primary and HTTP the fallback
  (in case it recovers). The old alt was the ancient SourceForge mirror (frozen at 1.0.9h)
  — falling back to THAT is what made a valid 1.2.0e install read as unrecognized. (The
  built-in shadows the catalog, so this can't be fixed from `mod.json` — recompile only;
  the template `mod.json` was synced for consistency.)
  **⚠ THAT FIX WAS DEAD ON ARRIVAL FOR EVERY EXISTING USER UNTIL `MigrateUpdateInfoUrls`, and
  the shape is worth recognising because nothing about it looks wrong in a diff.**
  `UpdateService.EffectiveUpdateInfoUrl()` prefers `_config.UpdateInfoUrl` over the profile
  **whenever it is non-empty** — and `LauncherConfig` shipped it with a non-empty DEFAULT
  (`http://aoe3wol.com/...`, the truncated endpoint) plus the frozen SourceForge mirror as the
  alt. Every property is serialised on the first `Save()`, so both were stamped into every
  config on disk; the corrected `ModRegistry` URLs above were therefore **never once used** for
  WoL, and the launcher took exactly the broken-primary → frozen-mirror path this bullet exists
  to describe. Fixed by emptying both defaults (the field is an *override*, and an override with
  a default is not one) plus `LauncherConfig.MigrateUpdateInfoUrls`, modelled on
  `MigrateLobbyBaseUrl` — the pure half is `ApplyUpdateInfoUrlMigration`, pinned by
  `LauncherConfigMigrationTests`, where **the REJECTION cases are the point**: it clears the two
  known-bad values *whole and case-insensitively* and never a mirror the user chose, and a
  substring match would wrongly clear the corrected HTTPS url on the very same host. **Don't give
  either field a non-empty default again** — the general rule is that a config field which
  overrides a profile must default to empty, or it silently overrides for everybody. **`payloadZipUrls`
  was the third case, found when the WoL payload moved from release `updater` to `1.2.0e`:** its
  default was the three `updater` parts, `UpdateService.EffectivePayloadZipUrls()` prefers it over
  the profile, so changing `ModRegistry` alone reached nobody. Emptied, plus
  `MigratePayloadZipUrls` / `ApplyPayloadZipUrlMigration`, which clears only that exact three-url
  list (pinned in `LauncherConfigMigrationTests`). The payload itself is built by
  `package-wol-payload.ps1`, which packs a patched WoL folder byte-for-byte (nothing excluded:
  even `README.md`/`validate_*.py` arrive with the official patches), requires the ROOT
  `wolai.upl`, and only WARNS on an `AI3\wolai.upl` — patch 1.1.1b's delete list removes that
  one, so it is not a Defender casualty. (2) **`ApplyCheckResult`'s
  `!versionKnown` branch is split on `result.IsValidInstall`**: a VALID-but-unrecognized
  install → `SetPrimaryAction(Play)` + neutral `StatusInstalledVersionUnknown` + **clears
  `_pendingDownloads`** (so nothing — e.g. a `--update-now` auto-apply — acts on the
  stale/downgrade "updates"); only a NON-valid install keeps the destructive Install CTA.
  **(3) The SAME guard is mirrored in `ModPropertiesDialog`** so the gear-menu dialog never
  contradicts the dashboard: `CheckUpdatesBtn_Click` shows `StatusInstalledVersionUnknown`
  (not "update available") when `result.IsValidInstall && result.CurrentVersion == null`,
  and `LoadGeneral` shows `ModPropVersionUnknown` ("installed — version not verified")
  instead of "(not installed)" when the version is null but `_service.InstallPath` is set.
  Without this, Properties said "An update is available — open the launcher to install it"
  while the dashboard showed Play → the user clicked "update" and nothing happened. Same
  philosophy as the offline fallback: a mod on disk stays playable regardless of a
  flaky/stale UpdateInfo; Repair/reinstall stays available via the gear menu but is never
  pushed, and every surface agrees.

- **An `UpdateInfo.xml` that PARSES but lists no versions counts as a FAILED fetch, not a
  successful one — `UpdateInfoService.IsUsable` — and the last validated manifest is kept
  on disk as a last resort.** This is the other half of the bullet above. `FetchAsync`
  only ever treated an EXCEPTION as failure, so a truncated body whose cut happens to land
  on an element boundary is still well-formed XML: it parsed, `ConnectivityState.ReportSuccess()`
  was reported, and `CheckCoreAsync` got `Versions = []` → `latest = null` → a perfectly
  good 1.2.0e install reads as matching no known version. Indistinguishable downstream
  from the failure that had users re-downloading 4 GB into `Wars of Liberty (2)`, and
  invisible in a diagnostic bundle because nothing errored. Now `FetchFromUrlAsync` throws
  `InvalidDataException` when `IsUsable` is false (versions count == 0), so **the ALT URL
  gets its turn** instead of the empty primary being accepted; if the ALT is empty too,
  `CheckAsync`'s existing catch degrades to `BuildOfflineResult`, which keeps PLAY and
  never proposes a reinstall. **The cache is deliberately NOT `DiagnosticLog.SaveSnapshot`'s
  `UpdateInfo-snapshot.xml`** — that one is a single shared file written even for the
  garbage bodies (which is exactly what makes it useful in a bundle), so reading it back
  would reintroduce the truncation this guards against. The validated copy is per-mod
  (`AppPaths.DataDir\updateinfo-cache-<modId>.xml`, keyed by the `cacheKey` argument
  `UpdateService` passes as `_profile.Id`), written only after a manifest passes
  `IsUsable`, and re-validated on read so a half-written cache can't do what a truncated
  download would have. **Risk direction, and why the cache is safe:** a stale manifest can
  only list FEWER patches than the live one, never invent one — `ComputePendingDownloads`
  filters by `MinReqDownload` and id. `IsUsable` and `ParseXml` are pure and pinned by
  `UpdateInfoServiceTests` (the empty-but-well-formed case is the point); before this the
  whole file had no test at all, making it the least-guarded link in the WoL version chain.

- **A STALE `translations\_originals\` snapshot used to brick an install — detection
  falls back to the LIVE stringtabley when the snapshot matches nothing, and re-syncs
  it. The refresh's guard is load-bearing.** `_originals` is only a COPY of the live
  file taken by `RefreshOriginalsSnapshot` at install/patch/pack time, so **a patch
  applied BY HAND** (copy-pasting the files — a workaround that circulates in the
  community) refreshes `data\` and leaves the snapshot on the OLD version. Since
  `DetectCurrentVersionAsync` hashes the snapshot on purpose (localization invariance),
  it then matches NOTHING — and that is not cosmetic, it makes the mod unusable in three
  ways at once, all from the one cause: (a) no version → the UI queues the **ENTIRE**
  patch chain (44 downloads from 1.0.13, 142 MB) instead of a real update, so "there's
  an update but it won't update"; (b) `ModHashService` hashes the same three files
  through the same snapshot → a HYBRID fingerprint matching no peer → **every lobby join
  is rejected as a version mismatch**; (c) the mod reads as unrecognized. Seen in the
  wild (user 69metal69): `proto=OK tech=OK` for 1.2.0e with an `_originals` stringtabley
  still at 1.2.0c2 — confirmed against his own `UpdateInfo.xml` snapshot. Fix: when the
  snapshot matched no version, retry the triple with the **live** file; on a match, use
  it and call `RefreshOriginalsSnapshot()` — which also repairs the MP fingerprint for
  free, since `ModHashService` reads that same snapshot (no change needed there).
  **The guard: only refresh when the live file MATCHES a known version** — that is what
  proves it is the canonical English one. With a translation applied the live file is
  the TRANSLATED one and matches nothing, so the fallback never fires and the snapshot
  is left alone; refreshing unconditionally would copy the translated file over the only
  canonical-English backup and permanently destroy BOTH revert-to-English and the
  fingerprint. The snapshot stays the PRIMARY source (that invariance is what lets a
  Spanish install play with English peers) — this is strictly a fallback for the case
  that currently just breaks. The **mirror case is deliberately NOT auto-healed**: live
  stale + snapshot correct (the game then shows an old version string) is left alone,
  because the live file may be NEWER than the snapshot — exactly what a hand-pasted
  patch produces — and auto-reverting would undo the user's own fix. Pinned by
  `StaleOriginalsFallbackTests`, where the **translation-applied case is the important
  one** (it's what protects the backup).

- **`IsolatedFolder` detection ALSO requires the base-game ENGINE at the folder root, not
  just the probe — a folder with only the mod's overlay is NOT an install.**
  `ModInstallProbe.Inspect` checks, for `ModInstallType.IsolatedFolder` only, that at least
  one engine DLL (`RockallDLL.dll`/`binkw32.dll`/`granny2.dll`/`deformerdlly.dll`) sits at the
  install root (new `ProbeOutcome.EngineMissing`, ranked between `MarkerMissing` and `Match`).
  An `IsolatedFolder` real install is a full AoE3 clone (bin\ flattened to root), so the engine
  is always there; a folder with the probe but no engine is a leftover **manual download of
  the mod's overlay** — the Napoleonic Era bug: the launcher adopted the user's stray
  `Napoleonic era\` folder (had `age3n.exe`, no engine, no manifest), read it as installed, and
  — being `GitHubReleases` with no known version — offered a bogus **Update** for a mod it never
  installed (the `ghUnknownInstalled` CTA). **Only `IsolatedFolder`:** an `InPlaceOverlay` mod
  installs INTO the base game, whose engine lives in `bin\`, not the install-path root, so the
  check is skipped for it. The engine list is the non-data `VerifyService.EngineCandidates`
  (NOT the data version-key files — a mod may ship its own, e.g. NE's `proton.xml` vs
  `protoy.xml`). Load-bearing: the install order (clone engine → flatten → overlay adds the
  probe LAST) means "probe without engine" never exists mid-install, so this can't reject an
  install in progress. Pinned by `ModInstallProbeTests` (engine-missing rejected, any single
  DLL satisfies, InPlaceOverlay unaffected); `ModInstallScannerTests`' fixtures lay the engine
  too. The stale `installPath` such an adopted folder left in the config self-heals — the next
  `ResolveInstallPath` rejects it as an invalid cached path.
  **That last sentence was FICTION until `UpdateService` was made to actually call this — it
  had its own, weaker copy of the rule, and the invariant above held nowhere on the
  resolution path.** `UpdateService.LooksLikeRealModInstall` used to be a local two-liner:
  require `InstallMarker` when the profile declares one, `return true` otherwise — **without
  touching the disk**. Napoleonic Era declares no marker, so every adoption path in that class
  (ctor cache, `forceInstallPath` step 0, cached path, registry, disk scan, broad scan)
  collapsed to "the probe file exists". The engine-less overlay folder above satisfied that,
  so the launcher reported it installed, showed PLAY, and `age3n.exe` died two seconds after
  every launch with nothing in the UI and a bare `Game exited.` in the log — the user's "I
  press play and it doesn't start". `CheckAsync`'s `valid` (which becomes
  `CheckResult.IsValidInstall` → `_modIsInstalled` → the PLAY-vs-INSTALL CTA) was looser
  still: probe file only. Both now go through `ModInstallProbe`. **Keep exactly one source of
  truth for "is this an install"** — a second opinion is how these drifted apart, and an empty
  `InstallMarker` must never again be read as "valid": no marker means *the probe is already
  exclusive*, not *skip the remaining checks*.
  **That rule is now STRUCTURAL, not just written down: `UpdateService.IsRealInstall` is a
  METHOD, where it used to be a two-call conjunction you had to remember to type.** The gate
  was `IsProfileInstalled(p) && LooksLikeRealModInstall(p)`, spelled out at six sites — and
  the second half had ALREADY gone missing at one of them (the `valid` recomputed after
  `BroadFallbackScan`). That site happened to be harmless, because the scan validates its own
  hits, but a conjunction that is correct only by luck at one of six sites is the same drift
  this bullet is about, one step from repeating. The first half was also redundant wherever a
  probe file IS declared, since `ModInstallProbe.Inspect` checks it too. `IsRealInstall` is
  `ModInstallProbe.LooksLikeModInstall` **plus one legacy allowance**: a profile declaring NO
  probe file must still pass `RegistryService.IsValidInstall` (the WoL `art\zulushield` marker),
  which is how pre-probe-file installs stay recognised — `Inspect` SKIPS the probe step for
  such a profile rather than failing it, so dropping that half would have silently widened
  the gate instead of narrowing it. `LooksLikeRealModInstall` is gone; don't reintroduce a
  second predicate beside `IsRealInstall`. Pinned by the no-probe-file cases in
  `ModInstallProbeTests`.

  **The engine requirement now covers `InPlaceOverlay` too — the old exemption was a hole,
  not a design.** It was written on the reasoning that an overlay's engine "lives in `bin\`,
  not the install root", which held only while overlays installed to the AoE3 ROOT. They now
  install to the folder the engine reads from (see the next bullet), so the exemption stopped
  protecting anything and started hiding the exact failure it sat next to: switching Napoleonic
  Era to `InPlaceOverlay` made its engine-less leftover folder pass again, by the other route.
  The two types differ only in WHERE the engine may be: `IsolatedFolder` requires it at the
  root exactly (a clone flattens `bin\` into the root), `InPlaceOverlay` accepts it at the path
  **or one level down in `bin\`** (`HasEngineNearby`) — a Steam overlay lands in `…\bin` where
  the engine is, other layouts keep `data\` at the root with the executables under `bin\`.
  Accepting both is what makes the check layout-independent instead of a guess.

- **`InPlaceOverlay` installs through `InstallModOnlyAsync` — the CLONE branch must never see
  it, because a clone stamps `clonedAoe3: true` and that flag is what tells Uninstall it may
  delete the whole folder.** `MainWindow.InstallAsync` computes `overlayInPlace`
  (`InstallType == InPlaceOverlay && !addNewSlot`) and routes on it; `addNewSlot` still clones,
  since two overlays can't share one game folder. The chain that makes this safe:
  a FIRST `InstallModOnlyAsync` has no previous manifest, so `InstallIdentity.ForReoverlay` yields
  `clonedAoe3: false` / `aoe3SourcePath: null` (a later re-overlay CARRIES whatever the install
  already recorded — see the repair-hardening bullet) →
  `UninstallService` takes the `overlayOnly` branch → only `OverlayNetNew` is removed and the
  player's AoE3 survives. **Caveat:** files the mod OVERWROTE aren't restored (Napoleonic Era
  overwrites exactly 1 of its 552); uninstall removes what was added, it doesn't revert what
  was replaced.
  **Why this is written so emphatically:** the type used to be ignored by the whole pipeline —
  the clone-vs-not decision hung on `aoe3SourcePath == null`, and `InstallFolderDialog`
  guaranteed it was never null, so `InstallModOnlyAsync` was dead code from `InstallAsync` and
  EVERY install stamped `clonedAoe3: true`. With the overlay destination pointed at the real
  game folder (which is where an overlay belongs), that combination would have cloned
  `directx\`/`msxml\` INTO the user's `bin\`, left a manifest there that makes
  `FolderCloneService` exclude `bin\` from every future clone (producing engine-less installs),
  and armed a **recursive delete of their AoE3** on uninstall. Two guards keep that from coming
  back: `InstallFolderDialog` still demands an AoE3 source for every CLONING install (the
  `requiresAoe3Source` flag only drops it for overlays), and `FindAoe3FolderConflict` refuses a
  destination that IS a detected `GameFolder`/`ModRoot` — skipped for overlays, since that is
  precisely where they go. The `…\Age Of Empires 3\<Mod Name>` convention stays allowed.
  **The overlay destination is the folder holding `data\`**, resolved with the same
  `GameLauncher.FindAoe3InstallRoot` the stock-game profile uses (parent of `bin\`, else the
  exe's folder — whichever has `data\`): `…\Age Of Empires 3\bin` on Steam, the root on a flat
  layout. `ModRoot` is one level above everything AoE3 loads.
  **Model choice for a non-UHC mod — the axis is WHERE THE EXE LOOKS, not whether the mod
  overwrites anything.** A non-UHC exe resolves its content through the registry `setuppath`,
  so any mod living in its own folder → `IsolatedFolder` + `privateSetupPath: true`, which
  gives it a key of its own and leaves vanilla's alone, both playable side by side. That is
  what BOTH shipped non-UHC mods use — Napoleonic Era and Struggle of Indonesia — even though
  only SoI overwrites base files. `InPlaceOverlay` (no key, install into the real AoE3) is
  still valid for a purely additive mod but **nothing ships on it**; see the fuller treatment
  in the UHC gotcha below before choosing it. The older `setupPathRedirect: true` solved the
  same problem with a junction and is mutually exclusive with vanilla while it runs — legacy,
  don't pick it for a new mod.
  **Applying UHC ourselves is not an option** — measured: WoL's UHC `age3y.exe` is 11,591,680
  bytes against the stock 11,598,648, a different *build* rather than a byte patch, so there is
  no "apply UHC" operation an installer could perform. It's done by the mod authors at build
  time.

- **A game that exits within `GameInstantExitSeconds` (8 s) of launching is reported as a
  FAILED start, not a short session.** `StartGameMonitor` only ever asked "is the pid still
  alive", so a game that couldn't start at all was indistinguishable from someone opening and
  quitting: the sole trace was `Game exited.` This is what let a broken install be launched
  over and over in silence. `MainWindow` stamps `_gameStartedUtc` beside `_gameProcessId` and
  `OnGameExited` warns (toast + status line, pointing at Verify/Repair) when the game died on
  its own inside that window. **`_stopRequestedByUser` is load-bearing**: `StopButton_Click`
  and `EnsureGameNotRunning`'s kill both set it, or pressing Stop — or agreeing to close the
  game before an install — would report the user's own action as a crash. The decision is made
  at the TOP of `OnGameExited`, before the bookkeeping it reads is cleared.

- **Install detection is by CONTENT, never by folder name —
  `InstallProbeFile` + an optional `InstallMarker`, unified in
  `Services/ModInstallProbe.cs`.** The historical bug: WoL (an
  `IsolatedFolder` mod) was only recognised when its folder was literally
  named "Wars of Liberty", so renaming/moving it — or pointing the launcher at
  it via "Change mod folder" — made it read as **not installed** (the next
  `CheckAsync` re-rejected the path and wiped it). Root cause: WoL's probe file
  `data\stringtabley.xml` ALSO ships in vanilla AoE3, so the old code used the
  **leaf folder name** (must equal `DisplayName`) as a proxy for "this isn't
  vanilla". The fix replaces that proxy with a content **marker** — a file/dir
  unique to the mod and absent from the base game it clones/overlays
  (`ModProfile.InstallMarker`; WoL = `art\zulushield`, the SAME marker the
  legacy Java updater and `RegistryService.IsValidInstall` already use). The
  single rule lives in `ModInstallProbe.LooksLikeModInstall(path, profile)`:
  folder exists → probe present (if declared) → marker present (if declared) →
  true; the **folder name is never consulted**. `UpdateService` uses it two
  ways: **`IsRealInstall` — the single gate every adoption route in that class
  goes through** (ctor cache fast-path, the forced/user-picked step 0, the saved
  path, the registry, the near-AoE3 disk scan, the broad scan, and the `valid`
  that becomes `CheckResult.IsValidInstall`), so a renamed install survives the
  re-check; and `IsolatedCandidates`' SECOND pass, which enumerates one
  level under the AoE3 root / its `bin\` / the parent-that-holds-AoE3-as-sibling
  and yields any child that passes the content check — so WoL is auto-detected
  in a folder with ANY name (the first pass still tries the name-based happy
  path as a fast guess). `MainWindow`'s tile-side `SavedPathLooksValid` and the
  manual-picker `LooksLikeModInstall` delegate to the same helper (the picker
  keeps its WoL Inno-registry fallback). **This is GENERIC, not WoL-specific:**
  Improvement Mod needs nothing (overlay, probe `age3m.exe` is exclusive, never
  used the name); catalog mods can declare `install.marker` in `mod.json`
  (exposed in `mod.schema.json`, documented in `docs/MODDING.md`). Declare a
  marker only when your probe file is shared with AoE3 — if the probe is already
  exclusive, it suffices alone, and the content scan needs at least one signal
  (probe or marker) or it bails (else every subfolder would match). Don't
  reintroduce a folder-name check; the marker is the anti-vanilla signal now.
  Pinned by `WarsOfLibertyLauncher.Tests/ModInstallProbeTests`.
  **⚠ "DECLARE A MARKER ONLY WHEN THE PROBE IS SHARED WITH VANILLA" WAS WRONG, AND THE
  CORRECTION COST A USER A MOD.** That rule — stated above, in `docs/MODDING.md` twice and
  in the catalog schema — treats "exclusive to my mod" as a property of the FILE. It is a
  property of the file **and of every folder that file can end up in**, and an
  `IsolatedFolder` install is a CLONE of the player's AoE3 folder: anything loose in that
  folder is copied into every mod folder on the machine. Napoleonic Era declared probe
  `age3n.exe` and no marker, on exactly the reasoning above. One orphan `age3n.exe` left in
  the AoE3 root by an old install rode the clone into Wars of Liberty's and Struggle of
  Indonesia's folders, both then read as Napoleonic Era installs, and **the launcher deleted
  the user's Struggle of Indonesia — 11,408 files — while reporting that it was uninstalling
  Napoleonic Era.** So: **every mod declares a marker, and it should be a DATA file it
  ships, never the executable.**
  **The launcher-side answer is OWNERSHIP, and it is the manifest it was already writing.**
  `NativeInstallService.WriteManifest` has stamped `modId` into every `install-manifest.json`
  since manifests gained the field, and **nothing had ever read it back**. Now
  `ModInstallProbe.Inspect` returns the new `ProbeOutcome.ForeignInstall` for a folder whose
  manifest names a different mod, which closes adoption at the source — the scanner,
  `ResolveInstallPath` and the manual picker all reach it through `LooksLikeModInstall`. It
  is the mirror of a rule the repo already trusted the other way round:
  `AoE3Detector.IsCleanAoE3Folder` refuses any folder holding a manifest as a clone SOURCE.
  ⚠ **It refuses only on POSITIVE evidence** — manifest present, `modId` non-empty, and not
  ours. `InstallManifest.ModId` is declared non-nullable with a `""` initialiser, but
  `"modId": null` writes a real null straight over it (System.Text.Json does not enforce the
  annotation), so `ManifestClaimsAnotherMod` takes a `string?` and leads with
  `IsNullOrWhiteSpace`: a plain `!=` there would read every legacy install as foreign and
  refuse to detect OR uninstall it. An unreadable manifest is likewise no evidence — which is
  the honest residual, and the reason the catalog marker is the half of the fix the launcher
  cannot supply. ⚠ `Inspect` runs once per directory under a 20,000-directory scan cap, so
  the check is `File.Exists`-then-parse, never parse-per-folder.
  ⚠ **One id is not enough once a mod is renamed.** A catalog rename changes the mod's id
  while the install folder on disk keeps the old stamp, so the mod's own installation would
  read as foreign — the probe reports `ForeignInstall`, `ResolveInstallPath` wipes the cached
  path, the disk scan rejects the same folder again, and the launcher offers a fresh multi-GB
  install beside the one already there. `ManifestClaimsAnotherMod` therefore also accepts the
  ids in `ModProfile.PreviousIds` (from the manifest's `previousIds`). That widening is
  one-way and bounded: it only ever adds ids a profile's OWN manifest declares — a tier-3
  reviewed change catalog-side — and `ModRegistry.SanitizePreviousIds` /
  `StripLivePreviousIds` additionally refuse a built-in id or one still live in the catalog,
  so no mod can reach another's folder. It must ship in the SAME build as
  `LauncherConfig.MigrateModId`: state moved without the probe fix is the sharpest failure
  mode there is.
  **Ranked just below `Match`, above `InstallInProgress`** — a finished install of someone
  else is more install-like than a half-written one of ours — because
  `ResolvePickedModInstall` reports the HIGHEST outcome across candidates, and that ranking
  is what lets the folder picker name the owner instead of listing signals.
  **`UninstallService.Plan` keeps its OWN copy of the veto and must not be reduced to calling
  the detector.** Detection and destruction are different questions with different costs: a
  wrong yes on detection is a wrong version chip, a wrong yes there is 11,408 files. Its gate
  was a single `File.Exists` on the probe file; it is now (1) refuse a foreign manifest —
  **before `ShouldRemoveOverlayOnly` is consulted**, because the overlay branch walks the
  FOREIGN manifest's net-new list and then deletes that manifest, so the next click on the
  same folder escalates to a blanket delete — (2) allow outright if the manifest names US,
  which is what keeps a DAMAGED install removable, else (3) `MayUninstallWithoutOwnership`.
  ⚠ That predicate is deliberately **not** `== Match`: `InstallInProgress` must be allowed,
  since an install that died mid-write is precisely what a user needs to remove, and the
  legacy no-probe-file profile still needs its `RegistryService.IsValidInstall` allowance.
  **Uninstall also CLEARS the per-mod state now** (`ModState.ClearInstallState`, the mirror of
  `AdoptInstall`, and only on the branch that leaves no install — the promotion branch has a
  live copy whose version is real). `LastKnownVersion` had never been cleared by any code path
  in the repo, which is why a mod re-detected in somebody else's folder came back wearing a
  version chip and an Update button. ⚠ The triple `LastKnownLatestVersion` /
  `LatestReleaseETag` / `LatestReleaseRepo` **survives**: it describes what is available
  upstream, which is still true with nothing installed, and it is indivisible — clearing one
  re-opens the tagless-304 or wrong-repo bug the others exist to close.
  Two smaller guards came with it: `FolderCloneService.SkipPatterns` now drops
  `*-manifest.json` so a manifest at the clone SOURCE root is never carried into the
  destination, and the disk-scan adoption log names its EVIDENCE (`own-manifest` vs
  `content signals only`), because that adoption is silent, it PERSISTS, and reconstructing it
  from timestamps on disk is what this incident cost.
  **The SEARCH for that install was later made robust in WHERE it looks (never in
  WHAT counts — the marker gate above is untouched), via `Services/ModInstallScanner.cs`.**
  The gap: the auto-scan only looked one level inside/next to a detected AoE3 install,
  so WoL on an unrelated drive (`D:\Juegos\WoL`), nested (`…\AoE3\Mods\WoL`), or with
  AoE3 undetected read as "not installed". `ModInstallScanner.FindDeep(root, profile,
  maxDepth, ct, visited?)` is a bounded BFS (skips system dirs, per-dir IO swallow, lazy
  yield, `MaxDirsScanned` cap, cancellable) that delegates each folder to
  `ModInstallProbe.LooksLikeModInstall` — so it can NEVER promote vanilla AoE3 to WoL.
  `FindBroad`/`EnumerateLikelyRoots(includeDriveRoots)` scan a curated root set (every
  `AoE3Detector.FindAll` ModRoot/GameFolder/parent, Steam-library `steamapps\common`, and per
  fixed drive the Program Files variants + — **only when `includeDriveRoots`** — the bare drive
  root) with a shared visited-set. **The bare-drive-root crawl is gated because enumerating whole
  drives (`C:\`, `D:\`…) is a ransomware-adjacent behavioural signal for AV heuristics; the
  AUTOMATIC/passive scan opts OUT (`includeDriveRoots:false`) and the MANUAL/user-initiated search
  keeps it in** (see uses 2 vs 4 below). `FindBroad`/`FindDeep` also take a `maxDirs` cap (default
  `MaxDirsScanned`=20_000; the passive scan passes a lower 6_000). `IsBareDriveRoot` (internal,
  unit-tested) classifies `C:\` vs `C:\Program Files\`. Four wired uses:
  (1) `IsolatedCandidates` pass-2 now scans the AoE3 root/`bin\` **2 levels** deep (parent
  still 1) via `FindDeep` — catches `Mods\WoL`, still bounded to the AoE3 tree, still
  synchronous (cheap). (2) A **broad fallback** in `UpdateService.CheckAsync`
  (`BroadFallbackScan`) runs `FindBroad` **off the UI thread** (`Task.Run`) ONLY when the cheap
  resolution (cache / registry / near-AoE3 scan) failed, gated to isolated-folder + non-stock +
  has-content-signal, and **once per session per profile** (`s_broadScanAttempted`, static) so a
  not-installed user pays it at most once. **This automatic scan is CONSERVATIVE**
  (`includeDriveRoots:false`, `maxDirs:6000`): it does NOT crawl bare drive roots — it covers only
  near-AoE3 + Steam `steamapps\common` + Program Files — to keep the unprompted background scan off
  AV behavioural radar. A mod on a bare drive root (`D:\WoL`) is instead found via use (4) below. (3) The manual folder picker
  (`MainWindow.ResolvePickedModInstall`, used by "Change mod folder" + "Add existing
  folder") deep-scans the CHOSEN tree (maxDepth 4) after the shallow candidates miss —
  point at any reasonable ancestor and it's found. (4) A hero **"¿YA LO TIENES?" / "ALREADY
  INSTALLED?"** button (`DashboardSearchInstallButton`, shown next to Install only when an
  isolated-folder non-stock mod reads not-installed) + the ModProperties → LOCAL FILES
  **"Search for my install…"** button both call `MainWindow.SearchInstallAsync` →
  `FindBroad` off-thread with the **THOROUGH defaults** (`includeDriveRoots:true`, full cap — a
  broad scan is expected when the user explicitly asks), adopt the first hit (near-AoE3 roots
  first) + re-check. **This is the deliberate split: passive scan quiet, on-demand scan
  exhaustive.** Also:
  `RegistryService.FindInstallPath` now reads **HKCU** as well as HKLM (per-user Inno
  installs). **Load-bearing:** the broad scan NEVER relaxes the marker (no
  false-positive-on-vanilla), NEVER runs on the UI thread, and is bounded (no full-disk
  crawl) — and the PASSIVE variant additionally skips bare-drive-root enumeration. Pinned by
  `WarsOfLibertyLauncher.Tests/ModInstallScannerTests` (nested-found / maxDepth / system-dir-skip /
  no-marker-rejected / multiple / shared-visited / **maxDirs-cap / IsBareDriveRoot**). **Known
  simplifications (not yet done):** the multi-install case adopts the first hit + tells the
  user to pick a specific one via "Change mod folder" (no chooser dialog yet); the whole
  search UI needs a manual Windows click-test (build/unit-tests don't exercise it).
  **A manually-picked folder that content-validates is now ADOPTED DIRECTLY, and the
  picker is no longer a silent black box — both from a real diagnostic bundle.** The bug: a
  user pointed "Change mod folder" at a valid separate WoL install (`D:\Wars of Liberty`);
  the picker MATCHED it (probe + marker present), `BrowseButton_Click` wrote
  `st.InstallPath = resolved` + `Save()` + `CheckAsync()` — yet `ResolveInstallPath` read
  `state.InstallPath` back EMPTY (no "rejecting stale cache" log, which only fires on a
  NON-empty invalid path), so the mod stayed "not installed". Deterministic (2/2), and
  unexplained statically (`GetActiveState()` and `GetState(profile.Id)` resolve to the SAME
  `ModState`; `_config` is one shared reference). Two fixes plus instrumentation:
  (1) **`ModInstallProbe.Inspect(path, profile) -> ProbeOutcome`** {NotADirectory, ProbeMissing,
  MarkerMissing, Match} (ordered least→most install-like) reports WHICH check failed;
  `LooksLikeModInstall` is now a wrapper `=> Inspect(...) == Match`. `ResolvePickedModInstall`
  logs the chosen folder + each candidate's outcome + the deep-scan hit, and returns the
  best (closest) failure reason so the rejection message can name the MISSING signal — a
  marker-missing folder (looks like base AoE3 / an uninstalled overlay) shows
  `DlgInvalidFolderMarkerBody` ("missing `art\zulushield`… reinstall"), everything else the
  probe+marker list (`DlgInvalidFolderBody`). Pinned by `ModInstallProbeTests`.
  (2) **`forceInstallPath`**: the picked, already-validated path is threaded THROUGH the
  check — `MainWindow.CheckAsync(forceInstallPath)` (optional; skips the session cache
  fast-path when set) → `UpdateService.CheckAsync(..., forceInstallPath)` →
  `ResolveInstallPath(forced)`, whose new **step 0** adopts `forced` directly when it passes
  `IsRealInstall` (re-validated defensively; invalid falls
  through to normal resolution). So a valid manual pick is adopted **without depending on the
  cached-path read that was observed failing.** Both "Change mod folder" (`BrowseButton_Click`)
  and "Add existing folder" (`AddExistingCopy`, when there is NO active install — otherwise it
  registers an inactive copy as before) route through it. Invariant: **a manual pick that
  validates probe+marker is ALWAYS adopted.** (3) **Instrumentation kept**: `ResolveInstallPath`
  now logs, at the top of every check, the `_profile.Id` + the `state.InstallPath` it actually
  reads + `forced` + `hasMultiple`, and `BrowseButton_Click` logs a readback of the ids/state
  right after the write — so the next bundle pins WHY the normal config read returned empty
  (root cause of the paradox still open; the `forceInstallPath` fix unblocks the user
  regardless). Don't drop the top-of-`ResolveInstallPath` log or the forced step-0.

- **Finding the BASE AoE3 install (`AoE3Detector.FindAll`) is by CONTENT too —
  the signal is the file `age3y.exe`, NOT the folder name.** `age3y.exe` is the
  exclusive executable of *The Asian Dynasties* (vanilla = `age3.exe`, WarChiefs =
  `age3x.exe`), so probing for it can't false-positive on another game and is the
  right identity check for the stock `aoe3-tad` profile (no SHA needed — a hash
  would only pin a patch/language and is fragile). `FindAll()` runs layered passes:
  hardcoded default paths per fixed drive (Steam/GOG/retail folder-name variants),
  a Steam-library pass reading `libraryfolders.vdf` (catches AoE3 on other disks),
  GOG + Microsoft-Games registry passes, all deduped via `seenFolders`. **The
  folder-name-independent pass** enumerates every `steamapps\common\*` directory of
  each Steam library (`SafeEnumerateDirectories`, swallows IO/ACL errors) and probes
  `<game>\bin\age3y.exe` / `<game>\age3y.exe` — so a RENAMED or localized AoE3
  folder is still detected (the hardcoded name list only covers the default). Don't
  drop this pass back to name-only matching. **A fifth pass, `FindByFolderName`, catches
  `Age of Empires*` folders outside Steam** — directly under each install prefix
  (Program Files (x86), Program Files, the drive root) and under its `Microsoft Studios`
  / `Microsoft Games` subfolder, probing `bin\age3y.exe` then `age3y.exe`. It exists
  because a player's `D:\Program Files (x86)\Age of Empires III - Complete Collection\bin\`
  matched no fixed name, so the base game read as NOT installed on a machine that had
  it. Two rules are load-bearing: it is a **one-level listing filtered by the OS**
  (`EnumerateDirectories(dir, "Age of Empires*")`), never a walk — `FindAll` is on hot
  paths and crawling drives is the AV signal `FindAllDeep` keeps out of the passive scan;
  and it accepts only a **clean** base (`data\` beside the exe or its folder, and NO
  manifest or mod marker at EITHER level), because a mod folder is often named after the
  game and ships its own `age3y.exe` — matching by name alone would hand the base-game
  profile a mod to launch. It runs last so a store-labelled hit keeps its label; its own
  hits carry an empty label (the install dialog's generic "detected" text). Pinned by the
  `FindByFolderName` cases in `AoE3DetectorTests`, where the refusals are the point.
  **`FindAll` reuses one probe for `CacheLifetime` (3 s), handing each caller its own copy of
  the list**: while the launcher starts, the constructor, the install check, the update check
  and the other mods' scan each ran the whole probe — every fixed drive, the Steam libraries,
  the registry — within the same moment, several on the UI thread. `Invalidate()` forgets it;
  `InstallAsync` calls it so an install always looks at the disk afresh.
  **Known gap (out of scope):** the
  Microsoft Store / Definitive Edition uses a different engine (no `age3y.exe`) and
  is incompatible with the mod fingerprint, so it's intentionally not detected.
  **`FindAll` still misses a real AoE3 in a NON-STANDARD folder (name AND location)
  outside Steam — so there is a SEPARATE, opt-in deep content scan
  `AoE3Detector.FindAllDeep`, used ONLY by the install flow.** The real report: an
  AoE3 install can live at e.g. `…\Program Files (x86)\Microsoft Studios\Age of
  Empires III` (note "Studios", not the probed "Microsoft **Games**") — not a
  Steam library, maybe no registry entry — so `FindAll` returns nothing and a fresh
  install said "AoE3 not detected". `FindAllDeep(includeDriveRoots, ct, maxDirs)`
  runs the fast `FindAll` first, then a **bounded content BFS** for `age3y.exe`
  across the likely roots (Program Files variants + Steam `common`; bare drive
  roots only when `includeDriveRoots`), **reusing `ModInstallScanner`'s machinery**
  via a NEW `FindDeep(root, Func<string,bool> match, …)` overload (skip-list, depth,
  shared visited-set, dir cap, cancellation). **Load-bearing invariants:** (1) it is
  **NOT** folded into `FindAll` on purpose — `FindAll`/`FindInstallRoot` are called
  on 9 HOT paths (multiplayer per-render/join, cold start, stock-game fingerprint,
  `GameLauncher`, uninstall, `ModInstallScanner`), and a deep scan there would slow
  every one; `FindAllDeep` is install-only, off the UI thread. (2) The per-folder
  predicate `AoE3Detector.IsCleanAoE3Folder(dir)` requires `age3y.exe` (flat or
  `bin\`) **AND** a `data\` dir **AND** that the folder is **NOT a mod install** —
  it excludes `install-manifest.json` and **ANY** `ModRegistry.All` `InstallMarker`
  (WoL's `art\zulushield` + every catalog mod's marker, via
  `ModInstallProbe.MarkerExists`), so a WoL / mod folder (which also ships
  `age3y.exe`) is **never** offered as a clone source (that would produce a
  contaminated mod-on-mod install). This is GLOBAL, not WoL-specific — every
  `IsolatedFolder` mod that clones AoE3 benefits, since the base game is
  mod-agnostic. Two wired uses: (a) **automatic** — `MainWindow.InstallAsync` runs
  `FindAllDeep(includeDriveRoots:false)` (conservative: no drive-root crawl, ~6000
  dir cap — the AV-signal rule from the mod scanner) off-thread ONLY when the fast
  `FindAll()` returned nothing, pre-filling `aoe3SourcePath`; (b) **manual** — a
  "Buscar mi Asian Dynasties…" button in `InstallFolderDialog` (shown only when no
  source) runs `FindAllDeep(includeDriveRoots:true, maxDirs:20_000)` (exhaustive,
  user-initiated), the base-game analog of WoL's "¿YA LO TIENES?" search. Backstops
  if the scan ever picked a bad source: the existing `CountCloneableFiles`
  preflight + `InstallBaseGameMissingException` (0-file abort) + the 3-key-file
  `data\` verify. **`InstallAsync` ALSO reuses the durable manual AoE3 pin as a LAST
  resort** — after both `FindAll` and `FindAllDeep` come up empty, it tries
  `AoE3Detector.InstallationFromManualRoot(config.Aoe3ManualPath)` (returns an
  `Installation` only when the pinned folder passes `IsCleanAoE3Folder`;
  `ModRoot = the pin` is the clone source, correct for both the standard game-root and
  the atypical `…\bin` layout). So a user who already pointed "Change AoE3 folder" at a
  non-standard AoE3 doesn't have to re-find it for EVERY mod install (WoL copies +
  community mods) — the same durable-pin learning as the stock-game detection, applied
  to the install flow. It's a fallback (fires only when the scans found nothing), so
  zero regression, and the same `CountCloneableFiles` preflight + 0-file abort backstop
  it. Pinned by `AoE3DetectorTests` (clean-vs-mod predicate, non-standard
  folder found, WoL folder never returned, `InstallationFromManualRoot` flat/bin/mod/blank)
  + the `FindDeep` predicate overload cases.
  A machine that has ONLY a WoL (its `age3y.exe` bundled inside the marked WoL
  folder) and no separate clean AoE3 correctly finds nothing to clone — the existing
  WoL is recognized by the mod-detection path instead; this is intended, not a miss.

- **The nav bar's ORDER and the tab that OPENS are two settings (2026-11-13).**
  `LauncherConfig.TopTabBarOrder` is where each tab sits (Settings → Interface → "Tab order",
  Library · Multiplayer by default), and the first entry of `TopTabOrder` is the tab that opens on
  launch ("Tab on opening"). Each segment moves its own list only (`_barOrder` / `_tabOrder` in
  `LauncherSettingsDialog`), so moving the tabs never changes which one opens and the reverse.
  The bar used to be drawn Multiplayer · Library whatever the config said (design 68a fixed it),
  so nobody ever chose that order and a config without `topTabBarOrder` simply gets the default.
  `ApplyTopTabOrder(switchToFirst)` refills `TopTabBar` from `GetTopTabBarOrder()` at startup and
  through `LauncherSettingsDialog.TabOrderChanged` the moment the order changes; only at startup
  does it switch to the tab that opens. **Never read either array raw** — go through
  `GetTopTabOrder()` / `GetTopTabBarOrder()`, which share `SanitizeTabOrder` (drops unknown ids,
  de-dupes, appends any missing tab) so a bad config can never hide a tab. The Workshop stays in
  both lists although its button is hidden. Pinned by `TopTabOrderTests` and
  `DialogXamlTests.TheTabOrderAndTheTabThatOpensNeverMoveEachOther`.

- **MainWindow is THREE rows: title bar (36) / nav (54) / content — the SAME three rows
  on a laptop window, only lower (34 / 42) — and the tabs have now moved between them four
  times, so read this before moving them again.**
  Handoff 1a folded the separate nav strip INTO the title bar (five stacked bars
  down to two); the later header reference split it back out, because a chrome row
  carrying only a wordmark can afford to BE the drag handle. Row 0 is the shared
  `controls:TitleBar` holding the brand, the version chip, and — in the SAME grid,
  right-aligned — the self-update pill, the offline chip and the notification bell.
  Row 1 is `MainNav`, a plain `Border` with the three tabs (`TopTabBar`, still a
  named panel in MainWindow's namescope so `ApplyTopTabOrder` can clear and refill
  its `Children`) and, on the right, the connection capsule, a divider and the
  account block. Row 2 is the content.
  **Below 1500 wide or 900 tall the rows are only LOWER — title bar 34, nav 42**
  (`docs/design/design_handoff_salas_laptop/`, turns 38-39; `MainWindow.Compact.cs`, one answer from
  `Services/CompactLayout.cs` with an 8-DIP hysteresis band, re-evaluated on
  `SizeChanged`/`StateChanged`, launcher-wide). `ApplyCompactHeader` sets heights and nothing
  else: the bar through `App.MainTitleBarHeightKey`, `MainNav` through `MainNavHeightCompact`,
  the tabs' style (`NavTabButtonCompact`, Padding 18, `NavTabCompactTextSize` 12) and the
  capsule's 26-px height. The account block is the wide one, second line and badge included.
  **Turn 36 had merged everything into ONE 40-px row and was reverted, and the reason is the
  rule:** a narrow window shows the same blocks as a wide one and only changes how much fits
  in each. In one row WORKSHOP slid under the Update pill, and the cure — re-parenting the
  tabs, the capsule and the account block between two host borders, plus a
  `CompactHeaderLayout` that dropped the wordmark, the version chip and the account name in
  turn — was a second layout to keep in step with the first. All of it is gone (the hosts,
  `TitleBarSeam`, `CompactHeaderLayout`, the bare ELO chip). **Don't bring the tabs back into
  the bar to save 42 px.**
  **The seam belongs to whichever bar sits directly above the content.** It was the
  nav strip's bottom border, then a TOP border on the content wrapper while the tabs
  lived in the bar, and it is the nav row's `BorderThickness="0,0,0,1"` again now —
  the content wrapper's was removed, since two 1px rules in different greys stack
  into a visible double line. Multiplayer draws its own sub-tab bar under this, but
  Library and Workshop have nothing, so the rule cannot simply be dropped. The
  title bar itself has **no bottom border on purpose**, in either layout; don't give it
  one.
  **Three things are coupled to this and are easy to break:**
  (1) the bar height must only ever be set through ONE key —
  `App.MainTitleBarHeightKey(compact)`, i.e. `TitleBarHeightMain` (36) or
  `TitleBarHeightMainCompact` (34) — because `WindowChrome.CaptionHeight` is derived
  from the same key and the caption region *is* the drag region. `ApplyWindowChrome`
  reads it at startup and `App.SyncMainCaptionHeight` updates it (cloning a frozen
  chrome) in the same call that changes the bar, so the two can never disagree. The
  nav row's height is a SEPARATE token (`MainNavHeight` / `MainNavHeightCompact`) for
  exactly that reason. Grow
  the bar key to cover both rows and the top of every tab starts dragging the window
  instead of switching tabs; leave the caption at 46 while the bar renders at 36 and
  you get the same bug in a 10px band. Silent either way.
  (2) **every interactive control in the bar needs `IsHitTestVisibleInChrome` set
  EXPLICITLY, and it must NOT be set on the content grid** — on the grid it makes the
  whole bar hit-testable and kills the drag. The tabs, the Connected capsule and the
  account block live in the nav row in BOTH layouts, which is below `CaptionHeight` and
  gets ordinary client hit-testing, hover and tooltips for free — so they carry no flag,
  and turn 36's five flags went with the single-row header.
  (3) the right-hand affordances are **in the bar's own grid now**, not overlaid.
  That retired the hand-computed right margins this bullet used to warn about (bell
  148, offline chip 200, content grid 58, all derived from `ButtonWidth=46 x 3`):
  column 0 of the shared template ends exactly where the caption buttons begin, so
  right-aligned content lands beside them with no arithmetic. Don't reintroduce a
  hand-computed inset. The notification *popup* stays a sibling of the TitleBar —
  a `Popup` renders in its own HWND against its `PlacementTarget`, so it has no
  reason to live inside the bar.
  **The hit-test rule bit us and the symptom was bizarre, so it's worth the detail:**
  `WindowChrome.IsHitTestVisibleInChrome` IS declared `Inherits`, but that inheritance
  does **not** reach an element placed in a `ContentControl`'s `Content` — the content's
  inheritance parent is the ContentControl itself, not the template's `ContentPresenter`
  that carries the flag. So the nav tabs, which relied on it, were **dead**: a click on
  one landed in the caption region and dragged the window instead. What made it look
  like a state bug rather than a hit-test bug is that they came ALIVE right after
  opening the brand popup — a `StaysOpen=false` popup takes mouse capture, and while
  captured every click is routed as a normal client hit, bypassing the caption
  hit-test entirely. So "click the brand, then a tab works, then it's dead again"
  is the signature of this exact bug. It no longer applies to the tabs (they left the
  caption region) but it governs every control that stays in the bar.
  **`UiScale`'s references are tied to the chrome height, and getting them wrong looks
  like a font bug, not a layout one.** The chrome went 47px (bar 46 + content seam) to
  90 (36 + 54), so `ContentHost` at the default 700-tall window drops 653 → 610 and the
  three `1100, 604` references became `1100, 560` (`MainWindow.xaml.cs`,
  `ModsBrowser.xaml.cs`, `MultiplayerTab.xaml.cs`), the hero's `1500, 760` became
  `1500, 710`. A fresh install would have looked fine either way — the danger is that
  the window height is PERSISTED, so anyone with a saved height near the break-even
  lands at 0.98-0.999, and `UiScale.SetTextCrispForScale` switches at `< 0.999`: the
  whole Workshop and Multiplayer surface swaps `Display`/`ClearType` for
  `Ideal`/`Grayscale` and every glyph goes soft for a 1% size change. Re-tune these
  whenever a chrome row's height changes. **The compact header did NOT require a
  re-tune, but only just — by arithmetic, not measured:** its chrome is 34 + 42 = 76, so at
  the 620-px minimum height `ContentHost` is 544 tall, 0.971 of the 560 reference — inside
  `UiScale.SnapToOneAbove` (0.97) by less than a pixel, so it snaps to 1.0 and keeps
  ClearType. Grow either compact row by one pixel and the minimum-height window crosses
  the line. The wide layout only applies at ≥ 900 tall, where 90 px of chrome leaves far
  more.
  **The launcher-wide ES/EN toggle that lived in the bar is GONE** — the language is
  changed in Launcher Settings, which was always the primary place;
  `LauncherConfig.LanguageExplicitlyChosen` is now written from there alone.
  **The active-tab marker follows the tabs, and has now
  changed twice:** a 2px underline (it worked because that edge *was* the chrome/
  content seam), then a filled pill once the tabs moved INSIDE the bar and there was
  no seam left to sit on, and a 2px `MpAction` underline again now that the nav row
  gives them a rule to land on — in both layouts, since the tabs stay in the nav row.
  The 2px is reserved as `Transparent` at rest rather
  than added when active, and the active tab is deliberately **not** bolded — either
  would resize the button and shuffle its neighbours on every tab switch. One related guard keeps the **content
  below** from reading as if it invades the chrome: the content host is
  `ClipToBounds="True"` so nothing in any tab — the PlayView full-bleed
  background image, the hero gradients, the scaled hero block — can render *up*
  over the title bar; it's defensive (clips content only, never the
  chrome) and on its own a near-no-op, because the image is a `Border`
  background and is already clipped to its bounds. Separately, the dashboard
  hero is a **single-layer brush stretched
  `Stretch.Fill`** by `DashboardBgFill`'s background — no blur, no scale, no
  overlay, **no aspect-ratio preservation**. It fills the whole panel
  edge-to-edge with no side bands and no crop, at the cost of **distorting the
  hero's aspect ratio** in a non-16:9 window (squished/stretched horizontally).
  The maintainer reached this by elimination, rejecting in order: (a) the
  two-layer "image fits + blurred margins" design — perceived as visible side
  bands ("franjas"); (b) a single-layer `UniformToFill` cover that crops a
  slice off top/bottom — disliked the crop. Stretch-to-fill (accept the
  distortion) was the explicit ask. Other historical rejects: a blur fill
  **with a dark scrim** read as "black borders"; `AlignmentY=Top` only moved
  the crop to the bottom. **Implementation gotcha:** the hero brush is now
  built by `MainWindow.BuildHeroFillBrush` (NOT the shared `TryLoadTileImage`,
  whose cached brush is `UniformToFill` and SHARED with the icon/tile paths —
  don't change its stretch globally or every mod icon distorts). `BuildHeroFillBrush`
  makes a fresh `Stretch.Fill` `ImageBrush` with `IgnoreImageCache` and a
  **decode cap** (`HeroDecodeWidth=2560`, applied only when the source is wider,
  so 1080p/1440p decode native and a 4K hero downscales — `HighQuality` scaling
  on the host Borders keeps it crisp; keeps a 4K hero off ~33 MB of RAM).
  Fallback when a profile ships no hero is a neutral dark gradient. **There are
  now TWO stacked Border layers** (`DashboardBgFill` = base, `DashboardBgFillB`
  = crossfade overlay, opacity 0 at rest), BEFORE the dim-gradient Rectangles —
  both owned by `ApplyDashboardHero`. This is the **rotating-hero** feature: a
  catalog `mod.json` may declare `heroImages` (2–6, each 16:9/≤5 MB, cached as
  `{modId}-hero-{i}` by `ModAssetCacheService.GetHeroImagePathsAsync`); with ≥2
  the dashboard cycles them every `HeroRotateSeconds` (7) by painting the next
  into `DashboardBgFillB` and fading its opacity in, then snapping the base. The
  `_heroRotateTimer` runs ONLY while `PlayView.IsVisible` (see
  `UpdateHeroRotationTimer`, hooked to `PlayView.IsVisibleChanged`) and is reset
  on every `RefreshActiveModBanner` (mod switch). A single `heroImage` (or none)
  never starts the timer — byte-for-byte the old static behaviour. Effective
  list = `LocalHeroImagePaths` (rotating) → single `LocalHeroImagePath` →
  `LocalBannerPath` → gradient. **Don't add a dark scrim back** (→ "black
  borders" again), and keep `DashboardBgFillB` BEFORE the readability gradients
  or the overlay covers them.

- **The title-bar brand button's hover illumination has a WPF-precedence
  trap — we hit it as a bug twice.** `TitleBarBrandButton` ("AoE3 Mod
  Launcher ▾") brightens on hover/press/open like the nav tabs, on the
  `Chrome*` ramp: idle `ChromeTextDim` `#93A4B5` (7.31:1) → hover
  `ChromeTextBright` `#F0F5FB` (17.04:1) → pressed/open `#FFFFFF` (18.67:1).
  **The hover is one rung BELOW pure white on purpose** — pressed and open are
  already white, and the only other signal that the menu is open is the chevron
  flip, so collapsing hover into white would leave "open" indistinguishable from
  "the pointer is on it". It sat at `ChromeTextSoft` (11.79:1) until a screenshot
  taken WITH the pointer on the button turned out to be indistinguishable from one
  taken without it. For that
  to work, the idle `Foreground` **must be a `Style` setter (or template
  default), never a local `Foreground="…"` attribute on the `<Button>`** —
  a local value (precedence 3) beats `ControlTemplate.Triggers` (4-6), so a
  local Foreground silently kills the hover/press/open colour. Equally, the
  `ContentPresenter` in the template must stay **default** (no explicit
  `TextElement.Foreground`): a `ContentControl`'s ContentPresenter
  auto-propagates the templated parent's `Foreground` to the content text,
  so flipping the Button's `Foreground` in a trigger flows to the wordmark;
  setting `TextElement.Foreground` directly on the ContentPresenter does
  **not** propagate (that looked dead). The icon next to it is a *bitmap*,
  not a glyph, so it can't follow `Foreground` — **so it does not illuminate at
  all, and that is deliberate.** It used to carry `Opacity` 0.7 → 1.0 on an
  `Image.Style` bound to the ancestor button's `IsMouseOver`/`Tag` (the Image
  lives in the button CONTENT, out of reach of template triggers); against the
  near-black bar that cost ~23% of the brightness of artwork already dark on its
  own (mean luminance 77/255 at render size), and the washed-out brand block was
  reported twice. The reference specifies a size and a colour for the mark and
  says nothing about opacity — the dimming was ours. The wordmark and chevron
  still answer the mouse, so the affordance survives without knocking the mark
  back at rest. The chevron flips ▾↔▴ and
  the button holds `Tag="open"` while the brand popup lives, both set in
  `BrandMenuButton_Click` + `popup.Closed`. Same precedence rule governs
  `NavTabButton` — copy that recipe for any new chrome button, don't
  reach for a local `Foreground`. **The icon's source is `AppIcon.png`,
  NOT `AppIcon.ico`, and both are intentionally shipped as `<Resource>`
  in the .csproj — don't "consolidate" them.** WPF's ICO codec picks the
  smallest frame `>=` the requested logical size and downscales it: a
  20-logical-pixel Image painted from the .ico selects the 24×24 frame
  and stretches, which is visibly soft at every DPI. The PNG (the
  256×256 frame extracted from the .ico) routes through the PNG codec
  instead, which lets `BitmapScalingMode="HighQuality"` bicubic-downscale
  from 256 straight to the physical pixel size — crisp at 100/125/150%.
  The `.ico` stays because (a) the .exe's Windows icon
  (`<ApplicationIcon>`) needs it, and (b) the `TaskbarIcon` (system
  tray, `MainWindow.xaml` line ~1063) genuinely needs an `.ico` because
  the Windows tray uses HICON natively — switching the tray to the
  PNG would either fail or render worse. The brand-button Image is the
  only in-app surface that uses the PNG; everywhere else still uses
  the .ico. The PNG Image sets `DecodePixelWidth=256` (the native frame
  size) so the only resample is the renderer's single HighQuality bicubic
  downscale to the 20-40 physical px render size. An earlier `=64` cap
  pre-shrank in the decoder, so a non-integer 64→40 second downscale
  *softened* the icon at some DPIs (reported as "se ve en baja
  resolución"); decoding native keeps it crisp. Costs ~256 KB RAM vs
  ~16 KB — trivial, and the right trade for a sharp brand mark. Don't drop it back
  to 64 to "save memory". **The Image is 16x16 as of the two-row header, and that
  SUPERSEDES the old "stays 20x20" rule** — the header reference specifies 16, the
  maintainer was shown the trade-off (a detailed raster logo loses detail at that
  size, and the identical "se ve en baja resolución" complaint was raised again) and
  chose fidelity to the reference. So a future report of the icon looking soft is a
  known, accepted cost, not a regression to fix — unless the maintainer revisits it.

- **A looping animation is STOPPED through its clock — `BeginAnimation(property, null)` only
  DETACHES it, and the detached clock keeps WPF drawing a frame every refresh until the garbage
  collector frees it.** This cost two players a launcher at ~40 % CPU that "froze" and lagged even
  in the tray: `RankBadge.Stop` used exactly that call, so every badge ever stopped — on going to
  the tray, and on every rebuild of the players panel and the chat, which happens on each presence
  and message frame — went on ticking for nobody, and the leftovers piled up between collections.
  Measured on a fast PC in the tray: 0 badges running, 72-106 redraws a second still driven by
  their clocks; on the players' laptops each of those frames took ~300 ms and the UI thread never
  rested. The rule now: a forever animation is started with `CreateClock()` +
  `ApplyAnimationClock`, the clock is kept, and stopping calls `clock.Controller.Stop()` before
  detaching (`RankBadge.Start`/`Stop`).
  **The update pill went further and has no forever animation at all** (2026-11-11): a running
  clock makes WPF draw every frame even while the value it holds is still, and the pill's
  "rest" between pulses was exactly that — measured 65 redraws a second with the window idle.
  `PulseLauncherUpdatePill` plays one FINITE breath (`BreatheLauncherUpdatePill`,
  `FillBehavior.Stop`, 30 fps, its clocks kept and stopped through their controller) and a
  `_pillBreathTimer` starts the next; `StopLauncherUpdatePillPulse` stops the timer and the clocks.
  Measured after: 16 redraws a second, CPU 4.6 % → 3.3 %. Between breaths nothing is drawn.
  **Since design 110 (2026-11-14) the pill is solid GOLD, and it BEATS with its halo**: the
  design's 2.4-s halo breath alone read as too quiet, so (the maintainer's call, the same day) the
  old double pulse of its size (1.08 then 1.05, 680 ms on `LauncherUpdatePillScale`) came back with
  the ring and glow flaring in step (two siblings behind the face — the Effect is on a shape with
  no text, and is never animated, because an Effect inside a template is frozen), one beat every
  3.6 s. The rest between beats is the forever-clock rule above. It holds still under the pointer and with the effects reduced, and
  the arrow is a drawn `Path` (`Tag="ready"` draws the restart arrow). Pinned by
  `LauncherUpdatePillTests`, which lifts the button out of `MainWindow.xaml` and builds it. `App.ShowMainWindow` also tells `RankBadge.SetAppActive` the window's real focus right
  after `Show()`: a window shown without focus never raises `Deactivated`, so lights kept running
  for nobody.
  A FINITE animation (a fade, the bell shake) ends on its own and needs none of this. Two more
  rules came with it, by the maintainer's choice: **looping light is capped at
  `RankBadge.FrameRate` (30)** — WPF otherwise redraws at the monitor's refresh rate while any clock
  runs (measured 58 % of a core at 120 Hz against 21 %) — and **it runs only while somebody can see
  it** (`RankBadge.ShouldRun`: the launcher is the foreground application, the element is on screen,
  its window is not minimized — a minimized window's content still reports itself VISIBLE, so App
  re-evaluates every badge on each window's `StateChanged` and on `Application.Activated`/
  `Deactivated`). The update pill follows the same rule through `MainWindow.RefreshPillPulse`, the
  only way it is started or stopped. Pinned by `RankBadgeClockTests`, which ticks WPF's time manager
  by reflection because a window shown from the harness's second STA thread never really shows; its
  control case (`DetachingAForeverAnimationLeavesItsClockRunning`) is what notices the day WPF
  changes the premise. **How it was found is the reusable part:** the `LAYOUT STORM` line (see
  Logging) names the active clocks, which is what showed the "stopped" badges' clocks still running.
  **And on a slow machine even a light somebody IS watching is too much — so lights are rare,
  blurs are cached, and a slow PC turns them off.** With every clock fixed, a player's laptop
  (hardware rendering, 1366×768, memory at 90 %) still paid ~300 ms per frame, and the lights were
  spread over the whole window, so each frame redrew most of it. Three rules, all in
  `Controls/RankBadge.cs`: (1) **a badge in a LIST is built still** (`animated: false`, the same
  badge Windows-animations-off draws — no light layers, no clocks); only the player's own badge
  (account, profile, result card) and the top `AnimatedTopPlaces` (3) of a ladder move. (2) **A
  blurred layer with no crisp text in it carries `BitmapCache`** (the badge's aura and numeral glow,
  the shadow underlays of the alert overlay, toast, activity panel, team countdown and PLAY's
  halo), so the blur is worked out once instead of every frame — **never on anything holding crisp
  text**, which would lose ClearType exactly like an Effect. (3) **`Services/EffectsGovernor`**
  turns every light off for the session (`RankBadge.SetReducedEffects`, which the update pill
  follows; the Settings choice "Effects and animations: Reduced" turns them off too, through the
  separate `SetUserReducedEffects`, so switching it back never re-lights a PC the governor found
  slow) after three watched seconds in a row spending ≥ 400 ms drawing at ≥ 60 ms a frame, or
  at start on a rendering tier below 2, and logs one `EFFECTS REDUCED` line. Both halves of that
  rule are needed: a fast PC dragging the window's edge also spends most of a second drawing, in
  many cheap frames, and must keep its lights. `AOE3ML_SOFTWARE_RENDER=1` forces software
  rendering — the developer's way to reproduce a weak machine on a fast one.
  **⚠ And the lights were not the whole of it.** A later bundle from a 1366×768 laptop running
  v1.0.15f had `EFFECTS REDUCED` — every light off — and still logged `LAYOUT STORM … 0/s layout
  passes … 246 ms a frame`, hours of it. What was left was a layout that never completed: see the
  `SizeChanged` gotcha right below. The three rules above still hold; they were not the last
  cause.

- **A `SizeChanged` handler must never write anything that can move the size it reacts to, and a
  panel must never hide a child by arranging it into a 0×0 slot — together they froze the Rooms
  page from v1.0.15 to v1.0.15f.** A player's laptop logged `LAYOUT STORM … 0/s layout passes …
  246 ms a frame` for hours, with thousands of size changes a second on the same few match lines
  of the community card; creating a room, which forces synchronous layouts, paid the same loop
  (`SLOW MP RenderRoomsTab — 16109 ms` in that bundle, though not all of it was this).
  Two halves, each harmless alone: (1) **WPF never lays an element out smaller than its
  DesiredSize** — `ArrangeCore` inflates a slot that is too small and clips — so the rows
  `FitStackPanel` had no room for, arranged into `new Rect(0,0,0,0)`, were laid out at their OWN
  content's width; (2) **`InlineFlagFit.Apply` ran from the match line's `SizeChanged` and set
  flags `Collapsed`**, and Visible↔Collapsed changes an element's measure (Visible↔Hidden does
  not), so the trimmed line's width moved — and in a hidden row that width WAS the row's. The row
  resized, `SizeChanged` ran Apply again, the answer flipped back, and WPF's layout loop gave up
  after 153 rounds WITHOUT raising `LayoutUpdated` (hence "0/s layout passes"), re-posted itself
  and did it all again on the next frame. Fixed on both sides — flags are `Hidden`, never
  `Collapsed`, and a row that does not fit is arranged at the panel's width with no height — and
  either side alone settles it (checked). **The rule:** from an element's own `SizeChanged`,
  write only what cannot reach that element's size through its DesiredSize, a parent that sizes
  to content, or a slot WPF inflates (`Visibility.Hidden`, a ToolTip, a brush); and a panel hides
  a child with a slot as wide as the panel (as tall, for a row) and nothing in the other
  dimension. `FitRowPanel` keeps 0×0 only because its facts hold nothing that writes layout, and
  its remarks say so. "At the panel's width" holds for a row that STRETCHES (the default, and every
  row the panel holds): a row aligned Left or Center is arranged at its own DesiredSize inside that
  slot and the loop is back. **In a bundle it reads as `LAYOUT STORM  NON-CONVERGING`** (see Logging).
  Pinned by `InlineFlagFitTests.THE_ONE_THAT_MATTERS_HidingAFlagNeverInvalidatesTheLine`,
  `RoomsActivityLayoutTests.ARowThatDoesNotFitIsLaidOutAtThePanelsWidth` and
  `CompactRoomsLayoutTests.THE_ONE_THAT_MATTERS_FlaggedMatchRowsSettleAtEveryWidth`.
  **A size MEASURED FROM the layout it then decides must ignore rounding — `RoomsActivityLayout.Settle`
  (2026-11-18).** The community block measures its minimum from what is drawn, and on a 125 % screen
  75 lays out at 75.2 and 74 at 73.6, so the measurement answered itself: 75 → 74 → 75, a thousand
  passes a second on the Rooms page of EVERY launcher on the server, for as long as one community
  match and an empty ladder were on screen (a new community, a restarted server). Found by the
  two-account rig on its first match; a unit test at 96 DPI cannot see it, which is why the pin is
  the pure rule (`RoomsActivityLayoutTests.THE_ONE_THAT_MATTERS_RoundingNeverMovesAMeasurementThatIsInUse`).
  A new measurement replaces the one in use only past `MeasurementTolerance` (2 px).

- **A `ControlTemplate` trigger that paints a template element by `TargetName` CANNOT be
  overridden by a style derived from it — so a template meant to be a `BasedOn` base must
  not hardcode a state colour there.** The sibling of the local-value precedence trap
  documented for `TitleBarBrandButton`, and it has now cost three rounds of the wrong fix.
  A derived style can only set the CONTROL's own property; the base template's
  `TargetName` setter overrides the `{TemplateBinding}` that would carry it down, so the
  derived declaration compiles, reads as intent, and does nothing. Two live cases were
  found together: `MpFooterPrimary` (BasedOn `MpFooterGhost`) hovered to the ghost's dark
  `MpRowHighlight` instead of blue — the reported "the interface eats the Create button" —
  and `PrimaryButton`/`DangerButton` (BasedOn `DialogButton`), whose gold and red hovers
  were **dead in ~15 dialogs**: every confirm and every destructive button in the launcher
  hovered neutral grey while its style said otherwise. The fix in both: move the state off
  `TargetName` into each Style's own triggers, on the control's `Background`, which reaches
  the template through the `TemplateBinding`. Triggers merge base-first down the `BasedOn`
  chain and the last setter wins, so the derived style's state is the one that lands. A
  style that supplies its OWN `Template` is exempt — that is why `MpRowJoinButton` and
  `QcButtonPrimary` legitimately keep a `TargetName` trigger. The implicit global `Button`
  style solves it a third way, by animating an overlay's `Opacity` rather than a colour.
  Pinned by `DialogXamlTests.NoDerivedStyleDeclaresAStateItsInheritedTemplateStomps`, which
  walks every style in `Styles/*.xaml` and asserts it examined a non-zero number of them.

- **A `Border` with a non-zero `CornerRadius` CLIPS its child, so a decoration hung inside it
  on a negative margin is invisible — and nothing says so.** WPF's Border builds a clip
  geometry for the rounded inner rect, which is the right thing for content and a trap for
  chrome. It cost two rounds on the room's free-seat row: that row needs a DASHED rim (a WPF
  `Border` draws solid lines only), the obvious shape is a `Rectangle` with a `StrokeDashArray`
  inside the Border pulled out by exactly the padding, and it draws NOTHING. The first reading
  was that the brush was too faint, which it was not. The working shape is to stop using a
  Border: a `Grid` with the Rectangle stretched behind the content and the former padding
  applied as a margin on the content instead. Same applies to any glow, focus ring or badge
  meant to sit on or outside a rounded Border's edge.

- **Popup menus use a TWO-TONE "punched-out" rim — don't reduce it back to a
  single border.** The gear ContextMenu + its cascading submenu
  (`ActionPanel.xaml`'s `MoreMenu` template) and the dashboard mod-switch
  popup (`MainWindow.xaml.cs` `DashboardChangeModButton_Click`) all wrap a
  bright 2px inner border (`MenuBorder` = `#7C8794`) in a 1px near-black
  outer band (`MenuBorderOuter` = `#000000`), painted via the outer
  `Border`'s `Background` + `Padding="1"`. Together that's a 3px effective
  boundary that reads as a discrete card over **any** backdrop: the dark
  outer rim pops against bright surfaces (the hero image), and the bright
  inner line pops against dark ones. The first attempt was a
  single brighter brush at 2px (the `MpDivider` lift recipe `#2C313A →
  #3A434F` reapplied) — the maintainer reported "yo lo veo igual", so the
  recipe escalated to two-tone. The drop shadow lives on the OUTER band so
  it skirts the whole composite rim; don't move it to the inner Border or
  the shadow gets clipped behind the black band.
  **The brand popup used to be the documented EXCEPTION to this — a single
  gold `AccentBrush` border — and it no longer is.** That exception was
  written when the chrome was `BgSidebar` `#314556`; the title bar is
  `ChromeTitleBg` `#0C131B` now, and a warm gold rim over a cold near-black
  bar made the menu read as belonging to a different application. Reported
  as "no se ve bien". **When the chrome moves, the rules that justified
  themselves by naming the old chrome colour have to move with it** — that
  is the general lesson, and this bullet's own "lighter BgSidebar chrome"
  phrasing was a second instance of it.
  **All FOUR menus that hang off the header — brand, MODS switcher,
  notifications, account — share one recipe**: surface `ChromePopupBg` `#1C2A3A`,
  the two-tone rim, `RadiusPopupInner`/`Outer` (6/7), and a 20/4/0.6 shadow.
  They previously disagreed on every one of those axes AND with each other
  (`#1B2025` warm grey / `#314556`, literally the pre-redesign title-bar
  colour / `#0F1A2B`), which is why "align it with its siblings" had no
  single target. Text follows the chrome ramp: `ChromeTextStrong` for
  titles (12.3:1), `ChromeTextDim` for secondary (5.7:1) — measured, after
  a first pass left subtitles at 2.4-2.6:1 by stacking `Opacity = 0.85` on
  top of an already-faint brush. **Gold survives in exactly one place here,
  deliberately: the "AOE3 LAUNCHER" / "CAMBIAR JUEGO" caption** (7.5:1),
  which still marks these as the launcher's own menus without the frame
  fighting the bar. **The ACCOUNT menu has no such caption, and that follows
  the rule rather than breaking it**: the caption says what a menu is OF, and
  there the identity header — avatar, name, rating, read straight off the
  account button — already says it.
  ⚠ **The account menu is also the reason to state the negative: a bare
  `new ContextMenu()` in code-behind is NOT themed.** There is no implicit
  `ContextMenu` or `MenuItem` style anywhere in this application; the only ones
  live inside the gear menu's own per-instance `ContextMenu.Resources` and are
  unreachable from outside it. The account menu was exactly that for months and
  rendered as a white OS menu on a near-black bar. Its old comment defended the
  choice — a ContextMenu "captures input and auto-dismisses reliably, which is
  exactly the behaviour the hand-built chrome popups need `ChromePopups` to
  coordinate for them" — which is true, and is why `ChromePopups` exists and is
  proven at three call sites. Take the machinery; it buys the look.
  The gear ContextMenu is NOT part of this set — it hangs
  off the dashboard, not the header.

- **Hand-built `Popup`s are coordinated centrally by `Controls/ChromePopups.cs`
  — don't add per-handler close logic.** The launcher's code-behind transient
  menus (the title-bar brand dropdown `BuildBrandPopup` and the dashboard MODS
  switcher `DashboardChangeModButton_Click`) are `AllowsTransparency=true` +
  `StaysOpen=false`, and WPF's auto-dismiss for that combo is **unreliable when a
  non-modal Window steals activation** — so a popup lingered behind a freshly-
  opened dialog (the reported "open MODS, click the gear, the menu stays open"
  bug). `ChromePopups` enforces a single-open invariant app-wide: each popup calls
  `ChromePopups.Track(popup)` once at construction (wires `Opened` = claim slot +
  close the previously-tracked popup → mutual exclusion, and `Closed` = release
  slot with a `ReferenceEquals` guard), and `ChromePopups.CloseOpen()` closes
  whatever is open. The **close-on-dialog-open** hook lives in
  `App.OnAnyWindowLoaded` (the same `Window.Loaded` class handler that does HiDPI
  / rounded corners / maximize-fix): for any window that is **not `MainWindow`**
  it calls `CloseOpen()` (covers a fresh dialog instance — `Loaded` fires per
  open, e.g. `ModPropertiesDialog` is rebuilt each time) AND subscribes
  `w.Activated += CloseOpen` (covers single-instance dialogs reused via
  `Activate()`). `MainWindow` is **excluded on purpose** — its own activation must
  never close a popup that legitimately lives on it (qualify the type as
  `WarsOfLibertyLauncher.MainWindow` in `App`, since bare `MainWindow` binds to
  the inherited `Application.MainWindow` property). WPF `ContextMenu`s (gear
  `MoreButton`, `ModsBrowser` menus) are NOT tracked — they capture input and
  auto-dismiss reliably on their own. A new hand-built popup only needs
  `ChromePopups.Track(popup, ownerButton)` to inherit all of this.
  **These openers are TOGGLES, but via TWO different mechanisms — don't assume
  `ConsumeToggleOff` is the toggle for every popup.** A re-click of a brand / MODS
  opener should CLOSE its popup, not reopen it — but a `StaysOpen=false` popup
  already auto-dismisses on the mouse-down that re-clicks its own opener, so by the
  time the button's `Click` fires the popup is gone and a naive "open on click"
  would immediately reopen it (the "just reopens" flicker).
  **(a) The brand popup** (`BrandMenuButton_Click`) uses the timing trick: it calls
  `ChromePopups.ConsumeToggleOff(btn)` at the TOP of its handler and returns when
  it's `true` — `Track(popup, owner)` stamps the owner+tick on `Closed`, and
  `ConsumeToggleOff` reports "a popup owned by this button was dismissed within the
  last 300 ms" (i.e. this click is the toggle-off). This depends on `Closed` firing
  (mouse-down) BEFORE `Click` (mouse-up), which is **runtime-fragile** — it failed
  for the MODS button ("solo se vuelve a abrir"). Pass the SAME stable button
  instance to both `Track` and `ConsumeToggleOff` for the owner match.
  **(b) The MODS switcher** (`DashboardChangeModButton_Click`) NO LONGER uses
  `ConsumeToggleOff` — it uses the **field-based model the gear uses**: a
  `_modSwitchPopup` field holds the live popup, the click handler returns early
  (`_modSwitchPopup.IsOpen = false`) when it's non-null, and the popup's `Closed`
  clears the field **DEFERRED at `DispatcherPriority.Background`** so the clear runs
  AFTER the opener's `Click` (Input priority beats Background). That ordering
  defeats the auto-dismiss/Click race deterministically without the 300 ms guess:
  on a re-click, mouse-down auto-dismisses + QUEUES the clear, then Click fires with
  the field still non-null → closes and returns; an outside click clears the field a
  moment later so the next MODS click opens fresh. `Track(popup, btn)` is still
  called (for mutual exclusion + close-on-dialog-open); only the *toggle* moved off
  `ConsumeToggleOff`. **The ACCOUNT menu (`AccountButton_Click`, `_accountPopup`) is
  the third consumer of that model and was written that way from the start** — the
  race is a property of `StaysOpen=false`, not of any one popup, so a new hand-built
  header menu should start here rather than discovering it. **The brand popup is a
  candidate for the same fix** if it ever toggles wrong. The **gear** is a toggle too
  but via a different path: it
  opens a real Window (`ModPropertiesDialog`), not a popup, so
  `DashboardSettingsButton_Click` simply does `if (_modPropertiesDialog != null)
  { _modPropertiesDialog.Close(); return; }` before `OpenModPropertiesDialog`
  (the dialog is non-modal, so the gear stays clickable behind it; `Close()`
  raises `Closed` synchronously which nulls the field + refreshes the chrome).

- **The cinema dashboard hero scales with the window — via one transform, not
  per-element font sizes.** The PlayView "Layer 4" Grid (title + description +
  version chip + action row + progress strip, `HeroContentGrid`) is scaled by
  the **shared window-size scaler** — `UiScale.Attach(HeroContentGrid, PlayView,
  1500, 710, Kind.Render, (0,1))` in `MainWindow`'s ctor (`Controls/UiScale.cs`,
  see its own bullet). The hero-private `HeroScaleTransform` / `UpdateHeroScale()`
  / `Hero*` consts are **retired** — folded into the shared scaler with the
  hero's SAME reference + floor + render-pin + crispness toggle, so the hero
  looks byte-for-byte what it did before. (Below, `HeroRefWidth`/`HeroRefHeight`/
  `HeroMinScale` describe the literals now passed to `Attach`, not consts.)
  The whole block scales as a unit so proportions stay fixed: it **adapts to the
  window size** — roughly **0.90 at a typical ~1357-wide window**, up to **1:1
  only on a large / maximized window**, and down to a floor of `HeroMinScale`
  (**0.82**) on small windows, so it neither shrinks to tiny nor blows up cramped.
  The scale is
  `min(PlayView.ActualWidth/HeroRefWidth, PlayView.ActualHeight/HeroRefHeight)`
  clamped to `[0.82, 1.0]`, where `HeroRefWidth`/`HeroRefHeight` are **fixed
  constants** (**1500x760** — deliberately a bit ABOVE a typical window's content
  area, so the hero keeps adapting across normal window sizes instead of capping
  at 1:1). `PlayView`'s ActualWidth/Height already exclude the 96 px chrome (title
  bar `Grid.Row=0`=40 + nav strip `Grid.Row=1`=56), so there is **no `- 96` in the
  code**; if you change those row heights, re-tune `HeroRefHeight`. **Two
  load-bearing tuning lessons:** (a) the FLOOR (`HeroMinScale`) controls how small
  the hero gets on small windows — raise it (it went 0.65→0.82) if it looks tiny
  there; (b) the REFERENCE controls when it caps at 1:1 and MUST stay above
  typical window widths, or the adjust dies (dropping it to ~1080 once made every
  normal window cap at 1:1, so the hero stopped adapting and looked oversized —
  the wrong lever; the fix for "too small on a small window" is the floor, not the
  reference). Three deliberate, non-obvious
  choices: (1) it's a **`RenderTransform` (not `LayoutTransform`) with
  `RenderTransformOrigin="0,1"`** so the block shrinks in place pinned to its
  bottom-left corner without reflowing or nudging the gradient/background layers
  behind it; (2) it's hooked to **`PlayView.SizeChanged`, not the window's** —
  switching tabs collapses PlayView to a 0-size (guarded no-op) and switching
  back grows it from 0 to its real size, a size change that recomputes the scale
  even though the window never resized (the window's own `SizeChanged` would
  miss that); (3) it caps at 1.0 so it never grows *past* the maximized look on
  huge monitors. Don't add per-XAML `FontSize` scaling, a `Viewbox`, or DPI
  tweaks to make the hero responsive — route everything through the shared
  `UiScale` scaler (`Kind.Render` for the hero). **Text crispness is coupled to
  the global HiDPI setup:**
  `App.OnStartup` renders all text in `TextFormattingMode=Display` (pixel-
  snapped) + `Fixed` hinting + `ClearType` — razor-sharp at 1:1 but **blurry
  once the scale transform shrinks the glyphs** (they're rasterised for the
  pre-transform pixel grid, then squashed). So the scaler
  (`UiScale.SetTextCrispForScale`) flips the `HeroContentGrid` subtree to `Ideal`
  formatting + `Animated` hinting + `Grayscale` rendering whenever scale < 1.0
  (WPF's mode for text under a transform), and restores the
  `Display`/`ClearType`/`Fixed` trio at exactly 1.0 so the maximized hero stays
  pixel-crisp. Don't hard-set static `TextOptions`
  on the hero subtree — the toggle owns them. (The reference is now a fixed
  window-content footprint, not the monitor's work area, so maximizing on any
  monitor lands at 1.0 — the old multi-monitor "secondary screen won't hit 1.0"
  edge case is gone.)

- **`LauncherConfig` is per-mod.** Real state lives in a `mods` dictionary of
  `ModState` keyed by mod id and selected by `activeModId`; the flat
  `modInstallPath` / `gameExecutable` / `activeTranslationId` fields are LEGACY,
  migrated into `mods[...]` on `Load()` (which also rewrites a retired
  `multiplayer.lobbyBaseUrl` and clears the session token). The config schema +
  example live in `docs/CONFIGURATION.md` (per-mod dict, not the legacy flat
  fields). `Save()` runs from background threads, so it is serialised (`SaveLock`) and goes
  through `LauncherConfig.WriteWhole`: a `.{guid}.tmp` beside the file, then a `File.Move` over
  it, three tries; a reader holding the file open (Windows refuses to replace an open file) makes
  it fall back to an in-place write rather than lose the save. It used to be a plain overwrite
  from several threads, and a `launcher-config.json.clobbered-…` in a player's data folder is
  what that left. Pinned by `ConfigSaveTests`.

- **Multi-install copies (`ModState.OtherInstalls`) are hidden/deduped, never
  hard-deleted — a phantom "Mod (2)" in the MODS switcher was a stale registration.**
  The flat `ModState` fields ARE the active install; inactive copies live in
  `OtherInstalls` (a `ModInstall` each: `Id`/`Label`/`InstallPath`/version/pin/
  translation). Copies are registered ONLY by "install another copy"
  (`InstallAsync(addNewSlot:true)`) and rotated by `SwitchActiveInstallAsync` — the
  disk scan NEVER writes copies. Three rules keep the switcher honest: (1) **dedup on
  load** — `ModState.NormalizeInstalls` drops empty entries and any copy whose
  `ModState.PathEquals`-normalized path equals the active `InstallPath` or an
  earlier-kept copy (pure, no disk I/O); (2) **hide non-existent at render** —
  `AppendInstallCopiesToModPopup` (`MainWindow`) skips OTHER copies whose folder fails
  `Directory.Exists` and collapses the whole "Installed copies" section when no live
  extra copy remains, so a deleted-folder phantom disappears WITHOUT being purged from
  config (a disconnected external drive re-appears when reconnected); (3) **manual
  remove** — `ModState.RemoveInstall(id)` + `Save()` only forgets the registration
  (does NOT delete files — that's Uninstall; string `RemoveInstallCopy`). The
  **switcher popup (`AppendInstallCopiesToModPopup`) is a pure copy SELECTOR — every
  row just switches, it has NO ✕ remove button** (that was deliberately dropped: quick
  copy-switching and destructive housekeeping are separate concerns). Removing a
  registered copy lives ONLY in ModProperties → LOCAL FILES → "Manage installs" (the
  `Remove` button, `RemoveInstallBtn`). Registration also dedups: `BrowseButton_Click`
  ("change mod folder") drops any `OtherInstalls` entry equal to the new active path,
  and the `addNewSlot` rotation guard compares via `PathEquals` and removes a stale
  entry equal to the new active folder. **Don't hard-prune non-existent copies on load**
  (the disconnected-drive footgun) and don't reintroduce a folder-name compare — use
  `ModState.PathEquals` (`Path.GetFullPath` + `OrdinalIgnoreCase` + trimmed separators).
  Pinned by `MultiInstallModelTests`.
  **The dashboard hero shows which copy is ACTIVE via a chip next to the version chip —
  ONLY when `HasMultipleInstalls`.** `RefreshActiveCopyChip` (`MainWindow`) fills
  `DashboardCopyChip`/`DashboardCopyText` with the active copy's real folder leaf
  (`CopyDisplayLabel(null, _updateService.InstallPath)`); a single-install mod (and the stock
  game) hides it, so the hero is byte-for-byte the old look for the common case. The chip is
  a `Button` reusing `DashboardChangeModButton_Click` (opens the same copy switcher, anchored
  to the chip). It's refreshed everywhere the version chip is (the two `DashboardVersionChip`
  sites) plus after `SwitchActiveInstallAsync` so it tracks the active copy live. Tooltip
  `DashboardActiveCopyTooltip`. So the user always knows which copy PLAY will launch without
  opening the MODS popup.
  **Multiplayer ALWAYS uses the ACTIVE copy, and now SHOWS it (create-room dialog +
  lobby) + lets the host CHOOSE it — all as active-copy switches, never a per-room
  override.** Both the fingerprint that gates join (`ModHashService.FingerprintAsync`
  over `_config.GetState(id).InstallPath`) and the game launch resolve the ACTIVE copy;
  the copy was invisible in the UI (reported: "I don't know which copy MP uses"). The
  create-room dialog (`CreateLobbyDialog`) now renders a copy row (`CopyRow`/`CopyCombo`,
  Collapsed unless `HasMultipleInstalls`): `MultiplayerTab.BuildCopyInfo` builds a
  `Models.ModCopyInfo`/`ModCopyChoice` (active first, labels via
  `PathDisplay.DisambiguateLabels`, leaf via `MultiplayerTab.CopyLeaf`). The combo is
  **interactive only when the selected mod is the active dashboard mod** (`CanSwitch`);
  choosing a copy calls the new `switchActiveCopy` Attach callback →
  `MainWindow.SwitchActiveInstallAsync(installId)` (rotates the active copy — single
  source of truth) then the dialog recomputes the fingerprint so the room's required
  hash matches what will launch. For a non-active mod it's display-only with a hint
  (`MpCreateDialogCopyHintReadonly`). The lobby `RoomInfoCard` gained a `RoomCopyRow`
  showing the room mod's active-copy leaf, again only when that mod `HasMultipleInstalls`.
  **Load-bearing:** don't thread a separate chosen-copy path through fingerprint/launch —
  choosing IS an active-copy switch, so the whole existing active-copy pipeline stays the
  one source of truth (avoids a host launching a different copy than the room's hash). The
  switch runs mid-modal (`ShowDialog`), which re-renders the dashboard behind the dialog —
  intended. Strings `MpCreateDialogCopyLabel`/`MpCreateDialogCopyHintReadonly`/`MpRoomFieldCopy`.
  **Switcher LABELS are folder-leaf-derived and disambiguated at display.** A copy's
  label defaults to its install-folder leaf (`ActiveInstallLabel`/`ModInstall.Label`), and
  `MakeUniqueInstallFolder` only guarantees full-PATH uniqueness within one parent — two
  copies in different parents can share a leaf ("Wars of Liberty (2)" twice). So
  `AppendInstallCopiesToModPopup` disambiguates at render: labels colliding
  case-insensitively get the distinguishing parent folder appended
  (`PathDisplay.ParentFolderName`), and the path subtitle uses
  `PathDisplay.CompactPathMiddle` (ellipsis in the MIDDLE, keeps the distinguishing TAIL —
  WPF `TextTrimming` only trims the end and would hide it). Both helpers are pure/static in
  `Services/PathDisplay.cs` (no WPF deps → unit-testable off the UI thread, pinned by
  `PathDisplayTests`; do NOT move them back into `MainWindow`, whose static brush fields
  throw off an STA-less test thread).
  **Correction (2026-10-27): `MakeUniqueInstallFolder` is now `InstallFolderSuggestion.MakeUnique`**
  (`Services/InstallFolderSuggestion.cs`) — same guarantee, unique within ONE parent only, so the
  render-time disambiguation above is still what tells two same-leaf copies apart.
  **The full copy manager lives in ModProperties → LOCAL FILES → "Manage installs".**
  `LoadManageInstalls`/`BuildInstallCard` (`ModPropertiesDialog`) render one card per install
  (active + each `OtherInstalls`) with a **read-only name = the real FOLDER name** (renaming
  was REMOVED — a custom label that doesn't match the folder is misleading; the display derives
  from the path via `DeriveLeaf`/`CopyDisplayLabel(null, path)` everywhere, ignoring any stale
  stored `Label`), path (`PathDisplay.CompactPathMiddle`), version, and Active-badge / **Switch**
  (`SwitchActiveInstallAsync`) / **Remove** (`ModState.RemoveInstall`) actions, plus
  **"Add existing folder"** (`MainWindow.AddExistingCopy` — reuses `BrowseButton_Click`'s
  picker + `ModInstallProbe` validation, then `ModState.RegisterInstall` which adopts a real
  on-disk folder WITHOUT reinstalling; this is the way to bring back a removed copy) and
  **"Install new copy"** (`InstallAsync(addNewSlot:true)`). Callbacks are threaded through the
  `ModPropertiesDialog` ctor (`switchInstall`/`removeInstall`/`addExistingFolder`).
  (`ModState.RenameInstall` remains as a dormant, unit-tested model method with no UI — don't
  re-add a rename textbox.) Names are made UNIQUE for display by
  `PathDisplay.DisambiguateLabels` (append parent folder, then a stable `#N` when copies share
  both name and parent), used by both the switcher popup and the manager. The stock game hides
  the whole section. **The manager list is ordered by install FOLDER (stable), NOT active-first
  — on purpose.** Active-first made a middle copy JUMP to the top when you Switched it (abrupt /
  ambiguous); a fixed order means only the gold highlight moves. `LoadManageInstalls` sorts rows
  by `r.Path` (Ordinal) before `DisambiguateLabels` + card build, and the Switch button stamps
  `_recentlyActivatedInstallId` before its `await` so the rebuilt list plays a one-shot gold-tint
  pulse on the now-active card (a `SolidColorBrush` `ColorAnimation` from `TintGoldHover` →
  `BgBase`, started on `card.Loaded`, ~450 ms EaseOut) — the "highlight moved here" cue. The flag
  is consumed + cleared inside `LoadManageInstalls` so a plain `RefreshData` doesn't re-animate.
  Don't revert the manager to active-first ordering. (The dashboard switcher POPUP
  `AppendInstallCopiesToModPopup` keeps its own active-first order — it's a quick selector, not
  the manager.)

- **The launcher opens on the SAVED active mod — and that only works because the catalog
  is primed from CACHE before the profile is resolved. Never pick the active profile before
  priming the registry.** `MainWindow`'s ctor resolves `_config.GetActiveProfile()` →
  `ModRegistry.Find(ActiveModId) ?? ModRegistry.Default`, but `RefreshFromCatalogAsync` runs
  much later (the `Loaded` handler's `Task.WhenAll`), so at ctor time `ModRegistry.All` was
  **built-ins only** (`wol` + `aoe3-tad`). A saved COMMUNITY mod id therefore never resolved,
  `Default` (WoL) was used, and **nothing reconciled the choice once the catalog landed** — so
  **the launcher could never open on a community mod at all**, only on the two built-ins. It was
  also completely SILENT: the fallback logged nothing, so `activeModId: "improvement-mod"` in the
  config next to `Active mod profile: 'wol'` in the log (one second before the catalog merged)
  was the only evidence, and the user just read it as "the launcher forgets". Three parts, all
  load-bearing: (1) **`ModRegistry.PrimeFromCache(repo)`** — synchronous, cache-only (no network,
  no `BackgroundRefreshAsync`), called in the ctor **before** `GetActiveProfile()`. It
  **ignores the cache TTL on purpose** (this pass resolves mod IDENTITY only; the normal refresh
  right after owns staleness) and is safe w.r.t. `ClearVanishedAssets`, which only
  runs when a PREVIOUS merge existed — the prime is always the first. **When that refresh finds
  the SAME fresh file** (same fetch time, entry count and local manifests — `CacheStamp`), it
  keeps the prime's merge instead of repeating it, once: the second merge rebuilt every community
  profile as new instances, dropping the cached image paths the first ones had picked up, and
  repainted every list of mods while the window was still opening. (2) **The fallback is
  LOGGED** when the saved id didn't resolve — that silence is what hid the bug. (3)
  **`MainWindow.ReconcileSavedActiveMod`**, called after the startup `WhenAll`, is the backstop
  for a COLD cache (fresh install / cleared cache): if the saved id resolves now and isn't what's
  displayed, it routes through `LoadModProfile` (the same path the switcher uses — don't
  re-implement the swap). No-op in the common case. Repo resolution is shared by
  `ModRegistry.ResolveCatalogRepo` (empty → `DefaultCatalogRepo`, `"none"` → null) so the prime and
  the refresh can't target different catalogs — a divergence there would make the prime read a
  cache the refresh never writes. Note `CheckUpdatesOnStartup=false` skips the whole `WhenAll`, so
  that session relies on the prime alone — fine, it needs no network.

- **The MODS switcher is ordered favourites → most-recently-played → alphabetical, and each row
  shows "Played X ago".** `ModState.LastPlayedUtc` (nullable; `null` = never played, and absent in
  old configs reads as that) is stamped by `MainWindow.MarkModPlayed` at the **two** launch sites:
  the dashboard PLAY (`ExecutePlay`, after `GameLauncher.Launch` returns — before the
  `CloseLauncherOnGameStart` early-return, or that path would never record it) and the
  **multiplayer** in-lobby launch, which stamps the **ROOM's** mod (it needn't be the displayed
  one). **Multiplayer stamps ONLY the play time, never `ActiveModId`** — moving the active mod
  mid-session would yank the dashboard and desync `_updateService` from every
  `_config.GetActiveState()` reader. `MarkModPlayed` saves **synchronously** (unlike the
  fire-and-forget save on a mod switch) because the dashboard launch can be followed immediately
  by a hard exit that would race a backgrounded write. The ordering rule lives in the pure
  `Services/ModOrdering.OrderForSwitcher` (pinned by `ModOrderingTests`) — favourite beats recency
  (an explicit user pin must outrank it), never-played sorts last, so a fresh install is plain
  alphabetical exactly as before. **Read `LastPlayedUtc` via `_config.Mods.TryGetValue`, NOT
  `GetState(id)`** — GetState CREATES the entry, so merely rendering the popup would write a blank
  `ModState` for every mod the user never touched. The recency text uses
  `RoomAgeFormat.Coarse` (single unit: "5 min" / "2 h" / "3 d"), a sibling of `Compact` — `Compact`
  keeps a second unit ("1 d 3 h") because a live room's exact age matters, which is noise here.
  The row is built by `MainWindow.BuildModSwitchRow` as a **`Grid`**
  (`Auto | * | Auto | Auto | Auto` — icon, name+subtitle, played-ago, active check,
  favourite star), not the horizontal `StackPanel` it used to be: the recency text has to sit
  hard right, and a horizontal StackPanel measures children with INFINITE width, which made the
  name's `CharacterEllipsis` inert (a long name grew the popup instead of trimming) — the same
  lesson as the rooms table. **Column 0 is the mod's ICON**, built by the shared
  `MainWindow.BuildModIconDisc` (shared so the switcher and the Workshop
  cards can't drift on the monogram fallback or the asset kick). It replaced a state glyph that
  was only ever checkmark-or-blank; **the active check moved to its own column beside the star**,
  where it reinforces the gold bold name rather than being the only signal, and inactive rows
  show nothing there — a placeholder glyph would read as a second, meaningless icon now that a
  real one leads the row.

- **Long ops (install / update) run in the BACKGROUND — the user can switch to another
  installed mod and PLAY it while one installs. Still ONE op at a time.** The op is owned by
  `_operatingModId` (the mod the live op belongs to, set/cleared in `SetBusy` for real ops)
  and `_operatingCts` (its OWN cancellation token — Install/Update/Repair/Verify use it, and
  `CancelButton_Click` cancels IT, so a mod-switch's `CheckAsync` reassigning `_cts` can't
  cross-cancel the op). Button gating flipped from "block everything while `_isBusy`" to
  **`RefreshOperationGate`**: the visible hero buttons key off **`DisplayedModIsOperating`** —
  which is now **per-INSTALL, not per-mod**: `_isBusy && !_isCheckOnly && operating mod ==
  displayed mod && (displayed install path is empty [fresh install] OR
  `PathEquals(_operatingInstallPath, displayed install path)`)`. `_operatingInstallPath` is the
  folder the op TARGETS (set in `SetBusy` = the active install; **overridden in `InstallAsync`
  to the NEW `installFolder`** for a copy install, since during a copy install
  `_updateService.InstallPath` is still the PREVIOUS copy). So installing a NEW copy of a mod
  leaves a DIFFERENT already-installed copy of the SAME mod **playable**; only the copy being
  written is gated. Only the **primary CTA** is disabled (and only for the operating install);
  the **gear (Settings) and MODS switch are ALWAYS enabled** — Properties (settings, manage
  installs, view logs) must stay reachable during an op, and its destructive actions
  (Verify/Repair/Uninstall) self-gate on `_isBusy` while the language tab locks via `SetModBusy`.
  `RefreshOperationGate` is called from `SetBusy`, `SetPrimaryAction`, and after a mod switch.
  **Only Install/Update are backgroundable** (`_operationIsBackgroundable`, set after their
  `SetBusy(true)`): they capture `svc`/`pending`/token LOCALLY so a mid-op `_updateService`
  swap can't corrupt them or mis-attribute the completion bell (attributed to `svc`, not the
  displayed mod). **Both tails (`InstallAsync`'s auto-continue+re-check AND `ApplyAsync`'s
  re-check) are GUARDED on `svc.Profile.Id == _updateService.Profile.Id`:** if the user
  switched away, the tail skips `CheckAsync`/`MaybeAutoContinueUpdateAfterInstall` (which read
  the DISPLAYED mod) — it would otherwise patch the wrong mod — and instead drops the operating
  mod's stale cache entry; that mod's pending patches surface as an Update CTA when the user
  returns to it. Don't remove either tail guard. The shorter Repair/Verify/Uninstall re-read `_updateService`, so the switch
  guard (`LoadModProfile`) still blocks a switch during them (`&& !_operationIsBackgroundable`);
  `SwitchActiveInstallAsync` blocks only when `DisplayedModIsOperating`. **The switch does NOT
  run the network `CheckAsync` while a background op is live** (`ReloadActiveServiceAsync`
  renders the newly-displayed mod from cache / install-presence instead) — `CheckAsync` toggles
  the shared `_isBusy`/`_cts` and would disrupt the op (its existing `if (_isBusy && !_isCheckOnly)
  return;` guard already keeps it from firing mid-op). **The single progress strip ALWAYS shows
  the current op** (`SyncDashboardProgressFromLegacyPanel`, `idle = _progressState == Idle` only)
  — its title already names the mod (`ProgressTitleInstalling` = "Installing Wars of Liberty"),
  so it doubles as the "what's installing in the background" indicator on EVERY mod's dashboard;
  pause/cancel show with it, and the displayed mod's PLAY stays live via the per-install gate.
  Do NOT re-gate the strip to idle on a non-operating mod (that produced the "Ready for
  operations" label over a live 84% bar bug). **`ResetProgressUI()` is routed through
  `MaybeResetProgressUI()` (a no-op while `_operatingModId != null`) at the mod/copy-switch
  reset points — `ReloadActiveServiceAsync` AND every terminal branch of `ApplyCheckResult`**
  (which the switch-to-a-copy local refresh calls) — so a switch during a live op doesn't zero
  the running bar/speed/eta (that "progress trail lost" flicker). Op FINALLYs keep their raw
  `ResetProgressUI()` (they run after `SetBusy(false)` cleared `_operatingModId`, so they still
  reset).
  **"Install another copy" installs the snapshot into a NEW folder, then — WHEN SAFE — auto-switches
  to it and brings it fully current (Option A), reusing the ACTIVE-install update flow.** When
  there's already an active copy, the new folder is `RegisterInstall`ed (id captured as
  `newCopyInstallId`) with NO version stamped (see the version-recording rule below). Then the
  `keptCurrentActive` tail: if it's **safe** — `!_isGameRunning` (a switch is blocked mid-game) AND
  the copy's mod is still the displayed/active one (`service.Profile.Id == _updateService.Profile.Id`,
  i.e. the user didn't switch mods during the background install) — it `SwitchActiveInstallAsync(newCopyInstallId)`
  (which re-checks the copy → detects its REAL version + pending) then `MaybeAutoContinueUpdateAfterInstall(Copy)`
  patches it to latest. So a copy ends up ready like a first install, and `ApplyAsync` raises the final
  bell (the "Copy installed" bell here only fires when we did NOT continue into an update — mirrors the
  fresh-install tail). **If NOT safe** (game running, or the user switched mods), it falls back to the
  old behavior: bell "Copy installed" + `RefreshActiveModBanner`, you stay on your current copy, and the
  new one updates when you switch to it by hand. A first install with no prior active copy still becomes
  active via the normal path. **Why "switch first, THEN update" (not a background non-active update):**
  making the copy active means the whole tested update flow (progress, cancel, the `--update-now` UAC
  relaunch that re-resolves the ACTIVE install) targets the copy CORRECTLY — no new plumbing. The
  alternative (updating a non-active copy in place) was deliberately NOT done: it needs a UAC-relaunch
  target arg + a second concurrent op on a non-active path. **This is UI/async — smoke-test on Windows:**
  install a copy of WoL while NOT in a game → it auto-switches to the new copy and updates it to latest;
  install a copy WHILE PLAYING the active copy → it stays on your copy (no yank), bells "Copy installed",
  and the new copy shows Update when you switch to it. Don't reintroduce a global `_isBusy` gate on the
  visible buttons. **The cleanest end-state is still a CURRENT payload** — then the copy lands on latest
  with nothing to update and the auto-switch has no patch to run.
  **Two coupled correctness rules make the "switch to the copy → it shows Update" escape hatch
  actually work — both were bugs.** (a) **The copy is registered with NO version, not the ACTIVE
  copy's version.** `InstallAsync`'s `addNewSlot` branch used to stamp the new copy's
  `LastKnownVersion`/`keptCopyVersion` with `installVersion = ResolveInstallVersion(service)` —
  which is the *active* copy's detected version, NOT the new copy's. When the payload snapshot is
  an OLDER version than the active copy (a stale `WolPayload.zip`), the copy was registered as the
  newer version it doesn't have → switching to it read "already on that version" → **no Update CTA
  → stuck**. Fix: leave the copy's `LastKnownVersion` empty; the bell shows "?" and the first
  switch re-detects the real version. (b) **`SwitchActiveInstallAsync` invalidates
  `_checkResultCache[modId]` before reloading.** The session check-cache is keyed by MOD id
  (shared across copies), and `CheckAsync` short-circuits on it, so switching to a copy replayed
  the PREVIOUS copy's `CheckResult` (its version/Update state) instead of re-detecting the new
  copy's real version from its own `data\` MD5s. Dropping the cache entry on switch forces a full
  `DetectCurrentVersionAsync` on the new copy's path. Don't remove either — together they make a
  behind copy correctly surface its Update CTA (both when the Option-A auto-switch re-checks it and
  when the user switches by hand). **The cleanest end-state remains a CURRENT payload** — a fresh
  copy then lands on latest with nothing to update, so even the fallback "switch by hand" has no
  patch to run.

- **An antivirus quarantining a payload file mid-install surfaces an ACTIONABLE error, not a raw
  IOException — `PayloadFileBlockedException`.** Windows Defender's real-time protection sometimes
  false-positives on a WoL payload file (observed: `AI3\wolai.upl`) and deletes it from `%TEMP%`
  *while* `CopyPayloadToDestinationAsync`'s `File.Copy` is reading it → `IOException`
  "...contains a virus or potentially unwanted software...". The copy loop catches ONLY that case
  — by **HRESULT `0x800700E1` (ERROR_VIRUS_INFECTED) / `0x800700E2` (ERROR_VIRUS_DELETED)**, which
  is locale-independent (the message text is localized, so don't match on it) — and rethrows
  `Services.PayloadFileBlockedException(relPath)`. `MainWindow.InstallAsync` catches it BEFORE the
  generic handler, shows the SHORT localized `InstallDefenderBlocked` in the status line and opens
  **`AntivirusExclusionDialog`** with the exact folders to exclude. **No auto-retry** — the temp
  source is already quarantined, so a retry re-fails; the guidance is the fix. Don't widen the catch
  to all `IOException` (a real disk/sharing error must still surface its own message).
  **The dialog is opened AFTER the `finally`, via a `string? antivirusBlockedFile` local set in the
  catch** — showing a modal from inside the catch would block the UI with the install still flagged
  busy and the progress strip frozen mid-run, because the `finally` that clears both hasn't run yet.
  **The dialog follows `docs/design/design_archivos_antivirus` (48a/48b)** — navy, a drawn shield (amber
  before installing, red after; it used to be the LOCK glyph `&#xE72E;`, which says "all safe"),
  "Copy both" in the header of the card it copies, four numbered steps, one solid button, Cancel as
  a link. Paths are display-only TextBlocks broken at their separators by
  `PathDisplay.BreakAtSeparators` (U+200B after each `\`, spaces made non-breaking) — never hand
  that string to the clipboard or the file system; `_clipboardText` stays the raw paths. "Open
  Windows Security" only launches `windowsdefender://threatsettings` (checked on Windows 11; the
  maintainer confirms Windows 10) and still writes nothing. **To look at it, or at the uninstall
  window, without an antivirus or a delete:** `--preview-antivirus=notice|blocked|notice-one`,
  `--preview-uninstall=valid|copy|userdata|overlay|invalid|base|nothing`, and
  `--open-mod-settings=local-files` — all paint only. Point `AOE3ML_DATA_DIR` at a copied config to
  capture another language without touching the real one.
  **This detection is KNOWN and PERMANENT, so the launcher also warns BEFORE installing.**
  `ModProfile.AntivirusFalsePositiveFile` (set to `AI3\wolai.upl` on the WoL built-in only) makes
  `MainWindow.InstallAsync` show the same dialog in its PREVENTIVE mode right after the install
  folder is picked and **before anything is downloaded** — warn-but-allow, exactly like the
  disk-space confirm next to it. That is the whole point: Defender quarantines the file mid-extract,
  `VerifyExtractIntact` aborts, and by then the user has already paid for the multi-GB download.
  `LauncherConfig.AntivirusNoticeAcknowledged` ("don't show again") is **launcher-wide, not per-mod**
  — an exclusion is a property of the machine — and is read ONLY by the preventive mode; the
  post-failure mode always shows, since anyone who hit it needs the paths regardless.
  **The advice names `AppPaths.InstallTempRoot` + the install folder, NOT `%TEMP%` wholesale** (the
  old string said to exclude all of `%TEMP%` and to "turn off real-time protection briefly" — both
  bad advice, and neither told the user the actual path). **All THREE writers of that folder derive
  from `InstallTempRoot`** — `NativeInstallService.TempDirectory`, `InstallerService.TempDirectory`
  and `UpdateService.ApplyUpdatesAsync` (which stages patch `.tar.xz` there, so the UPDATE flow is
  exposed to the same false positive an install is) — so the advice can't name a folder the code no
  longer writes to. Don't rebuild that path inline anywhere; a fourth copy that drifts makes the
  guidance wrong in silence. (Unrelated `Path.GetTempPath()` uses — `DeltaPatchService`,
  `DiagnosticLog`, `TranslationService`, `SelfInstallService`, `RadminVpnService` — create their own
  GUID-named scratch dirs and are deliberately NOT part of this.) **The launcher NEVER edits antivirus configuration** — no
  elevation, no `Add-MpPreference`: an installer that excludes itself from Defender is precisely the
  behaviour AV heuristics punish, which this project already fights over its own `.exe`. It only
  names the folders and copies them to the clipboard.
  **Correction to what this bullet used to claim:** the durable fix is NOT the SignPath signature —
  signing the launcher's `.exe` does nothing about Defender quarantining a WoL *data* file — and
  "report it to Microsoft" is already done: the detection predates the launcher entirely. `!MTB`
  verdicts come from re-trained ML models, so a correction can regress. Treat it as permanent and
  warn early; don't re-propose either as the fix.
  **That catch alone only covers the RACE (blocked mid-`File.Copy`) — the likelier, SILENT case is
  the AV quarantining the file AFTER a successful write, which threw nothing and produced an install
  missing it, permanently and invisibly.** `CopyPayloadToDestinationAsync` enumerates the DISK
  (`Directory.GetFiles(extractedFolder)`) with no expected-file list, so a vanished file is simply
  never copied; `WriteManifest` then records only what WAS copied, so the file stops being
  "expected" and **Verify reports the install intact forever** while Repair never restores it. That
  is the silent path a mid-game OOS traces back to (a missing AI file only loads once the match is
  under way — hence 8-40 min, not instant). Closed by three guards, all raising the SAME
  `PayloadFileBlockedException`: (1) `entry.ExtractToFile` now carries the same HRESULT catch as the
  copy (an AV block during EXTRACTION used to surface as a raw IOException); (2)
  `ExtractPayloadAsync` returns `PayloadExtract(Root, Written)` and `VerifyExtractIntact` re-checks
  every written path post-extract (fails fast, before the multi-minute clone); (3) the SAME check
  runs again at the top of `CopyPayloadToDestinationAsync` — **this is the one that matters**,
  because `InstallAsync`'s order is extract → **clone (~2 min on a real payload)** → flatten →
  overlay copy, so the extract sits in `%TEMP%` for MINUTES with the AV free to act. **Load-bearing:
  the expected set is built by COLLECTING the `destPath`s the extract loop actually writes — never
  reconstructed from `archive.Entries`.** Rebuilding it would have to re-derive the
  `NormalizePayloadRoot` wrapper rebasing, the directory entries (`entry.Name` empty) and the
  zip-slip rejects; get any subtly wrong and **every healthy install aborts with an antivirus
  message — worse than the bug**. The loop `continue`s past those before writing, so they can never
  enter the list. Existence-only (a quarantined file IS a deleted file), ~1 s per pass. This
  ENFORCES the byte-faithful invariant rather than conflicting with it: `RemoveStaleBuildArtifacts`
  stays the documented no-op, and nothing here deletes or strips. Pinned by `PayloadIntegrityTests`
  — where the **no-op tests are the important ones** (intact flat payload + wrapped payload with
  directory entries must NOT abort); if those ever fail, the guard is breaking real installs.
  (Caveat: the message names the antivirus, but "Clear temporary files"
  (`ModPropertiesDialog.ClearTempBtn_Click`) is NOT gated on `_isBusy`, so a user wiping `%TEMP%`
  mid-install would get the same, misattributed error — still better than today's silent
  zero-overlay install.)

- **WoL extracts its payload STRAIGHT into the install folder — `ModProfile.DirectPayloadInstall`
  — so no loose copy of the mod ever exists in `%TEMP%`. Read the honesty paragraph before you
  describe this to anyone as an antivirus fix.** The staged path writes every payload file
  **twice** (into `…\native-install\extracted\`, then again at the destination) and runs the whole
  AoE3 clone in between, so for WoL a loose `AI3\wolai.upl` sits in `%TEMP%` for MINUTES — and
  `%TEMP%` is the folder users report Defender acting on. `NativeInstallService.ExtractPayloadToDestinationAsync`
  replaces the `ExtractPayloadAsync` + `CopyPayloadToDestinationAsync` pair, returning the SAME
  `OverlayCaptureResult` so the delete-list strip, `ClassifyOverlay`, `ApplyUpdateDeletions`,
  `ApplyPrivateSetupPath`, `PruneMissingHashes` and `WriteManifest` are untouched. It covers
  install, repair AND update (both `InstallAsync` and `InstallModOnlyAsync` used that one pair).
  **Honesty:** antivirus scans a write wherever it lands, so a detection can still fire at the
  DESTINATION and raise the same `PayloadFileBlockedException`. What this buys is one write
  instead of two, no long-lived loose copy, and an exclusion list of one folder instead of two —
  **not** a way to hide the file. Don't "improve" it by renaming the file, staging it under
  another extension, or touching AV configuration; that is the evasion this project has always
  refused. Set on the WoL built-in only and deliberately **NOT** projected from a catalog
  `mod.json` — it reshapes the pipeline, so it is being run in on one known mod first.
  **Five things are load-bearing:**
  (1) **Order.** The extraction MUST run after the clone and `FlattenBinSubfolder` — `CloneAsync`
  copies with `overwrite:true`, so cloning over an already-extracted payload puts the base game's
  files back on top of the mod's. That is why `InstallAsync` now goes download → **validate zip**
  → clone → flatten → extract-to-destination.
  (2) **`ValidatePayloadZip` before the clone.** The staged path got the corrupt-download check
  for free by extracting first; extracting last would make a truncated download surface only
  AFTER the ~2 min clone, and `MainWindow`'s 3-attempt corrupt-payload retry would pay for that
  clone every time. Opening the archive reads its central directory, which IS the check.
  (3) **The wrapper rule is a TWIN, and the twins must agree.** `ResolvePayloadPrefix` reads the
  zip's ENTRY NAMES because there is no extracted folder to inspect, while `NormalizePayloadRoot`
  reads the FOLDER. They are kept in step by deriving the relative names from the same
  `GetFullPath(Combine(root, entry.FullName))` the staged path uses (so backslash separators,
  `./` prefixes and rooted/escaping entries normalise or drop identically) and by feeding the rule
  **FILE entries only** — the staged extraction skips directory entries BEFORE creating any
  directory, so an explicit empty `EmptyDir/` never reaches disk; counting it would see two
  top-level names where the disk sees one and the wrapper would not be stripped. Divergence is not
  cosmetic: the payload lands one level deep (the mod does nothing) and, for a `GitHubReleases`
  mod, `ApplyUpdateDeletions` would read every previously-shipped file as "no longer shipped" and
  delete it. Pinned by `DirectPayloadInstallTests.DirectExtraction_LandsTheSameFilesAsTheStagedPath`,
  a **differential** test over 10 zip shapes — the highest-value test in the change. It also pins
  the surprising case where a payload's only top-level folder is `data\`: that folder IS stripped,
  because the staged path strips it too.
  (4) **Hash + write in ONE pass, and the digest is recorded only after the stream CLOSES.**
  `IncrementalHash` (reset per entry) replaces extract → re-read → copy, so the install does about
  a third less disk I/O. Committing the digest while the file is still open would let a failed
  flush leave the manifest describing bytes that never reached disk — Verify would call that file
  corrupt forever and Repair would re-download gigabytes to "fix" it. The loop also stamps
  `LastWriteTime` from the zip entry: `ExtractToFile` did that and `File.Copy` preserved it, so
  without it every file would carry "now" and the install would visibly differ from a canonical
  peer's. And it honours `Pause`, which the staged EXTRACT never did (only the copy that followed
  it) — this is the long phase now.
  (5) **A half-written install can no longer be adopted — `ModInstallProbe.InstallInProgressMarker`.**
  This is the hazard the reorder creates, and it is nasty: a folder holding the clone plus part of
  the payload satisfies EVERY content signal (the clone supplies the probe file `data\stringtabley.xml`
  and the engine DLLs; the marker `art\zulushield` lands early in the payload), and
  `UpdateService.BroadFallbackScan` adopts the first content match it finds **without asking** — so
  an interrupted install could silently become "the install" and the launcher would offer PLAY on a
  mod missing most of its files. `InstallAsync` writes `.aoe3ml-install-in-progress` into the
  destination before the clone and deletes it **immediately before `WriteManifest`** (which
  enumerates the folder and would otherwise hand the marker to the uninstaller); `Inspect` returns
  the new `ProbeOutcome.InstallInProgress`. Written **only when the destination has no manifest
  yet**, so a failed reinstall over a working install can't strand it behind the marker. This also
  closes the pre-existing, smaller version of the same hole (a cancelled overlay copy). Pinned by
  the `InterruptedInstall_*` / `FinishedInstall_*` cases in `ModInstallProbeTests` — the
  finished-install one is the no-op that matters.
  **Temp lifecycle (all mods, not just WoL):** the `WolPayload.zip.00N` parts are deleted right
  after a successful `ConcatenateFilesAsync` and the combined zip right after a successful
  extraction. Nothing reads either again — `DownloadFileAsync` only ever resumes from a `.part`,
  never from a finished part file, so a retry re-fetches from byte 0 regardless. Peak `%TEMP%` for
  a WoL install goes from ~3× the payload (parts + combined zip + extracted tree, ~12 GB) to ~1×.
  **Net-new classification survives a retry — `OverlayBaseline`.** `existed` used to be read live
  from disk, so if an attempt died mid-extraction and MainWindow's corrupt-payload retry ran a
  second one over the same folder, everything the first attempt wrote read as pre-existing and
  dropped out of `FreshOnDisk` — and from there out of the manifest's `OverlayNetNew`, which is
  what `ApplyUpdateDeletions` uses to remove files a later release stopped shipping. Inert for WoL
  (uninstall removes the whole cloned folder, and `ApplyUpdateDeletions` never runs for
  `WolPatcher`) but NOT for anyone else: **every other mod is `GitHubReleases`**, where that list
  is live, and for an `InPlaceOverlay` mod an under-populated one would leave files behind in the
  player's own game folder on uninstall. `MainWindow.InstallAsync` now creates one
  `NativeInstallService.OverlayBaseline` **outside** the retry loop and threads it into both
  branches; the callee captures the destination's file set at the only correct moment — after the
  clone and flatten for `InstallAsync` (the base game IS the baseline), before writing anything
  for `InstallModOnlyAsync` — and `CaptureOnce` makes every later attempt reuse it. Passing none
  (as Repair does, having no retry loop) keeps the live check, so nothing else moves. Pinned by
  `DirectPayloadInstallTests.Baseline_KeepsNetNewIdenticalAcrossARetry_WhichLiveChecksDoNot`,
  whose **second half is the point**: without a baseline the second pass reports NOTHING as
  net-new, which is the bug written down as a test.
  **`ValidatePayloadZip` runs on the mod-only path too**, not just before the clone. Repair and
  update write over an install that WORKS; the staged path could not damage it (a bad zip died in
  `%TEMP%`), and validating first is what preserves that property — a corrupt download aborts
  before the first file is overwritten instead of halfway through.
  **Before making this the default for every mod**, two things: (a) let WoL ship one release on it
  — that is what the per-mod flag is for, and no other mod has an `AntivirusFalsePositiveFile` or a
  multi-GB multi-part payload, so their staged copy costs seconds and the urgency is low; (b)
  decide `InPlaceOverlay` deliberately. Nothing ships on that type today (Napoleonic Era and
  Struggle of Indonesia use `IsolatedFolder` + `privateSetupPath`, and the only `InPlaceOverlay`
  profile is the detect-only stock game), but its destination IS the player's real Age of Empires
  III folder, where a half-finished extraction is not recoverable by deleting the folder and the
  in-progress marker does not apply (that path goes through `InstallModOnlyAsync`). Either keep
  that type on the staged path or give it rollback-on-failure — `ArchiveService`'s `DeleteCreated`
  is the existing pattern to reuse, not a new one to invent.
  **Progress:** the merged step reports `InstallPhase.ModOverlay`, and the extract weight is set to
  **0** — which is what keeps the overlay handler's cumulative base (`download + extract + clone`)
  correct for the reordered pipeline with **no other arithmetic change**. Weights become DL 40 /
  Clone 25 / Overlay 30 / Finalize 5 (install), DL 50 / Overlay 45 / Finalize 5 (mod-only) and
  DL 60 / Overlay 40 (repair). Accepted cosmetic cost: `SpeedLabelKeyForPhase` maps `ModOverlay` to
  "💾 Copia" while it is really decompressing — accurate about writing to disk, and the status line
  says "🔧 Aplicando mod (n/m)".

- **`FolderCloneService.CloneAsync` returns files actually COPIED — keep `filesCopied++` INSIDE the
  try.** It used to sit after the try/catch, so a file skipped for `UnauthorizedAccessException`
  (Steam's read-only `_CommonRedist`) or a sharing violation (`0x80070020`, file locked by the Steam
  client) still counted. That made `Clone complete: N/N` mean **attempted/enumerated**, not copied —
  and it is not cosmetic: `InstallAsync` gates on `if (clonedFiles == 0) throw
  InstallBaseGameMissingException`, so **a clone where every file failed would return the full count
  and sail straight past the gate** that exists to stop a mod overlaying an empty base game. Skips
  are now counted separately (`skippedAccess`/`skippedLocked`) and reported in the summary — the
  same accounting `FlattenBinSubfolder` already does. **Skips stay NON-fatal on purpose**: the
  catches exist because some files are legitimately unreadable, and those installs work today. Don't
  make a skip fail the install; just count it honestly. Pinned by `CloneCountTests`.

- **`ModState.PinnedVersion` pauses update PROMPTS, it never auto-updates — and it
  self-corrects when stale.** Empty (default) = follow the latest, normal
  behaviour. When it equals the installed version, `MainWindow.IsUpdatePausedByPin`
  returns true and `ApplyCheckResult` keeps the PLAY button as **Play** (instead of
  flipping it to Update) and hides the secondary Update button — for BOTH WoL
  (`WolPatcher`, patches-pending branch) and `GitHubReleases` (the `ghPaused` split);
  status shows `StatusUpdatePausedPinned`. The user sets/clears it from the Mod
  Properties General tab (`StayOnVersionCheck`, pins to `_service.CurrentVersion.Ver`),
  and the dialog calls back `onUpdatePolicyChanged` so MainWindow re-applies the
  CACHED check result (no network). `ApplyCheckResult` is the SOLE place that raises
  the update CTA (the only `SetPrimaryAction(PrimaryAction.Update)` + the only
  `UpdateButton.Visibility = Visible`), so gating it there is complete — don't raise
  the update CTA from anywhere else. The pin only suppresses while it matches the
  installed version, so after a real update it stops matching and updates resume on
  their own (the checkbox also reads unchecked then). Nothing is ever auto-applied;
  this is purely "stop nagging me". Caveat surfaced to the user in the hint string:
  skipping updates can break multiplayer version-match with other players.

- **Offline mode is GLOBAL and the launcher stays playable with no internet — the
  update-check NEVER throws on a network error, and the cold-start UI renders PLAY
  from LOCAL state.** The launch engine + install detection are already 100% local;
  the two things that used to break offline were (1) `UpdateService.CheckAsync`'s
  WolPatcher branch fetched `UpdateInfo.xml` unguarded, so an offline throw discarded
  the locally-computed `valid` and `MainWindow.CheckAsync`'s catch only showed
  `Error: …` (PLAY stayed greyed for an installed WoL on a cold start), and (2) cold
  start had no local-first button render (unlike the mod-switch path
  `ReloadActiveServiceAsync`, which sets `_modIsInstalled` + `UpdateGameUI()` BEFORE
  the check). Both fixed: **(a)** `CheckAsync` computes `InstallPath`/`valid` locally,
  then wraps the WHOLE network core (`CheckCoreAsync`) in one try/catch — `catch
  (OperationCanceledException) { throw; }` then a generic catch that does
  `ct.ThrowIfCancellationRequested()` FIRST (the inner catch in
  `UpdateInfoService.FetchAsync` is UNFILTERED and rewraps a cancellation as
  `InvalidOperationException`, so without this guard a user-cancel reads as offline),
  reports offline, and returns `BuildOfflineResult(valid)`. This is GLOBAL: it covers
  every `ModUpdateMechanism` (the non-WolPatcher branches already short-circuit
  locally and never throw), not a WoL special-case — mirrors
  `LauncherUpdateService.CheckAsync`, which likewise never throws offline. The offline
  `CheckResult` (pure, testable `BuildOfflineResultData`) sets `CurrentVersion` NON-null
  when `valid` (cached `ModState.LastKnownVersion` → install-manifest `Version` → empty
  marker) so the UI renders PLAY not Install, `LatestVersion == CurrentVersion` (clean
  "up to date" status, not the misleading "reinstall from website"), `PendingDownloads`
  empty (no manifest ⇒ no verifiable update ⇒ don't nag), and **`Degraded = true`**.
  **`MainWindow.CheckAsync` MUST NOT cache a `Degraded` result** (`if (!result.Degraded)
  _checkResultCache[...] = result`) — else the sync cache fast-path would replay the
  stale offline result all session and never surface real updates after reconnect.
  **(b)** The `Loaded` handler sets `_modIsInstalled` from `_updateService.InstallPath`
  (resolved synchronously in the ctor) + `UpdateGameUI()` BEFORE the gated startup
  check, so PLAY is live at cold start for ANY installed mod — this also fixes the
  `CheckUpdatesOnStartup=false` case where the startup check is skipped entirely.
  **Connectivity is OBSERVED, never probed** (`Services/ConnectivityState.cs`, static):
  network code reports the outcome of calls it already makes — `ReportSuccess()` only
  from a call that actually reached the net (`UpdateInfoService.FetchAsync` success,
  `LauncherUpdateService.CheckAsync` after `SendAsync` returns — gated by a
  `reachedServer` flag so a post-response HTTP error / cancel isn't "offline",
  `ModCatalogService.FetchAsync` after the listing succeeds — the recurring call that
  clears the chip on reconnect), `ReportFailure(ex)` only when `IsNetworkError(ex)`
  (walks the inner-exception chain — the wrapper type isn't the signal, its inner
  `HttpRequestException`/`SocketException`/timeout is). A probe was rejected: a
  corporate proxy / TLS inspection / captive portal / active Radmin VPN adapter
  produce false negatives that would wrongly disable online features for an ONLINE
  user; observed never has that failure mode. **Don't report success unconditionally
  from `CheckAsync`** — the non-WolPatcher branches do NO network, so that would
  falsely read "online". UI: `MainWindow.ApplyOfflineModeUi` (subscribed to
  `ConnectivityState.OfflineChanged`, marshalled to the dispatcher) toggles a title-bar
  **offline chip** (overlay left of the notification bell, reuses the `MpStatusOffline`
  brush; clicking it re-probes via self-update + active-mod check) and greys the
  online-only controls — hides the self-update pill (and puts it BACK on reconnect while the
  update is still pending: `LauncherUpdateGate.PillShown(offline, pending)` decides both
  directions, since hiding and never re-showing it lifted the multiplayer gate for the rest of the
  session after any short offline spell), and delegates to
  `ModsBrowser.SetOfflineMode` (Workshop "Actualizar") /
  `MultiplayerTab.SetOfflineMode` (sign-in/create/refresh, re-applied at the end of
  `RefreshFromSession` so a session refresh can't silently re-enable them while
  offline) / `ModPropertiesDialog.ApplyConnectivityGate` (check-updates + refresh
  translations; the version picker self-disables offline). Strings are passed INTO
  `ModsBrowser` (it doesn't import the Localization layer). Pinned by
  `OfflineFallbackTests` (`BuildOfflineResultData` + `IsNetworkError`).
  **`MultiplayerTab.SetOfflineMode(false, …)` is the ONLY writer that gives those three
  buttons back — `RefreshFromSession` never enables them, it only re-applies the offline
  state.** The online branch used to restore Refresh alone and leave the other two to "the
  session logic", which does nothing of the kind: "+ Create room" had exactly one `IsEnabled`
  writer in the tab and it wrote false, so one network blip disabled it for the rest of the
  session. The sign-in and refresh click `finally`s write `!_offlineMode` rather than `true`,
  so going offline mid-click is not undone. Pinned by
  `OfflineModeButtonsTests.THE_ONE_THAT_MATTERS_GoingBackOnlineGivesBackEveryButtonOfflineTookAway`.

- **Version picker (Mod Properties → General) is GitHubReleases-only and installs
  through the SHARED re-overlay path — not a new install flow.** For an installed
  `GitHubReleases` mod, `ModPropertiesDialog.LoadVersions` lists the repo's releases
  (`GitHubReleaseDownloader.ListReleasesAsync` → `/releases?per_page=100`, the same
  endpoint the translation registry uses) and `InstallVersionBtn` installs the
  chosen tag via `MainWindow.InstallGitHubVersionAsync` →
  `RepairInstallAsync(asUpdate:true, targetReleaseTag:<tag>)`. The tag threads
  through `ResolvePayloadUrlsAsync`/`ResolveInstallVersion`/`GitHubReleaseDownloader.
  ResolveAssetAsync` (all gained an `overrideTag`/`targetReleaseTag` param defaulting
  to null = the EFFECTIVE tag — the approved tag, or the resolved latest for
  follow-latest mods; see the follow-latest gotcha below). **Three load-bearing rules:**
  (1) the section is gated to GitHubReleases + installed + NOT external-hosted —
  external hosts pin a SHA-256 for the approved tag only, so other versions can't be
  verified (`ResolveAssetAsync` throws on a non-approved tag for external hosts).
  (2) Installing a version OTHER than the effective baseline auto-sets
  `ModState.PinnedVersion` to it (reusing the pin above) so the launcher doesn't
  immediately offer to "update" the user back; installing the baseline clears the
  pin. The baseline is `EffectiveGitHubTag`, NOT the raw approved tag — for a
  follow-latest mod, picking the latest is "following the recommendation", and
  pinning it would suppress every future follow-latest update.
  (3) **Rollback is as clean as a forward update because it IS one** — the re-overlay
  runs `ApplyUpdateDeletions`, which auto-removes the previous overlay's net-new
  files the chosen version no longer ships (`previous.OverlayNetNew` minus the new
  capture), so downgrading doesn't leave v2's added files orphaned. The residual
  (base-game files v2 *modified* aren't reverted unless the payload's `delete.lst`
  says so) is identical to forward-update behaviour. Fresh first-time installs still
  take the recommended tag through the normal Install flow — version choice there is
  a deferred follow-up.
  (4) **A FORWARD pick may ride the delta chain now, not only a full re-overlay** —
  `DeltaPatchService.ResolveDeltaTarget` passes the picked tag through, so for a mod that ships
  patches the picker downloads what an ordinary update would. Rollback is unaffected: patches are
  directional, so the planner finds no route and (3) above describes it exactly. See the delta
  bullet, which also explains the patch-only failure that same condition was hiding.
  Known follow-up: `ListReleasesAsync` hits GitHub
  unauthenticated on every dialog open (60/h per IP — no ETag/304 like the self-
  updater yet). The picker's "recommended" badge reads
  `UpdateService.ResolveEffectiveGitHubTag`, not the newest list item —
  `ListReleasesAsync` KEEPS prereleases, so the first item may not be the effective
  latest.

- **`GitHubReleases` mods can OPT INTO follow-latest (`update.github.followLatest`)
  — the launcher then resolves "latest" from the modder's newest stable release
  instead of the catalog-pinned tag. Four rules are load-bearing.**
  `UpdateService.CheckCoreAsync`'s GitHubReleases branch calls
  `GitHubReleaseDownloader.GetLatestReleaseTagAsync` (`GET /releases/latest`, which
  excludes drafts + prereleases by definition — a modder's prerelease is never
  auto-published) with a per-mod conditional ETag
  (`ModState.LatestReleaseETag`, paired with `LastKnownLatestVersion`; 304s are
  free against the unauthenticated 60/h limit; the ETag is only SENT when the
  cached tag is non-empty, because a 304 has no body). Fallback chain: fresh tag →
  cached `LastKnownLatestVersion` → `ApprovedReleaseTag` (which stays REQUIRED in
  the catalog — seed for offline first installs; `ProjectToProfile`'s guard is
  unchanged). (1) **`GetLatestReleaseTagAsync` never throws except cancellation** —
  a failure inside `CheckCoreAsync` that bubbled to `CheckAsync`'s offline catch
  would degrade the WHOLE check to `BuildOfflineResult`, suppressing even the
  approved-tag update path that needs no network; it reports `ConnectivityState`
  itself via the reachedServer pattern. (2) **The effective install/update target
  is centralized in the pure `UpdateService.ResolveEffectiveGitHubTag(gh,
  cachedLatest)`** (pinned by `GitHubFollowLatestTests`) + the MainWindow wrapper
  `EffectiveGitHubTag(profile)`; `ResolveInstallVersion` / `ResolvePayloadUrlsAsync`
  / `ApplyGitHubPatchChainAsync` (via `DeltaPatchService.TryPrepareStepAsync`'s
  planned step) use it when `overrideTag == null`. External hosting resolves
  to approved INSIDE the rule, so `ResolveAssetAsync`'s external guard can never
  see a non-approved tag from a default path. (3) **Never thread the resolved
  latest through `targetReleaseTag`/`overrideTag`** — those mean "the USER chose a
  version" and trigger the version-picker auto-pin, which would pin the mod and
  kill every future follow-latest update. (4) The cache is fresh by construction
  (the Update CTA only appears after a `CheckAsync`, which writes it). Follow-up
  (repo `notifier-server`, non-blocking): the central feed publishes
  `latestVersion` from the catalog's approved tag, so the bell for INSTALLED
  NON-ACTIVE follow-latest mods lags behind until the feed also queries
  `/releases/latest`; the active mod's check and the sweep's per-mod fallback
  resolve the real latest.
  **A catalog `approvedReleaseTag` can go STALE SILENTLY, and the failure is total —
  `followLatest` is the fix, not a nicety.** A modder re-tagging their own releases is
  normal housekeeping, not a mistake: Napoleonic Era and Struggle of Indonesia were both
  catalogued at `1.0.0` and their authors later re-tagged to the mods' real version
  numbers (`2.1.7b`, `1.2`). `ResolveAssetAsync` fetches `/releases/tags/<approved>` with
  `GetFromJsonAsync`, so the now-missing tag 404s → throws → **every install of that mod
  fails for every player**, with nothing in the catalog looking wrong. It is invisible from
  this side: the manifest still validates, CI still passes, and the maintainer's own machine
  keeps working if the mod is already installed. Nothing in the launcher or the catalog CI
  checks that the approved tag still exists — a periodic catalog-side check would be the
  real guard, and doesn't exist yet. Meanwhile the mitigation is to have every
  GitHubReleases mod whose author publishes on their own schedule opt into `followLatest`,
  which reduces the pinned tag to an offline seed. What you give up is per-version review:
  a release that renames the executable or reshapes the payload makes `probeFile` / `marker`
  / `executable` stale and breaks installs unreviewed — bounded by the `CountCloneableFiles`
  preflight, the 0-file abort and the three-`data\`-file verify, all of which fail loudly.
  **A payload can be checked WITHOUT downloading it** (both mods above were, at ~450 MB and
  ~105 MB): range-GET the zip tail, find the EOCD, range-GET the central directory and read
  the names — the same trick `RemoteZipIndex` uses for version fingerprinting. Do that
  before trusting a manifest's `probeFile` / `marker` / `multiplayerProbeFiles` against a
  release nobody has installed yet.

- **`ActionPanelControl` (and everything else in `LegacyPlayContent`) is INVISIBLE
  — setting a control's `Visibility` there paints NOTHING on screen. Only what
  `SetPrimaryAction`/`Refresh*` MIRROR into the dashboard is real UI.**
  `MainWindow.xaml`'s `LegacyPlayContent` Grid is `Visibility="Collapsed"` and
  exists purely so the old code-behind keeps compiling/working (`ActionPanel`,
  `StatusCard`, `ProgressPanel`, `MainTabs`, `HeroBanner`); the cinema dashboard
  above it mirrors selected pieces. **A `Visibility = Visible` on a child of a
  Collapsed parent is a no-op** — that's how GitHubReleases mods ended up with NO
  reachable way to update: `ApplyCheckResult` dutifully set
  `ActionPanelControl.UpdateButton.Visibility = Visible` while the user only ever
  saw PLAY (reported for Improvement Mod sitting on `05.07.2026` with `19.07.2026`
  released, correctly resolved in the log and still unofferable). `SetPrimaryAction`
  mirrors ONLY the primary button into `DashboardPlayButton`/`DashboardPlayButtonText`;
  there is **no dashboard mirror for `UpdateButton`**. Fix: GitHubReleases now flips
  the PRIMARY CTA to `PrimaryAction.Update` when an update is on offer — the same
  rule WolPatcher already followed ("when patches are pending, the primary CTA IS
  update"). **Paired and mandatory:** `PlayButton_Click`'s `case PrimaryAction.Update`
  routes on the MECHANISM (`GitHubReleases` → `RepairInstallAsync(asUpdate:true)`,
  else `ApplyUpdateWithElevationCheckAsync`) — the latter applies `_pendingDownloads`,
  which is ALWAYS empty for GitHubReleases, so without the split the new CTA would
  do nothing. Gate on the mechanism, NOT on `GitHubUpdateAvailable()`: that predicate
  needs a known installed version and is false for the detected-install case that
  also raises this CTA. When adding any new affordance, mirror it into the dashboard
  — don't just unhide something in the legacy panel.
  **The same invisibility makes the primary CTA the ONLY reachable Stop, so
  `SetPrimaryAction` COERCES `Play`/`Update` to `Stop` while `_isGameRunning`.** The real
  `StopButton` is `Visibility="Collapsed"` (`Controls/ActionPanel.xaml`) inside the
  Collapsed `LegacyPlayContent`, and the sole route to `StopButton_Click` is
  `PlayButton_Click`'s `case PrimaryAction.Stop`. `ApplyCheckResult` sets `Play`/`Update`
  WITHOUT consulting `_isGameRunning`, and a `WolPatcher` check goes to the network — so its
  result routinely lands a second AFTER the launch, overwriting the Stop the monitor had
  just set. The old `Play` branch only consulted `_isGameRunning` for the LABEL, painting a
  disabled "PLAYING…" while leaving `_primaryAction = Play`, which made the Stop case
  unreachable and stranded the user with a running game and no way to close it (reported for
  Wars of Liberty; the stock game hid it because its `Manual` check resolves locally and
  finishes before you press Play). The coercion sits at the top of `SetPrimaryAction` — the
  one place no caller can bypass — mirroring the rule `UpdateGameUI` already encodes.
  `Update` is coerced too (its handler opens with `EnsureGameNotRunning()`, which asks to
  close the game anyway); `Install`/`Hidden` are left alone, since they can't legitimately
  co-occur with a running game and forcing them would mask a real state bug. `BtnPlaying`
  is now unreachable by construction. **Any new primary action must respect this** — an
  action that can be raised by a check completing mid-game will strand the user again.

- **The launched game is tracked by PID, not by executable name.** `GameProcessName()`
  derives from `ModProfile.GameExecutable`, and **WoL and the stock game both declare
  `age3y.exe`** (`ModRegistry`), so `GetProcessesByName("age3y")` cannot tell them apart.
  Consequences when it was the only signal: the 2 s exit monitor kept reading "still
  playing" while an unrelated AoE3 sat open, so the CTA stayed on Stop after the mod had
  closed; and Stop killed **every** `age3y.exe` on the machine, including copies the
  launcher never started. `GameLauncher.Launch` therefore returns
  `GameLaunchResult.ProcessId` — the pid from `StartReparented`, or `Process.Start(...)?.Id`
  on the fallback, `-1` when the OS hands back nothing usable (the elevated ShellExecute
  path). `MainWindow` stores it in `_gameProcessId` (cleared in `OnGameExited`) and both
  `StartGameMonitor`'s tick and `StopButton_Click` go through `TryGetLaunchedGameProcess()`.
  **The by-name sweep stays as the fallback for `ProcessId <= 0`** — don't delete it, it's
  what keeps the elevated launch working. `EnsureGameNotRunning` deliberately KEEPS the
  by-name sweep: its question is "is anything holding this folder open?", not "what did I
  launch?".

- **The follow-latest cache (`LastKnownLatestVersion` + `LatestReleaseETag`) is
  TIED to `ModState.LatestReleaseRepo` and discarded when the catalog moves a mod
  to a different repo — without that, a repo migration strands every existing user
  on the OLD version, silently.** The cached tag+ETag pair belongs to ONE repo but
  used to record only the values, never the source. When Improvement Mod moved from
  `papillo12/Improvement-Mod` to `mandosrex/AoE3ImpMod_New`, the stale ETag still
  MATCHED the old repo, so `GET /releases/latest` there answered **304** →
  `GetLatestReleaseTagAsync` returned a null tag → `CheckCoreAsync`'s fallback chain
  (fresh → cached → approved) served the **cached old-repo tag**, so the launcher
  reported `LatestVersion='Improvement-Mod'` while the catalog already said
  `19.07.2026`. Nothing errored and nothing was logged: indistinguishable from "no
  newer version". Fix: `LatestReleaseRepo` records where the pair came from; on a
  mismatch the whole pair is ignored (no `If-None-Match`, no cached-tag fallback)
  and the tag resolves fresh, mirroring `ModCatalogService.LoadFromCache`, which
  already discards its cache when `cache.Repo` != the active repo. An empty
  `LatestReleaseRepo` (pre-existing configs) reads as "doesn't match", which is the
  safe direction. **The 304 branch now LOGS** — it was the only path that returned
  without a trace, and that silence is what hid this. **Second half of the same
  incident, deliberately NOT fixed (known gap):** a catalog refresh does NOT rebuild
  the ACTIVE `UpdateService`'s `ModProfile`, so a launcher left running across a
  catalog change keeps querying the OLD `sourceRepo` until restarted; the cache fix
  bounds the damage (it can no longer get stuck on a wrong-repo tag) but seeing a
  migrated repo still needs a restart.

- **`GitHubReleases` mods now IDENTIFY the installed version by CRC-matching a few
  local files against each release's zip index, read remotely over HTTP range
  requests — no download, no modder cooperation.** This is the GitHubReleases
  answer to what WoL gets from `UpdateInfo.xml`'s per-version MD5s: a
  GitHubReleases version is otherwise just a string the launcher stamps when IT
  installs, so a mod detected on disk, updated by hand, or migrated to another repo
  has no usable version and can never be compared against the latest.
  `Services/RemoteZipIndex.cs` fetches the archive tail (~64 KB), finds the EOCD,
  then pulls the central directory (~250 KB for ~2200 entries) and parses
  `name → (CRC-32, size)`; `Services/ModVersionFingerprint.cs` indexes up to
  `MaxCandidates` (4) newest non-prerelease releases, keeps entries whose CRC
  DIFFERS across them (an identical file proves nothing), CRC-32s the **12
  smallest** such files locally (≤25 MB total) via `HashService.ComputeCrc32Async`,
  and `Decide` requires ≥60 % agreement AND a strict margin over the runner-up —
  "unknown" beats a wrong version. **Measured on the real Improvement Mod:** 2006
  common entries, only 15 discriminating, smallest 10.8 KB, verdict 15-0 correct.
  **Load-bearing details:** (a) range reads hit the **asset CDN**, not
  `api.github.com`, so they cost nothing against the 60/h limit — the only API call
  is `ListReleaseCandidatesAsync`, which reuses the SAME listing endpoint the
  version picker already calls; a ranged GET returns **206** and the github.com→CDN
  redirect preserves the Range header (verified: 100 bytes of a 1.19 GB asset).
  (b) The pass is **self-terminating**: it runs only when the stored version is
  empty or is not a real tag of the current repo, and persisting the identified tag
  makes that condition false — without that property it would re-fingerprint on
  every check for anyone merely behind. (c) A **single** indexable release returns
  null on purpose: with nothing to discriminate against, a match would only prove
  "some version of this mod". (d) **Zip64** (>4 GB payloads) is not parsed —
  `TryLocateCentralDirectory` returns false on the 0xFFFFFFFF sentinels and the
  whole chain degrades to the previous behaviour, like every other failure here.
  WoL/`WolPatcher` is untouched (it has MD5 detection) and the stock game never
  enters this path.

- **A DETECTED `GitHubReleases` install has NO version, and that used to mean it
  could never be updated — so a valid install with an unknown version is offered
  the Update button anyway.** A GitHubReleases mod's installed version is a plain
  string stamped ONLY when the launcher itself installs/updates/repairs it
  (`MainWindow` install tail + `RepairInstallAsync`'s post-verify tail); unlike
  WolPatcher there are no file hashes to deduce it from, and
  `UpdateService`'s `LastKnownVersion` write is circular for this mechanism
  (`current` IS `LastKnownVersion`), so it can never bootstrap itself. Any mod the
  launcher merely **finds** on disk — the content probe, `ModInstallScanner`, the
  "¿YA LO TIENES?" search, a manual folder pick — therefore keeps
  `LastKnownVersion == ""` forever. `ApplyCheckResult`'s GitHubReleases branch
  compares installed-vs-latest, so an empty installed version made `ghHasNewer`
  false and **hid the Update button permanently** (reported for a detected
  Improvement Mod: PLAY worked, a new release existed, nothing was ever offered).
  Fix: `ghUnknownInstalled` (valid install + empty `ghCur` + known `ghLatest`)
  also raises the Update CTA, with the neutral `StatusGhVersionUnknownCanUpdate`
  instead of "update available" — we don't know their copy is old, only that a
  release exists. **This does NOT violate the "never push a destructive
  reinstall" invariant**: for GitHubReleases the update is a re-overlay IN PLACE
  (`RepairInstallAsync(asUpdate:true)`), not a from-scratch install into a new
  folder, and PLAY stays the primary action. It is also **self-healing** — the
  repair tail stamps `LastKnownVersion` with the effective tag, so after one click
  the mod joins the normal follow-latest cycle and this branch stops firing. The
  **bell is deliberately NOT changed**: `MaybeNotifyUpdateAvailable` keeps its
  `versionKnown` gate, so a detected mod shows the button but never spams a
  notification.

- **`GitHubReleases` mods can ship OPT-IN incremental delta patches — a small
  "changed files only" update that's a best-effort shortcut with a GUARANTEED
  full fallback. Never make the delta path a hard requirement.** Owned by
  `Services/DeltaPatchService.cs` (+ `NativeInstallService.ApplyGitHubDeltaAsync`,
  `ArchiveService.ExtractZipWithBackupAsync`, `GitHubReleaseDownloader.ListReleaseGraphAsync`).
  Gated by `GitHubReleasesSettings.DeltaPatches` (catalog `update.github.deltaPatches:
  true`, threaded through `ModCatalogManifest`→`ModRegistry.ProjectToProfile`). **The
  modder** ships, on release vY alongside the full `.zip`, two extra assets:
  `patch-<X>-to-<Y>.zip` (only changed/added overlay files) + `patch-<X>-to-<Y>.json`
  (descriptor: `fromTag`/`toTag`/`payload`/`payloadSha256`/`changed[]{path,fromSha256,sha256}`/
  `deleted[]`), produced by the in-app **Settings → ADVANCED → DEVELOPER → "Incremental patch generator"**
  tool (the *Packager* button beside it is the TRANSLATION packager — a different tool, and the
  wrong name for this one wherever it still appears)
  (`PatchGeneratorDialog` → `DeltaPatchService.GeneratePatchAsync`, diffs two overlay zips
  by SHA-256). **Consumer flow** rides INSIDE `RepairInstallAsync`'s update `else` branch
  (`MainWindow.ApplyGitHubPatchChainAsync`): only for a normal update (`asUpdate && targetReleaseTag
  == null`) of an eligible mod (`DeltaPatchService.IsEligible`: GitHubReleases + flag + NOT
  external-hosted), it tries the delta and, on ANY false, falls through to the existing full
  `InstallModOnlyAsync` — so the shared tail (recheck, `LastKnownVersion` write,
  `ReconcileAfterUpdate`, notifications, `CheckAsync`) is inherited unchanged. `TryPrepareAsync`
  discovers the `patch-*.json` via `ListReleaseGraphAsync` (the assets are already
  in the one `/releases` listing the launcher makes; `ListAssetsAsync` is the older per-tag
  helper and is no longer on this path), matches by `SelectPatch` (`toTag==approved &&
  fromTag==LastKnownVersion`, now used to CONFIRM one planned hop rather than to discover it —
  see the chaining bullet below), **pre-verifies**
  (`PreVerify`: each `changed` file's recorded pre-state must match — strong via `fromSha256` vs
  `manifest.FileHashes`, degraded via live-file-vs-manifest; covered files through
  `ResolveHashTarget`/`_originals`), downloads + `payloadSha256`-verifies the zip.
  `ApplyGitHubDeltaAsync` extracts with backup/rollback, **post-verifies** against `changed[].sha256`
  (rollback → false → full on mismatch), reuses `ApplyUpdateDeletions` (auto-removes only
  net-new files no longer present — a base-shadowing file is NEVER deleted, no holes), recaptures
  hashes from the live canonical bytes, `ClassifyOverlay` + `WriteManifest` (Version=toTag,
  preserving shortcuts/source), `RefreshOriginalsSnapshot`. **Load-bearing invariants:** the
  result is byte-identical to a full update (MP-safe); the delta backup lives in `%TEMP%` (NOT the
  install, or `WriteManifest`'s enumeration would pick it up); the manifest is written LAST so a
  crash leaves the OLD version and the next update self-heals via full; hashes in the descriptor
  are OPTIONAL (verified when present, degraded when absent — same trust level as today's
  hash-less full GitHubReleases update). Pinned by `DeltaPatchTests` (diff/select/eligible/
  pre-verify + generator round-trip). Docs: `docs/MODDING.md` §5.1 "Incremental delta patches",
  catalog schema `update.github.deltaPatches`. **Out of scope (follow-ups):** auto-detection
  without the flag.
  **WHICH operation may patch lives in `DeltaPatchService.ResolveDeltaTarget`, and the VERSION
  PICKER is now one of them — the condition it replaced was hiding a second bug behind the first.**
  The gate read `asUpdate && targetReleaseTag == null`, so a version chosen in Mod Properties
  always downloaded in full even when a patch to it existed. The part that was not obvious: `graph`
  and `patchTargetTag` are populated INSIDE that block, and the `if (!deltaApplied)` fallback reads
  them to decide whether the target even ships a full `.zip` and to run the baseline rescue. On a
  version pick they were empty, so `targetHasFullZip` defaulted to true and the code walked into
  `ResolvePayloadUrlsAsync`'s catch — handing the player the raw
  `Error: No asset matching '' (or *.zip fallback)` that the rescue exists to prevent, for a release
  the picker had just offered them (`LoadVersions` lists every release and cannot filter: its
  `ReleaseInfo` carries no assets). Latent only because no catalog mod ships patch-only releases
  yet, which is exactly what the generator now advises. Passing the picked tag through fixes both
  at once. **Two rules the helper now pins** (`DeltaPatchTests.ResolveDeltaTarget_RefusesARepairAndPrefersThePickedVersion`):
  a plain REPAIR never patches — it runs because the install is damaged, and `PreVerify`'s degraded
  mode (no `fromSha256`) would let a patch land on bytes nobody can vouch for, the one case where
  patching is worse than the full path rather than faster; and a non-empty `targetReleaseTag` wins
  over the effective tag. A ROLLBACK gains nothing and needs no special case — patches are
  directional and nothing generates the inverse, so the planner finds no route and the full
  download happens as before; a rollback to a patch-only release is served by the rescue.

- **Which asset on a release is the mod's payload goes through
  `GitHubReleaseDownloader.PickAssetIndex`, and patch assets are EXCLUDED first. This was a live
  data-loss bug, not a hypothetical.** The rule used to be `FirstOrDefault(name ends with ".zip")`
  — and a delta release carries TWO zips. GitHub returns assets in upload order and
  `AssetNamePattern` is unreachable from the catalog (`ModRegistry.cs` hardcodes `""`, with a
  comment predating delta patches: *"first .zip wins covers every mod we've seen"*), so a modder
  who uploaded `patch-*.zip` before the full overlay — **following this repo's own documented
  three-asset recipe** — handed the launcher the patch as the whole mod. Downstream,
  `ApplyUpdateDeletions` computed "net-new files the new release no longer ships" against those
  few files and deleted essentially the entire overlay, then **discarded the backups because that
  is the success path**, and `PruneMissingHashes` dropped the hashes so **Verify reported the
  install intact**. `ListReleaseCandidatesAsync` shared the flaw and would index a patch zip as a
  release's version fingerprint. It had never bitten anyone only because no catalog mod had
  `deltaPatches` on yet.
  **The fix is name-only, pure and `internal` — it was `private` and took a `private` DTO, which is
  precisely why it shipped untested.** The single definition of "this is a patch asset" lives in
  `DeltaPatchService.PatchAssetNaming` and is used by BOTH the exclusion here and the discovery
  there; two copies would drift and re-open this from whichever side was not updated.
  **⚠ The fallback rule is the subtle half:** if excluding patches leaves nothing selectable, the
  selection is retried over the unfiltered list — **but only when the release carries no
  `patch-*.json`**. With a descriptor present the zip beside it really is a patch and a
  patch-only release has NO full payload; saying otherwise hands the planner a phantom baseline
  and reinstalls the mod from a patch, which is this same bug arriving through the fallback. With
  no descriptor anywhere, a lone `patch-*.zip` is just a mod whose payload happens to be named
  that way and must keep working. Both halves are pinned by `ReleaseAssetPickTests`.
  **⚠ `install.userDataPayload` REOPENED THIS THROUGH A SECOND DOOR, and the odds were bad.**
  That feature puts a SECOND `.zip` on the release — the seed for the player's `My Games` folder —
  and it is not a patch asset, so nothing excluded it. The rule is "the first `.zip`", GitHub lists
  assets in upload-COMPLETION order, and the seed is a few KB against a payload of hundreds of MB:
  a modder who drags both files in at once will usually have the SEED finish first. The launcher
  then installs a 17 KB zip as the entire mod — the install "succeeds" with no overlay — and the
  next update computes `ApplyUpdateDeletions` against those few files and removes the real overlay,
  discarding the backups because that is the success path. So `PickAssetIndex`,
  `PickPayloadPartIndices`, `ResolveAssetAsync` and `DeltaChainPlanner.Build`/`FullZipOf` all take a
  `nonPayloadAsset`, and every call site passes the profile's `UserDataPayload`.
  **The asymmetry with the patch rule is deliberate:** the patch exclusion is RETRIED over the
  unfiltered list (a lone `patch-*.zip` with no descriptor really may be the payload), while this
  one is NOT — the manifest DECLARED that asset is not the payload, so re-admitting it in the
  fallback would reopen the bug from the other side. It matters for the planner too: a few-KB
  "baseline" wins on cost every time, so an unexcluded seed would make the planner reinstall the
  mod from its own save-folder seed. Pinned by the seed cases in `ReleaseAssetPickTests`.

- **A payload too big for GitHub's 2 GB per-asset limit is published SPLIT across
  `<name>.zip.001` / `.002` / … assets, and the ordering rule is the load-bearing part.**
  The download side never needed anything: `DownloadAndConcatenatePartsAsync` has taken a
  `string[]` since WoL's three-part payload. The gap was RESOLUTION —
  `MainWindow.ResolvePayloadUrlsAsync` returned `new[] { asset.Url }`, exactly one url, so a
  GitHubReleases mod could never exceed one asset. `GitHubReleaseDownloader.ResolveAssetAsync`
  returns a `ResolvedPayload` with a url LIST now, and the selection lives in the pure
  `PickPayloadPartIndices`.
  **Four rules, and three of them are refusals.** (a) Parts are ordered by their parsed NUMBER,
  never by the order GitHub lists assets in — get that wrong and the concatenation is a corrupt
  zip after a multi-GB download, which reads as a network fault. (b) The run must be contiguous
  from `001`: a gap is refused up front with a message naming the missing part
  (`DescribeUnusablePartSet`), instead of the generic "no asset matching ''" that reads like a
  launcher bug. (c) A lone `.001` is not a split payload. (d) A patch split across parts is
  still patch machinery — the exclusion is by STEM, asking `DeltaPatchService.PatchAssetNaming`
  rather than re-deriving what a patch asset is.
  **`PickAssetIndex` was deliberately NOT taught about parts.** It also answers "which asset can
  be range-read as a zip", which is how `ListReleaseCandidatesAsync` fingerprints an installed
  version — and a `.zip.001` has no end-of-central-directory record. A split-only release
  correctly yields nothing there and is skipped; making that method part-aware would hand
  `RemoteZipIndex` a file it cannot parse. `DeltaChainPlanner.FullZipOf` DOES have to know
  (a split release is a full baseline, costed at the sum of its parts), and its consumers
  re-derive the urls through `BaselineUrlsOf` from the step's own `HostReleaseAssets` rather
  than widening `PlanStep`. **GitHub-hosted parts carry no SHA-256**, same trust boundary as a
  single asset; the external-hosting branch stays single-url, since one template pins one hash.
  Pinned by the split cases in `ReleaseAssetPickTests` and `DeltaChainPlannerTests`.

- **`install.userDataPayload` seeds a mod's `Documents\My Games\<mod>` folder from a SECOND
  release asset — and the whole feature is one invariant: COPY-IF-ABSENT, NEVER OVERWRITE.**
  Some mods do not merely prefer that folder, they need it to already have a shape: *Knights and
  Barbarians* falls back to the stock maps and will not start when its subfolders are missing,
  and the game only creates them lazily. The asset name is declared in the catalog, projected
  onto `ModProfile.UserDataPayload`, and applied by `Services/UserDataPayloadService`.
  **Why the invariant is not negotiable:** that folder holds the player's saved games, home-city
  decks, profile and hotkeys. A seed that could replace a file there would destroy data while
  the launcher reported a successful install — silent at both ends. So the pure `Plan` DROPS any
  entry whose destination exists (it is never queued, so it cannot be written AND is never
  recorded as ours), and the writer opens `FileMode.CreateNew` so even a race loses safely.
  **⚠ NOTHING IN `Seed` MAY BLOCK ON A TASK — it froze a real install at 95 % with no error and
  no log line.** It recorded each written file with
  `HashService.ComputeSha256Async(...).GetAwaiter().GetResult()`. `ApplyAsync` is awaited from
  `InstallAsync`, so its continuation resumes on the UI thread; the async hash awaits without
  `ConfigureAwait(false)`, so ITS continuation is posted back to the WPF SynchronizationContext
  that the blocking call is holding — the same trap `TryWriteInstallSnapshot` documents. The
  install tail never ran: no seeded files, no `Record`, no settings import, the bar stuck at 95 %.
  Closed at both ends: `Seed` uses the synchronous `HashService.ComputeSha256`, and `ApplyAsync`
  runs `Seed` inside `Task.Run`. **No unit test can catch a regression here** — a test host has no
  SynchronizationContext, so the broken call returns instantly and the suite stays green (2,193
  tests passed over this one). Verify it by installing, never by running the tests.
  **The asset is found ACROSS releases, not just on the one being installed — `SelectSeedAsset`.**
  That WAS the rule and its failure mode hid itself: a player who already installed is
  unaffected for ever (`SeedLooksComplete` short-circuits BEFORE any network call), so the
  only people broken by a modder forgetting to re-attach it are the ones installing AFTERWARDS
  — who get a mod that falls back to the stock maps and will not start, out of an install that
  reported success. The order is: the release being installed, then `approvedReleaseTag`, then
  the newest release carrying it, stable ahead of prerelease. It reads the whole release graph
  through `ListReleaseGraphAsync`, which is the SAME single `GET /releases?per_page=100` the
  version picker and the delta planner already make — so it REPLACED the per-tag
  `ListAssetsAsync` call rather than adding to it and the rate-limit cost is unchanged.
  ⚠ **A fallback MUST log both tags.** Without that line the safety net makes the mistake
  INVISIBLE instead of merely harmless, and neither the author nor a diagnostics bundle would
  ever show that a release shipped with no seed.
  **Five things are load-bearing:**
  (1) **The destination must be DECLARED.** `ProjectToProfile` drops the payload when the
  manifest has no `userDataFolder`. `UserDataService` can DISCOVER a folder for a mod that named
  none, which is fine for reading it (backups, diagnostics) and not fine for writing into it —
  a wrong guess drops one mod's files into another mod's save folder.
  (2) **The wrapper rule is NOT `ResolvePayloadPrefix`.** That strips any single shared
  top-level folder, which is right for a mod payload and wrong here: a zip holding only
  `Users3\…` would have `Users3` stripped and the profile written loose in the root. Only the
  folder the payload is FOR is ever stripped.
  (3) **`WriteManifest` must PRESERVE the four `userData*` fields.** It builds a brand-new
  manifest on every install, repair, update and delta hop, and these describe files OUTSIDE the
  install folder, so no phase can recompute them. Drop them and uninstall forgets what it
  created for ever and the already-seeded check re-downloads on every repair. `AddonFiles` has
  this same hole, which is why addon ownership had to move to its own sidecar — don't let this
  one follow.
  (4) **ONE call site covers repair, update, version pick, the delta chain AND the baseline
  rescue**: `MainWindow.RepairInstallAsync` right after `ReapplyAddonsAfterOverlayAsync`, which
  is downstream of all of them. The fresh-install tail is the only other one. Best-effort like
  the addons: a seed that cannot be fetched must never fail an install.
  (5) **Uninstall is opt-in AND fingerprint-gated.** `UninstallOptions.DeleteUserDataFiles`
  defaults false, the checkbox is hidden unless something was actually seeded, and even then
  `SelectForRemoval` takes only files still byte-identical to what the launcher wrote — the game
  rewrites its profile on every run, so a player who has launched once owns that file. A
  directory is removed only while empty, and the root only when the launcher created it. Note
  `DoUninstall` loads the manifest at the TOP: phase 2 destroys it on both branches, so reading
  it later would make the whole phase a silent no-op that still reports success.
  **The seed is checked against the SHA-256 GitHub published for its asset** (2026-11-18,
  `SeedAssetPick.Sha256`, `SeedMatches`): a seed that does not match is deleted and never unpacked
  into the save folder; an upload GitHub kept no digest for is used and logged, as before.
  Pinned by `UserDataPayloadTests`, where every case but three is a refusal.

- **A mod may ship PATCH-ONLY releases — the full `.zip` goes up once (a "baseline") and later
  releases carry patches alone. `Services/DeltaChainPlanner.cs` picks the route; the rules that
  make it safe are all rejections.** Same `deltaPatches` flag, no new catalog field: a
  `baselineTag` would duplicate a fact the release assets already state (which releases carry a
  full zip), and a duplicated fact goes stale while a derived one cannot.
  **One API call does it all** — `ListReleaseGraphAsync` reuses the very
  `GET /releases?per_page=100` that `ListReleasesAsync`/`ListReleaseCandidatesAsync` already make,
  which returns every release WITH its assets, sizes and urls. That is what makes planning
  affordable against 60 requests/hour, and it is why the route is DERIVED rather than declared.
  **`DeltaChainPlanner.Build` is bounded-hop dynamic programming, not a shortest-path search.**
  GitHub tags have no total order (`SelectPatch` avoids comparing them on purpose), so it walks a
  graph whose nodes are tags; indexing the table by hop count makes **the cap double as the
  termination guard** — a `k`-indexed table cannot revisit, so a modder-written `fromTag`/`toTag`
  cycle is structurally harmless and needs no visited set. **⚠ A HOP IS NOT FREE and counting only
  download bytes gets this badly wrong:** every hop runs a full `ApplyGitHubDeltaAsync` finalize
  (`WriteManifest` enumerates the whole install and re-hashes, `ClassifyOverlay`,
  `RefreshOriginalsSnapshot`) — minutes on a multi-GB overlay for a 2 MB patch. Hence
  `HopPenaltyBytes` (64 MB) inside the cost function and `MaxHops` (4); don't raise either without
  measuring. **A tie goes to the full download**, because a full re-overlay also repairs a diverged
  install and a patch does not; then fewer hops, then ordinal name, so shuffling the input cannot
  change the plan. `BaselinePolicy.TargetOnly` on an update keeps the comparison honestly "chain vs
  what we'd download anyway"; `Any` is for a fresh install.
  **⚠ THE INVARIANT: `ApplyGitHubPatchChainAsync` commits after EVERY hop** — `manifest.Version`
  (written by `ApplyGitHubDeltaAsync`) AND `ModState.LastKnownVersion` name that hop's tag before
  the next starts. Two things ride on it: a chain dying at hop 3 leaves a coherent, identifiable
  install at hop 2 instead of files and manifest disagreeing, and each hop's `PreVerify` runs
  against a real freshly-written manifest instead of a predicted state — which is what makes
  transitive verification unnecessary. **WoL's `ApplyUpdatesAsync` re-stamps only at the END of its
  chain and that is its known weakness; this is deliberately not a copy of it.** Nothing about the
  plan is persisted — resumability is by recomputation from the identified installed version.
  **The filename only PROPOSES a hop; the descriptor CONFIRMS it.** `Sanitize` is lossy, so
  `PatchAssetNaming.ProposeHop` inverts it against the repo's real tags and **rejects every
  ambiguity** (a tag may itself contain `-to-`, so two valid split points → refuse; a token
  matching no tag, or two tags collapsing to one token → refuse). `TryPrepareStepAsync` then makes
  ZERO API calls (the planner carried the host release's assets in the step) and re-asks
  `SelectPatch` with the downloaded descriptor.
  **Fresh install:** `InstallAsync` resolves the newest baseline ≤ target, stamps THAT tag, and
  `MaybeAutoContinueUpdateAfterInstall` — which grew a GitHubReleases arm beside its WolPatcher
  one — chains to the latest in the same operation. Being left behind is not cosmetic: the MP
  fingerprint gate would refuse to let the player join a game. That arm is inert until a modder
  actually publishes patch-only (today a GH install already lands on the target), and there is no
  recursion (`RepairInstallAsync`'s tail calls `CheckAsync`, never the auto-continue). It threads
  `InstallCompletion` through to `RaiseRepairFinishedBell` so the bell says *installed*, not
  *updated*, after what the user experienced as a first install.
  **⚠ The full payload URL is no longer resolved eagerly** at the top of `RepairInstallAsync`:
  that call aborted the whole run for a release carrying only patches. `CanResolvePayload` keeps
  the synchronous "no install URL" guard for `DelegatedExternal`/`Manual`, and the memoized
  `EnsurePayloadAsync` does the network lookup immediately before each full download.
  **⚠ THE FULL FALLBACK NEEDED A FALLBACK OF ITS OWN, and the hole only opens once somebody
  actually publishes patch-only.** `RepairInstallAsync`'s `if (!deltaApplied)` branch downloads the
  TARGET release's zip — which a patch-only release does not have, so `ResolveAssetAsync` threw and
  the player saw `No asset matching '' (or *.zip fallback)` and could not update at all. It hits
  the people the chain cannot reach: a **DETECTED install whose version was never known** (which
  `ghUnknownInstalled` deliberately offers to update, precisely so one click self-heals that
  state), anyone further behind than `MaxHops`, anyone whose tag fell off the 100-release page, and
  anyone whose install diverged enough that `PreVerify` refuses every hop. The **rescue** is what a
  fresh install already does: re-plan with `BaselinePolicy.Any`, re-install from the newest
  baseline, and chain up. Three details are load-bearing: (1) whether the target ships a full zip
  is answered **from the graph already in hand** — no second rate-limited call, and no error status
  from a lookup we expect to fail; (2) the rescue plan is asked with **`installedTag: null` on
  purpose**, which forces a route starting at a `FullBaseline` — passing the real tag would let the
  planner re-propose the very hops that just failed; (3) a rescue may legitimately **stop short of
  the target**, so the tail's `laidDownVersion` prefers `actuallyLaidDown` over
  `ResolveInstallVersion` — stamping the target there would claim a version the install does not
  have, which is the exact incoherence the per-hop commit exists to prevent, and every later
  pre-verify would refuse. When no baseline exists anywhere the player gets
  `StatusNoBaselineRelease` (the MOD has no complete version published, not a fault of their PC)
  instead of the raw exception text. Pinned by the rescue cases in `DeltaChainPlannerTests`, where
  the **no-baseline-anywhere rejection** is the one that drives that message.

  **⚠ "Baseline" is DERIVED FROM THE ASSET NAME AND NEVER STORED, and that is what makes the whole
  lifecycle maintenance-free.** A release is a baseline iff `PickAssetIndex` finds a non-patch
  `.zip` on it (`DeltaChainPlanner.FullZipOf`) — nothing is declared in the catalog and nothing is
  persisted anywhere, so the graph is re-derived on every check. Two properties fall out and both
  are relied on: **several baselines coexist** (the `starts` loop admits EVERY release carrying a
  full zip, and the DP picks the cheapest total, which for a fresh install is normally the newest),
  and a modder can publish a roll-up release — the full `.zip` again after a run of patch-only ones
  — as an **ordinary release with nothing to migrate**. **Don't add a `baselineTag` catalog field:**
  it would duplicate a fact the assets already state, and a duplicated fact goes stale on exactly
  the release that re-baselines. Pinned by `AFreshInstallPicksTheCheapestBaselineNotTheNewestOne`
  and `APatchOnlyReleaseHasNoFullPayloadAtAll`.

  **Hard rule for modders (documented, not enforced): at least ONE baseline must always exist** —
  a fresh install starts from a full `.zip` and patches cannot bootstrap one. Note it is "at least
  one", not "keep the first forever": once a newer baseline is published the older one is safe to
  delete, and so are intermediate patch-only releases — the planner routes around them. The generator advises a new baseline via
  `ShouldAdviseRebaseline` (`RebaselineRatio` 0.5) and can emit both patches at once. Pinned by
  `DeltaChainPlannerTests` (the refusals and limits are the point) and `ReleaseAssetPickTests`.

  **⚠ THE MODDER-FACING COPY IS PART OF THE FEATURE, and it shipped contradicting itself.** The
  patch-only model was built underneath copy written for the model before it, so the generator
  dialog presented BOTH at once: a title naming one "incremental" patch while the dialog writes
  two, a `BASELINE (OPTIONAL)` section carrying the new model, and — between them — the hint
  *"you still upload this one too"* on the new overlay zip. Six strings and doc-comments said the
  full `.zip` still goes up. **A modder who believes them re-uploads the whole mod every release
  and loses the entire saving, with nothing failing to tell them** — the same silent-failure class
  as a patch on the wrong release. So: **whenever the upload contract changes, the strings change
  in the same edit.** The rule the copy now states, and the one to keep it stating, is that the
  zips fed to the generator are read for COMPARISON ONLY and the full `.zip` goes up only on a
  release that is itself a baseline. `DlgPatchGenHowBody` is the single place the whole flow is
  narrated; `DlgPatchGenUploadTo` names the files and the destination release, because "upload
  both" named neither. Same reason the docs' route to the tool is load-bearing: it had drifted to
  *"Settings → General → tick Developer mode"* and *"Settings → Packager"* (the TRANSLATION
  packager), so `MODDING.md` sent modders to a switch that no longer exists and then to the wrong
  tool — the real route is the seven-tap unlock, then ADVANCED → DEVELOPER → *Incremental patch
  generator*.

  **The window was then rebuilt to the `docs/design/design_generar_parche` handoff (18a / 18b), and two
  of its instructions were deliberately NOT followed.**
  The redesign itself is one idea: **a card per RELEASE, each holding that release's `.zip` AND
  its tag.** It used to group by field type — `SOURCE OVERLAYS` held both zips and `VERSION TAGS`
  both tags, ~400 px apart — so the pairing had to be reconstructed across the screen, while the
  baseline section already did the right thing. Six shouted words (`OLD`, `NEW`, `EXACTLY`,
  `ONCE`, `TWO`, `FRESH`) went with it: they were the crutch of a structure that could not
  distinguish its own fields.
  **⚠ (1) The content FILLS the window; the handoff's "acota la columna de contenido" is
  overruled.** Its reasoning was sound — an unbounded path field stretched to ~2400 px — but
  bounded-and-centred is what that produces, and it is the shape this project already rejected
  once for Settings (*"nada más lo pusiste en el medio"*): a narrow strip with the space split
  into two empty halves. It was shipped that way, reported, and reverted. What keeps filling
  readable is Settings' own remedy — **fill the width, but every piece that must not stretch
  carries its own limit**: the tag column stays 158, the Browse buttons keep
  `SetActionButtonSm`'s fixed width, and each wrapping hint is a `SetRowDesc`, which brings
  `SetDescMaxWidth` (840) with it. Don't re-cap the column from reading the handoff.
  **⚠ (2) The field focus ring needed a per-window override, and getting this wrong is
  invisible.** `TextBoxFocusBrush` is GOLD globally and the shared TextBox template applies it
  through a trigger targeting its inner Border **by `TargetName`**, so a field cannot opt out on
  its own. The dialog declares `<SolidColorBrush x:Key="TextBoxFocusBrush" Color="#2F7FE0"/>` in
  its own `Window.Resources`, exactly as `LobbyWindow` and `MultiplayerTab` do — a literal,
  because a `SolidColorBrush` cannot take another brush's colour.
  **The `SE ESCRIBIRÁ` preview names files from `PatchAssetNaming.StemFor`, the SAME method the
  generator writes with** — the rule used to be spelled out inline inside `GeneratePatchAsync`.
  A second copy would let the screen name one thing and the disk hold another, and the modder
  could only catch it by comparing a folder against a screen they had already believed. Pinned in
  `DeltaPatchTests`' generator round-trip.
  **The explainer's diagram is ONE `Grid` of three columns with the bars on `Grid.ColumnSpan`**
  (incremental 2-3, cumulative 1-3). In a diagram the position IS the meaning, so a bar that
  stops short of the node it points at is a lie; sharing one Grid makes the edges line up by
  construction — the handoff's own first attempt used separate grids and the cumulative bar
  landed 167 px short. Its nodes carry the tags the modder actually typed, and an empty field
  shows a dash rather than the prototype's illustrative `v1.2.0a`: an invented tag in a diagram
  is the one thing a reader would take at face value.
  **Deviations, declared rather than approximated:** no `letter-spacing` (WPF has none); four
  text colours resolve to their nearest existing brush instead of adding four; the diagram's node
  subtitle is `SetTinySize` (9.5) where the reference says 10. The purple is the `MpPrivate*`
  ramp, which means "password-gated room" elsewhere — reused because it is the value the
  reference asks for, and noted in the XAML.

- **The "Publish my mod" wizard and the "where it installs" dialog were rebuilt to
  `docs/design/design_publicar_e_instalar` (20a-20c, 19a-19b), and BOTH were windows that could not
  fit their own contents — each said so in its own source.** `PublishModDialog` carried a
  comment promising its rows stay tight "so all six steps fit in the 640px window", over a
  step 3 with TEN unconditional fields; `InstallFolderDialog` put two paths in identical `*`
  columns at 560 px where NEITHER fitted — the source lost its end, the destination lost its
  start and with it the drive letter, in a window whose only job is to have you confirm two
  paths. Both moved off the gold theme onto the blue one, the same move the settings windows
  made.
  **⚠ THE WIZARD IS `ResizeMode="NoResize"` AND `ShowMaximize="False"`, AND THAT IS A
  MAINTAINER DECISION, NOT A DEFAULT.** It used to be resizable and maximisable over a `Grid`
  with no `MaxWidth`, so maximising stretched the field for a twenty-character id to ~1900 px.
  The obvious remedy — cap the column, let the window grow — is the shape this project has
  already rejected on sight twice (*"nada más lo pusiste en el medio"*), so the window is what
  caps it: at a fixed 760 the reference's 20 px gutters leave exactly the 620 px column it
  draws. Don't make it resizable again without re-deciding the column.
  **⚠ THE INSTALL DIALOG'S DESTINATION SHORTENS WHAT IS PAINTED AND NEVER WHAT IS STORED.**
  `FolderTextBox.Text` **is** `SelectedFolder` — read back at five sites, into
  `Path.GetFullPath` and into the installer — so an ellipsis in that string installs the mod
  into a folder that does not exist. The three-part display (`PathDisplay.SplitForDisplay`:
  root + elided middle + last folder) is a SIBLING that covers the box while it is unfocused
  and gets out of the way on focus. The SOURCE needed no such care — it was `IsReadOnly` and
  fed nothing, the truth being `Aoe3SourcePath` — so it is a display block outright. Pinned by
  `DialogXamlTests.InstallFolderDialog_ShortensWhatIsPaintedAndNeverWhatIsStored`.
  **Correction (2026-10-27): `SelectedFolder` is now DERIVED from `FolderTextBox.Text`, not
  identical to it** — OK stores `InstallFolderRules.Validate`'s canonical full path (quotes
  removed, `/` → `\`, `..` resolved; see the "A mod's NAME is not a folder name" gotcha). The rule
  above stands: it is still built from the text, so the text must never be elided.
  **⚠ THE ASYNC-MEASURE TRAP IS WIDER THAN THE EXISTING WARNING SAYS.** `DialogXamlTests`
  records "do not pass an AoE3 source to this dialog in a test", because the measure's
  continuation resumes on the pool and takes the host down. But
  `TryInferAoe3FromDestination` adopts the destination's PARENT as the source when it looks
  like AoE3, on construction as well as on every keystroke — so a test whose DESTINATION is
  spelled `…\Steam\steamapps\common\Age Of Empires 3\…` enumerates the maintainer's real
  ten-gigabyte install and dies, on that machine only, with the run still reporting success
  on a smaller total (2214 → 2011). Every path in those tests lives under a GUID that cannot
  exist. Don't "tidy" them into readable ones.
  **Four instructions from the handoff were NOT followed, each for a reason that changes the
  work.** (1) **The step-6 "what's missing" list is not derived from `mod.schema.json`.** That
  schema requires exactly `id`, `displayName`, `install.type` and `update.mechanism` and
  contains no conditionals at all, so a derived list would be EMPTY for precisely the
  four-field manifest the handoff complains about, and none of the four pills its own mockup
  draws is schema-required. The list is what manual review asks for — a probe file, an
  executable, a description, an icon — and it never blocks. (2) **The install dialog is 700,
  not the 560 its Medidas table states**: that table is the geometry it was measuring, its
  mockup draws 700, and the house rule settles a self-contradicting reference in favour of the
  markup. (3) **The three url+SHA pairs were REGROUPED, not merged**: they write to three
  different branches (`install.payload*`, `update.wol.payload*`,
  `update.github.externalAsset*`), so they sit together on step 4 and are told apart by their
  labels. Their two SHA hints were literally identical, which is half of why they read as one
  field asked three times. (4) **The "↳ inside the folder above" note is COMPUTED**, shown
  only while the destination really is under the source — the default puts it there, but the
  field is editable and a note that quietly stops being true is worse than no note.
  **Two things it fixed that were drift rather than design.** The wizard was HALF LOCALISED —
  23 hardcoded English assignments beside 31 `Strings.Get`, plus four update mechanisms whose
  `Content` was nailed into the XAML and never translated — and nothing in this file sanctioned
  the English half; `ApplyDefaultLabels` reads the table for everything now, which also makes
  the dialog correct when constructed without `MainWindow`'s configurator, as the tests do.
  And the update mechanism defaulted to the legacy `WolPatcher` while the hint underneath
  called `GitHubReleases` the recommendation for a new mod; the recommended one is first and
  selected now.
  **`Styles/Controls.xaml` gained `SetCheckBox`** — the blue checkbox both surfaces needed at
  once. It is a real checkbox rather than the `SetToggle` switch because the question it
  answers REVEALS more form (the marker field, the copy-settings source), and a switch is read
  by colour at a glance rather than as an answer you can see you gave.

- **A mod's NAME is not a folder name — every folder, shortcut and registry key derived from a
  `displayName` goes through `Services/SafeFolderName.cs`, and the install destination is checked
  BEFORE anything downloads (`Services/InstallFolderRules.cs`).** The catalog shipped
  "Age of Empires 1: HD Edition": `MainWindow.InstallAsync` suggested `<AoE3>\Age of Empires 1: HD
  Edition`, nothing validated it (the dialog relied on `Path.GetFullPath` throwing, which .NET Core
  never does for `: ? * < > | "`), and the 301 MB payload downloaded and extracted before
  `FolderCloneService.CloneAsync → Directory.CreateDirectory` failed with ERROR_DIRECTORY — NTFS
  reads the colon as an alternate-data-stream separator. A hand-typed `Age-of-Empires-1:-HD-Edition`
  failed the same way, after another full download. Worse, and silent: shortcuts were named after
  the raw AppName, so `Desktop\Age of Empires 1: HD Edition.lnk` became a STREAM on a 0-byte file
  called "Age of Empires 1" (no shortcut, an empty file, an uninstall that removed only the stream),
  and the Start Menu folder was never created.
  **The rule (the maintainer's call): DROP the character.** A run of forbidden characters together
  with the whitespace around it becomes one space — `Age of Empires 1 HD Edition`, the same name the
  catalog uses for that mod's `defaultFolder` and `userDataFolder`. Trailing dots and whitespace are
  trimmed, a device name gets a `_` prefix, an empty result falls back to the mod id and then
  `Mod`, cap 255 (the NTFS limit). **A valid name comes back unchanged, byte for byte, and cleaning
  twice changes nothing** — that is what keeps every existing install, shortcut and private key
  exactly where it is (`From(x) == x ⇔ IsValid(x)`, pinned over every shipped name).
  **Where it is used:** the suggestion (`Services/InstallFolderSuggestion.cs`, extracted from
  MainWindow — it never returns a RELATIVE path any more; two fallbacks returned the bare display
  name), the dialog's two Browse buttons (they re-appended the raw name, behind an `EndsWith`
  suffix test), shortcut file and Start Menu folder names (`NativeInstallService.ShortcutStemFor`
  — it keeps a name that already WORKS exactly as written, `SafeFolderName.CanBeUsedAsIs`, so a copy
  labelled "WoL v1." keeps overwriting its own shortcuts instead of orphaning them beside new "WoL
  v1" ones. "Works" is precise: no forbidden character or device name, no space at either end — a
  re-overlay carries the AppName TRIMMED, so " Foo" would get new shortcuts at its first repair —
  and nothing past ONE final dot that ends in a dot or a space: the Start Menu folder is the LAST
  segment when created and a MIDDLE one when the shortcut inside it is saved, and Windows trims
  those differently, so "Mod v1..", "Mod ." or "Foo " made a folder and then looked for the
  shortcut in another), the uninstall fallback names (`UninstallService.FallbackShortcutNames`: the
  name an install makes today, the cleaned name, and the raw display name older builds used),
  `UpdateService.IsolatedCandidates` pass 1, `ResolvePickedModInstall`'s candidates, and the
  privateSetupPath key (`SetupPathPatcher.KeyNameFor`, the SAME at all three key sites).
  `PrivateKeyFor` now refuses `:` and `"` — it accepted them while `ProductNameToRemove` and
  `PrivateKeyHelper.IsAllowedKey` refused them, so a `:` name used to throw after the download.
  **What stays RAW:** `AppName` (it is also the Add/Remove Programs name, where a colon is legal)
  and `ProductGuidFor` (pinned by `InstallIdentityTests`). **Trusting a saved path** (the old
  `expectedLeafs`) accepts `SafeFolderName.KnownLeaves` — the raw name, the clean name and the
  `defaultFolder` leaf — so an install made under either name is still recognised; a trusted path
  Windows trimmed ("Mod v1." lives on disk as "Mod v1") is suggested as the folder it really is.
  **Validation reads the RAW segments**, because Win32 normalisation removes one trailing dot from
  a middle folder (`C:\Games.\Mod` → `C:\Games\Mod`) and every trailing dot and space at the end of
  the path, while it KEEPS a middle folder's trailing space: checked after `GetFullPath`, the
  folder on disk would not be the one the player typed. `Validate` is pure — the drive list is
  `Environment.GetLogicalDrives()`, no disk I/O — and runs on every keystroke, refusing: not fully
  qualified (`C:`, `C:x`, relative), `\\?\` forms, a UNC path with a separator too many in front
  (`\\\server\share` — `GetFullPath` keeps it and Windows cannot open it; the root is measured on
  the text as typed, since the string `GetPathRoot` collapses doubled separators), a forbidden
  character in a UNC server or share name, a drive root, a forbidden character (the message names
  it AND the folder holding it), a device name, a trailing dot/space, >255, the Windows folder, a
  missing drive. **A drive root is refused even for an in-place overlay whose game sits there**
  (`data\` at `E:\data`): Uninstall refuses a drive root outright and the manifest cannot list one
  (`System Volume Information`), so the install could be made and never removed. An exemption was
  tried and backed out for exactly that. That case gets its own message instead of "the mod needs
  a folder of its own" (`WarnPathDriveRootOverlay`, the dialog's `inPlaceOverlay` flag).
  `GameLauncher.DeriveAoe3RootFromExe` keeps such a root as `E:\`, no longer the drive-RELATIVE
  `E:` it also saved as `Aoe3ManualPath`; `AoE3Detector.ResolveModRoot`/`InstallationFromManualRoot`
  still trim it, so `InstallFolderSuggestion` restores the separator and the player reads the real
  reason rather than "write the whole path". OK adds ONE
  read-only disk check (`FindFileInTheWay`: a FILE where the folder has to go) and keeps the dialog
  open on it. `MainWindow` re-validates the folder the dialog returns right after it closes —
  BEFORE the antivirus notice, which shows the path and copies it to the clipboard — and the
  elevation probe uses the nearest EXISTING ancestor (a missing parent chain used to read as "not
  writable" and ask for admin). `SelectedFolder` is the canonical full path: Explorer's "Copy as
  path" quotes are removed, and a typed `D:\` no longer becomes the drive-RELATIVE `D:` — the same
  `TrimEnd('\\','/')` bug the folder pickers had, fixed with `Path.TrimEndingDirectorySeparator`.
  Uninstall refuses a path that is not fully qualified and treats `C:` as a drive root.
  **Legacy stream shortcuts (narrow, the maintainer's call):** `Services/LegacyShortcuts.cs`
  removes only a RECORDED `.lnk` whose file name has a colon, and its base file only while it is
  0 bytes — every operation through `\\?\`, or `Foo : Bar.lnk`'s base `Foo ` (trailing space)
  would be confused with a neighbouring `Foo`. It runs on reinstall (reading the manifest from
  BEFORE the clone — after the overlay it could be one the payload shipped), re-overlay, the delta
  path (MERGING — a missing exe must not drop the valid records), uninstall (a folder that is gone
  counts as removed), and Repair on every route that COMPLETES — intact, granular, re-lay, delta
  (`NativeInstallService.HealLegacyShortcuts`; an intact or granular repair lays no overlay; a
  repair that stops early leaves it for the next one). A stream path whose removal failed — the
  stream locked, its empty base still there, or another Windows account's Desktop answering
  "access denied" to every check — STAYS recorded for the next try, and the uninstall skips a
  stream this account cannot see exactly as it skips an ordinary shortcut that is not there
  (failing on it kept the install registered for ever). The heal does nothing while the install
  folder is not writable (the manifest could not record the change, and an uninstall would then
  orphan the new shortcuts), and never overwrites a clean-named shortcut that starts a live program
  in ANOTHER folder (`MayReplaceShortcut` reads its target; one pointing into this install or at
  nothing is rewritten and recorded): a copy carries the primary's AppName, so it may be another
  install's. Never at startup; the startup icon heal skips stream paths.
  Also: `ModRegistry.ProjectToProfile` stores a declared `userDataFolder` WITHOUT trailing dots and
  spaces — the folder Windows really uses; "Age of Empires 3." IS the vanilla folder, and the
  guards downstream compare names as strings — and drops one that still cannot be one folder
  (`SafeFolderName.IsUsableDeclaredName`: a forbidden character — `C:x` is ROOTED, so
  `Path.Combine(docs, "My Games", "C:x")` escaped My Games — a name made only of dots and spaces —
  `..` is the parent, `...` is My Games itself — or a device name); the payload goes with it. And
  `StatusInstallSuccessVerified` names the mod (it said "Wars of Liberty" for every mod). Pinned by
  `SafeFolderNameTests`, `InstallFolderRulesTests`, `InstallFolderSuggestionTests`,
  `LegacyShortcutsTests` (real NTFS streams under a temp folder), `ShortcutNamesTests`,
  `InstallFolderTextTests`, and new cases in `GameLauncherRootTests`, `SetupPathPatcherTests`,
  `UninstallSafetyTests`, `UserDataPayloadTests` and `DialogXamlTests` — where OK is only ever
  clicked on a FAILING path: on success it sets `DialogResult`, which throws on a window that was
  never shown.

- **`config.GameExecutable` is a GLOBAL exe cache that two profiles share — it
  MUST be cleared on mod switch.** Despite the per-mod `Mods` dictionary, the
  resolved game-exe path is cached in the flat, launcher-wide
  `config.GameExecutable` (legacy field), and `GameLauncher.EnumerateCandidates`
  trusts it as candidate #1 on a **filename-only** match. Both the WoL built-in
  and the stock `aoe3-tad` profile declare `GameExecutable="age3y.exe"`, so a
  path cached while one was active satisfies the match for the other and the
  **wrong game launches after a switch** (play AoE3 → switch to WoL → PLAY
  opened AoE3). The blessed fix is to clear `config.GameExecutable = ""` whenever
  the active mod changes — `LoadModProfile` does this right after setting
  `ActiveModId`, mirroring the existing clear-on-uninstall step
  (`UninstallMenuItem_Click` / browser uninstall). After the clear, resolution
  falls through to the new mod's per-mod install-folder walk + disk scan, which
  is mod-correct. Don't reintroduce a code path that swaps the active profile
  without clearing this cache.
  **Multiplayer is a SECOND, switch-less variant of the same trap.** The MP game
  launch runs the **room's** mod (`LaunchActiveModGame` resolves it from
  `_currentLobbyModId`, not the Play tab), which can differ from the active
  dashboard mod *without any mod switch* — host/join a WoL room while AoE3 is
  active and `config.GameExecutable` still legitimately holds AoE3's
  `age3y.exe`, so trusting it opens AoE3 for a WoL room (reported bug: "changed
  to a WoL room, still opened Asian Dynasties"). The clear-on-switch fix can't
  help here (there's no switch). The fix is a `trustConfigCache` parameter
  threaded through `GameLauncher.Find` / `EnumerateCandidates` / `LaunchAndWatch`:
  the MP launch callback (in `MainWindow`'s `MultiplayerView.Attach`) passes
  **`trustConfigCache: false`**, which (a) skips the cache as candidate #1 so the
  exe resolves purely from the **room mod's** install folder, and (b) skips
  writing the resolved exe back to `config.GameExecutable` — otherwise a WoL MP
  launch would poison the cache and the dashboard's next AoE3 PLAY would open WoL
  (the reverse bug). The dashboard `GameLauncher.Launch` keeps `trustConfigCache`
  at its default `true` (it launches the active mod, so the cache is correct and
  worth persisting). Don't drop the `false` on the MP path.

- **The game is launched RE-PARENTED under `explorer.exe`, not as a child of the
  launcher — don't "simplify" it back to a plain `Process.Start`.** Windows Task
  Manager's "End task" force-terminates the target's whole **process tree**, so a
  game launched as a normal child of the launcher gets killed when the user force-
  closes the launcher that way (reported bug: "closing the launcher via Task
  Manager also killed discord.exe" — a process-tree cascade; the launcher has NO
  code that touches Discord — no Job Objects, no `discord://`, no RPC — so the only
  fix vector is making launched processes break out of the launcher's tree).
  `Services/DetachedProcessLauncher.StartReparented` uses
  `CreateProcess` + `PROC_THREAD_ATTRIBUTE_PARENT_PROCESS` (via a
  `STARTUPINFOEX` attribute list) pointing at `explorer.exe` in the current session,
  so the game becomes explorer's child — outside the launcher's tree — and survives
  an "End task" on the launcher. Both `GameLauncher.Launch` (dashboard, fire-and-
  forget) and `GameLauncher.LaunchAndWatch` (MP in-lobby) use it. **Two load-bearing
  rules:** (1) it's **fail-safe** — `StartReparented` returns `-1` (never throws)
  when re-parenting isn't possible (no explorer, insufficient rights, interop
  failure), and BOTH callers **fall back** to the original `Process.Start` path, so
  launching the game can never fail because of this hardening; (2) `LaunchAndWatch`
  still needs the `Exited` callback + a `Process` handle (for the cancel/leave
  `Kill(entireProcessTree:true)`), so after the re-parented spawn it opens the new
  pid via `Process.GetProcessById(pid)` + `EnableRaisingEvents` — `Process.Exited`
  fires for any process you hold a handle to, not only children. The game keeps the
  launcher's token/env/desktop (only the tree parent is explorer), so elevation and
  the window show unchanged. Pinned by
  `WarsOfLibertyLauncher.Tests/DetachedProcessLauncherTests` (interop launches
  without throwing; returns a valid pid or the `-1` fallback).

- **A compat layer Windows pins on `age3y.exe` is what forces the UAC prompt on the stock
  game — the launcher DETECTS it (read-only) and offers to remove it on an explicit click,
  and never writes AppCompatFlags on its own.** This bullet supersedes an earlier one that
  said the launcher must never touch compat settings at all; **two of its factual claims were
  measured and found FALSE** (see below), so re-read this before "restoring" the old rule.
  **The chain, verified end to end on a reporting machine:** the manifest went
  `requireAdministrator` → `asInvoker` (`aa13bdd`, for the Run-key auto-start — see that
  bullet), so the launcher stopped running elevated and the game stopped INHERITING elevation;
  the stock profile launches the RAW `bin\age3y.exe`; Windows' Program Compatibility Assistant
  then pinned **`~ WINXPSP3`** on that exe under `HKCU\…\AppCompatFlags\Layers` on its own; that
  layer makes `CreateProcessW` fail with **740 `ERROR_ELEVATION_REQUIRED`**, so
  `DetachedProcessLauncher.StartReparented` returns `-1` and `GameLauncher` falls back to
  `UseShellExecute=true` — the only path that can elevate — which is what raises the UAC prompt.
  **The `~` prefix is PCA's signature**: it marks a layer Windows applied itself
  (`age3.exe`/`age3x.exe` on the same machine carry `WINXPSP3 RUNASADMIN` **without** it —
  those are the user's own, set years earlier). The launcher still has **ZERO code that WRITES
  AppCompatFlags unprompted**.
  **Two corrections to what this file used to assert.** (1) *"Clearing the layer doesn't help —
  the elevation is intrinsic"*: **false.** Removing the layer removes the UAC prompt, and the
  log flips from `Detached launch unavailable; falling back to Process.Start` to
  `Game launched detached (pid …)` — so the layer was ALSO silently defeating the explorer.exe
  re-parenting that keeps the game alive when the launcher is force-closed. That second cost is
  the reason this is worth fixing rather than tolerating. (2) *"the UAC dialog says 'Age of
  Empires III: The War Chiefs' because that's age3y.exe's embedded product-name"*: **false** —
  that string does not exist inside the binary (its `FileDescription` is "Age of Empires III
  Expansion 2"; "The WarChiefs" belongs to `age3x.exe`). The name comes from Windows' own shim
  database, which also fires a harmless built-in fix ("Age of Empires 3 Expansion 2",
  `{984d57c7-…}`) on EVERY launch including ones that need no elevation. Still cosmetic — it
  does launch Asian Dynasties.
  **What the launcher does now.** `Services/AppCompatLayerService.cs` reads the layer
  (`Probe`, pure parser `Parse` pinned by `AppCompatLayerTests`) and can delete it (`Remove`).
  `GameLauncher.Launch` returns a `GameLaunchResult` whose `NeededElevation` reflects the 740,
  and `MainWindow.MaybeOfferCompatLayerFix` opens `CompatibilityLayerDialog` explaining that
  **Windows** did this, with "Remove it" / "Open file properties" and a don't-ask-again flag
  (`LauncherConfig.CompatLayerNoticeAcknowledged`). **The old rule's spirit is what constrains
  it, and these guards are load-bearing:** nothing happens without an explicit click; only
  **HKCU** is written (never HKLM — needs admin and isn't this user's to undo); only the one exe
  that was launched; the removed value is logged verbatim so it can be restored by hand; and a
  layer WITHOUT the `~` marker (the user set it deliberately) or in HKLM hides the Remove button
  entirely. **The offer is deferred to `OnGameExited`**, never shown at launch — a modal over a
  game that is opening steals focus and can knock AoE3 out of fullscreen (same reasoning as the
  toast rule). On the CANCEL path it shows immediately, since nothing is running.
  **Trigger, unproven and now unmitigated:** what makes PCA pin the layer is not established —
  the event log only reaches back to the day it happened, so there is no "before" to compare
  against. Repeatedly `TerminateProcess`-ing a legacy game is a known PCA trigger, and a
  graceful-close attempt was built for exactly that; it was then **measured and removed**
  (AoE3 never honours WM_CLOSE, so it waited 5 s and killed the process anyway — see the
  `GameProcessCloser` bullet). So the launcher still terminates the game abruptly when the user
  presses Stop, and there is no mitigation in place — the detect-and-offer flow above is the
  whole answer, which is fine precisely because it is deterministic rather than a theory.
  **Don't re-add a SILENT compat write, and don't widen this past the one exe / HKCU /
  explicit-click shape.**
  **The genuine MP bug that WAS fixed:** the MP `LaunchAndWatch` fallback launched via
  `UseShellExecute=false` (needed for `Process.Exited`), which CANNOT elevate — so for an
  elevation-required exe `process.Start()` threw `Win32Exception` `ERROR_ELEVATION_REQUIRED`
  (740), the MainWindow launch hook swallowed it, and **the game silently never opened from
  multiplayer** (the dashboard `Launch` fallback already used `UseShellExecute=true`, so it at
  least prompted UAC and launched — the MP path was strictly worse). Now the fallback wraps
  `process.Start()` and, on a 740, RETRIES with `UseShellExecute=true` so the game launches
  (with the UAC Windows imposes). It only engages when BOTH the reparent AND the watched launch
  fail on elevation, so normal `asInvoker` mods (WoL/IM/SoI) keep the reparented watched launch
  untouched.
  **CORRECTION — this bullet used to call the lost exit watcher an acceptable trade ("the game
  starting matters more, and the caller gets a best-effort `Process`, enough for the last-played
  stamp"). That badly understated it.** `Process.Exited` was the ONLY trigger for
  `OnGameExitedAsync`, and the multiplayer path had no polling backstop — so losing it did not
  cost the tree-kill, it switched off **the entire post-match pipeline**, silently: no recording
  read, no match reported, no `game_ended` sent (the room and its Discord embed stuck "In game"),
  and `_matchContext` leaking into the next match. A real player's bundle showed **three launches
  and not one game-exit handler run**; had he hosted, none of his matches would have been
  reported at all. And it fed itself, because the offer to remove the compat layer causing the
  elevation hung off the DASHBOARD's exit handling, so a multiplayer-only player could never
  reach it. **What is actually lost now is only `Kill(entireProcessTree)`** —
  `Services/GameExitWatcher.cs` reports the exit by polling when the event cannot fire, and the
  compat offer reaches multiplayer via `MainWindow.OfferPendingCompatLayerFix`. See the
  exit-detection bullet in `.claude/rules/multiplayer.md`. `LaunchAndWatch` also returns a
  `WatchedLaunch` rather than a bare `Process?`, because a non-null process with no watcher on it
  is exactly what made this invisible for so long.

- **Declining the UAC prompt is a DECISION, not a failure — and `StartReparented` must log
  WHY it failed.** Two small gaps that together made the compat-layer bug above cost an hour
  instead of a glance. (1) `GameLauncher.Launch`'s fallback `Process.Start` sat outside any
  `try`, so clicking "No" on the UAC prompt threw `Win32Exception` 1223 (`ERROR_CANCELLED`)
  straight into `ExecutePlay`'s generic `catch`, which showed the framework's raw message in a
  red error dialog — telling the user something broke immediately after they chose that it
  shouldn't happen. It now raises `GameLaunchCancelledException` (same shape as
  `NsisExtractionException.DeclinedByUser`), caught BEFORE the generic handler: status line and
  log only, plus the compat-layer offer. The MP `LaunchAndWatch` elevated retry does the same.
  (2) `DetachedProcessLauncher` declares `SetLastError=true` on every P/Invoke and **never read
  `Marshal.GetLastWin32Error()`**, so "no explorer in this session", "OpenProcess denied" and
  "this exe demands elevation" all collapsed into one anonymous `-1` and a single
  `Detached launch unavailable` line. The `out int lastError` overload now names the failing
  step and its code, and calls out 740 explicitly. **Don't drop either** — the 740 is what tells
  `GameLauncher` that elevation (not some interop hiccup) cost the re-parenting, and it is the
  signal the compat-layer offer keys off. Note the first `InitializeProcThreadAttributeList`
  call is EXPECTED to fail (that's how it reports the buffer size); its error is deliberately
  not inspected.

- **Stopping the game KILLS it outright — `Services/GameProcessCloser.Stop`. Asking politely
  first was tried, measured, and removed; don't reintroduce it.** The class exists only to give
  the five kill sites one shared "kill, confirm with a short `WaitForExit`, log the pid"
  instead of the same try/catch copied five times: `MainWindow.StopButton_Click` +
  `EnsureGameNotRunning` (synchronous, as they always were — after a `Kill` the wait returns in
  milliseconds), and the three multiplayer ones (`MultiplayerTab` leave-room / `game_cancelled`
  / `EndMatchAsync`), which pass `killEntireTree: true` and run on `Task.Run` so a WS/UI
  callback can't block on the wait.
  **What was tried:** `CloseMainWindow()` → wait 5 s → `Kill()` only if refused, to avoid
  `TerminateProcess` (half-written saves, and the suspected PCA trigger behind the compat
  layer). **The log killed it:** across six stops, `"closed gracefully"` appeared **zero**
  times — four `"ignored the close request after 5000 ms"`, two `"has no main window to ask"`.
  AoE3 answers WM_CLOSE with its own in-game confirmation dialog, invisible while the launcher
  has focus, so the wait always expired. That made it strictly worse than doing nothing: five
  seconds of frozen UI (the Stop button calls this synchronously) **and** the same abrupt kill
  at the end, so the PCA mitigation never applied once. Every mod runs the same 2007 engine, so
  no profile will behave differently.

- **A translation pack is UNTRUSTED input — it may only replace the mod's own covered files,
  and its id is never handed to the file system unchecked. `Services/TranslationPathPolicy.cs`
  is the single rule; don't add a second one.** A pack can come from a repository the player
  added by hand, and its `translation.json` chose both what `Apply` overwrote (each
  `files[].path`, copied to `Path.Combine(install, path)` as given — so `..` or a rooted path
  wrote anywhere on the disk) and the folder `InstallPackFromZipAsync` DELETED recursively
  (`translations\<manifest.Id>`, with an id nobody had looked at, so `..\..` reached a
  `Directory.Delete(recursive)` outside the install). Five rules now, all load-bearing:
  (1) **an allow-list, not a filter** — `TryResolveCoveredTarget` maps a pack path onto one of
  the profile's `Translations.CoveredFiles` (case-insensitive, as Windows is) and the
  destination is built from the COVERED spelling, never the pack's; structural checks run first
  (`..`/`.` segments, rooted paths in every spelling, any `:`, a trailing dot or space, device
  names), because a path that can mean two things on Windows must be refused rather than
  compared. A final `IsUnderRoot` check follows the `Path.Combine`. Everything refused is logged
  BY NAME. (2) **`IsSafePackId`** — `^[A-Za-z0-9][A-Za-z0-9._-]{0,63}\z` (note `\z`: a `$` also
  matches before a trailing newline), no trailing dot, no device name. Starting with a letter or
  digit is what keeps out `_originals` and the installer's `.incoming-*` / `.old-*` scratch
  folders, and `GetPackFolder` THROWS on anything else as the backstop. (3) **extraction is
  allow-listed and capped** — only `translation.json` (exactly one, ≤ 256 KiB) plus the ROOT
  entries named after approved files; the bytes are counted while copying (the zip's declared
  size is whatever its author wrote): 64 MiB per file, 128 MiB in total, 64 MiB for the zip
  itself (`TranslationService.Max*`). The result is built in `translations\.incoming-<guid>\` and
  swapped in only when complete (old folder → `.old-<guid>` → deleted; moved back if the swap
  fails), so a refused pack leaves the previous one exactly as it was. The caller passes the id
  the player CHOSE (`expectedId`) and a zip naming another is refused. (The apply dialog now
  splits this into stage → apply → promote with more checks — see the integrity bullet below;
  `InstallPackFromZip` is stage + promote.) (4) **`ListInstalled`
  counts a folder only when its NAME is the manifest's id** and skips dot-folders — `Apply`
  reads `translations\<id>\`, so a folder `foo\` whose manifest says `bar` would apply one pack's
  files under the other's name. (5) **`TranslationService.ForProfile`** is what every install /
  apply / reconcile site uses: a profile with NO Translations block accepts no pack at all
  (with the plain constructor its covered list falls back to WoL's, so a pack sitting on disk
  could overwrite the stock game's string table — the Language tab lists local packs for every
  mod). An empty `CoveredFiles` still means the WoL default. The launcher's OWN snapshot and
  revert are trusted data and stay ungated — and deliberately so: a mod without a block that
  already has a `_originals` snapshot must keep it fresh, because `ModHashService` reads through
  it. **Downloads** (`TranslationRegistryService.DownloadPackAsync`): https only through
  `SafeUrl`, capped as they arrive (`CopyCappedAsync`), and the file must start with `PK\x03\x04`
  — a share link that answers with a web page is reported as exactly that instead of as a
  corrupt zip later. `ExportPackageAsync` and the packager dialog validate the id and version
  with the same policy, so the packager can never build a pack the launcher refuses (and a `..`
  can't escape its output folder). Pinned by `TranslationPathPolicyTests`,
  `TranslationApplyPolicyTests` and `TranslationPackInstallTests`, where nearly every case is a
  refusal and every refusal also checks that nothing outside the install — and no previous pack
  — was touched. All six packs published today (three folders in `Gorgorito12/translations`,
  three releases in `papillo12/translations`) are flat zips whose files match their manifests,
  so none of this refuses a real pack.

- **Community translations are PROFILE-scoped, and the index is re-fetched on
  mod switch.** Two coupled rules: (1) `UpdateService.EffectiveTranslationsRepo()`
  returns the repo from the active `ModProfile.Translations` block, or `""` when
  the profile has none (the stock `aoe3-tad` game, any mod without a Translations
  block). It must NOT blanket-fall-back to the global, WoL-centric
  `config.TranslationsRepo` for those — doing so made every mod inherit WoL's
  `papillo12/translations` packs, so the stock game offered WoL's Spanish pack
  and applying it would overwrite the base game's `data\stringtabley.xml` /
  `unithelpstringsy.xml` with WoL strings. The global field stays as an override
  only for a profile that already participates. (2) `_cachedTranslationIndex` is
  a single launcher-wide field, reset to null on every mod switch in
  `LoadModProfile`; the switch path must therefore **re-fetch it**
  (`RefreshTranslationIndexAsync`, gated on `CheckUpdatesOnStartup` like the boot
  pre-fetch) before `PopulateGameLanguageMenu`, or the gear-menu / Mod Properties
  language list comes up empty and previously-visible community translations
  vanish until the user hits Refresh. The fetch itself was never the problem
  (`launcher-debug.log` shows "Translation releases scanned: N valid entries") —
  the index was just being discarded without re-fetching.

- **Translations come from SOURCES, and there is ONE CARD PER TRANSLATOR — never a union of
  several translators under one language id (`Services/TranslationSources.cs`,
  `TranslationRegistryService.FetchAsync(TranslationSources, modId)`).** A source is a
  `TranslationSourceRef`: a GitHub repository's `translations/<id>/<version>/` folders (`gh:`,
  read with ONE recursive Git Trees API call), a repository's legacy releases (`ghr:`), or a
  `translations-index.json` at any https address (`url:` — Drive, Dropbox, a gist, a website; see
  the index bullet). `UpdateService.EffectiveTranslationSources()` lists them in fetch order: the
  profile's own `Translations.FolderRepo` (official), its releases repo (official only when it
  IS the profile's own `Repo` — **official is decided by identity, never by position in a
  list**), then `config.ExtraTranslationsFolderRepos`, then `config.ExtraTranslationIndexUrls`,
  de-duplicated by `Key`. It is EMPTY for a profile with no Translations block or with
  `CommunityTranslationsDisabled` — the participation gate, so an added source can never inject
  packs into a mod that takes none. Each source is fetched in its own try/catch
  (`FetchSourceAsync` → `SourceFetchResult` with `Reachable` / `ErrorKey`), so one dead source
  never blanks the list. **Fixed layout** `translations/<id>/<version>/translation.json` + its
  zip; a flat `translations/<id>/translation.json` is still read as one version (back-compat);
  a `translation.json` at any other depth is skipped and LOGGED with the expected shape, and a
  folder whose name isn't the manifest's id is logged too (the template's CI enforces the layout
  on the publishing side). **Grouping is `TranslationSourceGrouping.BuildForMod` (pure):** the
  target-mod filter runs per VERSION, before grouping — an empty `targetMod` (packs made before
  the field) is accepted only from the OFFICIAL source, an added source must name the mod — then
  one `TranslationIndexEntry` per (source, id), keyed everywhere by `CardKey` (`SourceKey|Id`),
  with `Versions[]` newest-first (`TranslationCompat.OrderVersions`: `date` desc then version,
  capped at 10) and the top-level fields describing the newest. The old cross-repo union
  (`MergeFolderEntries`, which put another translator's versions inside the official card under
  the default repo's name and metadata) is GONE — don't bring it back. The only fold left is the
  official pair: an official RELEASE whose id the official FOLDER also has is hidden (folder
  wins); another translator's releases never fold. A card with 2+ versions gets a version picker
  (`BuildVersionedLanguageCard`), each labelled `"<version> · for <mod versions>"`
  (`LangCardVerForMod`, `ModPropertiesDialog.VersionLabel`); applying a non-newest one clones the
  entry with that version's URL / hash / sha256 / source (`ApplyChosenVersion`). The gear menu
  stays single-entry. **Keys are `TranslationCompat.KeyOf` / `KeyOfVersion`** (same format, so a
  version and the entry it heads never bell twice): release tag → `id@contentHash` →
  `id@sha256:<16>` (an index item with no content hash; the prefix can't collide with a 16-hex
  hash) → `id@version`. The content-hash recipe — files sorted by path, `path\ntranslatedHash`
  joined with `\n`, SHA-256, first 16 hex — MUST stay byte-identical to the notifier's
  `computeContentHash` (pinned: cross-implementation value `67426f0ebcfec85f`), and
  `TranslationCompat.EffectiveContentHash(manifest)` (declared, else computed) is the ONE
  expression both the advertised hash and the recorded hash come from. Don't reintroduce an
  inline `KeyOf` in `MainWindow`. `EffectiveTranslationsFolderRepos()` /
  `EffectiveTranslationsRepo()` remain for the packager and the logs; the deprecated
  `config.TranslationsFolderRepo` is migrated on load (`MigrateTranslationsFolderRepo`). Pinned
  by `TranslationSourceGroupingTests`, `MultiTranslationRepoTests`, `TranslationCompatTests` and
  `TranslationCardRulesTests`.

- **A player follows another translator from the mod's Language tab, and that translator's NEW
  versions then appear there on their own.** The "Translation sources" block at the bottom of
  `LanguagePanel` (`TxSourcesSection`) lists every source — the mod's own with an "official"
  badge and no Remove — with Copy link, plus one box that takes `owner/repo`, a GitHub URL or any
  https link. `MainWindow.AddTranslationSourceAsync`: (1) `TranslationSourceRef.TryParse` — **the
  ONE door every source comes through** (this box, Settings, the add-source link); each refusal
  names its reason (`TxSrcErr*`: a Mega link, a Drive folder, plain http…), because "invalid"
  tells nobody what to ask the translator for; (2) disabled / already added (by `Key`, the mod's
  own repo included) / cap (`MaxExtraTranslationSources` = 20 per kind); (3) **the source is
  fetched ALONE first** — unreachable means not added, with its error; reachable with nothing
  for this mod is added, with "they will show up when it publishes them"; (4) saved to
  `ExtraTranslationsFolderRepos` or `ExtraTranslationIndexUrls`, then
  `_launcherSettingsDialog?.ReloadTranslationSources()` — Settings applies sources instantly
  through its fingerprint, and its stale working copy would otherwise drop the add on the next
  change; (5) refresh. Removing forgets the source and deletes nothing. Sources are
  LAUNCHER-WIDE (each pack's `targetMod` decides which mod shows it); Settings → Translation
  sources shows the same list with the same validation. **"Keeps appearing"**: the index is
  re-fetched at startup, on a mod switch, every 6th `_catalogPollTimer` tick (~30 min, gated by
  `CheckUpdatesOnStartup` — the launcher can sit in the tray for days), and when the Language tab
  opens on a cache older than `TranslationIndexMaxAge` (10 min, `refreshTranslationsIfStale`).
  **What the cards mark "in use"**: `PickActiveCard` — the card from the SOURCE it was applied
  from, else the card listing its CONTENT HASH, else (a config that recorded neither) the
  official card; null when the applied pack is in no card, and then an installed pack whose hash
  no card lists gets a LOCAL card (`SourceKey = "local"`), so it can be seen and re-applied.
  Inside a card `IsActiveVersion` matches by hash whenever both sides have one and by version
  text only when no hash is recorded — two different packs both said "1.1". A single-version
  active card whose newest hash differs from the installed one reads "Update"
  (`LangCardUpdate`) instead of a dead "In use". Order: `OrderCardsForDisplay` (active,
  compatible, official, fetch order, name). **State**: `ModState.ActiveTranslationContentHash` +
  `ActiveTranslationSource`, mirrored on `ModInstall` and carried by `SnapshotActive` /
  `AdoptInstall` / `ClearInstallState`; always written through `SetActiveTranslation(id, version,
  hash, source)` / `ClearActiveTranslation()`, never field by field. Pinned by
  `TranslationSourceRefTests`, `TranslationSourceConfigTests` and `TranslationLanguageTabTests`.

- **An index source is one `translations-index.json` at any https address, and share links are
  converted — or refused with a reason — by `Services/ShareLinkResolver.cs`.** Format (parsed by
  `TranslationIndexSource.Parse`, pure): `{ "name"?, "translations": [ { id, name, author?,
  language?, targetMod, version, compatibleWith, zip, sha256, size?, contentHash?, date?,
  description? } ] }`. **`sha256` (64 hex) and `targetMod` are REQUIRED** — anything at an
  arbitrary address can change under the player. A malformed item is DROPPED and logged rather
  than failing the index (one typo mustn't hide a translator's other work); ≤ 200 items, 1 MiB,
  20 s; JSON comments and trailing commas are forgiven; every string from the file loses control
  and bidi-override characters before it can label anything. A relative `zip` resolves against
  the index's address — except on a share host (Drive, Dropbox, gist), where one file's address
  says nothing about another's and the item is dropped. The resolver: Drive `/file/d/<id>`,
  `open?id=`, `uc?id=` → `drive.usercontent.google.com/download?id=…&export=download&confirm=t`
  (keeping `resourcekey`); Drive's large-file "can't scan" page is followed ONCE through
  `TryParseDriveConfirmForm`, and only when its form posts to that host over https; Dropbox `/s/`
  and `/scl/fi/` get `dl=1` (keeping `rlkey`); a GitHub `blob` link becomes raw; a gist page
  becomes `/raw`, and **a raw gist link pinned to one revision is UNPINNED** — pinned, it would
  never show the next version. Refused, each with its own key: Mega, MediaFire, OneDrive /
  SharePoint, Google Docs, Drive and Dropbox folders, http, credentials in the URL, any other
  scheme. A body that starts with `<` is a viewer page (`TxSrcErrHtml`), never parsed or
  unzipped. An index's `Key` is its normalized RESOLVED address, so two share links to one Drive
  file are one source. Pinned by `ShareLinkResolverTests` and `TranslationIndexSourceTests`.

- **A download is verified against what the LISTING promised, staged, applied, and only then
  promoted — so `translations\<id>\` always holds the LAST SUCCESSFULLY APPLIED pack.**
  `DownloadPackAsync(url, dest, expectedSha256)` goes through the resolver (with the Drive retry),
  https only, capped, and streams a SHA-256 that must match BEFORE anything is staged
  (`DlgLangShaMismatch`); an index version without one is refused before downloading
  (`DlgLangNoSha256`). `StagePackFromZipAsync(zip, PackExpectation(Id, ModId,
  AdvertisedContentHash, RequireTargetMod))` extracts into `.incoming-<guid>` and refuses: another
  id than the one chosen; a `targetMod` naming another mod (an empty one only from the mod's own
  source); any extracted file whose MD5 isn't its `translatedHash` (none recorded is a refusal
  too — that hash is what ties the bytes to the listing); a content hash that is neither the
  advertised computed one nor the declared one. A different version TEXT is tolerated — real
  packs carry one in their folder and another inside the zip. `TranslationApplyDialog` then runs
  `ApplyStaged` → `PromoteStaged` (only after the apply succeeded) and `DiscardStaged` on Closed;
  whether to download at all is decided by content hash (`IsSamePack`), never version text.
  Several translators' packs of one id share that folder, which is why the stale check below
  can compare against it. **Snapshot guard**: when `_originals` is built just before an apply, a
  live file byte-identical to the incoming pack file is NOT snapshotted — it would store the
  translation as "English" and "English" would then restore it. Pinned by
  `TranslationStagingTests` and `TranslationPackInstallTests`.

- **The bell rings per VERSION (`Services/TranslationNotificationPlanner.cs`), with two traps
  pinned.** `KeysOf` keys every version of every card, not each card's newest, so a version from
  a translator the player follows rings even when it isn't the newest of that language.
  **Trap 1, the flood:** until `ModState.TranslationVersionBaselineSeeded` is set, keys are
  recorded SILENTLY. **Trap 2, the partial look:** only a COMPLETE look (every source reachable)
  sets that flag. The background sweep fetches only the sources the player ADDED
  (`NotifyFromAddedSourcesAsync`; the central feed covers the official packs), so it may seed
  keys but must never declare the baseline done, or the mod's own older versions would ring the
  first time it is opened. Same `id@contentHash` format as the feed, so nothing bells twice; the
  key set is capped at 1000 (`NotificationCenter.TrimTranslationKeys`); the text names the
  translator (`NotifNewTranslationVersionBody`). Pinned by `TranslationNotificationPlannerTests`.

- **A stale "in use" is checked against the DISK and CLEARED, never re-applied
  (`TranslationService.AssessApplied`).** From a real player's bundle: the config said
  `ES-LA v1.0`, the live table was English, there was no `_originals`, the card read "In use"
  and couldn't be clicked, and "English" failed with "cannot revert". `AssessApplied(id)`
  compares the live bytes with `translations\<id>\` for approved files only: all equal →
  Applied, none → NotApplied, some → Mixed, a locked file → Unknown; with no pack to compare, no
  snapshot either → NotApplied, live == snapshot → NotApplied, otherwise Unknown.
  `UpdateService.CheckAsync` calls `ReconcileStaleActiveTranslationAsync` after the broad scan —
  only for a valid install, a profile with a Translations block, and when the copy being checked
  IS the one the note belongs to (`state.InstallPath`); it assesses off the UI thread and clears
  back on the caller's thread only if the id / hash / source didn't change meanwhile; Mixed and
  Unknown change nothing; Applied backfills a missing hash. `StaleTranslationCleared` makes
  `MainWindow` rebuild the Language tab. "English" is `RevertOrConfirmEnglish` → Reverted /
  **AlreadyEnglish** (no snapshot, but the disk proves the pack isn't applied: success, not an
  error the player can't act on) / Failed, through `ForProfile` so the mod's `CoveredFiles` are
  used. The pack-gone branches of `ReapplyActiveTranslationAfterRepair` and
  `ReconcileAfterUpdate` assess the same way, and the diagnostic bundle records the verdict, hash
  and source. Pinned by `TranslationAppliedAssessmentTests`.

- **`wol-launcher://add-source?url=…` (or `?repo=…`) follows a translator in one click, and it
  is UNTRUSTED like the join link.** `DeepLinkService.TryParseAddSource`: exactly one `url` or
  `repo` parameter, `url` must be a link and `repo` must not, no control characters (encoded
  ones included), ≤ 4096 characters, then `TranslationSourceRef.TryParse`.
  `MainWindow.HandleAddSourceDeepLinkAsync` shows the full `AbsoluteUri`, the IDN (punycode) host
  and an "unofficial" warning in a `ThemedConfirmDialog` whose DEFAULT is Cancel
  (`defaultIsCancel`), then runs the same `AddTranslationSourceAsync` and opens the Language tab.
  A second instance forwards it over the single-instance pipe as `src <canonical link>` (a
  bounded 4 KiB line read, re-validated by the primary, and never a valid lobby id); a cold start
  parks it in `App.PendingAddSource` until ContextIdle; `StartupUpdateGate.BuildRelaunchArguments`
  rebuilds it from the VALIDATED source (a join link wins). Registered by the same
  `EnableJoinLinks` toggle, relabelled "wol-launcher:// links". Discord doesn't linkify custom
  schemes — an https bounce route in the lobby backend is a follow-up. Pinned by
  `DeepLinkAddSourceTests`.

- **The packager publishes so followers get the new version (`TranslationPackagerDialog`,
  `Services/TranslationIndexWriter.cs`).** The version defaults to the next free
  `<mod version>-r<N>` (`NextRevision`) — a version names the mod version it is for, and two packs
  never share a label again; `LooksLikeModVersion` doesn't warn on that shape. The output is
  `translations/<id>/<version>/`, and a version that already exists locally or in the mod's
  official repo is warned about (`ListManifestPathsAsync`, paths only; a network failure doesn't
  block). "Add to my index…" merges the pack into a chosen `translations-index.json`
  (`TranslationIndexWriter.Merge`: the same id + version is replaced, every other item and
  unknown field kept, accents written as-is, and a file it can't parse is REFUSED, never
  "repaired") with sha256, content hash, size and date; the zip link is the https link the
  translator pasted (checked by the resolver) or a relative path. A test holds the writer to
  what `TranslationIndexSource.Parse` accepts. The instructions say the important part: replace
  the SAME index file (Drive "Manage versions", Dropbox overwrite, gist edit) so the link
  players added keeps working. Pinned by `TranslationIndexWriterTests`.

- **"In use ✓" on a translation is checked against the DISK, and a compiled `.XMB` twin is
  the likeliest reason the game ignores one — `TranslationService.CheckLive` /
  `FindShadowingCompiled`.** Reported as "Spanish is on and it doesn't work" with the card
  saying "In use ✓": that mark came from `ActiveTranslationId` alone, a note the launcher wrote
  when the copy succeeded. AoE3 reads `data\<file>.xml.XMB` BEFORE the loose `.xml` (the rule
  behind `CloneFilesRemovedByPatches` / `RemoveSupersededCompiledXml`), and a translation only
  ever writes the `.xml` — so on an install made before those rules the copy succeeds and the
  game goes on reading the player's own AoE3 text. `CheckLive` answers `Shadowed` (a twin exists
  — checked FIRST, since the file can match and still not be read), `NotOnDisk` (the live MD5 is
  not the pack's `translatedHash`: an update or repair put English back), `Live` or `Unknown`
  (no hashes to compare, never a guess). The LANGUAGE section raises an amber notice
  (`LanguageLiveWarning`) off the UI thread and offers **Repair only when
  `LeftoverCleanup.Select` would really remove every twin** — a mod that SHIPS a compiled copy
  of a translated file cannot be fixed from there, and offering Repair would send the player
  round a loop. `Apply` itself reports the twins (`ApplyResult.ShadowingFiles`), so the status
  line after applying says so instead of "applied". Read-only: removal stays `LeftoverCleanup`'s.
  Pinned by `TranslationLiveCheckTests`.

- **A version-mismatched translation WARNS, it does NOT block — don't re-disable
  it.** A pack whose `compatibleWith` list doesn't include the installed mod
  version (`TranslationCompat.IsVersionBlocked`, `Models/TranslationPack.cs`) is
  surfaced as a *caution the user can override*, not a dead entry: the gear
  language menu item (`MainWindow.BuildLanguageMenuItem`) stays **enabled** in
  **amber + ⚠** (not disabled/grey), and the Mod Properties language card
  (`ModPropertiesDialog.BuildLanguageCard`) stays **clickable** showing
  **"Use anyway"** (`LangCardUseAnyway`) with a warning hint. Both route to
  `ApplyTranslationAsync` → `TranslationApplyDialog`, which is the real gate: it
  shows the ⚠ badge + the pack's declared compatible versions and **soft-blocks**
  (first click warns + flips the button to "Apply anyway"/`DlgLangApplyBtnForce`,
  second click proceeds), then does the deep MD5 hash recheck. Two HARD blocks
  stay: a pack for a **different mod** (`TargetModMatches`, would overwrite another
  mod's files) and the post-update auto-revert-to-English (`ReconcileAfterUpdate`).
  Don't reintroduce `IsEnabled = !incompatible` on the menu item or
  `clickable = !blocked` on the card — incompatibility is a warning, the apply
  dialog owns the confirmation. **Ordering of the language list**: the gear menu
  (`PopulateGameLanguageMenu`) uses `TranslationCompat.OrderForDisplay` (active pack →
  compatible-with-installed-version → newest → name, "newest" being the id's position in the
  fetched index); the Mod Properties Language tab (`LoadLanguage`), where one id can be several
  cards, uses `OrderCardsForDisplay` (active CARD → compatible → official → fetch order → name).
  Don't revert either to a plain `OrderBy(e => e.Name)`. Pinned by `TranslationCompatTests` and
  `TranslationCardRulesTests`.

- **The multiplayer fingerprint PROBE FILES are per-profile — a mod that ships its own
  `data\` files instead of the base `y` ones must declare them, or its lobby version gate
  is INERT.** `ModHashService.DefaultProbeFiles` is the three `y` files, but a mod like
  **Napoleonic Era** (`age3n.exe`) ships `data\proton.xml` + `data\techtreen.xml` (the `n`
  suffix) and does NOT overwrite the `y` files — those come from the AoE3 clone, so they're
  byte-identical for every NE player regardless of version. Fingerprinting the defaults there
  would make every NE install hash the same → two different versions could share a match and
  desync, undetected. `ModProfile.MultiplayerProbeFiles` (catalog `install.multiplayerProbeFiles`,
  a **tier-3 critical** field — it decides who can play with whom) declares the real files, and
  **the resolution lives INSIDE `ModHashService.ProbeFilesFor` / the 2-arg `FingerprintAsync`
  overload, NOT in the caller**, so every call site is correct at once (the one in `MainWindow`
  today and any added later). Empty list = the defaults, so WoL / IM / the stock game are
  byte-for-byte unchanged. Pinned by the per-profile cases in `ModHashServiceTests`. **Modelling
  gotcha for `IsolatedFolder` mods (learned the hard way with NE):** the AoE3 engine loads its
  `.bar` data from the **launch WORKING DIRECTORY**, not the registry `setuppath` — proven by
  WoL launching fine with `setuppath` pointing at an unrelated mod folder. So the launcher's
  existing "launch with `WorkingDirectory = mod folder`" is all these mods need; do NOT add a
  registry-`setuppath` redirect. NE's own probe file `age3n.exe` is exclusive to the mod (not in
  base AoE3), so its profile needs **no `marker`** (unlike WoL, whose probe `stringtabley.xml`
  ships in vanilla).

- **The multiplayer fingerprint is LOCALIZATION-INVARIANT — applying a translation
  must NOT lock a player out of English lobbies.** `ModHashService` gates the lobby
  join on the SHA-256 of three files (`data\protoy.xml`, `techtreey.xml`,
  `stringtabley.xml`). But `stringtabley.xml` is exactly what a community translation
  overwrites, so hashing the LIVE file made a Spanish install and an English one on
  the same build produce different `CombinedHash`es → the lobby wrongly rejected the
  join ("apliqué español y no puedo jugar con peers en inglés"). String tables don't
  affect the simulation, so that's a FALSE mismatch. The fix: `FingerprintAsync`
  hashes the canonical English snapshot (`translations\_originals\`) for covered files
  via `TranslationService.ResolveHashableFile`, **exactly like
  `UpdateService.DetectCurrentVersionAsync` already does** for version detection. It's
  read-side only (the live files stay translated, so the player keeps their language
  IN multiplayer): no-op for English (snapshot == live); `protoy`/`techtreey` have no
  snapshot so they keep hashing the live file (a real OOS still mismatches); falls back
  to the live file when no snapshot exists; host and joiner compute it identically →
  symmetric. Pinned by `WarsOfLibertyLauncher.Tests/ModHashServiceTests`. **It runs on the
  thread pool**: create, join and the mod selection all wait on it from the UI thread, and the
  probe, each file open and the antivirus scan of that open ran there before the first await —
  so `MainWindow`'s fingerprint callback starts it with `Task.Run` and every await inside
  carries `ConfigureAwait(false)` (an async file read can complete synchronously, which is why
  the `ConfigureAwait` alone is not enough). Pinned by `FingerprintingNeverRunsOnTheCallersThread`.
  **CAVEAT (not
  yet smoke-tested):** this fixes the LAUNCHER's lobby gate. AoE3 community evidence
  (CRC/version-mismatch and OOS are blamed on `proto`/`techtree`, and vanilla AoE3's
  cross-language MP works) indicates `age3y.exe`'s own LAN version match is centered on
  the simulation files, NOT the string tables — so the engine almost certainly does NOT
  independently block a translated player. Confirm with a Windows LAN smoke test (host
  EN + joiner ES on the same WoL build); the exact coverage of AoE3's CRC isn't publicly
  documented. If the engine DID gate on `stringtabley`, the fallback would be to swap the
  English file in only for the MP launch (which would sacrifice the in-game language).

- **The translator-facing packager lives in Settings → Packager tab, NOT the
  Game-language gear submenu, and it's globalised across mods.** The packaging
  dialog (`TranslationPackagerDialog`) used to be a `MenuItem` ("📦 Empaquetar
  mi traducción…") in the ActionPanel's `MenuGameLanguage` gear submenu and was
  hard-coded to the launcher's *active* mod — so packaging a Spanish pack for
  Improvement Mod while WoL was active forced a mod-switch first. The entry
  point moved to the **LauncherSettings → PACKAGER / EMPAQUETADOR** tab
  (`DlgLauncherSettingsSectionTranslations` — kept that key name for git-blame
  continuity even though the label is no longer "TRADUCCIONES"). It was renamed
  from "TRADUCCIONES" because users read that as a launcher-language switch; the
  tab only builds translation `.zip`s. It's a thin sidebar tab
  (icon `\xF2B7`) holding a header + description + "📦 Abrir empaquetador de
  traducciones" button that opens the dialog modally. The dialog's first form
  field is now a **"Mod a traducir" combo** populated from `ModRegistry.All`
  minus `IsStockGame` (translating the base game isn't in scope). Switching
  the combo: (a) re-instantiates `_translationService = new
  TranslationService(state.InstallPath)` for that mod (`_translationService` is
  a field, not a constructor arg), so `HasOriginalsSnapshot` / `OriginalsFolder`
  point at the picked mod's `<install>\translations\_originals\`; (b) refreshes
  the "current version" compatibility checkbox label from
  `config.GetState(profile.Id).LastKnownVersion` (or "?" when unknown, in which
  case the checkbox auto-disables); (c) updates the default output filename
  prefix from `wol-…` to `<modid>-…` (so a multi-mod translator's desktop
  doesn't get `wol-es.zip` clobbered by a later Improvement Mod export). The
  auto-suggest is opt-out: once the user types into `OutputBox` themselves the
  `_outputIsAutoSuggested` flag flips false and we stop overwriting their path
  — the `TextChanged` handler detects manual edits by comparing against
  `BuildSuggestedOutput()`. The dialog's chrome was also redone (it used to
  open with the white default WPF chrome) to match the rest of the launcher:
  `WindowStyle="None"` + custom `WindowChrome`, sticky footer, custom ✕ close,
  sectioned body (`SectionHeader` style: TARGET MOD / PACK IDENTITY / SOURCE
  FILES / COMPATIBILITY / OUTPUT). Constructor is `(LauncherConfig config)` —
  not `(TranslationService, string?)` like before; if you see a call passing
  the old args, it's a stale reference. Don't reintroduce the gear-menu entry:
  the global Settings location is now the canonical place.

- **The stock base game is a detect-only built-in profile
  (`ModProfile.IsStockGame`).** `ModRegistry._builtIn` now has TWO entries: WoL
  and `aoe3-tad` ("Age of Empires III: The Asian Dynasties"). The stock entry is
  modelled as `InstallType=InPlaceOverlay` + `UpdateMechanism=Manual` purely to
  reuse the existing detection + "Ready to play" UI paths, but `IsStockGame=true`
  is what makes it special: the launcher only *detects* the base game on disk —
  it never downloads / installs / updates / uninstalls it (it's the user's own
  legally-owned copy). **Safety-critical:** uninstall is a blanket recursive
  delete of the install folder, and a stock profile's "install folder" IS the
  user's real AoE3 directory, so a stray uninstall would wipe their game.
  `UninstallService.Plan` hard-refuses any `IsStockGame` profile (returns
  `NotAValidInstall`); the gear-menu handlers (`UninstallMenuItem_Click` /
  `MenuRepairInstall_Click` / `MenuVerifyFiles_Click`) early-return; and
  `ModPropertiesDialog` hides the Maintenance + Danger Zone sections.
  **Don't remove these guards.** **Version display:** the stock game (Manual, detect-only)
  has NO launcher-tracked version by design, so `CurrentVersion` is always null — that is
  NOT a failure. Properties → GENERAL therefore shows `ModPropStockVersion`
  ("detected — ready to play") for a detected stock game, NOT the alarming
  `ModPropVersionUnknown` ("version not verified"), and **hides "Check for updates"**
  (`CheckUpdatesBtn`/`CheckUpdatesResult`) — the launcher doesn't manage the base game's
  updates. The dashboard already collapses the version chip when there's no version and
  shows `StatusStockReady`. Don't "fix" the null version by trying to detect a patch
  level (fragile — see the `AoE3Detector` no-SHA note). Detection: because the launcher never wrote a
  saved `InstallPath` for it, the stock game's install is resolved fresh each check
  by **`GameLauncher.FindAoe3InstallRoot(config)` — CONFIG-AWARE, not the bare
  `AoE3Detector.FindInstallRoot()`** — used by `UpdateService.ResolveInstallPath`'s
  stock branch (dashboard), `MainWindow.IsModInstalled`, and the multiplayer
  host/join + fingerprint callbacks. **Why config-aware is load-bearing (a real
  bug):** `AoE3Detector.FindInstallRoot()`/`FindAll()` only cover known folder-name
  variants (Steam/GOG/"Microsoft Games") and **never read `config.GameExecutable`**,
  so a non-standard install like
  `…\Microsoft Studios\Age of Empires III - Complete Collection` — even after the
  user pointed the "Change AoE3 folder" picker straight at its `age3y.exe` — read as
  "AoE3 not installed" for `aoe3-tad` (while the *general* "AoE3 found" badge, which
  DID go through `GameLauncher.FindAoe3Install`, worked — the two detections
  disagreed). `FindAoe3InstallRoot` derives the `data\`-containing root
  (`GameLauncher.DeriveAoe3RootFromExe`, pure + unit-tested `GameLauncherRootTests`:
  parent-of-`bin\` else the exe folder, whichever has `data\`) from
  `FindAoe3Install(config)`, which consults `config.GameExecutable` **and the durable
  `config.Aoe3ManualPath`** and every `FindAll` pass, falling back to the bare
  auto-scan. **`config.Aoe3ManualPath` is a SEPARATE durable field on purpose:**
  `config.GameExecutable` is a volatile launch cache **cleared on every mod switch**
  (`MainWindow` line ~1325, so the wrong game can't launch after a switch), so
  relying on it alone loses a manually-pointed non-standard AoE3 the moment you
  switch mods and back. The manual picker (`BrowseAoE3Button_Click`) writes BOTH:
  `GameExecutable` (volatile) and `Aoe3ManualPath` (the derived root, never cleared).
  **It also drops the cached check of every `IsStockGame` profile and, when the base game
  is the active profile, re-runs `CheckAsync` on the spot — and that is what made the
  pick work at all.** It used to save the path and stop: the session's `_checkResultCache`
  still held the base game's "not installed", `CheckAsync`'s sanity check only ever evicts
  a cached "installed" that vanished (never a "not installed" that now exists), and the
  stock profile's `UpdateService` ctor resolves no path, so the stale result was replayed
  on every visit until the launcher restarted. A player's bundle shows three picks in a
  row with no check after any of them. Every stock profile, not just the active one: the
  pick can be made from another mod's page. `GameLauncher.EnumerateCandidates` yields `Aoe3ManualPath\age3y.exe` +
  `\bin\age3y.exe` so the general finder survives switches too. **That candidate is
  GATED on `modInstallPath` being empty — it's a BASE-game resolver, NEVER for a mod
  launch.** `Aoe3ManualPath` is the *base* AoE3, which also ships `age3y.exe`; WoL is
  an isolated clone with its OWN `age3y.exe` and launches with an empty
  `GameExecutable` (relying on the walk-up from `modInstallPath`, step 2), so if the
  base path were preferred over the mod's own folder, PLAY would launch **vanilla AoE3
  instead of the mod** (the same filename-match hijack the `GameExecutable`
  clear-on-switch guards against). The stock game + the general `FindAoe3Install` badge
  both call with `modInstallPath: null`, so they still resolve the manual base; any mod
  launch passes its own folder and the base candidate is skipped. Pinned by
  `GameLauncherFindTests`. **The stock game still gets NO saved `ModState.InstallPath`**
  (resolved read-time only — preserving the uninstall-safety invariant above; don't
  "fix" detection by persisting a stock InstallPath). `ModHashService` then
  fingerprints the same TAD data files (`protoy/techtreey/stringtabley.xml`), so two
  stock players on the same game version match and can share a lobby. The host launch
  appends `OverrideAddress="<ip>"` exactly like the mods. Like WoL, the entry is
  mirrored in the catalog repo (`mods/aoe3-tad/mod.json`) for the public listing, but
  the built-in **shadows** it at runtime (built-in wins on id collision).

- **ANNOUNCEMENTS ride the notification feed into the bell, which inverts "join the Discord to
  see my announcements" into "the launcher tells you, and Discord has the detail".** A link the
  player has to remember to click only ever reaches the people who were already going to look.
  The pieces all existed: `NotificationFeedService`, the bell, and `SafeUrl`.
  **Publishing one is a COMMIT to `announcements.json` in this repo** — no deploy — which the
  notifier (`notifier-server`, a separate repo) republishes in the manifest every launcher
  already fetches.
  **EVERY RELEASE GETS ONE, and that rule deliberately lives with the release STEPS
  (`docs/BUILDING.md`, "Every release, whichever channel"), not here.** This bullet explains the
  mechanism, and explaining a mechanism is not what anybody reads while publishing — which is
  exactly how v1.0.13l came within a commit of shipping with its notes written and no
  announcement at all. Without the entry a release is silent: only somebody who happens to open
  the update dialog finds out. The trap worth knowing from here is the ordering — the entry's
  `url` points at `blob/main/releases/vX.Y.Z.md`, so announcing before that file is on `main`
  hands everyone who taps the bell a 404. `NotificationKind.Announcement` is mod-less, like `LauncherUpdate` and
  `Connectivity`, so its branch in `NavigateToNotification` must sit ABOVE the
  `ModRegistry.Find(item.ModId)` guard. Its `TargetId` carries a URL rather than an id, because
  clicking it leaves the app; an empty one falls back to the Discord.
  **Three things are load-bearing, and each is a silent total failure if missed:**
  (1) **The server's `computeEtag` must hash the announcements.** Launchers read the feed with
  `If-None-Match`, so the ETag alone decides whether anybody ever sees a change — leave them out
  and every launcher gets a `304` forever and no announcement is ever delivered, with the service
  looking perfectly healthy. Pinned by the notifier's own `manifest.test.ts`.
  (2) **`SeedAnnouncementBaseline` on the first read**, or the day somebody installs the launcher
  they are handed the entire back catalogue at once — the same trap the catalog listing and the
  translation index each had to solve. **Seed it EVEN WHEN THE FEED CARRIES NONE**, and that half
  was a real bug: gating the seed on there being something to seed meant that, with
  `announcements.json` shipping empty, the marker was never written — so the FIRST announcement
  ever published ran the seed, was swallowed as "the backlog", and reached nobody. The unit tests
  pin the store's contract (an empty seed still sets the marker, and a later announcement bells)
  but they cannot catch this: the ordering lives in `MainWindow.MaybeNotifyAnnouncements`, which
  no test constructs. Read that method before changing it.
  (3) **A `DataTrigger` for the new kind in `MainWindow.xaml`'s badge style.** A kind with no
  trigger falls back to the default bell glyph in silence, so project news would read as an
  ordinary update.
  An `id` is permanent: changing one re-announces to everybody, reusing one silently suppresses
  the new item for everyone who saw the old. Pinned by the announcement cases in
  `NotificationCenterTests`.

- **Last month's HIGHLIGHTS ride the bell once a month (2026-11-10) — the one multiplayer item the
  bell carries** (`NotificationKind.MonthlyHighlights`, `NotificationView.BelongsInTheBell`; the
  maintainer asked for it "para que todos lo vean"). The notification sweep asks the public
  `GET /stats/highlights` only in the first `HighlightsNotice.DaysToSay` (7) days of a month and only
  until that month has been said (`LauncherConfig.NotifiedHighlightsMonth`); a month with no rated
  match is marked seen silently, an older "previous" month is never said, and a failed request marks
  nothing so the next sweep tries again. The text is pure (`HighlightsNotice`, `HighlightsNoticeTests`):
  who climbed most, who played most, the best streak, a category with nobody left out. Clicking opens
  Ranking › Highlights on that month (`MultiplayerTab.ShowHighlightsOfLastMonth`). It is news, so "Do
  not disturb" keeps it in the bell without a pop-up.

- **The project's Discord has ONE owner on each side — `LauncherConfig.SupportDiscordUrl`
  (a `const`, like `PrivacyPolicyUrl`) and `Controls/SupportLink` — and WHERE it appears is
  the whole design.** Before this there was no route from the app to the project at all: no
  Discord, no repo link, no "report a bug". The word "Discord" appeared in the entire UI
  exactly once outside the sign-in flow, in a TOOLTIP telling the player to attach their
  diagnostics zip to a bug report there, with nothing to click.
  **A support link in an About box is the version that does not work** — it asks the player to
  remember it exists at the moment they least need it. So the pill lives where the launcher has
  just told somebody something went wrong and then stopped: `AntivirusExclusionDialog` (which
  hands them Windows Security's own menus and no way to ask), `CompatibilityLayerDialog`
  (whose no-remove branch answers "review it yourself in Properties"), `RadminAssistantWindow`
  (the "Help connecting" button, whose last step is "verify it yourself in Radmin"), and beside
  the diagnostics button that already promised Discord. Plus one always-reachable entry in the
  brand menu, which is the launcher's own menu.
  **`SupportLink.Build()` is a shared builder for a reason**: five copies of "glyph, label,
  tooltip, open" is five things that drift, and the one most likely to be lost is the tooltip —
  which carries the FULL url, the same anti-phishing measure the mod link pills make. It reuses
  `ModLinkPill` and `ModLink.GlyphFor(ModLinkType.Discord)` so it reads as the same kind of
  thing as a mod's own links, and it opens through `SafeUrl.TryOpen`.
  **`Build` takes an OPTIONAL caption size, and only one of the four hosts passes it.** Three
  of them put the pill alone on its line in a dialog running on the app-wide type scale,
  where `ModLinkPill`'s own `FontSizeBody` is right. The fourth is the DIAGNOSTICS row of the
  mod properties window, where it stands beside two buttons on the smaller `Set*` scale: at
  14 it read a size and a half heavier than its neighbours, **and** that surplus width pushed
  the Spanish caption clean off the edge of the card. The size is a property of the HOST, so
  it is a parameter rather than a second builder — the shared-builder rule above is about the
  glyph, the label, the tooltip and the open, and all four still live in one place.
  **That row is a `WrapPanel`, and it has to stay one.** A horizontal `StackPanel` measures
  its children with INFINITE width, so nothing negotiates: the pill asked for its full width,
  was arranged at it, and the card clipped it mid-word. Nothing in the row trims and a Button
  cannot ellipsise its own caption — the same failure, in the same shape, as the rooms
  toolbar and the Workshop's filter chips. Spanish only in practice ("¿Necesitas ayuda?
  Pregunta en Discord" is 36 characters against the English 25), which is why
  `DialogXamlTests.TheDiagnosticsRowFitsAtTheNarrowestWindow` sets the language explicitly:
  in English it passes over a broken layout.
  **Two moments are deliberately still missing, and both need a slot that does not exist**: an
  install failure (`ProgressPanel` collapses its action row, because install passes no `retry:`)
  and a multiplayer error (`MpAlertOverlay`'s card has no room for a second button). Half-fitting
  a link into either would be worse than the honest gap. Pinned by `SupportLinkTests` — a URL
  `SafeUrl` refuses would not break the build, would not throw, and would just silently do
  nothing in five places at once — and by `DialogXamlTests.SupportLink_Builds`, since a
  code-built control is checked by nothing at compile time.

- **EVERY url the launcher didn't author goes through `Services/SafeUrl.cs` — never
  `Process.Start` directly. That's the whole anti-abuse story for mod-supplied links.**
  Three sites used to shell out with a raw catalog/config string
  (`MainWindow.ModsBrowserView_OpenWebsiteRequested`, `MainWindow.OpenExternalUrl`,
  `ModPropertiesDialog.ValWebsite_Click`), and with `UseShellExecute = true` the shell
  runs whatever it is handed — a `file:///` URI, a UNC path, an `.exe`. The catalog
  schema's `^https?://` only guards the CI, and **CI is not the only door**: built-in
  profiles are hard-coded and never pass through it, and `launcher-config.json` is
  user-writable. So validation has to happen at OPEN time or it doesn't happen.
  `SafeUrl.IsAllowed` = absolute + scheme ∈ {http,https} + **empty `UserInfo`** (the
  `https://real-site.com@evil/` display trick) + non-empty host; `TryOpen` logs and
  returns false instead of throwing. The other ~25 `UseShellExecute = true` sites in
  the repo open local paths / `explorer.exe` / hardcoded URLs and are deliberately NOT
  routed. Pinned by `SafeUrlTests`.
  **A mod can declare community links (`links` in `mod.json`) — Discord / ModDB /
  forum / wiki / video — rendered as pills in the Workshop detail panel.** Model
  `Models/ModProfile.cs` (`ModLink`, `ModLinkType`, `ModLink.Sanitize`), DTO
  `ModLinkManifest` in `ModCatalogManifest.cs`, projection in
  `ModRegistry.ProjectToProfile`, UI `ModsBrowser.BuildDetailLinks`. Load-bearing:
  (1) **sanitised at PROJECTION, not at render** — HTTPS-only (stricter than
  `officialWebsite`, whose HTTP allowance is a legacy concession to `aoe3wol.com`;
  **don't fold the two fields together**), deduped, capped at `ModLink.MaxLinks` (4),
  label control-char-stripped then length-capped (stripping first, so control-char
  padding can't smuggle visible text past the cap), unknown `type` → `Other` rather
  than dropping the link. It repeats the CI's rules ON PURPOSE — same "CI isn't the
  only door" reasoning as above. (2) **The pill's tooltip is the full URL**
  (`TooltipHelper.Wrap`) — a label can claim anything, so showing the destination is
  the real anti-phishing measure; a Steam-style "you are leaving" interstitial was
  deliberately NOT built. (3) **No emoji and no brand logos** — the pills use GENERIC
  Segoe MDL2 system icons chosen per `type` by `ModLink.GlyphFor` (globe / speech bubble /
  camera …), plus a trailing `\uE8A7` marking that the link leaves the launcher. The rule
  is about never reproducing someone's LOGO, not about every link looking alike; it used to
  be one `\uE71B` for every type, which made the row read as static badges. `GlyphFor`'s
  `_ =>` returns the generic link glyph, so a type added later still renders an icon —
  pinned by `ModLinkTests`, which enumerates the enum rather than listing cases and asserts
  the glyphs sit in the Private Use Area (outside it they would render as literal
  characters). **The pill's colours come from the keyed `ModLinkPill` style in
  `Buttons.xaml`, NEVER from the instance:** `BuildLinkPill` used to set
  `Background`/`BorderBrush` locally, and a local value (precedence 3) beats
  `ControlTemplate.Triggers` (4-6), so every hover trigger was dead and the pills had no
  click affordance at all — the same precedence trap documented for `TitleBarBrandButton`.
  For the same reason the caption `TextBlock` must NOT set `Foreground` (the
  `ContentPresenter` propagates the button's, which is the only route hover has to reach
  it); the leading glyph DOES set one, so it stays gold on hover. (4) The section is
  **collapsed when `Links` is empty**, so every built-in and every pre-`links`
  manifest renders byte-for-byte as before. **(5) `OfficialWebsite` is FOLDED INTO the row
  as the first pill** (`ModLink.BuildDisplayList`, pure + tested), unless a `links` entry
  already carries that url. This inverted an earlier rule that SKIPPED such a link because
  the action bar had a "view mod page" button; that button was removed as redundant, and
  since the metadata "Website" line is plain text, the row became the only clickable route
  to the site — dropping the button without folding it in would have left every mod's
  website unreachable, and a mod that declares no `links` with nothing clickable at all.
  **The website must NOT go through `ModLink.Sanitize`:** that is HTTPS-only, while
  `OfficialWebsite` keeps a deliberate legacy HTTP allowance (WoL's is
  `http://aoe3wol.com/`), so sanitising it would silently delete the pill. The correct gate
  is `SafeUrl.IsAllowed`, which takes http and https — the same check that runs on open.
  The "Website" metadata row was also dropped: the pill's tooltip already shows the full
  url. **(6) `links` is
  the ONE field a catalog entry may contribute to a BUILT-IN — the single documented
  exception to the shadow rule, via `ModRegistry.ApplyBuiltInCosmeticOverlay`.** `wol` /
  `aoe3-tad` are constructed directly in `ModRegistry._builtIn` and never go through
  `ProjectToProfile`, and the built-in wins on id collision, so everything else in
  `mods/wol/mod.json` stays inert. Without an exception WoL could only get links by
  hardcoding them here — meaning a **new release for every Discord-invite change**. So
  `ApplyMerged`'s shadow branch calls the overlay before its `continue`: the entry is
  still never projected (it can't touch install paths, payload urls or the update
  mechanism), it just supplies `Links`. Safe because the field is cosmetic and defended
  twice — the catalog CI's per-mod ownership gate and `ModLink.Sanitize` on this side,
  which runs regardless of what CI did. **The assignment is UNCONDITIONAL, including for
  a manifest with no links** — `_builtIn` is a `static readonly` list and `ApplyMerged`
  copies the LIST, not the profiles, so the overlay mutates the singleton and survives
  every later merge; always assigning is what makes it idempotent, so dropping a link
  from the manifest drops it from the UI on the next refresh. An
  `if (manifest.Links != null)` guard would strand phantom links until restart (pinned by
  the `Overlay_*` cases in `ModLinkTests`). **The whitelist was widened ONCE, to WoL's payload,
  and only behind a SHA-256 pin per part** (`ModRegistry.ApplyPayloadOverlay` /
  `TryAcceptPayloadOverride`): `update.wol.payloadZipUrls` + `payloadSha256` in `mods/wol/mod.json`
  replace the compiled urls, so a new WoL payload is a catalog PR instead of a launcher release.
  The pins are the load-bearing part — the download verifies each part, so a compromised release
  or mirror cannot swap the bytes; only a catalog change can, and `update` is tier 3 behind the
  ownership gate. urls without pins, a count mismatch, non-https or a `SafeUrl` refusal are
  rejected WHOLE and the compiled payload stays (and returns when an override is withdrawn —
  the compiled urls are captured per profile the first time). Pins travel only with the
  profile's own urls, never with a user's `payloadZipUrls` config mirror. Pinned by
  `CatalogPayloadOverlayTests`, where the refusals are the point. Don't widen it again — every
  other field keeps the shadow rule's security property. Note
  the sibling asset rule is unchanged: `IconUrl` is still hardcoded on the built-in and
  points at the catalog's raw `icon.png`, which is the same "editable without a release"
  idea applied to assets rather than manifest data. Catalog side:
  `links` is in `classify_pr.py`'s `TIER_1_FIELDS`, so it inherits the per-mod
  **ownership gate** (only the mod's `maintainers` auto-merge it) — that gate plus the
  visible URL IS the abuse control; a per-type host allowlist was considered and
  rejected as maintenance the ownership gate already covers. The wizard's
  `PublishModDialog.ParseLinkLines` (`type|url` per line, pipe optional) drops what
  the schema would reject so a modder's first PR isn't red. Pinned by `ModLinkTests`
  + the `Links_*` cases in `BuildModJsonTests`.

- **The Workshop row is 86 px and says three things, in this order: whose mod, what it does,
  which version — `ModsBrowser.BuildRow`.** Name and author share one line (an `Auto|Auto|*`
  Grid, never a horizontal `StackPanel`: that measures its children with INFINITE width so
  `CharacterEllipsis` never fires), the description is ONE line with an ellipsis, and the
  version is a mono line under it. The description used to wrap to two truncated lines in the
  list while the detail panel showed it whole, which `SPEC-3` calls the screen's first defect:
  half a broken sentence helps nobody decide anything.
  The right column is the status chip over a **fixed 132x31** action — fixed, not padded, so
  every row's button starts on the same vertical line. Selection is a brighter rim and a
  lifted surface at **1 px in both states**; growing a border to 2 shifts every child of the
  row by a pixel the moment you click it.
  **The base game is a DIMMER row (`MpPanelDim`) with its own `BASE` chip**, from
  `ModProfile.IsStockGame`. It is not a mod — it is the copy installs are cloned from — and on
  the mod surface it competed with the total conversions. Its idle brush comes from
  `IdleBackgroundFor`, which hover, leave and `HighlightSelectedRow` all go through, or the
  first mouse-over would repaint it back.
  The header is now TWO heading levels, not four: "Workshop" + its subtitle are Collapsed
  (kept in the tree so their code-behind still runs), the sub-tabs moved up onto the actions
  row, and the count rides in the filter row beside the sort control. Pinned by
  `WorkshopAndAddonsLayoutTests`.

- **The Workshop wears the SAME blue palette as everything else — it was the last surface
  still painted in the gold-theme keys.** `BgBase`/`BgPanel`/`BgPanelAlt`/`BorderSubtle`/
  `TextPrimary`/`TextSecondary`/`AccentBrush`/`CatalogBlue` in `ModsBrowser.xaml(.cs)` are now
  `MpAppBg`/`MpPanel`/`MpSurfaceAlt`/`MpRimSoft`/`MpTextBody`/`MpTextMuted`/`MpAction`. Side by
  side with the two settings windows the tab read as a different application, which is the
  whole thing `docs/design/design_handoff_ajustes_y_taller` exists to stop.
  In the detail panel the two-column metadata grid became a **table with a fixed 104 px label
  column** (`BuildMetaRow`), author and version moved onto an identity line under the name
  where they belong, and `Install type` / `Updates` stopped printing `Isolated folder` and
  `WoL patcher (UpdateInfo.xml)`. Those were hard-coded English literals AND internal jargon;
  they are string-table entries now that say what the choice means for the player's machine
  ("In its own folder. Doesn't touch your AoE3."). `WolPatcher` and `GitHubReleases` read
  IDENTICALLY — from the player's side both mean "the launcher fetches it", and the
  distinction stays where it matters, in `UpdateService`.
  **Size on disk, free space and "N players on this version" are deliberately NOT drawn.**
  `SPEC-3` asks for all three; `DiskSpaceService` is not wired to this panel and the
  per-version player count does not exist at all. An invented figure in a details table is
  worse than a table with three rows — the same rule the gallery already follows.

- **The Workshop NEVER installs — it hands off to the Library, and that handoff has to be
  a real, enabled button. Adding a mod used to be a DEAD END, and it cost a real user the
  install.** Two orthogonal axes sit side by side in every Workshop row: the status badge
  is DISK state (`ModRowStatus.Installed`/`NotInstalled`) while the button is COLLECTION
  membership (`ModRowState.IsInUserCollection`). Nothing distinguished them, so "Add to my
  mods" on a not-installed mod read as the install button — and after pressing it the
  primary became a **disabled** "In my mods" pill while `BuildDetailMoreMenu` is empty by
  design, leaving Remove as the only clickable thing: the one action that undoes what the
  user just did. A user reported Improvement Mod as impossible to install from exactly
  this state. The fix, in `ModsBrowser`: a mod already in the collection (**including
  built-ins** — WoL and stock AoE3 *are* in the Library) shows an enabled
  **`OpenInLibraryRequested`** button in BOTH the row and the detail panel, wired in
  `MainWindow` to the same shape `NavigateToNotification` uses — `LoadModProfile(profile)`
  only when it isn't already active (it rebuilds `_updateService`), then
  `SwitchTopTab(TopTab.Play)`. **Load-bearing rules:** (a) the label is the SAME whether or
  not the mod is installed ("See in Library") — it names a destination, never an outcome,
  so it can't repeat the original confusion; (b) it must stay **enabled with a full-strength
  foreground** — `TextSecondary` is what made the old pill read as dead; (c) it does NOT
  install: the dashboard CTA already reads INSTALL for a mod that isn't on disk, so adding
  a second install trigger here would duplicate the state machine. The status badge carries
  a tooltip naming its axis (`ModsBrowserBadgeTooltip`) because that ambiguity is the root
  cause, not the button alone. Don't reintroduce a disabled pill in either slot.

- **"Remove from my mods" is a VISIBILITY toggle — it never deletes a file — and it is
  confirmed WHEN INSTALLED, from a secondary button, precisely because none of that is
  visible.**
  `LauncherConfig.RemoveUserMod` only drops the id from `UserModIds`; `_config.Mods[id]`
  (install path, `LastKnownVersion`, active translation, registered copies) is untouched,
  so re-adding from the Workshop restores the install with nothing re-downloaded. The
  problem it caused is perceptual, not data loss: an INSTALLED mod vanishes from the
  dashboard MODS popup while its multi-GB folder sits on disk, which reads as an
  uninstall — and nobody guesses re-adding brings it back. Three parts: (1) **one gate,
  ONE entry point** — only the detail panel's secondary `DetailRemoveButton` raises
  `RemoveFromCollectionRequested`, and confirming inside
  `MainWindow.ModsBrowserView_RemoveFromCollectionRequested` covers it; don't add a
  second check at the call site, and don't put Remove back on the row (it used to be the
  row button for every added mod, which made the destructive verb the most visible thing
  in the catalogue — see the Workshop→Library bullet). (2) **The prompt is gated on
  `IsProfileInstalledLocally` — a mod that isn't installed is removed outright.** That
  asymmetry is deliberate, not an oversight: nothing is at stake there, and confirming
  harmless actions is exactly what trains users to click through the prompt that matters.
  So `RemoveFromCollectionDialog` (themed, modeled on `SelfInstallPromptDialog`) has ONE
  unconditional body — it promises the files stay and shows the folder
  (`ResolveDisplayInstallPath`, which mirrors `IsProfileInstalledLocally`'s resolution
  order so the path can't contradict the badge that produced it). If you ever add a
  not-installed variant, move that gate too or it'll be dead code. **Cancel is
  `IsDefault`** — on a destructive confirm, Enter must not act. It shows the PATH, not a
  folder size: sizing ~40k files takes seconds and would need to leave the UI thread,
  while the path is free and is where you'd go look.
  (3) **The detail panel's PRIMARY button is a disabled "In my mods" status pill** (the
  same treatment as the built-in pill), with removal moved to the secondary
  `DetailRemoveButton`; the destructive action must not sit in the biggest slot. The
  dialog's copy is only honest as long as `RemoveUserMod` keeps its hands off
  `config.Mods` — that invariant is pinned by `UserModCollectionTests`, so if someone
  makes removal clear the per-mod state, those fail rather than the launcher silently
  lying to the user. Unrelated-but-adjacent: removing the ACTIVE mod doesn't make it
  disappear mid-session — the popup keeps it via the `|| p.Id == activeId` fallback in
  `BuildModSwitchRow`'s source list.

- **Mod icons come from two different places — don't assume the catalog.**
  Community mods and the stock game (`aoe3-tad`) get their icon from the
  catalog repo (`mods/<id>/icon.png` → `ModProfile.IconUrl`; INSTALLED/active
  mods additionally get it cached by `ModAssetCacheService` under
  `%LocalAppData%\AoE3ModLauncher\mod-assets\` → `LocalIconPath` — see the
  disk-cache-policy gotcha below). The
  first-party **WoL built-in sets BOTH**: an `IconUrl` pointing at the catalog
  (`mods/wol/icon.png`) AND `BannerImage` = the `WoL.ico` **embedded in the
  `.exe`** (a `<Resource>` in the `.csproj`). Resolution is centralized in
  **`ModProfile.ResolveIconSource()`**: `LocalIconPath` (the cached catalog
  icon, installed/active mods only) → `IconUrl` **painted live from the
  network** (skipped while `ConnectivityState.IsOffline`) → `BannerImage`
  (packed) → null = letter monogram — so the catalog icon wins when present
  and the embedded `WoL.ico` is the offline / 404 fallback — WoL's icon is
  editable from the catalog (commit `mods/wol/icon.png`, no recompile) yet
  always renders even with no network. (`ResolveBannerSource` /
  `ResolveHeroSources` / `ResolveScreenshotSources` are the sibling resolvers
  for the other roles; the banner one deliberately has NO packed fallback — a
  256px .ico stretched to 1200×300 looks broken. Pinned by
  `ModProfileResolverTests`.) That `IconUrl` is hardcoded on the built-in in
  `ModRegistry`; the catalog `mods/wol/mod.json` is shadowed at runtime
  (id-collision rule above), so a community PR editing that manifest can't
  redirect WoL's branding — the override is the raw `icon.png` the hardcoded
  URL points at. Every icon surface calls `ModProfile.ResolveIconSource()`
  (the old per-surface duplicates `ResolveModIcon`/`ResolveIconUri` are gone);
  `TryLoadBitmap` / `TryLoadTileImage` accept on-disk paths, `pack://` URIs
  **and http(s) URLs**. The resolved icon is painted on the dashboard hero
  (`DashboardIconHost`), the Workshop tiles / rows / detail header, the Mod
  Properties header (`HeaderIconHost`), the Create-room mod card **and its
  mod-dropdown items** (the latter via `ModProfileIconBrushConverter`, bound from
  each item's `Tag`; the item Content stays the name string so the combo's
  selection box shows just the name while the disc beside it paints the selected
  icon), the **rooms-browser room cards** (`ResolveRoomModIcon`, gold ★ fallback),
  and the install shortcut. **The desktop / Start-Menu shortcut (`.lnk`
  IconLocation) uses a DIFFERENT, stricter resolution than every surface above
  — and getting it wrong silently shows the stock-AoE3 exe icon (the original
  "el juego está sin icono del mod" bug).** A Windows `.lnk` IconLocation only
  renders `.ico` / `.exe` / `.dll`; a `.png` path is NOT rejected — it silently
  falls back to the **target exe's** embedded icon. The old `FindShortcutIcon`
  returned `LocalIconPath` (the cached **`icon.png`**) first, so every
  launcher-made WoL shortcut pointed at a PNG and showed the generic AoE3 icon,
  even though the real `WoL.ico` ships right there in the install folder.
  `FindShortcutIcon` (`NativeInstallService`) now resolves in this order, and
  the invariant **"never hand a `.png` to a `.lnk`"** must be preserved: (1) any
  `.ico` in the **install-folder root** (WoL/stock ship `WoL.ico`) — wins
  outright; (2) `LocalIconPath` **only if it is itself a `.ico`**; (3) else the
  cached PNG is wrapped into a real `<modid>-shortcut.ico` by
  `IconConverter.TryWritePngAsIco` (a dependency-free PNG→ICO container writer —
  Vista+ renders PNG-compressed icon frames, so the PNG bytes are embedded
  verbatim, no `System.Drawing`), written into the **install folder** so the
  manifest tracks it (clean uninstall) and it survives the "clear icons cache"
  button (which only wipes `mod-assets\`); (4) else null → the exe icon. The
  generated `.ico` is created during `CreateShortcuts`, which runs **before**
  `WriteManifest`, so `EnumerateInstalledItems` records it. Pre-existing broken
  shortcuts self-heal: `NativeInstallService.TryHealShortcutIcons` (kicked once
  per mod per session from `MainWindow.ApplyCheckResult`, off-thread, guarded by
  `_shortcutHealAttempted`) reads the manifest's `Shortcuts`, and for any `.lnk`
  whose IconLocation points at a non-`.ico` / missing file, re-points **only**
  the IconLocation at the resolved `.ico`. For WoL that's a pure re-point of the
  user-writable Desktop / Start-Menu `.lnk` to the already-present `WoL.ico` —
  no elevation, no re-download. Don't reintroduce a path that lets a PNG reach a
  shortcut's IconLocation.

- **A mod's detail panel has a screenshot/GIF gallery — and GIFs animate ONLY
  there, not in the icon/banner/hero.** A catalog `mod.json` may declare a
  `screenshots` array (`screenshot1..8.<ext>`, PNG/JPEG/**GIF**, ≤5 MB each, max
  8 — see the catalog repo's `CLAUDE.md`/`mod.schema.json`). It flows
  `ModCatalogManifest.Screenshots` → `ModCatalogEntry.ScreenshotUrls` (resolved
  through the same anti-traversal `ResolveAssetUrl` as icon/banner) →
  `ModProfile.ScreenshotUrls`, and — for INSTALLED mods only (the strictest
  tier of the disk-cache policy below: screenshots are the heavy role, up to
  8×5 MB) — is cached as `{modId}-shot-{i}{ext}`
  (5 MB cap) by `ModAssetCacheService.GetScreenshotPathsAsync`. **It's lazy and
  separate from the icon/banner fetch:** screenshots download only when the
  detail panel opens (`MainWindow.EnsureScreenshotsAsync`, its OWN per-session
  guard `_screenshotFetchAttempted`), never eagerly per card. A NON-installed
  mod's gallery paints live from the catalog URLs instead
  (`ModProfile.ResolveScreenshotSources`) — nothing written to disk; a remote
  GIF still animates (XamlAnimatedGif downloads remote URIs itself, at the
  cost of a re-download per selection). The UI
  (`ModsBrowser`: `DetailGalleryStrip` thumbnails + the big `DetailGalleryViewer`
  Image) is **collapsed when the mod has no screenshots** (zero regression for
  old manifests / built-ins). **GIF animation is confined to the large viewer
  on purpose:** the viewer is a WPF `Image`, so a `.gif` animates via
  `XamlAnimatedGif.AnimationBehavior.SetSourceUri` (the `XamlAnimatedGif` 2.3.2
  package, Apache-2.0, managed-only); thumbnails stay static because
  `TryLoadBitmap` decodes only frame 0. The banner/hero surfaces are
  `ImageBrush`, which `XamlAnimatedGif` can't animate, so a GIF there would look
  static anyway — hence the catalog schema forbids GIF outside `screenshots`.
  `ClearGallery`/`SelectGalleryShot` stop the animation on a non-GIF shot and on
  detail close. (Localized via the `WorkshopGalleryTitle` key, passed into
  `ModsBrowser` as the `GalleryTitleText` property — `ModsBrowser` doesn't import
  `Localization`, so strings reach it as properties set in `ApplyLanguage`.)

- **The mod-asset DISK cache is gated: only INSTALLED mods + the ACTIVE
  dashboard mod (+ the mod with an op in flight) get images written to
  `mod-assets\` — everything else paints LIVE from the catalog URL. Don't
  re-widen the gate; browsing the Workshop must not fill the disk.**
  `EnsureModAssetsAsync` early-returns on `!ShouldCacheAssetsToDisk(profile)`
  (installed ‖ active ‖ `_operatingModId`; install-detection via
  `IsProfileInstalledLocally`, the same rule `BuildModRowState` uses) and
  `EnsureScreenshotsAsync` on `!IsProfileInstalledLocally` (stricter —
  screenshots are the heavy role). **Both gates sit BEFORE the per-session
  `_assetFetchAttempted`/`_screenshotFetchAttempted` guards on purpose:** an
  ineligible mod must not consume its one attempt, so when it becomes eligible
  later in the session (installed/activated) the same call sites re-enter and
  the fetch actually runs. The eligibility TRIGGERS are: `RefreshModCards` (one kick per mod) and
  `RefreshActiveModBanner` kick `EnsureModAssetsAsync` **unconditionally**
  (the old "only when the brush is null / asset missing" gates are gone —
  with live URL painting the brush is never null, so they'd never re-fire for
  a newly-installed mod; the internal gate + session guard keep it cheap),
  and `InstallAsync`'s success tail clears BOTH session guards for the
  installed mod (`service.Profile`, not the displayed one) and re-kicks.
  Non-eligible mods flow through the `ModProfile.Resolve*Source()` resolvers
  (see the icons gotcha) straight to `BitmapImage.UriSource = <https url>`,
  which WPF downloads asynchronously: **`Freeze()` on a still-downloading
  bitmap/brush THROWS and the image never renders — every loader must use
  `if (x.CanFreeze) x.Freeze()`** (an unfrozen brush repaints itself when the
  download completes, no `DownloadCompleted` handler needed), and
  `IgnoreImageCache` is set for LOCAL paths only (for remote URLs, WPF's
  in-memory per-URI cache is the per-session download dedupe — net8 WPF does
  NOT use WinINet, so there is no OS-level HTTP cache; between sessions a
  non-installed mod re-downloads its ~60 KB icon, the accepted cost). The
  memo caches (`s_tileImageCache`, `_roomModIconCache`) subscribe
  `DownloadFailed` to evict, so a transient network failure doesn't pin an
  empty brush for the whole session. A one-time-per-launch migration sweep
  (`PurgeNonEligibleModAssetsAsync`, called from the `Loaded` handler after
  the catalog refresh — that call is the policy's single opt-out point)
  `Clear()`s the cached assets old builds wrote for non-eligible mods; that's
  a deterministic policy delete, NOT a violation of the offline-safe rule
  below (which is about NETWORK errors). Offline UX: `Resolve*Source` skips
  the URL step while `ConnectivityState.IsOffline`, so a non-installed mod
  falls straight to packed icon / monogram instead of waiting on a download
  that will never finish.

- **The mod-asset cache is stale-while-revalidate: it reflects a catalog image
  being DELETED or REPLACED, and it's offline-safe — don't revert it to
  fetch-once.** Each cached asset has a sidecar `{modId}-{role}.meta` (JSON
  `{ url, etag }`). `ModAssetCacheService` has two tracks: (1) the FAST path
  (`GetIconPathAsync`/banner/hero/screenshots) — **no network** when the cached
  file's URL matches; an empty/null URL means "removed from the catalog" → purge
  the file + return null (UI falls to the monogram/gradient); a changed
  URL/extension downloads. (2) the BACKGROUND path
  (`RevalidateIconAsync`/banner/hero/screenshots, returning a
  `RevalidateOutcome`) — a conditional GET (`If-None-Match` with the stored
  ETag); a **304 is free** (`Unchanged`), a **200 means the modder replaced the
  image under the SAME file name** (`Replaced`) → re-download in place, a
  **404/410 means the file was DELETED at the source** (`Removed`) → purge.
  **The 404 case is load-bearing and easy to miss:** deleting `mods/wol/hero.jpg`
  from the repo does NOT null the URL — WoL's `HeroImageUrl` is a *hardcoded*
  built-in (`ModRegistry`), and even for a community mod the `mod.json` usually
  still declares `heroImage` after the file is gone — so the only signal is the
  asset URL returning 404. A 404 is treated as deletion (definitive: a successful
  connection saying "gone"; throttling returns 403/429, offline throws), in BOTH
  the fast path (covers a PRE-meta cached file with no `.meta` to revalidate) and
  the revalidation path (covers a meta'd cache); 5xx/transient/offline always
  keep the cached copy. On `Removed`, `EnsureModAssetsAsync` nulls the
  `Local*Path` so the UI drops to the fallback. `MainWindow.EnsureModAssetsAsync` runs both in order:
  Phase 1 resolves every role from disk (reconciling a now-null URL too — the old
  `isEmpty(LocalIconPath)` gate was removed so deletion is handled) and paints;
  Phase 2 revalidates and, on a replacement, calls `InvalidateTileImageCache`
  then repaints. **Two load-bearing invariants:** (a) **offline-safe — NEVER
  delete a cached file on a network error.** The fast-path download is
  download-FIRST, purge-stale-variants-AFTER a successful write (an existing user
  with no `.meta` yet, or any failed/offline fetch, keeps serving the cached
  image and self-heals the meta on the next online launch); the only deletes are
  an explicit null URL (confirmed deletion) or a confirmed 200 replacement.
  (b) **the bitmap loaders must `IgnoreImageCache` for LOCAL paths** —
  `TryLoadTileImage` (MainWindow, plus its in-memory `s_tileImageCache` memo,
  invalidated by `InvalidateTileImageCache`) and `TryLoadBitmap` (ModsBrowser)
  both set `BitmapCreateOptions.IgnoreImageCache` for non-http sources, or a
  same-name replacement would repaint WPF's stale per-URI cached bitmap
  (deliberately NOT set for http URLs — see the disk-cache-policy gotcha
  above). `RefreshModCards` kicks `EnsureModAssetsAsync` unconditionally (gated
  internally) so a mod that dropped its ONLY image still purges the orphan.
  `PurgeRole`/`Clear` are
  anchored to the exact `{modId}-{role}.` prefix (so `Clear("wol")` can't sweep
  `wol-extra-*`); `GetScreenshotPathsAsync` purges surplus `shot-{i}` when a
  gallery shrinks; and `ModRegistry.ApplyMerged`'s `ClearVanishedAssets` wipes a
  community mod's assets when it leaves the catalog (built-ins/stock excluded).
  **Known gap:** replacing a **GIF** shown in the large viewer goes through
  `XamlAnimatedGif.SetSourceUri`, which has its own load path that
  `IgnoreImageCache` doesn't cover, so a same-name GIF replacement can look stale
  in the viewer until restart (thumbnails via `TryLoadBitmap` are fine).

- **Catalog + image edits show up WITHOUT a restart — three triggers, gated by
  `CheckUpdatesOnStartup`.** The catalog is cache-first with a 24h TTL and was
  historically fetched only once at startup; image revalidation ran once per mod
  per session (the `_assetFetchAttempted`/`_screenshotFetchAttempted` guards
  never cleared). So a maintainer editing the catalog couldn't see changes
  without relaunching. Now: (1) `ModRegistry.RefreshFromCatalogAsync` takes
  `bool force` — `force:true` skips BOTH the fresh and stale cache branches and
  re-fetches online now (used to bypass the 24h TTL). (2)
  `MainWindow.RevalidateVisibleAssetsAsync(activeOnly)` clears the fetch guards
  and re-invokes `EnsureModAssetsAsync` per profile so its Phase-2 conditional
  GETs re-run (detect 404→purge / 200→replace and repaint). Its loop over
  `ModRegistry.All` self-limits: the disk-cache gate inside
  `EnsureModAssetsAsync` filters non-installed mods, so the automatic triggers
  generate no traffic/disk for mods the user doesn't have. Three
  triggers: the **Workshop "Actualizar" button** (`force:true` + revalidate ALL
  mods, **unconditional** — explicit user action); **window `Activated`**
  (throttle 60s, revalidate all + a forced catalog refresh if ≥5 min stale); a
  **5-min `DispatcherTimer`** (revalidate only the ACTIVE mod each tick to
  minimize GETs; force a catalog re-fetch every 3rd tick ≈15 min). **The two
  AUTOMATIC triggers (timer + focus) early-return / don't start when
  `CheckUpdatesOnStartup` is false** — that setting means "metered / be silent",
  so they must not generate background traffic; only the manual button ignores
  it. **Quota math is load-bearing:** image revalidation hits `raw` (ETag 304,
  not rate-limited) so it's cheap and frequent; the catalog manifest fetch is one
  `api.github.com/.../contents/mods` call (**60/h per IP**), so a single shared
  throttle `_lastCatalogRefreshUtc` (≥5 min, seeded after the startup fetch so the
  first focus doesn't re-force) keeps forced re-fetches to ≈4-12/h. `5 min`
  aligns with `raw`'s CDN cache (~5 min to propagate a delete/replace), so polling
  faster wouldn't surface changes sooner. "Limpiar caché de iconos" in Launcher
  Settings now fires an `AssetsCleared` callback → `RevalidateVisibleAssetsAsync`
  so cleared images re-download live instead of staying monograms until restart.

- **Sharing graphics/sound/hotkeys between mods GRAFTS XML SECTIONS — and the profile's real
  shape is NOT what an inspection suggests.** `Services/GameSettingsSync.cs` (pure, tested) +
  `GameSettingsStore.cs` (the disk side) carry a player's settings between mods. Two surfaces,
  both in **ModProperties → USER DATA**, because these settings live in the mod's own My Games
  folder and putting the decision on the mod's page is what makes the blast radius visible:
  an **"import from…"** picker (one-shot, explicit, `ImportFrom` goes straight between two
  profiles and never touches the shared copy) and a per-mod **`ModState.SyncGameSettings`**
  checkbox (**default false**) putting the mod in a shared GROUP — any member played updates the
  copy, any member launched applies it; a non-member is never read or written by the sync.
  **This replaced a launcher-wide `ShareGameSettingsAcrossMods` flag** — wrong on two counts:
  nobody finds a global checkbox (the very problem the request described), and it rewrote any
  mod's profile at launch with no clue on screen where that came from. The candidate rules live
  in the pure `GameSettingsStore.CanImportFrom` (installed, not stock, has a user-data folder,
  never the mod itself) so they are tested rather than buried in the dialog; `LoadGameSettings`
  is called ONCE from the ctor and deliberately NOT from `LoadUserData`, since `RefreshData()`
  re-runs that and would reset a half-made combo selection — the same reason `LoadVersions` sits
  outside it.
  **There is now a THIRD surface, and its whole design is dictated by one fact: at the end of an
  install the file to write into does not exist yet.** `InstallFolderDialog` offers "copy
  graphics, sound and hotkeys from…" as an optional row, because the moment somebody wants their
  own hotkeys is the moment they install a mod, not the moment they go looking through
  Properties. **The row is collapsed when there is no eligible source**, so a first-ever install
  never shows it — a question nobody could answer is worse than no question — and the list comes
  from `MainWindow.BuildSettingsSources`, extracted so the settings page and the installer cannot
  disagree about who is eligible. Not offered for `addNewSlot`: both copies of a mod share one My
  Games folder, so there is nothing to bring.
  **The dialog only REPORTS the choice (`CopySettingsFromModId`); `InstallAsync` records it in
  `ModState.PendingSettingsImportFrom` and makes the copy at the end of the install, so the
  settings are there from the FIRST launch.** AoE3 writes `Users3\NewProfile3.xml` ~15 s into a
  mod's first run, and the import used to wait for it: the whole first session ran at 1024×768
  with the default volumes, which a player reported as the copy not working. Now `ImportFrom`,
  finding no target profile, **creates the one the game would have written**
  (`GameSettingsSync.BuildSeedProfile` + `GameSettingsStore.TrySeedProfile`): the game's own
  first-run `UserInformation` (name `NewProfile3`, a new GUID, no ESO account, empty home cities —
  never the source's identity), the source's `GameOptions` + `KeyMapGroups` (recording stripped, as
  in the shared copy) and **none of the six lobby blocks**, which hold another mod's civilisation
  and map; the game writes its own on that first run. Plus `Users3\LastProfile3.dat` (int32 LE
  length + UTF-16LE name, 26 bytes — byte for byte the game's). Both with `CreateNew`, only into a
  `Users3` holding no `*.xml` and no `.dat`, the profile complete before the pointer, and a pointer
  that fails takes the profile back with it. Every write failure maps to `NoTargetProfile`, never
  `Failed`, so the choice survives and the next launch grafts as before. **The seed carries no
  `optionrecordgame`, and that needed one more rule to be safe:** `ModState.GameRecordingApplied`
  SURVIVES an uninstall, so on a reinstall the marker still said "true" while the new profile had
  no setting at all — `EnsureGameRecording` saw nothing to do and recording stayed off (caught in
  the first real test, on Age of Dynasties). `GameSettingsStore.EffectiveRecordingMarker` (pure,
  tested) reopens a TRUE marker when the profile has NO `optionrecordgame`: the game writes that
  setting into every profile it writes (`false` in a fresh one — checked across every mod on disk),
  so an absent one means a profile the game has not written yet. An explicit value, `false`
  included, is the player's in-game choice and is never overridden; it costs one profile read per
  launch, only while recording is on. This is NOT a relaxation of `EnsureSetting`'s rule (never invent structure inside
  a profile the game wrote) — it builds a whole document, only where there is no profile at all.
  **Two cases still wait for the game's first run, and `CanSeedBeforeFirstLaunch` (pure, tested)
  names them:** a mod whose My Games folder is unknown before it has ever run (no `userDataFolder`
  — today only Improvement Mod), and a mod with a `userDataPayload`, which ships a starter profile
  copied only where none exists (Knights and Barbarians carries `Users3\NewProfile3.xml`) — a seed
  written first would shadow it for good. The install-dialog hint is chosen to match
  (`settingsBeforeFirstLaunch`, from `ResolveFolderName`): "from the first time you open the mod"
  or the old "from your SECOND launch". **An import that lands settles the one still pending**
  (`GameSettingsStore.SettlePending`, called inside `ImportFrom`): a manual "Import" made after the
  install used to be overwritten at the next launch by the install's pending choice — reported, and
  silent.
  **Its position in `ApplyLaunchRedirects` is load-bearing at both ends**: AFTER the My Games
  junction (same reason as the group graft — for a `UserDataRedirect` mod the junction decides
  which physical folder is written), and BEFORE the group graft, because a mod can be both in the
  group and owed an import and the group is the standing preference.
  **`ImportFrom` returns `SettingsImportResult`, not a bool, and that fixed a pre-existing lie.**
  Four unrelated causes used to return the same `false` — two without even logging — so the
  settings page told a player whose mod had never been opened that "the settings couldn't be
  read", which is false and names nothing to fix. The distinction that carries weight is
  `NoTargetProfile` = **not yet**, isolated in the pure `KeepPending` (pinned by a test that
  **enumerates the enum**, so a value added later must be classified on purpose instead of
  inheriting "give up" and silently discarding a player's choice). Same shape, and same reason, as
  `GameRecordingWrite.NoProfile` right beside it.
  **Testing the install dialog: pass NO AoE3 source.** With one, the constructor kicks
  `MeasureCloneSizeAsync`, whose `await` continuation returns through the captured
  SynchronizationContext — which a bare STA test thread does not have, so it resumes on the thread
  pool, touches a `TextBox` it does not own, and **kills the whole test host**. The run then still
  reports success with a smaller total, which is how it hides: 1145 tests became 1115, then 1106,
  before anyone noticed the number was the symptom. Everything lives in ONE file per mod,
  `My Games\<mod>\Users3\<profile>.xml` (UTF-16; the active profile is named inside
  `Users3\LastProfile3.dat`). **Only `GameOptions` and `KeyMapGroups` travel** — the six
  `*GameSettings` blocks are last-used lobby setups and a civ from one mod means nothing in
  another, and the whole file would drag `UserInformation` too.
  **The trap, which cost a full wrong implementation: only `KeyMapGroups` is an element of its
  own name.** The rest are identical `<GameSettings Name="…">` siblings keyed by an ATTRIBUTE, so
  `FindSection` matches the `Name` attribute FIRST and only falls back to the element name.
  Matching by element name alone finds `KeyMapGroups` and nothing else — it shares nothing and
  reports success. It was written that way because **PowerShell's XML adapter returns the `Name`
  ATTRIBUTE from `$node.Name`**, so inspecting a real profile there prints a tree of neatly named
  sections that does not exist; the unit tests then encoded the same misreading and passed.
  `GameSettingsSyncTests`' fixture is copied from a real profile for exactly this reason — if you
  change it, diff it against one on disk first. Push happens LAST inside
  `GameLauncher.ApplyLaunchRedirects`, after the `My Games` junction, or a `userDataRedirect`
  mod's settings land in the wrong physical folder; capture happens in `MainWindow.OnGameExited`
  (using the profile captured AT LAUNCH — the user may switch mods mid-game) and
  `MultiplayerTab.OnGameExitedAsync`. Every path is best-effort, and `Graft` returns **null**
  rather than a partial document: this runs moments before the game starts, and the worst outcome
  would be a profile the game can no longer read.
  **The same file now also does SURGICAL single-setting writes — `ReadSetting` / `EnsureSetting`
  — and one setting is deliberately excluded from the sharing.** `EnsureSetting` keeps `Graft`'s
  contract exactly (**null when there is nothing to change**, so an already-correct profile is
  never rewritten on the launch path) and **never fabricates a `GameSettings` or `Settings`
  element**: a profile without that shape is not one we understand, and inventing structure risks
  a file the game refuses to load. A missing `Setting` IS created, since that is an absent value
  inside a shape we do recognise. `ReadSetting` exists because `EnsureSetting`'s null conflates
  "already correct" with "unreadable", and a caller that records having applied something must not
  confuse the two. Both look at **direct children only** — the same rule as `FindSection`, because
  `optionsoundlevel` in `GameOptions` sits beside a `civ` in `RandomMapGameSettings`.
  **The exclusion: `optionrecordgame` never travels between mods.** It lives inside `GameOptions`,
  which the sync grafts wholesale, so without this a capture would carry it into the shared copy
  and re-enable game recording over a player who had just turned it off — with the code that owns
  that preference correctly concluding it had already applied what was asked, so nothing could
  notice. `ExtractSections` strips it and **`Graft` carries the target's own value across**:
  omitting it alone would DELETE the setting, since a graft replaces the entire section. It cuts
  both ways on purpose — a mod where recording was switched off in-game must not export that over
  one where it is wanted. Recording is a launcher preference, not a setting the player asked to
  share; the rest of its story lives in `.claude/rules/multiplayer.md`.

- **WHICH `My Games` folder belongs to a mod is resolved by
  `UserDataService.ResolveFolderName(profile, config)` — the single source of truth.
  Never read `ModProfile.UserDataFolder` raw; that is what made three features
  invisible for most mods.** `userDataFolder` is a catalog field the mod's AUTHOR has
  to declare, and most don't: of the five shipped mods only WoL, Napoleonic Era and
  Struggle of Indonesia do. Improvement Mod never did, yet
  `Documents\My Games\AoE3 Improvement Mod` exists on every player's disk — so
  `ModPropertiesDialog.LoadGameSettings` collapsed its whole "Game settings" block,
  it could never appear as an import SOURCE for another mod
  (`GameSettingsStore.CanImportFrom` requires a folder), user-data backup/restore was
  inert, and `DiagnosticLog`'s bundle collected none of the game artifacts that make
  an OOS report diagnosable. The bug reads as "the feature was lost".
  **Order: declared → remembered (`ModState.UserDataFolder`) → discovered by name →
  learned from a launch.** Discovery (`MatchUserDataFolder`, pure + pinned by
  `UserDataDiscoveryTests`) normalizes both names (lowercase, alphanumerics only, a
  leading `aoe3`/`ageofempires3` dropped) and accepts an exact match or a folder that
  STARTS WITH the mod's name — which is what resolves `AoE3 Improvement Mod` →
  *Improvement Mod* and `Napoleonic Era Beta 2` → *Napoleonic Era*.
  **Three guards, and they are the point.** Choosing wrong writes one mod's
  graphics/hotkeys into ANOTHER mod's profile — silent, and not something a player
  could diagnose: (1) never the vanilla `Age of Empires 3` folder; (2) never a folder
  another profile already claims (`ClaimedFolderNames`) — one folder, one mod;
  (3) it must actually look like AoE3 data (`Users3\`, which is also the file the
  settings feature reads). **Ambiguity returns null on purpose** — no answer leaves
  the UI offering the section with nothing selected, which the user can fix, while a
  wrong answer corrupts another mod's settings. The rejection tests are the ones that
  matter, same philosophy as `SafeUrlTests`.
  **`MainWindow.LearnUserDataFolderFromLaunch` is what covers mods that don't exist
  yet**: on game exit, a mod still without a folder adopts the one written during the
  session — the game just told us, so no name heuristic is needed. It takes
  `launchedAtUtc` as a PARAMETER because `OnGameExited` clears `_gameStartedUtc` a few
  lines above the call (the same "decide before clearing the launch bookkeeping" rule
  the instant-exit detection follows); reading the field would make it always no-op.
  It skips `UserDataRedirect` mods, where the standard folder is junctioned at the
  mod's and the answer would be the junction rather than the destination.
  **Declaring `userDataFolder` in the catalog is still the exact, guess-free path and
  stays authoritative — the launcher just no longer DEPENDS on it.**

- **AoE3's END-OF-MATCH STATISTICS SCREEN is on disk — but only for a game with an AI in it, and
  only until the next launch. `Services/AiGameStats.cs` reads it and `AiGameStatsStore` keeps it,
  because the game does not.** The screen is computed in the live simulation and discarded;
  measured, it is **nowhere** else — not in the recording (which carries DECISIONS like civ and
  map, never OUTCOMES), not in `Users3\<profile>.xml` (114,833 characters, 2,313 `<Setting>`, zero
  statistics), not in `Age3Log.txt`, not in the `RM4\*.dmp.txt` XS dumps. What DOES exist is
  `My Games\<mod>\AI4\<ai>.personality`: UTF-16 XML, a `<game>` block per match **about the
  human**, with `<unitcounts>` by proto name, `<myteamwon>`, `<firstattacktime>`, `<score>`,
  `<villagerefficiency>` and `<totalresources>` (gold/wood/food/fame/xp/**ships**/trade).
  `<ships>` is the shipment count — the closest thing to "cards played" outside the command
  stream.
  **Four measured facts, and three of them are load-bearing:**
  (1) **It only exists when an AI played.** It is the AI's memory of the humans it faced, so a
  1v1 between people writes nothing. Every surface has to say so rather than let a player wonder
  why their multiplayer games are missing.
  (2) **ONLY THE NEWEST BLOCK CARRIES THE TOTALS.** On a real four-game file the latest game reads
  gold 300820 / xp 84506 / 42 shipments while the three before it read **zero for every one of
  those, with their unit counts intact**. So the score, the resources and the shipment count of a
  match exist on disk for exactly one launch — which is the whole reason there is a store: the
  launcher harvesting at each game exit is what turns one visible game into a history. Unit counts
  survive every rewrite.
  (3) **The dedup key must NOT include the score, and the merge must keep the RICHER value, never
  the newer.** Both follow from (2) and both fail silently: with the score in the key the same game
  read again is a different game and the store fills with zeroed twins, and with "last write wins"
  every stored game loses its totals one launch at a time — the exact data the store exists to
  preserve, destroyed by the mechanism meant to keep it. The key is `(personality, player,
  durationMs, unit fingerprint)` and `Merge` takes the maximum of every total. Pinned by
  `AiGameStatsTests.ARereadWithZeroedTotalsNeverErasesWhatWasCaptured`.
  (4) **`myteamwon` is the HUMAN's result, 1 = won — measured, not assumed.** "my" could as easily
  have been the AI's team, and reading it backwards would print every defeat as a victory. The
  `.personality` file and the recording of the same match share a write time to the minute, so each
  game was checked against that recording's own outcome trailer: three games, both directions, two
  losses reading 0 and a win reading 1.
  **Two parsing traps.** `<player>` and `<stattime>` are MIXED CONTENT — the name and the duration
  are the element's own leading text, with children after — so `Element.Value` returns the name
  with every number in the file stuck to it. And the file declares `encoding="UTF-16"` with a BOM:
  read as UTF-8 it yields NULs and parses as nothing, silently.
  **Where it shows: ModProperties -> STATISTICS**, as the SECOND group — under games against
  people, which read the recordings instead — and not the multiplayer Profile. The data is per mod
  like the tab, and the Profile requires signing in to Discord — somebody who only plays the AI may
  never have done so, which would make it a screen its own audience cannot open. Hidden for the
  stock game, whose `ResolveFolderName` deliberately returns `""`. **Zero is rendered as ABSENCE,
  never as a number** (see (2)): a game with no recorded totals shows its units and says nothing
  about shipments, because "0 shipments" would be a false statement.
  **The date comes from the FILE's write time, never from the clock at harvest.** Nothing inside
  the file carries one, and AoE3 writes the file as the match ends — so for the game that just
  finished it IS when it finished, exact for every game harvested normally. For the older blocks
  already sitting in a file the first time it is read it is an upper bound (they share the newest
  game's stamp), which is bounded and explainable, where stamping them "now" would date a July
  game to today. `Merge` keeps the EARLIER of two stamps, so a re-read cannot make an old game
  look new — and that same rule is what lets a store written by an earlier build correct itself.

  **There is deliberately NO "skip the write if nothing new" guard, and one was removed after it
  discarded a correction.** It compared only DEDUP KEYS, so a fresh reading that IMPROVED an
  existing record — a better timestamp, a total recovered — matched an existing key, counted as
  "nothing new", and was thrown away without ever reaching `Merge`. That is precisely what Merge
  exists to fold in. A guard that can silently drop a correction is worth less than the write it
  saves: the file is a few kilobytes, once per game exit.

  **Nothing is uploaded.** Local only, so it needs no consent and no privacy note; the day any of it
  leaves the machine that changes and it becomes opt-in like the multiplayer telemetry.

  **The same file names the OPPONENT, and the card now says who it was** —
  `AiGameStats.ParseIdentity` reads `<nameid>` (a string-table id), `<icon>` (the AI's portrait)
  and `<forcedciv>` from the root of the personality file, and `LocalGames.ResolveOpponents` turns
  them into "vs Ali Pasha (Egyptians)" with the portrait and the flag. ⚠ **Direct children of
  `<ai>` only**: `<nameid>` recurs inside `<playernames>`, and taking the first at any depth puts
  a wrong name on the card. The game list is newest-first, units are merged by display name with
  `RT_*` map props dropped (`LocalGames.UnitLines`), and a unit name the mod cannot resolve is
  kept but drawn dim — usually a game played with another mod's executable. Pinned by
  `AiOpponentTests`.

- **Games against PEOPLE get their own group in ModProperties → STATISTICS, read from the player's
  own recordings — and it says little because there is little to say, not because it is
  unfinished.** The reading is `Services/LocalGames` (`ReadHumanMatches`, `LoadAiGamesAsync`,
  `ResolveDeckArtAsync`; pinned by `LocalGamesTests`) and the cards are `Controls/LocalGameCards`,
  with the pure rules in `Services/Multiplayer/LocalMatchView` (pinned by `LocalMatchViewTests`).
  **Two screens show these and both go through that shared code** — this section, and the
  multiplayer Profile's MATCHES section (see the ProfileWindow bullet in
  `.claude/rules/multiplayer.md`). They were copied rather than moved, because the mod window is
  where a player looks for one mod's files; a second implementation would let the two disagree
  about what one recording says.

  **It does NOT duplicate the match history.** That list comes from the lobby backend and a row
  exists only because the HOST called `POST /matches` at game exit, so a skirmish, a LAN game
  outside a room, or a match whose host closed the launcher never appears in it. These files are
  the only record of those. It sits beside `AiGameStats` because that is the launcher's other
  local-file statistics surface, and it goes FIRST because it is the group most players have
  something in.

  **Three things do not exist and are therefore not shown** — measured, not assumed. There is **no
  end-of-match statistics file for a match without an AI in it**, so score, resources, units, XP
  and cards sent exist nowhere: not in the recording, not in `Users3\<profile>.xml`, not in
  `Age3Log.txt`. There is **no duration** (`gamehosttime` is not a wall clock — 59 / 36 / 1,507,369
  across three files). And there is **no date inside the file**, so the card uses
  `FileInfo.LastWriteTime`, which is when the match ended — the same choice `AiGameStats` makes.

  **The verdict is marked per PLAYER, not for the viewer, and that is the whole point.** Most
  recordings a player keeps are somebody ELSE's — a game they were sent — and the file still names
  who lost. Reporting only `HostResultFrom` threw that away on exactly the cards with nothing else
  to say: measured on a real folder, one of three human matches carried a usable outcome and the
  viewer was not in it. Who LOST is the measured fact and is marked whenever it is present; who
  WON is derived and only in a clean two-human 1v1, so the caller passes -1 otherwise and nobody is
  marked. **Never a draw** — "not known" and "drawn" are different and only one of them is ever
  true here; two of that player's three human matches carry no outcome block at all
  (`SignaturePresent == false`) and correctly say nothing.

  **Bounded on purpose:** `MaxRecordingsScanned` (20), newest first, off the UI thread. Reading one
  means inflating the whole file, so this is a real cost rather than a directory listing. No store
  is needed — unlike the AI totals, which the game destroys, a recording is a file that stays — but
  the section SAYS that `GameRecordingPurge` keeps only the newest ten auto-named ones and that
  renaming is how you keep a game, because that is the other thing a missing match would look like.

- **What a player's decks held WHEN A MATCH ENDED is kept, because the file itself is mutable —
  `Services/DeckSnapshotStore`.** The recording names the home city FILE and nothing else about
  the deck, and that file keeps changing, so opening a July match would otherwise show
  September's cards. The only honest record is one taken at the time.

  ⚠ **Captured at EXIT, never at launch.** At launch the launcher cannot know which home city
  the player is about to pick; at exit the recording names it and the file on disk is still the
  one that was used. Hooked into BOTH exit paths — `MainWindow.OnGameExited` and
  `MultiplayerTab.OnGameExitedAsync` — which is exactly why the store DEBOUNCES: a multiplayer
  match reaches its end through both, and without it one match would leave two entries.

  **Content-addressed**, and the reason is the usage pattern: a deck rarely changes between
  matches, so a copy per match would keep forty identical 23 KB files to preserve the three days
  it did change. Each distinct file is written once under its content hash and entries point at
  it — which is also why a blob dies only when the LAST entry referencing it is trimmed, not
  when any one of them is.

  **Paired to a match by TIME**, both being "when the match ended" and seconds apart, within
  `MatchWindow`. ⚠ Past that window the answer is **no snapshot**, not the nearest deck — a
  snapshot matched to the wrong game is a confident wrong answer, and every match already on
  disk has none.

  **Two things the UI must say and does** (ModProperties → STATISTICS, folded away behind a
  button so a match card never grows 25 tiles by itself, and because opening the deck needs the
  12 MB card-name scan): the cards are **as they were that day**, and **all of that city's decks
  are shown** rather than one picked — the game records no deck id, no deck name and no active
  marker, and two decks can share a `gameid`.

- **A player's HOME CITY DECKS are on disk and the launcher reads them — `Services/HomeCityDeckService`
  — and the reason this exists is that a recording carries no card at all.** The game keeps every deck
  in `My Games\<mod>\Savegame\sp_<City>_homecity.xml`, one file per civilization, holding the civ,
  the city, the level and each deck's cards as `<card dbid="4128">YPHCExpandedTradingPost</card>`.
  Those ids are the SAME `<DBID>` `techtree*.xml` gives that tech (50 of 50 checked), so
  `Services/CardNameResolver` — the sibling of `ProtoNameResolver`, one file along — turns them into
  real names through `ModStringTable`: **4,390 of Wars of Liberty's 4,517 cards, 97.2%**.

  **Say what it IS on every surface: the cards a player BRINGS, never the ones they played.** A deck
  holds 25 and a match may use five, so reading it as "cards played" overstates it by a factor
  nothing on screen could reveal. That distinction is not a nicety — it exists because the OTHER
  question was chased for four sessions and answered negatively: **the deck is not in the
  `.age3Yrec` and neither is the card played** (measured, with the exact deck in hand — see the card
  section in `.claude/rules/multiplayer.md`).

  **Four rules are load-bearing:**
  (1) **The slot is the file's ORDER**, never a sort. It is the one thing this file carries that
  nothing else does, and a sort would still print 25 correct cards while destroying it silently
  (pinned by `HomeCityDeckTests.TheSlotComesFromTheFilesOrderAndNeverFromASort`).
  (2) **`LastHomeCity*.xml` is a byte-for-byte copy of whichever city was used last** — on a real
  disk its MD5 matches `sp_Beijing_homecity.xml` exactly — so `Deduplicate` drops it, keyed on
  (civ, city) and preferring the `sp_` file. Two cities of one civilization are two real profiles.
  (3) **The files are UTF-16 with a BOM and reading them as UTF-8 yields nothing without erroring**
  — the same silent failure the `.personality` files have, and it cost a wasted diagnosis once.
  `File.ReadAllText` with no encoding argument detects the BOM, which is why none is passed.
  (4) **The civilization is resolved by its INTERNAL name through
  `CivNameResolver.ResolveByInternalName`**, a second lookup added for this. A mod that reskins a
  base civ keeps the original inside the file: Struggle of Indonesia's Solo deck is filed under
  `Ottomans` and the player knows it as **Surakarta**. Printing the internal name would name a
  civilization they have never heard of. That method reads TWO fields per `<civ>`, which is why it
  cannot be shaped like `ReadDisplayNameId` — `ReadElementContentAsString` already advances, so the
  loop's own `Read` swallows the second field; the `advanced` flag suppresses it for one turn. This
  is the same trap `ModStringTable` documents, and it produced a failing test here before the shape
  was fixed.

  Shown in its **own MAZOS / DECKS rail section** of ModProperties, by `LoadDecksAsync` — it used
  to be a block under the AI games, and once a card carries art and a description it is a screen
  rather than a footnote, reading a completely different set of files. Hidden for the stock game,
  like STATISTICS. **Nothing is uploaded**: local only, so it needs no consent; aggregating it for
  a community balance table would make it opt-in like the multiplayer telemetry, and that is a
  separate decision.

  **The layout is what keeps it small, and the shape was chosen against two alternatives.** One
  deck at a time — picked with a wrapping row of pills, hidden when there is only one — then a
  grid of 48 px tiles, then ONE detail panel showing the selected card large with its description.
  That is a fixed ~300 px whether the player has two decks or twenty. A list of name-plus-
  description reads without hovering and costs ~1,250 px **per deck**; a grid per deck with the
  text only in tooltips shows every deck at once but never has a description on screen.
  The tiles are **in deck order and never sorted** — the file's order IS the slot — and the
  selection changes the rim's COLOUR, never its thickness, or clicking a tile shifts its own
  contents by a pixel.

  ⚠ **Each tile carries its card's internal name in `Tag`, and that is for the TESTS.** Once a
  card is a picture its name lives in a tooltip and nowhere in the visual tree as text, so the
  order assertions — which read the rendered strings while a deck was a line of names — would have
  gone on passing while checking nothing at all. Both surfaces' order tests read `Tag` now.

  **SELECTION ONLY — hovering does not change the detail**, and the tiles are `Button`s because
  of it. Hover used to preview, which flicked the description past on the way to the card you
  wanted. ⚠ Removing it made the click load-bearing, and `MouseLeftButtonUp` on a `Border` **can
  be swallowed by the surrounding ScrollViewer** — the trap `BuildLanguageCard` already documents
  and solves the same way, with a chromeless `Button` (a template that is just a
  `ContentPresenter`). While hover covered the gap a swallowed click cost nothing; now it would
  be a card that cannot be opened at all. Keyboard focus comes free with the Button.

  ⚠ **Two things about those Buttons are thread-affinity traps, and one of them shipped as an
  intermittent test failure.** A `ControlTemplate` is SEALED the first time it is applied and
  belongs to that thread ever after, so a `static readonly` one throws "the calling thread cannot
  access this object" the moment a second thread draws a deck — hence one template per deck,
  built by `DeckTiles.Build` itself. And each tile gets an **empty `Style` of its own** so it does
  not pick up the app-wide implicit `Button` style: nothing of that style would be visible under
  the replaced template, but applying it seals the SHARED style on whichever thread drew first,
  and the next thread to read it throws. That was `NoDerivedStyleDeclaresAStateItsInheritedTemplateStomps`
  failing in a full run and passing alone.

  **`Controls/DeckTiles` is the one builder both surfaces use** — the mod window at 48 px and the
  multiplayer profile at 40 px with a fainter rim, which is the whole of the difference. It
  replaced two copies; the order test covers both configurations rather than each copy having
  its own.

  **Everything expensive happens in ONE background pass** (`Task.Run`): reading the home city
  files, streaming 12 MB of tech files for names and descriptions, and indexing the art archives.
  Nothing is drawn until it returns — a grid that appeared as empty squares and filled in later
  would look broken rather than busy. Note `HomeCityDeckService.Read` itself used to run on the UI
  thread here while multiplayer already had it off; both are off it now.

- **Card ART is decoded by the launcher — `Services/DdtDecoder` + `Services/BarArchive` +
  `Services/CardArtService` — because WPF has no codec for the format and three quarters of a real
  deck is not even a loose file.** Measured on a real 35-card deck: every card has an `<Icon>`,
  **9 are loose under `art\` and 26 exist only inside a `.bar`** — the bar-only ones being the
  generic Asian Dynasties art (crates, combat upgrades) that the most cards share. A loose-file-only
  reader shows a quarter of a deck, which is what the first build did.

  **`.ddt` is Ensemble's `RTS3` container**: a 24-byte header (magic, usage, alpha bits, format,
  mip count, width, height, mip-0 offset and length) then pixels. `format` **1 = raw BGRA,
  4 = DXT1, 8 = DXT5** — confirmed by size arithmetic, and the three are all the card icons use.
  **Mip 0 ONLY**: several carry a full chain (`hc_wood_crate_128` has six levels), so the length at
  0x14 is the slice; taking the rest of the file decodes the whole pyramid as one image.

  **BGRA, top-down — proven, not assumed.** The install ships 60 format-1 `.ddt` files with a
  same-name 32-bit TGA sibling, and the payload matches those **vertically flipped with no channel
  swap**, byte for byte, on every pair checked; a TGA of that shape is BGRA and bottom-up by its
  own header. So `BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, bgra, w * 4)` is a
  direct hand-off. DXT has no such ground truth, so it was checked by DECODING REAL ICONS AND
  LOOKING AT THEM — do that again if the block code is touched.

  **`.bar` needs no decompressor**: across the eight archives Wars of Liberty ships, 44,997 entries
  were read and `size` differed from `sizeUncompressed` in **none**, and 400 sampled `.ddt` entries
  all begin with the plain `RTS3` magic at their recorded offset. So an entry is a seek and a read
  — ⚠ **and an entry whose two sizes DO disagree is skipped rather than read**, because handing it
  to the decoder as raw would make garbage pixels in silence where a missing icon is visible.
  Only `.ddt` entries are indexed: the archives hold ~45,000 files and barely a third are textures.

  ⚠ **The index is keyed by `CardArtService.Normalize`, which STRIPS `.ddt`, so the archive lookup
  must not append it.** Appending it made every key miss — 26 of 35 icons gone — while looking
  exactly like archives that had failed to parse. `<Icon>` values carry no extension, use
  backslashes, sometimes already start with `art\`, and mix casing, so both the loose candidates
  and the archive keys are tried with and without that prefix.

  **`Services/GameText.Clean` strips the display markup** the string table stores — `<color=r, g, b>`
  with floats 0-1, `<icon=…>`, and line breaks written as the two characters `\` and `n`. It is
  deliberately NOT `<[^>]+>`: these strings are written by modders, and a general rule eats a lone
  `<` together with everything after it.

  **`CardNameResolver.ResolveDetails` reads all three fields in the SAME pass** over the 12 MB of
  tech files — `DisplayNameID`, `RolloverTextID` and `Icon` are siblings inside one `<Tech>`.
  ⚠ That is exactly where `ReadElementContentAsString`'s already-advanced trap bites hardest: with
  one field wanted it cost a node nobody needed, with three it costs **the next field**, and a card
  whose title and description sit adjacent loses its description while every other card looks
  perfect. It reads as a patchy string table rather than as a parser bug. The loop advances by
  hand, like `ModStringTable.ReadFrom`; pinned by the adjacency case in `CardNameResolverTests`.
  **`Resolve` (names only) is now a thin view over it** so the two cannot disagree about which
  cards resolve.

- **The DETAILED card description — the one with the percentages — is BUILT, because the game
  does not store it either. `Services/CardEffectText` + `Services/CardEffectRenderer`.** A card
  carries a short hand-written line in `RolloverTextID` ("Trading Posts are cheaper and
  stronger") and the numbers live only in its `<Effect>` blocks; the engine renders them through
  printf templates that sit in the mod's OWN string table under a `symbol`. So the launcher
  reproduces what the game prints rather than wording anything itself.

  ⚠ **`TextOutput` is NOT that text, and it looks like it should be.** Every one of the 1,770
  home-city techs that carries one resolves to "*&lt;Card&gt;* Shipment has arrived." — the chat
  line printed when the shipment lands, shorter than the written description and with no number
  in it. It was checked before the effects were.

  **The rules, all measured:** `(amount − 1) × 100` gives the percentage for both `Percent` and
  `BasePercent`; `relativity` picks the verb (`Percent`/`BasePercent` → `cStringChange*`,
  `Absolute` → `cStringAdd*`, `Assign` → `cStringSet*` — exactly four values exist); and `%1s` is
  the target, resolved through the `proto*.xml` → `displaynameid` → string-table chain
  `ProtoNameResolver` already walks. **`Resource` is the one subtype with no verb of its own**
  (`cStringResourceEffect`), and it is also the one that puts the NUMBER IN THE MIDDLE —
  `"%1s: Adds %2.2f %3s to your inventory"` — which is why the argument order cannot be inferred
  from the attributes an effect happens to carry.

  ⚠ **`allactions='1'` is load-bearing and easy to miss.** 2,715 of the tech tree's damage
  effects name no action and set that flag instead, and the templates still want a word in the
  slot. The engine has one — `cStringAllActionsEffect`, "All Actions" — and without it those
  effects have an empty slot and are dropped, which is most damage cards. Wiring it took the
  real deck from 126 rendered lines to 148 of 155.

  **The safety property is `Format` returning NULL rather than something plausible.** A
  misordered argument list does not throw and does not look broken: it produces a confident
  sentence saying a card changes wood cost by 33 %, which is worse than showing nothing. So a
  template is filled only when its slots match the arguments in **COUNT and in KIND** — a `%s`
  must receive a string and a `%f`/`%d` a number. The kind half is what catches the swaps count
  alone lets through, `Resource`'s three arguments being the case in point. A subtype the engine
  cannot describe (`AddTrain`, `AllowedAge`, `PopulationCount`…) simply names a symbol that is
  not in the table, so **the list is self-limiting** — nothing to keep in step with 41 subtypes.

  **By SYMBOL and never by id**: `ModStringTable.ResolveBySymbol`. Wars of Liberty numbers
  `cStringChangeCostEffect` 42010 and nothing says another mod must — and reading it this way
  means a mod translated into Spanish yields Spanish lines for free.

  **What is refused, and why that is right:** an effect whose target is `Player` or `techAll` has
  no name for `%1s`, and the engine has no generic word to borrow (its "Player" symbols are all
  UI captions). Seven of the real deck's 155 effects land there and say nothing. Abstract unit
  TYPES get one more chance — `cStringAbstractName<Type>` — but Wars of Liberty defines no name
  for `AbstractVillager`, so those keep the internal name, which still identifies the group.

  **A card with no description is drawn as ABSENCE, never as a placeholder.** 12 of that real
  deck's 35 carry no `<RolloverTextID>` at all — and every one of them is a unit shipment whose
  title already IS the description ("8 Tigermen"), so showing only the title loses nothing. Same
  rule as "zero is absence" in the AI statistics.

- **Unit and civilization display names share ONE string-table reader — `Services/ModStringTable.cs`
  — and the reason is a bug that already happened.** Both answers are the same chain, one file
  apart: `data\civs.xml` gives a `<displaynameid>` per `<civ>` and `data\proto*.xml` gives one per
  `<Unit name='...'>`, and the id becomes text in `stringtabley` -> `stringtablex` -> `stringtable`,
  read from the canonical-English `_originals` snapshot when there is one. The trap the shared
  reader now holds once: **`XmlReader.ReadElementContentAsString` already advances**, so a plain
  `while (reader.Read())` loop around it steps over the NEXT string — which skipped every second id
  it was looking for, scattering misses that read as a bad string table rather than as a parser bug.
  **`ProtoNameResolver` differs from `CivNameResolver` in one deliberate way: an unresolved proto
  falls back to its INTERNAL name.** A civ index that resolves to nothing is a number, and printing
  it would put a value nobody can interpret into a stored match; an unresolved proto is already a
  word that identifies the unit to anyone who mods. It also reads the mod's own layer, derived from
  the executable (`age3n.exe` -> `proton.xml`), and **must not run on the UI thread the first time
  for an install** — Wars of Liberty's `protoy.xml` is 12 MB (229 ms measured, cached after).

- **User-data paths are DUAL-ROOT: the system Documents folder can be
  redirected (OneDrive Known Folder Move / moved to another drive) and the
  game's saves may live in EITHER root — don't collapse the resolution back
  to a single `GetFolderPath(MyDocuments)`.** The real-world shape (a German
  user's report, and the maintainer's own machine): `GetFolderPath(MyDocuments)`
  returns the REDIRECTED path (e.g. `...\OneDrive\Dokumente` — OneDrive uses
  localized real folder names), while saves written by the 2007 engine before
  the redirection still sit in the physical `%USERPROFILE%\Documents\My Games\`.
  `UserDataService.GetUserDataFolder` probes BOTH candidates
  (`GetCandidateUserDataFolders`: redirected first, physical second, deduped)
  via the pure `PickUserDataFolder` (first root whose folder EXISTS wins;
  neither → the redirected one, so new data follows the system convention —
  pinned by `UserDataRootTests`), logs divergence once per mod per session
  (`"User-data roots diverge..."` — the evidence a diagnostic bundle needs),
  `ListBackups` scans `<folder>.bak.*` in BOTH parents, and `RestoreBackup`
  falls back to a recursive COPY (source left in place) when the chosen backup
  lives on another volume and `Directory.Move` throws. Every consumer
  (gear menu, Properties tab, MP replay finder) goes
  through `UserDataService` — don't rebuild the path by hand. **Backups are ON DEMAND
  only.** A `UserDataAlertDialog` used to open before every fresh install that found
  pre-existing data, offering to back it up; it was removed because it interrupted the
  user right after they had already committed to installing. `MainWindow.InstallAsync`
  still calls `LogPreExistingUserData()` at that point — detection and logging with no
  UI, kept because the log line is the only record that prior data existed at install
  time, which is what a diagnostic bundle needs when someone reports losing saves.
  Don't re-add an unprompted backup dialog to the install flow. The Properties
  USER DATA tab makes this visible on purpose: it shows the resolved path
  (Consolas), an amber warning when the OTHER root also holds files, the
  backup count + latest date on the Restore row (button disabled with a
  "no backups yet" hint instead of a surprise message box), and an inline
  result line after Backup/Restore — the `createBackup`/`restoreBackup`
  callbacks are `Func<string?>` (result text or null) because the main-window
  status bar sits BEHIND the non-modal dialog; the shared cores are
  `MainWindow.CreateUserDataBackupCore`/`RestoreUserDataCore` (the gear menu
  items call the same cores).

- **A mod can get an EXCLUSIVE My Games save folder via a launch-time JUNCTION
  redirect — `Services/AoE3UserDataRedirect.cs`, gated by
  `ModProfile.UserDataRedirect` (`install.userDataRedirect` in `mod.json`).** The
  AoE3 engine writes to the fixed `My Games\Age of Empires 3\`. WoL / Improvement
  Mod ship builds that already write to their OWN `My Games\<name>` folder (so they
  need nothing — verified: those folders exist on disk next to `Age of Empires 3`).
  But some mods (**King's Return**, `age3k.exe`) write to the SHARED
  `Age of Empires 3` folder, mixing saves with vanilla. For those, `GameLauncher`
  (both `Launch` and `LaunchAndWatch`, via `ApplyUserDataRedirect`) calls
  `EnsureRedirected(profile.UserDataFolder)` right before launch — it moves the real
  `Age of Empires 3` aside (once, to `Age of Empires 3 (AoE3 vanilla)`) and makes
  `Age of Empires 3` a directory JUNCTION to the mod's exclusive folder — and calls
  `EnsureDefault()` for every NON-redirect launch (vanilla / WoL / IM) to restore the
  real folder. `App.OnStartup` also calls `EnsureDefault()` (self-heal if a prior
  session was killed mid-play). **`MainWindow.OnGameExited` calls BOTH `EnsureDefault()`s
  too, and that hook is load-bearing — this bullet used to claim "no game-exit hook
  needed" and that claim was the bug.** Restoring only on the next launcher start / next
  other launch is not a bound at all: the launcher auto-starts minimised and lives in the
  tray, so it can stay open for days. Observed on a real machine — `My Games\Age of Empires 3`
  sat junctioned at Struggle of Indonesia for four hours with the launcher running, and any
  AoE3 opened outside the launcher in that window would have written its saves into the mod's
  folder. The dashboard `Launch` being fire-and-forget is irrelevant: the 2 s
  `StartGameMonitor` already detects the exit. **Safety is load-bearing:** it NEVER deletes a real folder —
  only moves it aside + creates/removes a junction, and the junction is removed with
  `Directory.Delete(std, recursive:false)` (drops ONLY the link, never the target);
  if an aside already exists it bails rather than clobber; every op is best-effort
  try/caught so it can never block a launch. Junctions use `mklink /J` (no elevation).
  **`EnsureDefault` restores ONLY a junction it owns, and the aside folder is the proof
  — this fixed a real latent bug in BOTH redirect services.** It used to delete ANY
  reparse point sitting at the target path and only afterwards restore, if an aside
  happened to exist. Two failures in one: redirecting saves (or a game folder) to
  another drive with a junction is something users do on their own, and such a link was
  deleted out from under them; and with no aside to put back, the path was left simply
  GONE. Only these services ever create `"<name> (AoE3 vanilla)"`, so requiring it both
  proves the link is ours and guarantees there is something to restore — one condition
  closing both holes. The link target is captured before the delete so a failed
  `Directory.Move` rolls the junction back rather than leaving the path missing. Pinned
  by the `EnsureDefault_LeavesAForeignJunctionAlone` cases in both test suites — those
  are the ones that matter.
  **CAVEAT:** this touches the user's My Games — it's clean on a NON-OneDrive Documents
  (junctions inside OneDrive-synced Documents are risky); the maintainer's machine is
  physical `C:\Users\…\Documents`. Pinned by `AoE3UserDataRedirectTests` (real→junction
  →restore preserves vanilla data + isolates the mod's; idempotent; no-vanilla case).
  **King's Return catalog note (`mods/kings-return`, Beta 1.01):** KR ships as an Inno
  Setup 5.5.7 `setup.exe` (the launcher CAN'T run installers — that flow was removed), so
  the payload is the INSTALLED folder, flat, minus `_backupfiles\` and `unins000.*`: 138
  files, ~545 MB unpacked, one `KingsReturn-payload.zip` asset on
  `papillo12/Age-of-Empires-3-The-King-s-Return`, tag **`1.01`** (CRC-checked entry by entry
  against an install from the official setup). It ships NO engine, so it is
  `IsolatedFolder` over a clone. **The payload is byte-faithful EXCEPT two files, and that is
  the fix that makes the mod start at all:** KR's own 2017 `UHC.DLL` (118 KB) with
  `noAILimit` throws an uncaught C++ `int` (`0xe06d7363`) on Windows 11 while it appends KR's
  four extra AI personalities (`AIK\abbas.personality` first) — the personality array is
  asked to grow to ~27 million entries, an uninitialised stack value the old hook relies on.
  Every launch died ~15 s in, right after the TAD intro starts; that is why the Sep 7 2026
  entry was pulled (12 identical crashes in the Application log). Dropping `noAILimit` lets
  it start but loses KR's four civilizations. The `1.01` payload therefore ships the newer
  `UHC.DLL` Wars of Liberty uses (1,187,840 bytes) and a `Startup\uhc.cfg` of just
  `noAILimitV2` — verified in a real skirmish with the new civs listed. LAA is NOT the cause
  (measured: 574 MB peak with the old DLL). Four facts measured in its binaries decide the
  manifest:
  (1) **`age3k.exe` is ALSO Knights and Barbarians' exe**, so neither the probe nor the
  marker may be the exe — probe `data\protok.xml`, marker `art\KingsReturn` (neither exists
  in K&B or base TAD). (2) **The exe is UHC but its `Startup\uhc.cfg` enables only
  `noAILimit`, not `ignoreRegistryPath`**, so it resolves content through the TAD registry
  key exactly like a stock exe → `privateSetupPath: true` (K&B runs from any folder because
  ITS `uhc.cfg` sets `ignoreRegistryPath`; adding that line to KR's file was rejected —
  it modifies the author's payload). (3) **The My Games path is hardcoded**
  (`My Games\Age of Empires 3\Savegame` in the exe) → `userDataRedirect: true` with
  `userDataFolder: "King's Return"`. (4) It ships its OWN `k` tables, so the base `y`
  files are identical for every player → `multiplayerProbeFiles` = `protok` / `techtreek` /
  `stringtablek`. It also replaces three UNSUFFIXED base files (`data\protounitcommands.xml`,
  `data\abilities\abilities.xml`, `powers.xml`) — harmless in a clone, and none has a `.XMB`
  twin in base TAD, so no `supersedeCompiledXml`. The tag `1.0.0` release still holds the
  untouched payload with the old `UHC.DLL`; nothing should point at it.
  **Correction (2026-10-27, checked against the GitHub API): the release layout above no longer
  holds.** `/releases/tags/1.01` returns 404. The repo's only release is tag `1.0.0`, named
  "1.0.1", carrying `KingsReturn-payload.zip` (393,629,659 B), and its zip directory shows the
  CORRECTED pair (`UHC.DLL` 1,187,840 B, `Startup\uhc.cfg` 13 B). The catalog still says
  `approvedReleaseTag "1.01"` with `followLatest: true`, so installs work only once the
  latest-release lookup has resolved `1.0.0`; when that lookup fails with nothing cached, the
  install stops before the dialog with a 404 (no download is wasted). **Fixed in the catalog
  checkout on 2026-11-18** (`approvedReleaseTag` → `1.0.0`); it reaches players once the maintainer
  commits it there.
  **Enhanced Legacy Edition catalog note (`mods/enhanced-legacy-edition`, 3.0):** ELE ships a
  manual-install zip whose files live in `Art\~ELE` / `Data\~ELE` / `Sound\~ELE`, and runs
  through `age3e.bat`, which moves every loose item of those three folders aside, pulls ELE's
  out, starts `age3e.exe` and undoes it all on exit. **The payload is the "permanent install"
  the bat itself documents instead** — the `~ELE` contents one level up, launched as
  `age3e.exe` directly — and `age3e.bat`, `age3eutil.bat` (the Asset Configuration Utility)
  and `ELELauncher.exe` are LEFT OUT, because running any of them would move folders and undo
  that layout. Consequence, and a decision: the map set is fixed to the multiplayer-compatible
  one the zip ships (`RME` active, `RME-SP` inactive), which is also why `Data\~ELE\resources.xml`
  is not shipped — the bat hides it in that mode. ELE requires **ESOC Patch Unchained 9.0.0.1**
  (an Inno installer in the zip); measured with innoextract, `age3e.exe` loads only `UHE.dll`
  (ESOC's UHC, renamed) and `uhe.cfg`'s `customSyscalls UHCPluginESOC.upl` from it — no
  `ESOCP*.dll`, no `DataPF*.bar` — so the payload carries `UHCPluginESOC.upl`, `ESOCP1-3.dll`,
  ESOC's root `ui\` and `RM3\groupings`, and drops ESOC's own executables, bars and map
  folders (~600 MB). `uhe.cfg` has `ignoreRegistryPath`, so no `privateSetupPath`; the exe
  hardcodes the shared `My Games\Age of Empires 3`, so `userDataRedirect` to
  `Enhanced Legacy Edition`. Packaged with `package-mod-payload.ps1 -NewOnlyDir Sound`: the
  8,084 "changed" sound files were only ELE's ENGLISH voices against a Spanish reference
  install, so each player keeps their own language and the payload is one 1.83 GB asset.
  `defaultkeymap.xml` is identical to stock and is dropped, so `supersedeCompiledXml` would
  remove nothing and is not set. Smoke-tested from a clone before upload: reaches the menu,
  Americans and Maltese listed, clean exit.
  **Age of Dynasties (Remake) catalog note (`mods/age-of-dynasties-remake`, Theta):** ships as a FreeArc GUI
  self-extractor (UPX stub + `ArC\x01` archive). Its methods (`rep`/`lzp`/`ppmd`/`grzip`) have no
  Python decoder and the SFX ignores unarc-style command lines, so it was extracted by running it by
  hand into an empty folder: 640 files, 178 MB, one ~95 MB asset, none of them equal to a base-game
  file. It is ADDITIVE, like Napoleonic Era: `age3s.exe` is the stock `age3y.exe` (same link
  timestamp, same three TAD-key sites) with its file names hex-edited to a `z` set (`datapz.bar`,
  `protoz`/`techtreez`/`StringTablez`, `RMZ\`, `AI4\`, `gamez.con`) plus one code patch that
  enumerates `AI4\*.personality` relative to the WORKING directory. So it is not UHC and needs
  `privateSetupPath`, and launching with the exe's folder as working directory is load-bearing. Its
  `stringtablez.xml` sets `cStringLuaFolder` to `My Games\Age of Dynasties\`, and that string is
  what decides the user-data folder (the `My Games\Age of Empires 3\Savegame` strings in the exe
  are the Game Explorer GDF resource, not the save path), so `userDataFolder` is declared and there
  is NO `userDataRedirect`. King's Return's string table keeps `Age of Empires 3`, which is why it
  needs the redirect. The exe also asks for `avi\logosz.bik`, `avi\Age3_zpack.bik` and
  `RMZ\mapgamekez.xml`, which the mod never shipped; a canonical install lacks them too. Probe
  `data\protoz.xml`, marker `DataPZ.bar` (never the exe). It ships its own `.xml.xmb` twins and
  base TAD has no `z` tables, so no `supersedeCompiledXml`. Launches with `+noIntroCinematics`,
  like King's Return and ELE.

- **Hundred Days catalog note (Beta 0.1.0 + Improved HD AI, 2026-10-25).**
  The original mod supplies English additions in `data/randommapstringso.xml`, but NO
  `stringtable*.xml` replacements. Cloning Spanish AoE3 therefore leaves Spanish menus even
  after removing every loose XMB — measured again with a verified fresh process. The normalized
  payload includes the three original ENGLISH base tables (`stringtable.xml`, `stringtablex.xml`,
  `stringtabley.xml`) from the maintainer's Complete Collection installer, with provenance and
  SHA-256 recorded in `publish/hundred-days/english-base/provenance.json`. Declare
  `install.supersedeCompiledXml: true`: the normal installer then removes exactly their THREE
  inherited compiled twins and keeps the other nine loose XMB plus every compiled file inside
  `DataPO.bar`. Adding the English XML AND removing their stale twins are both necessary.
  The corrected payload has 207 files, SHA-256
  `45f7d98c1b88a51b986e33163b044fbe08d3d594080ae36f2da42649c09e4816`.
  The maintainer published it at `papillo12/hundred-days`, tag `beta-0.10` (not the
  originally planned `papillo12/HundredDays` / `0.1.0-beta`). Keep that exact repo/tag
  in the catalog; the asset name remains `HundredDays-0.1.0-beta-payload.zip` and
  `userdata.zip` is a separate asset on the same release. GitHub's published digests match.
  A fresh launch showed English main/single-player menus and home-city dialog. The mod's wiki
  documents fixed home cities per nation and tactics represented by decks; differences from
  vanilla customization are intentional, not by themselves a bug. Full skirmish/AI validation
  was not completed. Never use another mod's modified base stringtables
  as the English source, and do not apply this language normalization to unrelated mods.

- **Fire and Reform DE catalog note (Beta 1.0, 2026-10-25).**
  The original `beta1.0.rar` (SHA-256
  `9db67d1396a9fca3d529d8bd8664bc4c6bbb835b38386f761441e48257709f2f`)
  was installed through `NativeInstallService` into an isolated clone; all 8,240
  packaged files passed `VerifyService`. Its `age3y.exe` imports `UHC.dll`, but
  `Startup/uhc.cfg` does NOT enable `ignoreRegistryPath`: use `privateSetupPath`.
  `cStringLuaFolder` still names the base game's shared My Games folder, so also
  use `userDataRedirect` with `userDataFolder: "Fire and Reform DE"`.
  The README requests replacing `AI3`; the clean TAD reference's 14 personalities
  are all supplied by the mod, plus eight additions. Preserve the supplied XMB
  files and leave `supersedeCompiledXml` off (this is an overlay distribution).
  **The original DLL/config crashes before the menu on Windows 11 with
  `0xe06d7363`**, like the old King's Return report above; that similarity is a
  hypothesis, not proof of the cause. The maintainer then approved the WoL UHC
  replacement plus `noAILimitV2`: the game log reports startup complete (15.93 s),
  but desktop control was stopped and no skirmish / multiplayer check completed.
  The maintainer accepted leaving it there. The corrected payload is
  `release/FireAndReform-beta1.0-win11.zip` (only the DLL and cfg differ); the
  original ZIP is preserved. The corrected payload is published at
  `papillo12/FireAndReform`, tag `beta-1.0`, SHA-256
  `8872192388310f416a8d63f52561f811773b43c3bb1fefc0f9213bd939ba7d6f`.
  The catalog submission is `Gorgorito12/aoe3-mods-catalog#18`, with the payload
  host corrected in #19 to the maintainer's supplied release; local packaging
  evidence remains in ignored `publish/fire-and-reform/`. The game is in Chinese;
  "Definitive Edition" here names the mod, NOT the 2020 AoE3 game.
  On 2026-10-26 a conventional silver-letter variant was rejected: the maintainer
  wanted the same blue/gold logo or a faithful HD enhancement. A built-in image
  edit now uses the PREVIOUS blue/gold icon as reference, preserving blackletter,
  wording and bright gold/red III. Unmodified output is 1254x1254; local catalog
  export is 1024x1024 RGBA, 1,001,277 bytes, SHA-256
  `ad9e26bbcd1843f813a3763e2208c46bb8c7baf8fb95c98b36f789eb924df53c`.
  This is an enhanced derivative. The 1 MiB cap required 128 RGB colors while
  preserving resized alpha; full-color source remains untouched. Exact prompt,
  source, comparison and proof: `publish/fire-and-reform/art-sources/icon-hd/`.
  The rejected version remains in `icon-legibility/`; its generator is disabled.
  Use `export_hd_icon.py`. Catalog validation and actual loader/WPF decoding
  passed; manifest/banner/hero/payload unchanged, no game launch or Git publishing.

- **Age of Empires 1: HD Edition integration note (2.0, 2026-10-26).**
  The maintainer's `AoE3AoE1MOD.zip` matches the official ModDB release's MD5
  `33375dbfb79fa6384bb9dc8bb7c4fc86` and size (318,390,198 bytes); SHA-256 is
  `7628366ff46e73b81eb152ddc110812fe4f503b0179f9b31031682b00cab1e3a`.
  Work and the staged `mods/aoe1-hd-edition` entry live under ignored
  `publish/aoe1-hd-edition/`. Use `IsolatedFolder`, `age3y.exe`, probe
  `AoE1ModVersion.txt`, marker `art/50by50s/assy_brz_hse.ddt`. Its UHC config
  enables `ignoreRegistryPath`, so NO `privateSetupPath`. Its `cStringLuaFolder`
  names the shared AoE3 saves: use `userDataRedirect` with `userDataFolder`
  `Age of Empires 1 HD Edition`. Seed `userdata.zip` on every release: 18 files
  for nine custom maps, plus the folder skeleton. The earlier count of twenty
  included directory entries. Preserve the author's nested inert folders rather
  than promoting their files into active paths. The payload's active game files
  are the CONTENTS of the outer `bin`, at the ZIP root.
  `supersedeCompiledXml: true` removes three inherited loose XMBs (`protoy`,
  `techtreey`, `stringtabley`); keep every compiled file the author supplies.
  The original UHC/noAILimit crashed before the menu on Windows 11 with
  `0xe06d7363`; disabling ONLY noAILimit reached the menu. The corrected payload
  replaces ONLY UHC.dll with WoL's 1,187,840-byte DLL (SHA-256
  `c070d138c2b4ead70ef07f44dae57a6667ffc53b59a178ddade39db48e01efb2`)
  and changes noAILimit to noAILimitV2, retaining the other three options.
  `AoE1HDEdition-2.0-win11-payload.zip` SHA-256 is
  `4e79fa222d4c9f27512a6fb19b63c8e786060e52ce8dc62fb5d8950d7488295c`;
  `userdata.zip` is `2766d4b3a65dd1ebe2085da29e72f2fc301c4d3e33b1c0e51e1e7acb6da52b83`.
  Original distribution and unmodified payload are preserved separately.
  Native install verified 4,919 files; schema, images, byte parity, seed preservation
  and 60 relevant unit tests passed. Corrected build reached menu, LAN entry and
  new-home-city dialog. The maintainer stopped further game testing: no completed
  LAN match, gameplay, AI or original-build peer compatibility is claimed. The
  AUTHOR calls v2.0 multiplayer-only; enable Custom Maps and create a fresh city.
  The maintainer published the release at `papillo12/AgeofEmpires1-HDEdition`,
  tag `2.0`. GitHub's asset sizes and SHA-256 digests match both prepared ZIPs.
  `bind_release.py` filled the catalog's real repo/tag and pinned the corrected
  payload URL/hash; the entry and its images were copied to the local sibling
  catalog's `mods/aoe1-hd-edition/`. The maintainer explicitly handles commits:
  no commit, push, catalog PR or Git synchronization was performed.

- **The Ancient Age integration note (TAA-0.1.1 / Alpha 0.1, 2026-10-26).**
  The supplied RAR is SHA-256
  `b5f72bbfdbdc2105c7691a99b711b23cd4e78032e57ef98326968d07eecab523`.
  It ships no executable or UHC: use the player's cloned `age3y.exe`,
  `IsolatedFolder` + `privateSetupPath`, and `userDataRedirect` to `The Ancient Age`.
  Probe `data/RomanHC.xml.xmb`, marker `data/HellenesHC.xml.xmb`. The README and
  observed menu say Alpha 0.1; the input archive is named TAA-0.1.1. Describe the
  Romans and Hellenes available in this alpha, not the five planned civilizations.
  Seed the six files from the original `My Games/Age of Empires 3` tree (Germania
  XML/XS plus four home-city files) with `userdata.zip`, never overwriting saves.
  **Compiled tables are the mod's actual data:** multiplayer probes must name its
  `protoy.xml.xmb`, `techtreey.xml.xmb`, and `stringtabley.xml.XMB`, not inherited XML.
  **The initial install reached the menu but showed SPANISH; keeping the author's
  English XMB alone was insufficient.** Three Spanish XML tables and two Spanish
  base XMBs were inherited from the clone. The normalized payload adds the verified
  original ENGLISH `stringtable.xml` and `stringtablex.xml` from the Complete
  Collection installer provenance cached by Hundred Days, plus `stringtabley.xml`
  decoded losslessly from TAA's OWN XMB (30,213 strings). Never replace TAA's y table
  with vanilla/Hundred Days text. All original mod files, including XMBs, are kept.
  Enable `supersedeCompiledXml`: it removes ONLY the two inherited base stringtable
  XMBs because the payload supplies y's compiled twin. Its MP fingerprint is unchanged.
  Final `TAA-0.1.1-payload.zip` has 1,045 files, SHA-256
  `8d7a19211751943b2ddb2d5809d87b6316c5573f857b44a64c94fb604dbb0013`;
  `userdata.zip` is `edb88d51685fca6d4b3318e77dcf6cd45aa3b6be39dbb2aad01fa9ea73dfc482`.
  Native verification, seed preservation, schema/images, English XML parity and
  100 relevant tests passed. The first opening reached a Spanish menu. After the
  correction the maintainer explicitly requested another opening: the menu was
  visually verified in English (Single Player, Multiplayer, Help and Tools, Exit).
  No match was tested. A hidden watcher restores the save junction when that review
  session closes; the game was left open at the maintainer's request.
  Hash snapshots prove all 11,405 stock files and seven vanilla user files unchanged;
  the vanilla save-folder junction is restored. Work, provenance and staged catalog
  entry live in ignored `publish/the-ancient-age/`. The maintainer published both
  ZIPs at `papillo12/The-Ancient-Age`, tag `Alpha-0.1`; GitHub's asset sizes and
  SHA-256 digests match the English-corrected payload and userdata above. The
  finalized entry, with explicit payload URL/hash, is copied to the sibling local
  catalog's `mods/the-ancient-age/`. No commit, staging, push, PR or Git
  synchronization was performed; the maintainer handles commits.
  The initial AI-generated catalog images were rejected and replaced with crops of
  the ORIGINAL `loading1024y0.ddt` battle illustration for hero/banner. The 256px
  icon uses the original helmet from `splashy.bmp`, with a hand-traced alpha mask
  removing the parchment and ordinary Lanczos resize; no reconstruction, synthetic
  details or sharpening. Exact masks/crops and hashes are recorded in
  `publish/the-ancient-age/art-original/` provenance JSONs; no payload/release changed.
  The maintainer later chose banner option 3: a conventional 1200x300 crop of
  TilanusCommodor's original ModDB `Hellenic Photoshooting` (`bonusbeta.png`, 2012).
  Its source, hash and crop are in `art-original/banner-selection.json`; the old
  battle banner is preserved in `art-original/banner-before-hellenes/`. The new
  banner is copied to the local catalog and the catalog ZIP regenerated; icon,
  hero, manifest and release assets are unchanged. No AI generation was used.

- **The Ottoman Empire integration note (1.01, 2026-10-26).**
  The supplied `The_Ottoman_Empire.rar` matches the official ModDB release's size
  (129,870,065 bytes) and MD5 `b24c0b635ec96b451a3f2c4ff7cb4888`; SHA-256 is
  `5a356c34f04eee45ef57a9251313a6aa85b06fb606ea961d5b87fb18836300e7`.
  Work, original archive, provenance and the staged entry live under ignored
  `publish/the-ottoman-empire/`. Use `IsolatedFolder`, the player's `age3y.exe`,
  `privateSetupPath`, and `userDataRedirect` to `The Ottoman Empire`. Probe
  `Art/ui/techs/otto/mimar.ddt`, marker `Art/units/wardogs/kangal.gr2`; both were
  absent in the existing installs checked. Preserve the author's y XML AND XMB;
  multiplayer probes name the three original `protoy`/`techtreey`/`stringtabley`
  XMBs. Add only the verified original English base/x stringtables cached by
  Hundred Days; `supersedeCompiledXml` removes exactly their TWO inherited XMBs.
  All 312 supplied XMBs and 49 mod sounds are preserved. Exclude the external
  modloader EXE, `knb.dll` and three INF files; keep them in the original RAR.
  No user files to seed, so no `userdata.zip`. The existing packager omits three
  stock-identical splash textures; all 1,935 author files remain unchanged in
  the work copy. Final `TheOttomanEmpire-1.01-payload.zip`: 1,934 files,
  144,391,579 bytes, SHA-256
  `dada2a91ce1e6346ab79afab99d767dc6b20993cf02c9f13178a90600aa922e4`.
  Native install/verify, installed byte parity, schema, WPF image loading and
  92 relevant tests passed. One opening reached an English menu and exited
  normally; no match or gameplay-content check was performed. The menu retains
  TAD's appearance. Vanilla saves were restored; hashes of all 11,405 base bin
  files, 21 directx/msxml files and seven vanilla user files stayed unchanged.
  Icon/banner use conventional crops/resizing of original DDTs (loading y1 banner,
  original Ottoman flag alpha icon), with provenance. The hero first used loading
  y2 and a conventional crop without its logo/frame. The maintainer then explicitly
  requested HD while retaining the essence AND logo: the final 1920x1080 hero is
  an AI-enhanced derivative of the original logo-bearing artwork, made with the
  built-in image tool. Do not describe it as untouched original pixels. References,
  prior versions and exact prompt are preserved in `art-original/hero-before-reframe/`,
  `art-original/hero-before-hd/` and `art-hd/`. Only the catalog hero changed.
  The maintainer published the ZIP and SHA256SUMS at `papillo12/The-Ottoman-Empire`,
  tag `1.01`. GitHub's digests AND direct downloads match the prepared files.
  The final entry uses `GitHubReleases` with explicit payload URL/hash, and its
  four files were copied to the sibling catalog's `mods/the-ottoman-empire/`.
  Schema, images and launcher loading passed again; no second game opening.
  No launcher code, UHC, staging, commits, pushes, PRs or Git synchronization.

- **AoE3 Unleashed Reloaded integration note (1.013b, 2026-10-26).**
  The supplied RAR matches the official RomRomRya release: 18,324,428 bytes,
  MD5 `a21b145d7f2bd841c406f168f133c5a8`, SHA-256
  `3e44e61058306ddcc0d4df67db1b269105111ac8e677d908b860b3ac95fba09f`.
  Work and staged `mods/aoe3-unleashed/` live under ignored `publish/aoe3-unleashed/`.
  It supplies no executable or DLL: use `IsolatedFolder`, the player's cloned
  `age3y.exe`, `privateSetupPath` and `userDataRedirect` to `AoE3 Unleashed Reloaded`.
  Probe `art/ui/home_city/hc_civ_british.ddt`, marker `Sound/cannonshot4.wav`, both
  absent in the other installs examined. MP probes are its original three y XMBs.
  Preserve all 532 author files, including 138 XMBs and 51 sounds; do not use
  `NewOnlyDir Sound`, because replaced firearm effects are intentional. The y XML
  and XMB each contain 29,803 strings with 633 differing IDs; preserve BOTH byte
  for byte, never replace either with vanilla text or regenerate one from the other.
  Add only the two verified English base/x stringtables cached by Hundred Days;
  `supersedeCompiledXml` removes exactly their TWO inherited XMBs. Its homecity
  XMBs are game data, not saved player cities: no `userdata.zip`.
  `AoE3UnleashedReloaded-1.013b-payload.zip`: 534 files, 23,021,906 bytes, SHA-256
  `b68bb5b2191abb96f377128ed5b21eb85a7eb18092a1e0408a6588687f6052af`.
  Native verification, source parity, schema, WPF image loading and 92 relevant
  tests passed; the Windows build has 0 warnings/errors. The first opening was
  interrupted by the user's physical Escape in Computer Use. A second opening
  was explicitly requested, reached the English main menu and exited normally;
  separate guards/logs preserve both runs. No match/AI/balance/LAN test is claimed.
  Vanilla saves were restored; hashes of 11,405 base bin files, 21 directx/msxml
  files and eight vanilla user files remained unchanged after both openings.
  The initial tower-crop icon and gameplay artwork were rejected. Corrected
  icon uses the author's complete unversioned `unleashed2.png` title artwork,
  found via the official ModDB article RSS. The maintainer then swapped roles:
  hero now crops the historical battle header from RomRomrya's Nexus mod page
  to 16:9; banner places the complete original title artwork on the right over
  a conventionally blurred/darkened crop of that header. No generation or
  redrawing; the 1400x400 header is conventionally cropped/scaled, not native HD.
  Inspected all 532 archive files: 295 DDTs, 284 decoded and visually reviewed,
  eleven unsupported wall bump/normal maps. Gameplay icons exist (technologies,
  shipments, surgeon) but no dedicated Unleashed emblem or ICO/EXE/DLL was found.
  Keep the verified author cover icon; proof/contact sheets in
  `art-original/game-icon-review/`. Prior artwork/provenance/hashes remain in
  `art-original/before-branding-correction/` and `before-role-swap/`.
  Revalidated schema/images and WPF,
  rebuilt the submission ZIP and replaced only the three catalog images;
  manifest and payload SHA remain unchanged. Public release
  `papillo12/Age-of-Empires-3-Unleashed` tag `1.013b`: the ZIP and SHA256SUMS
  downloads match the prepared bytes and GitHub digests. The entry now uses
  `GitHubReleases` with pinned repo/tag/payload URL/SHA-256. Revalidated the
  schema, payload and WPF loading, regenerated `catalog-submission.zip`, and
  copied all four entry files byte-identically to the sibling catalog's
  `mods/aoe3-unleashed/`. Proof: `public-download-verification.json` and
  `catalog-copy-verification.json`; no additional game opening for metadata.
  No launcher code, UHC, staging, commits, pushes, PRs or Git synchronization.

- **Italy and Africa Expansion HD integration note (2.0, 2026-12-25).**
  Camo90's `IAAHD2_setup.rar` from ModDB: 1,077,647,797 bytes, MD5
  `7183e6ff66e66edc0ab78d28f96ae529`, SHA-256
  `d77577b8a488dcebf6f146a84bcddf3564b52675bc471cd116ec1e3108b6294b`. The
  installer was unpacked with 7-Zip and never run: 5,205 files.
  Its `age3y.exe` (`d21d0173...`) is the "stock + UHC loader" build of Knights and
  Barbarians, 16 bytes away from WoL's, and the installer does NOT bring the
  `UHC.dll` it needs: the author asked for the Unhardcoded Patch apart. The payload
  adds WoL's `UHC.dll` (`c070d138...`) and `Startup\uhc.cfg` with `noAILimitV2` and
  `ignoreRegistryPath`, so it needs neither `privateSetupPath` nor an elevation.
  **The dates of the files are part of the mod:** it ships XML tables of August 2020
  beside XMBs of May and June, and the game reads the newer of the two. Proven in the
  game with a different save-folder name in each table: it created the XML's. Keep the
  dates in any repack; no `supersedeCompiledXml`.
  **The 17 African and Italian maps are not in the normal map list.** They show under
  "Custom Maps", and only when they are in `My Games\<folder>\RM3`, so `userdata.zip`
  carries copies of the mod's own 34 files (`.xs` + `.xml`). `africanmaps.set` stays
  out: it names `CongoBasin`, `RiftValley` and `SouthAfrica`, and the files have a space.
  `ItalyAfricaHD-2.0-win11-payload.zip`: 4,604 files, 1,246,739,619 bytes, SHA-256
  `6e35926447c8ab6ce1a139c3eca19cf296e2e9d07042ad30a844cef78a030bb1`; `userdata.zip`:
  150,698 bytes, SHA-256
  `0cdf78f4309bebf59ced2236d08495b14c6c1e1cc7529e59721ef310ba28dcf7`.
  The 603 files left out are identical to the base game.
  Tested with the launcher's own code in a throwaway folder: install, verify (0 missing,
  0 corrupt), seed (a file already there is kept) and uninstall. In the game on Windows
  11: English menu, the eight new civilizations (Papal State, Padanians, Swedes, United
  States, Mali, Ethiopians, Ashanti, Zulu) and a Zulu skirmish on African Savanna against
  three AIs. NOT tested: the campaign, multiplayer, a whole match. The 10,192 files of the
  base `bin` and the vanilla saves kept their hashes.
  Two later files of the author on ModDB were not at hand and are NOT in the payload: a
  `techtreey.xml` of 2020-08-28 (German heavy cavalry upgrades, banks) and "Homecity
  files" (`userdata.exe`, home cities and maps).
  Pictures: the hero and the banner are Canaletto's "Bucentaur's return to the pier by the
  Palazzo Ducale" (public domain, Wikimedia Commons), the painting of the mod's own
  `loading1024y2.ddt`, in high resolution; the icon is the emblem of `loading1024y0.ddt`.
  No licence nor permission of the author to host it again was found.
  A trap for whoever tests like this: `NativeInstallService.TempDirectory` is shared by
  every launcher of the PC. A test install without its own `TEMP`/`TMP` wiped the payload
  the maintainer's launcher was installing, which then blamed the antivirus.

- **UHC decides the install model: a mod's `.exe` locates its `.bar`/data by the
  registry `setuppath` UNLESS it's UHC-patched (then it uses the working directory).
  This is the root rule behind why `IsolatedFolder` works for some mods and not
  others — get it wrong and the game either fails to load or launches VANILLA.** UHC
  ("Unofficial Hotfix / extension hack" applied onto the game exes — confirmed by
  modder Mandos/Improvement Mod) is what lets a mod run from ANY folder. WoL,
  Improvement Mod and ESOC ship UHC-patched exes (`age3y.exe`/`age3m.exe` read the
  launch **working directory**) → the launcher's `IsolatedFolder` clone-and-launch
  model works. A mod that ships the **stock** exe (no UHC) reads the registry
  `setuppath` (the TAD key `HKLM\…\Age of Empires 3 Expansion Pack 2\1.0\setuppath`,
  = the real `…\bin`), NOT the working dir → an isolated clone loads the base game's
  content, not the mod. **Empirically confirmed** (Napoleonic Era's `age3n.exe`: the
  isolated install said "Could not load DATAPN.BAR" until `setuppath` was pointed at
  its folder; Struggle of Indonesia's `age3y.exe` is byte-identical to the stock exe →
  no UHC). We CAN'T add UHC ourselves (needs a custom exe → forks multiplayer
  compatibility with the original mod's players). So NON-UHC mods use one of two models
  by whether they're ADDITIVE or REPLACEMENT:
  **(1) Additive non-UHC mods CAN go `InPlaceOverlay` into the real AoE3 — but this is
  NOT what Napoleonic Era ships, and the distinction is worth reading before you trust
  the model.** An additive mod brings its own exe + suffixed files that don't collide
  with the base `y` ones (NE: `age3n.exe`, `DataPN.bar`, `data\proton.xml`, `RMN\`,
  `AIN\`, `triggerN\`, `loading*n*.ddt`), so overlaying them where `setuppath` points
  makes the mod load with the registry **UNCHANGED** → TAD and the mod coexist, nothing
  global touched. That is the layout NE's official Inno installer produces, and it is why
  this was the original plan for NE. (In the Steam layout `…\bin` holds EVERYTHING —
  `data\`/`RM\`/`AI\`/`Sound\`/`loading*.ddt` are all inside `bin\`, so all of NE's files
  map into `bin\`.) Uninstall stays safe here: an `InPlaceOverlay` manifest is
  `ClonedAoe3=false`, so `UninstallService` removes only the mod's net-new files.
  **NE was nonetheless moved to `IsolatedFolder` + `privateSetupPath` (2) once the
  patcher existed**, and the catalog is the authority (`mods/napoleonic-era/mod.json`:
  `type: IsolatedFolder`, `privateSetupPath: true`). The reason is that additive-vs-
  replacement is the WRONG axis for this decision: what actually decides it is whether
  the exe resolves content through the **registry key** or through its **working
  directory**. A non-UHC exe reads the key, so the moment the mod lives in its own
  folder — for ANY reason, collisions or not — it needs a key of its own. Writing into
  the player's real AoE3 was the thing worth avoiding. So: **`InPlaceOverlay` is a valid
  model, but no shipped mod uses it today** — don't "fix" NE back to it on the strength
  of the paragraph above.
  **(2) Replacement non-UHC mods → `PrivateSetupPath` (patch the key name inside the mod's
  own exe). This SUPERSEDES the `SetupPathRedirect` junction described below, which is kept
  only so an install made by an older build still gets its `bin\` restored.**
  `Services/SetupPathPatcher.cs` (gated by `ModProfile.PrivateSetupPath` /
  `install.privateSetupPath`) rewrites the registry-key string inside the install's OWN copy
  of the executable to name a key belonging to the mod, and creates that key with
  `setuppath` = the install folder. Nothing global moves: vanilla keeps its key and its
  folder, both stay playable at once, and an abrupt exit leaves nothing to restore — which is
  the whole reason it replaced the junction (the maintainer rejected having `bin\` renamed
  while playing).
  **The flag is REFUSED outside `IsolatedFolder`, in BOTH `ModRegistry.ProjectToProfile`
  (dropped at projection, logged) and `NativeInstallService.ApplyPrivateSetupPath` (refused at
  use).** For an `InPlaceOverlay` the install folder IS the player's own AoE3, so the patcher
  would rewrite their BASE-GAME executable, break its signature and repoint vanilla at the mod's
  key — reachable from nothing worse than a catalogue typo, and not undoable by the player. The
  docs asserting the two are exclusive is not a guard; these two are.
  **The `displayName` is validated BEFORE the download** (`MainWindow.InstallAsync`, beside the
  elevation gate; `SetupPathPatcher.MaxModNameLength` = 33 → `StatusInstallSetupPathBadName`):
  the patch runs at the END of the install, so an unusable name would otherwise clone AoE3,
  download several GB and only then abort — reporting "the mod was NOT installed" with ten
  gigabytes sitting on disk. And `PatchExecutable` writes `<exe>.patching` then
  `File.Move(overwrite:true)` rather than rewriting in place: for a mod whose exe comes from the
  clone (SoI) a torn write is unrecoverable, because Repair only re-lays the overlay.
  **Measured on the real binaries, don't re-derive:** the key
  `Software\Microsoft\Microsoft Games\Age of Empires 3 Expansion Pack 2\1.0` occurs at
  **exactly 3 sites** — one ANSI (`8272016`) and two UTF-16 (`8009984`, `8626656`) — and is
  **72 chars**, the hard ceiling on the replacement (so `displayName` is capped at 33). Three
  OTHER keys (vanilla, WarChiefs) are deliberately left alone; the vanilla one is only 54
  chars, so patching those too would tighten the ceiling. **Four invariants:** (a) the private
  key must clone **every value** of the base key, not just `setuppath` — writing only the path
  makes the game demand the 25-character product key, because the licence check reads `pid` /
  `digitalproductid` / `doublehash` from the SAME key, and two of those are `REG_BINARY` so
  each value keeps its original kind; (b) the engine reads **HKLM only** — HKCU was tried and
  ignored, so writing the key needs elevation. **The key is written ONCE**: `EnsurePrivateKey`
  early-returns on `IsPrivateKeyCurrent` (read-only: key exists, `setuppath` matches, carries
  every value name the base key has), so the player is asked for admin at install and never
  again on a Repair/Update. That predicate is also what the elevation guard keys off —
  `MainWindow.PlanPrivateKeyWrite` (the key still to write, or null), consumed by
  `EnsureInstallWritableOrElevateAsync(writeProbe, installFolder, profile, resume)`, which
  `InstallAsync` and both `RepairInstallAsync` sites call. **Keep that rule in the one helper**:
  it lived only in `InstallAsync` at first, and because a Steam library folder is writable the
  repair path sailed past the folder check and threw at the HKLM write — *after* the multi-GB
  download, as a raw non-localized .NET message.
  **⚠ A WRITABLE FOLDER NEVER RESTARTS THE LAUNCHER FOR THE KEY** (`ElevationService.Decide`,
  pinned): when only the key is missing, Windows is asked for that one write — the launcher runs
  ITSELF elevated as a headless helper, `Aoe3ModLauncher.exe --write-private-key "<key>"
  "<folder>"` (`Services/PrivateKeyHelper.cs`), waits for it (`ElevationService.RunSelfElevatedAsync`,
  off the UI thread because `runas` blocks until the consent prompt is answered) and carries on
  unelevated with every choice the player made. It used to restart the whole launcher elevated:
  the install dialog's choices were lost, the player had to press Install again, and the rest of
  the session — the game included — ran as administrator. Worse, the prompt it showed
  (`DlgElevationRequiredBody`, now gone) said "Wars of Liberty is installed in a protected folder…
  to apply updates" for every mod and every reason, so an Age of Dynasties install that only needed
  its key read as if choosing to copy settings FROM Wars of Liberty had asked for admin. The two
  reasons now have their own themed prompts naming the mod: `DlgPrivateKey*` (the key, no restart)
  and `DlgElevationFolderBody` (a folder this account cannot write — still a full restart). The
  helper is dispatched as the FIRST statement of `App.OnStartup` — before the mutex (it would
  otherwise forward "show" to the running launcher and exit having done nothing), the log rotation,
  the junction self-heals and the data folder — and silences the log
  (`DiagnosticLog.DisableForHelperProcess`): two processes appending to one file lose batches, and
  an over-the-shoulder elevation may be another Windows account. Its arguments are validated as if
  hostile (`IsAllowedKey`: exactly `PrivateKeyFor(<name>)`, never a base-game key, no quotes;
  `IsAllowedSetupPath`: absolute and canonical) and only HKLM is written — the per-user EULA marker
  stays with the unelevated launcher at the end of the install. The launcher re-reads the key
  afterwards whatever the exit code said; the base game's own key is checked BEFORE prompting
  (`SetupPathPatcher.BaseGameKeyExists`), since without it no key can be created. A key whose name
  cannot cross a command line falls back to the full restart (`DlgPrivateKeyRestartBody`).
  `ElevationService.ResolveSelfLaunch` replaced the old `.dll`→`.exe` swap, which never ran: under
  the `dotnet X.dll` smoke test the process path is `dotnet.exe`, so both the helper and
  `RelaunchElevated` now start the apphost beside the assembly (or `dotnet "<dll>"`), never the
  bare host with launcher arguments. A cancel AFTER the helper ran leaves an orphan key pointing at
  a folder with no manifest — harmless (it reads as stale and is reused next time). A mod's
  uninstall without admin still skips the HKLM delete (`RemovePrivateKey` logs and moves on); such a
  key is a LEFTOVER, and the launcher's OWN uninstall now removes leftovers through the helper's
  second verb, `--remove-private-key "<key>" …` (`Services/PrivateKeySweep.cs`, 2026-10-28). A key
  is a leftover only when ALL hold: its name is one a catalogue mod's install could have been given
  (`SetupPathPatcher.CandidateKeys` — the SAME list `ChooseKey` walks, extracted so the two cannot
  drift), no live manifest names it (`PrivateSetupPathKey`, read only when something already looks
  like a leftover), it has an absolute `setuppath` that is PROVABLY gone (`ProbePath`: "not found" on
  a present drive — access denied, another account's folder or an unplugged drive all keep it), and
  its `pid`/`digitalproductid`/`doublehash` equal the base key's (`LicenceValuesMatch`: a key with
  other values was not cloned by the launcher). `IsInvocation` recognises BOTH verbs — otherwise the
  removal would reach the single-instance mutex and "succeed" doing nothing — `TryParseRemove` takes
  1-16 distinct allowed keys, and `RunRemove` re-checks each one and touches HKLM only
  (`RemovePrivateKeyMachine`; `RemovePrivateKey` is now that plus `RemovePrivateKeyUser`, unchanged
  for mods). The per-user marker goes afterwards, from the launcher, only for keys whose HKLM half
  is gone, and only when its product folder holds nothing but `1.0` (`RemoveLeftoverUserMarker`).
  Pinned by `PrivateKeyHelperTests` (the refusals are the point), `PrivateKeySweepTests` (likewise)
  and `ElevationStringsTests`.
  A permission failure at the end of the install (rare now) still raises
  `SetupPathKeyAccessException` → `StatusPrivateKeyNeedsAdmin`, kept separate from
  `SetupPathPatchException` because the two ask the user for different things (try again so the
  launcher asks Windows vs. this exe is unsupported); (c) the 32-bit registry view is mandatory (the game is
  32-bit → its `HKLM\Software` is `WOW6432Node`, this launcher is x64); (d) `PatchExecutable`
  is **idempotent** — a Repair
  re-lays only the overlay, and for a mod whose exe comes from the AoE3 clone that file is
  never rewritten, so the step re-runs over an already-patched exe and treating that as a
  failure would abort every repair of exactly the mods this exists for. Applied in **all THREE**
  paths that write a manifest — `InstallAsync`, `InstallModOnlyAsync` and
  `ApplyGitHubDeltaAsync` — before `WriteManifest`, which records the key in
  `InstallManifest.PrivateSetupPathKey` so `UninstallService.RemoveRegistryEntries` takes it
  away; `RemovePrivateKey` refuses anything outside the AoE3 product root or naming a base
  game. It also **carries over the base game's EULA marker** (`FIRSTRUN` /
  `SystemInitialization` in HKCU) — a mod under its own product key otherwise re-prompts for
  a licence the player already accepted for this same game; it only ever propagates an
  acceptance that ALREADY exists, never fabricates one. Patching the exe **invalidates its
  Authenticode signature** and is an AV-sensitive edit, so it is done to the player's local
  copy and no modified binary is ever redistributed. **Don't "simplify" this by shipping a
  pre-patched exe in the mod's payload** — it was asked and it does not work: the patched exe
  is useless without its key, and the key CANNOT be packaged, because `setuppath` is that
  player's install folder and `pid`/`digitalproductid`/`doublehash` are that player's licence.
  A shipped exe with no key reproduces exactly the product-key dialog this feature exists to
  avoid, and would additionally mean redistributing Microsoft's executable (SoI's payload does
  not contain `age3y.exe` today — it comes from the player's own AoE3 clone). The flip side is
  the property that makes this correct: the mod's key is cloned from that machine's base-game
  key, so **the mod's licence state always equals vanilla's**. If the base key isn't found (unknown
  build), the install **aborts** (`SetupPathPatchException` → `StatusInstallSetupPathFailed`)
  rather than shipping a mod that silently loads vanilla. Pinned by `SetupPathPatcherTests`
  — the ABSENT case is the one that matters, since it is what makes a clean abort possible.
  **(2b, legacy) `SetupPathRedirect` (junction the setuppath folder).**
  Struggle of Indonesia ships the STOCK `age3y.exe` and REPLACES base TAD files
  (`data\civs.xml`, `homecity*.xml`, `protoy/techtreey/stringtabley.xml` with the
  Indonesian civs), so it can't be overlaid (would destroy vanilla) and it shares the
  exe+registry-key with vanilla TAD. It stays an `IsolatedFolder` clone; the new
  `Services/AoE3SetupPathRedirect.cs` (gated by `ModProfile.SetupPathRedirect` /
  `install.setupPathRedirect`) — a near-copy of `AoE3UserDataRedirect` — makes the
  folder `setuppath` points at (the real `bin\`) resolve to the mod's clone folder via
  a **directory junction** around launch, WITHOUT touching the registry (no admin): it
  reads `setuppath` from the registry, moves the real `bin\` aside once (to
  `bin\ (AoE3 vanilla)`), `mklink /J` `bin\` → the mod folder, launches (stock
  `age3y.exe` reads `setuppath=bin` = the junction = SoI content), and restores on the
  next non-redirect launch / `App.OnStartup` self-heal. `GameLauncher.ApplyLaunchRedirects`
  (renamed from `ApplyUserDataRedirect`, now takes `modInstallPath`) applies BOTH
  redirects on every launch. **Load-bearing:** NEVER deletes a real folder (junction
  removed with `recursive:false` = link only); bails if the aside already exists;
  best-effort try/caught; **stricter than the My Games variant — it refuses to junction
  when the setup folder doesn't already exist** (won't create a link where the base game
  should be); and `EnsureDefault` only removes a junction that has its `(AoE3 vanilla)`
  aside beside it — see the ownership-proof note in the My Games bullet above, which
  applies identically here (a user's own junction on `bin\` must survive untouched). While a replacement mod plays, the real `bin\` (base + NE) is aside, so a
  crash leaves it junctioned until the next launcher start heals it — accepted trade-off
  (the user chose this over per-launch-admin `setuppath` writes, which broke TAD when a
  manual restore failed). Pinned by `AoE3SetupPathRedirectTests`. **`ModInstallProbe`'s
  engine check still applies** (SoI is `IsolatedFolder` with the base engine DLLs); its
  probe (`data\stringtabley.xml`, shared with vanilla) needs a marker
  (`art\buildings\soi`, verified present). **Don't confuse the models:** additive →
  InPlaceOverlay (no registry, coexists), replacement → PrivateSetupPath (own registry key,
  coexists, one admin prompt at install) — with SetupPathRedirect as the legacy junction
  variant of the latter, mutually exclusive with vanilla while playing. **SoI's `mod.json` now
  declares `privateSetupPath`**, so `ApplyLaunchRedirects` sees the old flag off and calls
  `EnsureDefault()`, which is exactly what restores `bin\` for anyone coming from the old
  model. Note `AoE3SetupPathRedirect` therefore has no live consumer in the catalog and is
  kept solely for that migration — don't delete it while installs made by older builds exist.
  **Modder-facing surfaces (keep in sync with this gotcha):** `docs/MODDING.md §4` is the
  authoritative guide — §4.0 the UHC decision rule + the "copy the folder and run the exe"
  UHC test, §4.1 IsolatedFolder (UHC only), §4.2 InPlaceOverlay (additive non-UHC, NE),
  §4.3 `privateSetupPath` (stock-exe replacement, SoI — with `setupPathRedirect` noted as the
  legacy variant); §3.4 documents the
  `privateSetupPath`/`setupPathRedirect`/`multiplayerProbeFiles`/`userDataRedirect` fields;
  §9 has the "my mod won't open" runtime entry. (Known drift, pre-existing: the template
  schema at `aoe3-mods-catalog-template/schema/mod.schema.json` is missing
  `userDataRedirect`, `multiplayerProbeFiles` and both setup-path fields — the live catalog's
  schema is the current one.) The **"Publish my mod" wizard** (`PublishModDialog`, Step 3) no
  longer shows the raw `IsolatedFolder`/`InPlaceOverlay` combo — it asks ONE plain-language
  question ("how your mod installs and runs") with 3 options whose `Tag` encodes the type +
  a `+setupPathRedirect` suffix; `InstallTypeFromTag`/`SetupRedirectFromTag` split it in
  `ReadFormInput`, and `BuildModJson` emits `install.setupPathRedirect` only when true
  (pinned by `BuildModJsonTests`).

- **The notification bell (Steam-style) is a persistent, deduped history fed by
  detection hooks — NOT a second toast pipeline.** `Services/NotificationCenter.cs`
  is the UI-free backing store (testable: `NotificationCenterTests`): owns the
  `ObservableCollection<NotificationItem>` the bell panel binds to, mirrors it into
  `LauncherConfig.Notifications` (persisted, capped at `MaxItems=50`), exposes
  `UnreadCount` + `Changed`/`ItemAdded`/`ToastRequested` events, and applies the
  per-kind dedup. Three kinds (`NotificationKind`): **UpdateAvailable**,
  **UpdateFinished**, **NewTranslation**. **Dedup survives the 50-cap** via per-mod
  `ModState` fields — `NotifiedUpdateVersion` (one bell per (mod, latest-version))
  and `NotifiedTranslationKeys` (`id@version` set) — NOT the visible list, so an old
  item rolling off never re-bells. The bell UI lives in `MainWindow.xaml` **overlaid
  on `Grid.Row=0`** (title bar, right-aligned, `Margin=0,0,138,0` to clear the 3×46px
  caption buttons, `IsHitTestVisibleInChrome=True` like the brand button) — a
  `TitleBarButton` with a Segoe MDL2 bell (`\xEA8F`) + a red count badge; a `Popup`
  holds the panel (`MpSurface` card, `NotifRowButton`/`NotifLinkButton` styles).
  **Indicator: static red badge with the count; a one-shot ~1.3s `RotateTransform`
  shake (`PulseNotificationBell`) fires only on `ItemAdded`, never looping.**
  **Each row shows the ICON of the mod it is about, with the per-kind glyph demoted to
  a small badge on its corner** — the icon says which mod, the badge says what happened.
  It resolves from the `ModId` the item already carries, via `Controls/ModIconConverter`
  → `ModRegistry.Find` → `ModProfile.ResolveIconSource()` →
  `MainWindow.TryLoadTileImage` (`internal` for exactly this reason — a second icon
  cache would be a second thing `InvalidateTileImageCache` can miss). **The glyph
  fallback is load-bearing, not a leftover:** kinds with no mod (`LauncherUpdate`,
  `Connectivity`) resolve to null, and so do items whose mod has left the catalog —
  which is normal, because notifications PERSIST across sessions. `ModIconPresentConverter`
  (with `ConverterParameter=invert`) is what swaps the two; a `DataTrigger` can't do it
  because "the icon failed to load" isn't a value the row's bindings can see. Opening
  the panel `MarkAllRead()`s (badge → 0, items stay). Click → `NavigateToNotification`
  (`LoadModProfile` + `SwitchTopTab(TopTab.Play)`; NewTranslation opens Mod Properties on
  the Language tab, `ShowLanguageTab`). **Detection hooks**: update-available in `ApplyCheckResult`
  (`MaybeNotifyUpdateAvailable`, skips pinned / unknown-version); update-finished
  REPLACES the old direct `ShowToast` in `ApplyAsync`'s success block (so one toast,
  not two — the toast now rides `ToastRequested → ShowToast`); new-translation in
  `RefreshTranslationIndexAsync` (`NotifyNewTranslations`, one key per VERSION, **seeds a
  silent baseline on the first complete look** — see the per-version notification bullet in
  the translations section). **All installed
  mods**, not just the active one: `SweepInstalledModsForNotificationsAsync` runs
  `new UpdateService(_config, profile).CheckAsync()` + translations fetch for each
  installed non-active, non-stock mod — sequential, gated by `CheckUpdatesOnStartup`,
  fired once at startup + every 6th `_catalogPollTimer` tick (~30 min) to respect the
  GitHub API budget.
  **The bell has SEVEN kinds and its own reliability + UX rules (added later):**
  (0) **`Installed` is distinct from `UpdateFinished`.** A "fresh install" of WoL chains
  install → auto-continue update internally, so `ApplyAsync`'s success block used to always
  bell "Update complete" even for a from-scratch copy. Fix: an `InstallCompletion`
  (`None`/`Fresh`/`Copy`) enum is threaded `InstallAsync → MaybeAutoContinueUpdateAfterInstall
  → ApplyUpdateWithElevationCheckAsync → ApplyAsync`; at the raise site, a non-`None`
  context raises `NotificationCenter.RaiseInstalled` ("Installation complete" / "Copy
  installed", `Notif{Installed,CopyInstalled}{Title,Body}`) instead of `RaiseUpdateFinished`,
  and the genuine-update callers (leave it `None`) are unchanged. `MaybeAutoContinueUpdateAfterInstall`
  now returns bool; when it DIDN'T continue (payload already latest), `InstallAsync` raises
  the install bell itself with the installed version. `RaiseInstalled` is NOT deduped (an
  install is user-initiated + raised once; no reconciliation double-fires it). **Known
  limitation:** if the install needs elevation, the `--update-now` relaunch loses the
  context and that leg falls back to "Update complete" (covering it needs threading the
  context through the relaunch arg).
  (1) **Three extra `NotificationKind`s** beyond the original three — `LauncherUpdate`
  (raised in `CheckForLauncherUpdateInnerAsync` alongside the gold self-update pill,
  deduped by `LauncherConfig.NotifiedLauncherTag`; click → the self-update dialog),
  `Connectivity` (raised in `MainWindow.OnConnectivityChanged` on a real offline/online
  flip, deduped by `NotificationCenter._lastConnectivityOffline` so a flaky network
  doesn't spam; never fired for the initial online state), and `NewMod` (raised in
  `RefreshCatalogAsync → MaybeNotifyNewMods` for a community mod that newly appears in
  the catalog, deduped by `LauncherConfig.NotifiedCatalogModIds`; click → Workshop +
  `ModsBrowser.ShowDetail`). Each has a per-kind icon `DataTrigger` in the
  `NotificationList` template and en/es `Notif*` strings. **`MaybeNotifyNewMods` MUST
  seed a SILENT baseline on the first catalog fetch** (`SeedCatalogBaseline`, guarded by
  `LauncherConfig.CatalogBaselineSeeded`) or the whole existing catalog floods the bell
  on first launch — same pattern as the translation baseline; the stock game is excluded
  and the WoL built-in is caught by the baseline. (2) **"Update finished" is raised in
  THREE places** — the direct raise in `ApplyAsync`'s success block (WolPatcher), the
  direct raise in `RepairInstallAsync` via `RaiseRepairFinishedBell` (the WHOLE
  GitHubReleases surface: update, version pick and repair all funnel through
  `InstallModOnlyAsync`), AND a **startup
  reconciliation** (`MainWindow.ReconcileUpdateFinishedNotification`, called from
  `ApplyCheckResult`): it compares the freshly-detected installed version against the
  per-mod `ModState.NotifiedInstalledVersion` (silent baseline the first time, bell only
  on a version ADVANCE via `LauncherUpdateService.TryParseSemVer` — now `internal` for
  reuse — else on any change). This is the backstop for the real bug: the WoL update
  usually applies in an ELEVATED `--update-now` relaunch, which persists the direct
  notification to the ELEVATING account's `%LocalAppData%` (a different admin's profile),
  so the user's normal session never saw it; the reconciliation re-raises it in the
  user's own session/config. Idempotent with the direct raise (that dedups on the visible
  list). Also, `--update-now` now runs `CheckAsync` even when `CheckUpdatesOnStartup` is
  off, so `_pendingDownloads` is populated and the elevated apply actually happens.
  Pinned by `NotificationCenterTests`.
  **(2b) The GitHubReleases raise exists because the backstop alone is NOT enough, and its
  two rules are load-bearing.** The reconciliation only reacts to a version **ADVANCE**, so
  before this every operation that didn't raise the version was silent: a repair, a
  re-install of the same version, and a **downgrade** through the version picker (which
  additionally rewrites `NotifiedInstalledVersion` regardless). Reported for real —
  a maintainer downgraded Improvement Mod to `19.07.2026`, updated back to `24.07.2026`
  and got nothing, because the update path raised nothing directly and the backstop's
  raise was **deduped** against the `(mod, version)` item from the earlier update.
  So: (a) **the direct raise passes `bypassDedup: true`** — an action the user performed
  must answer even if that version already belled, the same reasoning that keeps
  `RaiseInstalled` undeduped; the BACKSTOP keeps its dedup because it runs on every check
  and has to stay idempotent. (b) **The direct raise must run BEFORE the post-operation
  `CheckAsync`** (it does: the raise is inside the success branch, the re-check fires after
  the `finally` via `else if (updated)`), so the backstop finds the fresh item and dedups
  itself out — reverse the order and both fire, since the direct one ignores dedup.
  Wording is picked per operation: an update gets `UpdateFinished`, while a version pick
  and a repair get **`Installed`** with their own strings — "Actualización completada"
  after a downgrade would be a lie, and the kind only drives icon/sound/click-target, all
  identical, so no new enum value is warranted. An `intact` repair (nothing damaged, no
  files re-laid) deliberately raises **nothing**. (3) **The bell POPUP follows the window.** A WPF
  `Popup` renders in its own HWND and only computes placement on open, so it didn't move
  when the window was dragged. `MainWindow` attaches `LocationChanged`/`SizeChanged →
  RepositionNotifPopup` (nudges `HorizontalOffset` to force a placement recompute against
  `NotificationBellButton`) ONLY while the popup is open, in the same `Opened`/`Closed`
  hooks that attach the outside-click/deactivate close handlers — don't move that wiring
  out of the open-scoped block.

- **The notification sweep above can read a CENTRAL FEED instead of polling
  GitHub per-mod — `Services/NotificationFeedService.cs`, served by a SEPARATE,
  now-deployed Oracle VM.** `SweepInstalledModsForNotificationsAsync` first tries a
  single cheap `GET /manifest` (ETag/304) against the **notifier feed** — a tiny
  Node/Fastify service that polls GitHub ONCE for everyone and publishes each mod's
  `latestVersion` + translation keys — and only falls back to the per-mod
  `UpdateService.CheckAsync()` + translation fetch when the feed is unreachable or
  returns bad JSON, so **the feed is never a single point of failure**. The launcher
  still does the version/translation diff + dedup LOCALLY (the feed reports
  availability only). The URL comes from `ResolveNotificationFeedUrl()`
  (`MainWindow.xaml.cs`): `LauncherConfig.NotificationFeedUrl` defaults to `""` →
  the **hardcoded built-in `https://wol-notify.duckdns.org/manifest`**; `"none"`
  opts out (always GitHub); any URL overrides. `NotificationFeedETag` is echoed as
  `If-None-Match` for the 304. **Infra:** the feed runs on its **OWN free Oracle VM**
  (systemd `notifier`, nginx + Let's Encrypt) — **the IP is deliberately not recorded here**:
  the launcher depends on the DOMAIN alone, and a written-down address goes stale on the next
  migration, which has already happened once,
  **deliberately separate** from the lobby backend (`wol-lobby.duckdns.org`) — same
  split rationale as that backend. Sources + the tested deploy runbook live in the
  **companion `notifier-server` repo** (`github.com/Gorgorito12/notifier-server`,
  its `DEPLOY.md`); it auto-discovers tracked mods from the same catalog
  (`Gorgorito12/aoe3-mods-catalog`), so the launcher's default just works with no
  config. (The manifest shape is a CONTRACT with `NotificationFeed` /
  `NotificationFeedMod`: adding fields is safe, renaming/removing `mods` /
  `latestVersion` / `translations` silently breaks every client → coordinate across
  both repos.)

- **"A new room was created" fires a Windows notification via a BACKGROUND lobby
  poll (`MainWindow.PollNewRoomsAsync`), not a WS push.** There is no `lobby_created`
  push (the `/global/ws` channel is chat-only; emitting lobby events is deferred to
  the backend repo). So a MainWindow-owned `DispatcherTimer` (`_lobbyNotifyTimer`,
  **90 s** — process-wide, tab-independent) polls `_multiplayerSession.Api.ListLobbiesAsync()`
  and diffs lobby **`Id`s** (NOT `CreatedAt`, which is an unparsed string) against the
  session set `_knownLobbyIds`. The **first successful poll seeds `_knownLobbyIds`
  silently** (`_lobbyBaselineSeeded`) so existing rooms don't flood — only rooms
  created AFTER the poll starts notify. For each genuinely-new id it skips **your own
  room** (host id / DiscordUsername match) and rooms whose **mod isn't installed**
  (`MainWindow.IsModInstalled`, ported from `MultiplayerTab.IsModInstalledLocally` —
  the user chose "only joinable rooms"). **Room notifications DELIBERATELY do NOT go
  to the bell** (the user found room items cluttered the notification history) — the
  poll instead surfaces each genuinely-new room as a **Windows tray toast + a red dot**
  on the MULTIPLAYER nav tab and the Rooms subtab: it calls
  `NotificationCenter.TryMarkRoomNotified(id)` (persistent cross-restart dedup on
  `LauncherConfig.NotifiedRoomIds`, capped 500, **no** bell item — replaced the old
  `RaiseRoomCreated`) and, on first-seen, fires `ShowToast(...)` directly plus
  `SetMultiplayerTabDot(true)` (`MainWindow`, the `MultiplayerTabDot` ellipse on the
  `TopTabMultiplayer` button, cleared in `SwitchTopTab` when Multiplayer becomes
  active) and `MultiplayerView.SetNewRoomIndicator(true)` (`MultiplayerTab`, the
  `RoomsSubtabDot` on `SubtabRooms`, cleared when the user opens the Rooms subtab via
  `SubtabRooms_Click`/`ShowRooms`→`UpdateSubtabHighlights`; the `_hasNewRoomSignal`
  field keeps a repaint from stomping it). Both dots reuse the notification bell's
  badge recipe (7px `#E5484D` ellipse + a `DynamicResource` ring — `BgSidebar` on the
  nav tab, `MpSurface` on the subtab). Dedup is two-layer: the in-memory
  `_knownLobbyIds` (per session, seeds the silent baseline) + persisted
  `NotifiedRoomIds`. **`NotificationKind.RoomCreated` + its `KindBrush` /
  `NavigateToNotification`→`MultiplayerTab.ShowRooms()` handling are KEPT only for
  backward compat** — room items persisted by OLDER builds still render/click; no new
  room items are ever added. **Gating (load-bearing):** the tick early-returns unless
  `_config.NotifyNewRooms` (a dedicated Settings toggle, default true — now = toast +
  dot, no longer bell — separate from `ShowToastNotifications`; the WS push
  `OnNewRoomFromWs` obeys it too, read before any card, dot or sound — it ignored it until
  2026-10-28) **AND**
  `_config.CheckUpdatesOnStartup` (metered/silent mode) **AND** the session is
  `SignedIn`. **Budget:** `/lobbies` is 60/min·2000/day per IP; 90 s ⇒ ~960/day — don't
  drop the interval (per-IP cap is shared behind NAT/Radmin). Detection lives ONLY in
  this poll (the MP tab's render poll doesn't raise it). Toast is still suppressed while
  the window is focused (existing `ShowToast` rule — fine, you'd see the room appear).
  **Future:** the efficient path is a backend `lobby_created` WS push + an app-level
  persistent `/global/ws`; that needs the separate backend repo, so the poll is the
  launcher-only MVP. **(Done — see the AppToast bullet below: `lobby_created` is now
  pushed over `/global/ws` for an INSTANT toast; this 90 s poll stays as the fallback,
  sharing dedup via `_knownLobbyIds` + `NotifiedRoomIds` so a room is announced once.)**

- **In-app "toasts" + multiplayer invites — `Controls/AppToast.cs` + a `/global/ws`
  invite/lobby-created protocol. A THIRD notification surface, distinct from the bell
  (persistent history) and the OS tray balloon.** `AppToast` is a small, NON-modal,
  auto-dismissing card that slides into the window's bottom-right and STACKS (host =
  `ToastHost` StackPanel in `MainWindow.xaml`, spans all rows, `Background=null` so only
  the cards catch clicks). Reuses `MpAlertOverlay`'s card look (MpSurface + two-tone rim +
  shadow) but has no scrim, times out (~9 s), and carries optional action buttons
  (Join/Ignore). Wired to `MultiplayerTab` via the `showAppToast` callback in
  `MultiplayerView.Attach`.
  **An action CLOSES the card unless it says `KeepOpen`** (`ToastAction(..., KeepOpen, DoneLabel)`,
  both optional so every existing call is unchanged). Use it for an action that is not the card's
  answer: the Verify card's "Copy list" closed the card and took its Repair button along, which was
  the one worth pressing next. `DoneLabel` replaces the caption after the click, because a clipboard
  write happens off screen and the button is the only place left to say it worked.
  **`MainWindow.ShowAppToast` ROUTES the card to the surface the user can actually see —
  ONE surface per event, never two.** Looking at the window → in-window (`ToastHost`)
  — **unless the card asks for `ToastOptions.PreferDesktop`, which skips that branch and
  goes to the desktop even with the launcher in front.** Exactly one card still appears;
  it just always appears in the same place. **The room INVITE sets it** (and so does the
  "muted" confirmation, which answers a button pressed on a desktop card): an invite
  expires and carries a Join worth pressing, and drawn inside the window it is missed from
  another tab or another monitor — which is what was reported. "A room opened" is ambient
  and keeps the normal routing. `PreferDesktop` does NOT override the suppression below,
  and the ORDER of the two checks is load-bearing: the suppression sits AFTER the
  in-window branch, so a launcher in the foreground during a game still draws in-window,
  which is harmless because the game is not the frontmost window then. Continuing:
  **game running → nothing** (a topmost window can knock AoE3 out of
  full-screen, and a room invite is useless mid-match; the bell entry and sound still
  happen). "Running" is `_isGameRunning` (the dashboard's PLAY) **OR
  `MultiplayerTab.IsGameRunning`** (`InGame`, or a resumed match whose exit was not seen yet) —
  until 2026-10-28 only the first was read, so a desktop card could float over a MULTIPLAYER
  game. Not `IsMatchActive`: that includes the result hold after the game closed, and would hide
  the very result cards the hold exists for. Otherwise (minimised, in the tray, buried) →
  **`Controls/DesktopToastWindow`**,
  a `Topmost`, `ShowInTaskbar=false` window pinned to the bottom-right of
  `SystemParameters.WorkArea` that hosts the SAME card. It reuses `AppToast` untouched
  because `AppToast.Show` takes any `Panel` and resolves brushes via `Application.Current`
  — it never depended on the main window. **Load-bearing:** `ShowActivated=false` (or the
  toast steals keystrokes from whatever the user is doing), `AllowsTransparency=true` (the
  deliberate exception to the repo's no-transparency rule for dialogs — the card has
  rounded corners and a shadow over an arbitrary desktop, and it is small and transient),
  and it closes itself once its panel empties so an invisible topmost window can't linger.
  **"Do not disturb" (`LauncherConfig.DoNotDisturb`, off by default, first row of Settings →
  General → NOTIFICATIONS, applied the instant it is touched) silences every UNASKED pop-up —
  the in-window card, the desktop card AND the tray balloon — while the bell keeps recording
  everything.** The rule is the pure `Services/ToastRouting.Decide(dnd, cause, looking,
  preferDesktop, gameRunning)`, read FIRST in `ShowAppToast`; with the setting off it is exactly
  the old routing (pinned case by case). Each card says what it is in
  `ToastOptions.Cause` (`ToastCause`): **`News`** (the default — a caller that forgets to say is
  silenced, which gets noticed, rather than breaking the promise the setting makes) is silenced;
  **`Answer`** (the reply to the player's own click: Verify's result, an invite sent / refused /
  to someone playing, "muted", a recording saved or downloaded, the compat layer removed, PLAY
  cancelled, a game that closed at once, the developer previews, and results recorded nowhere
  else — an interrupted operation, a match result with no room window, a missing recording) and
  **`Request`** (a call with a clock on it: a ROOM INVITE — it exists only as this card, expires
  in minutes, and already has its own switch, "Let players invite me" — and the tournament pushes
  `match_ready` / `room_opened` / `match_replay`, since an organiser can disqualify a no-show,
  `MultiplayerTab.TournamentToastCause`) still show. The tray balloon goes through
  `ShowToast(title, body, bypassDoNotDisturb)` → `ToastRouting.ShouldShowBalloon`; only the
  "finishing the match result" balloon from `OnClosing` bypasses it. **The funnel is pinned**
  (`ToastFunnelTests`): `AppToast.Show(` and `DesktopToastWindow.Show(` appear only in
  `ShowAppToast`, `ShowBalloonTip(` exactly three times in MainWindow — a third path would
  silently ignore the setting. The bell's tooltip adds a line while it is on
  (`NotifBellDoNotDisturb`), and the startup log says `doNotDisturb=`.
  **Seeing any of this without a second player: `MainWindow.PreviewNotificationToasts`**,
  reachable from Settings → Developer and from the **`--preview-toasts`** launch argument.
  A real invite needs another account on another machine, which makes "how does it look"
  almost untestable by waiting; the preview builds the same cards through the same routing
  — never by calling `DesktopToastWindow` directly, which would flatter it and hide the
  very bug worth finding — with inert buttons and a long dismiss so there is time to look.
  The ARGUMENT is what makes a screenshot scriptable; the Settings route needs clicks. To
  capture it: `EnumWindows` finds the window (UI Automation does not — it is
  `ShowInTaskbar=false`), but use a SCREEN capture, **not `PrintWindow`**: PrintWindow
  draws onto an opaque DC, so the transparent margin comes out black and cannot answer
  whether the real thing leaves a black box on the desktop. It does not — verified on
  screen, composited over another app.
  **It replaced a tray-balloon fallback** (`ShowToast`) that Windows drops easily and —
  the real defect — **cannot carry action buttons**, so a "new room" arrived with no way to
  Join. `ShowToast` still serves the BELL (`NotificationCenter.ToastRequested`); don't
  re-add it here. The Join action calls `BringToForeground()` FIRST, since the click can
  come from the desktop card with the window hidden in the tray.
  **Every early return in `OnNewRoomFromWs` LOGS** (own room / mod not installed / already
  announced) — the path used to be entirely silent, which made "the notification didn't
  appear" indistinguishable between a bug and the three deliberate filters; hosting the
  room yourself is the usual answer.
  **Three real-time frames over the always-on `/global/ws`** (owned by `MultiplayerTab`,
  sent via `LobbyWebSocket.SendAsync`): (1) **invite** — right-click a player in the
  Players panel → "Invite to my room" (`AttachInviteContextMenu`, enabled only while
  `_session.CurrentLobbyId != null`) sends `{type:"invite", target_user_id, lobby_id}`;
  the backend (`GlobalChatRoom.handleInvite`) VALIDATES the sender is a member of that
  lobby, rate-limits (`globalChatInvitesPerMin`), and routes `{type:"invite", from,
  lobbyId, roomName, modId}` to the target's one socket + acks the sender
  `invite_sent`. The recipient's `HandleInviteFrame` shows an AppToast whose Join runs
  the SAME `JoinByLobbyIdAsync` as the deep link — **after `bringMultiplayerToFront`**
  (MainWindow's `BringToForeground()` + the Multiplayer tab, passed through `Attach`), because the
  invite is `PreferDesktop` and is pressed with the window in the tray or behind another app;
  without it the join opened a room window over a launcher nobody could see, which is what the
  new-room card had always avoided. Invite errors (`invite_*`) surface as a
  toast, not the chat composer notice. **Receiver-side anti-spam (3 client-only gates in
  `HandleInviteFrame`, complement the backend's sender-side rate-limit + room-membership
  validation — no backend change):** each incoming invite is dropped SILENTLY (no toast, no
  `PlayConnect` sound, logged) when (a) the global opt-out `LauncherConfig.ReceiveInvites` is
  off (Settings → "Let players invite me…" / `DlgSettingsReceiveInvites`, default true), (b)
  the sender is in the session-only mute set `_ignoredInviters` (the toast's **"Mute"** action
  = the old no-op "Ignore" repurposed; adds the sender + shows a 🔕 confirm; NOT persisted, so
  a restart clears it — the global toggle is the durable opt-out), or (c) the sender is within
  the per-sender `InviteCooldownMs` (60 s) window tracked in `_inviteCooldownByUser` (kills a
  flood). All three key off a stable `senderKey` = `from.userId` (fallback `from.id`, fallback
  `from.login`) so a griefer's repeat invites collapse to one identity; the toast's ✕ /
  auto-dismiss still handle "ignore just this one". Don't persist the mute set or drop the
  cooldown; if the community grows, THEN lower `globalChatInvitesPerMin` / add backend
  strike-timeout (like the global chat), not now. **An invite to a player IN A MATCH is not
  sent — whoever invites is warned instead** (`Services/Multiplayer/InviteTarget.Decide`,
  asked for by a player: "warning whoever invites that they are playing would be enough"). The
  target's launcher shows no card while their game runs (`ShowAppToast`'s `_isGameRunning`
  branch) and nothing queues it, so the invite was simply lost — and it spent gate (c)'s
  cooldown, so the invite after the match was dropped too — while the inviter read "Invite
  sent". Keyed on the presence `status == "in_game"` the server sends; any other or missing
  status still SENDS, so an older backend changes nothing. The chip keeps its look, its tooltip
  names the player and the match (`MpInviteTooltipInGame`), and a click raises an in-window
  toast (`MpInviteTargetInGame`) with nothing on the wire. Pinned by `InviteTargetTests`.
  (2) **lobby_created** — POST /lobbies broadcasts it
  (backend `announceLobbyCreated`, **skips private rooms**); `HandleLobbyCreatedFrame`
  hands it to `MainWindow.OnNewRoomFromWs`, which SHARES the poll's dedup (`_knownLobbyIds`
  + `NotifiedRoomIds.TryMarkRoomNotified`), gates (not my room, mod installed), shows the
  toast (Join), and sets the same tab/subtab dots — so the WS push and the 90 s poll never
  double-announce. (3) **invite_sent** — brief confirmation toast. **Load-bearing:** the
  `lobby_created` dedup MUST feed `_knownLobbyIds` (so the fallback poll skips the room)
  AND gate on `TryMarkRoomNotified`; don't split them. **Backend contract** (repo
  `wol-launcher-lobby-node`): `GlobalChatRoom` gained `handleInvite`/`announceLobbyCreated`
  + the `invite` dispatch case + `inviteWindowStart/inviteCount` on `AttachedSocket`;
  `rest.ts` POST /lobbies reads the host once and calls both `announceLobbyCreated`
  (in-app, all non-private) and the Discord webhook; `env.ts` `globalChatInvitesPerMin`
  (default 10). Forward-compatible: an old launcher ignores the new frames; an old backend
  answers the `invite` with `unknown_type` (swallowed). Deploy: `git pull` +
  `systemctl restart wol-lobby`.


- **Seeing a populated tournament bracket without running one: `MultiplayerTab.ShowDemoTournaments`**,
  reachable from Settings → Developer and from the **`--demo-tournaments`** launch argument,
  which takes a scenario: `--demo-tournaments=teams`, `=big32`, `=myroom`, `=waiting`, `=registration`,
  `=finished`, or `=dialog` for the new-tournament modal. Six samples and not four, because a
  person is one entrant in a tournament and an entrant has one live match: `Playable`,
  `JoinRoom`, `ReturnToRoom` and `WaitingOpponent` are four answers to one question and no
  single bracket can show two of them.
  **The Statistics page has the same aid, `--demo-stats` and its own Settings row**, for a
  harder reason: the filled civilization table needs hundreds of rated matches carrying a
  civilization, and this community has none yet. Three scenarios: `=full`, `=empty`, and
  `=other` — the second mod. That last one is not variety: the page is scoped to a MOD now,
  and with one mod on screen a broken filter and a working one draw the same page.
  Same problem as the toast preview and worse: a bracket with sixteen entrants and played
  rounds needs sixteen people and fifteen games before anybody can look at one, so "how does
  it look" is otherwise unanswerable. Four samples — a big 1v1 in progress, a 3v3, one still
  taking registrations, and a finished one with a champion — and **the list is the scenario
  picker**, so clicking through them is how you see all four.
  The fixture is `Services/Multiplayer/TournamentDemoData.cs`, pure and WPF-free, and
  `TournamentDemoDataTests` pins what each sample is FOR rather than what it contains: the
  failure mode of a fixture like this is not breaking, it is decaying into four identical
  brackets while everything still renders. `DialogXamlTests` renders all four in both
  languages, so the samples double as the only automated check that the code-built cards
  resolve every token they use.
  **The buttons WORK, against a server simulated inside the launcher** (`TournamentSimulator`
  behind `ITournamentApi`), so a sample can be played from its first match to a champion with
  the production confirmations, refusals and refresh — and nothing leaves the launcher. Every
  tournament call goes through `TournamentApi`, never `_session.Api`; the rules are in
  `.claude/rules/multiplayer.md` (TOURNAMENTS). The detail pane carries an amber strip saying
  the data is fabricated, because a populated bracket is indistinguishable from a real one in
  a screenshot.
  **The argument only works with no launcher running.** The single-instance mutex ends a
  second process before its window exists, so with one already open the argument merely raises
  it. That is why there are two doors, exactly as for `--preview-toasts`; the Settings button
  is the one that works from inside a running launcher.
- **Feedback sounds are a tiny dependency-free layer — `Services/SoundService.cs`
  playing embedded WAVs via `SoundPlayer` — gated by one config toggle, and the
  "don't sound on history / on my own message" rules are load-bearing.** Five
  short synthesized WAVs (`Assets/Sounds/{chat,notify,connect,success,error}.wav`,
  shipped as `<Resource>` next to the icons) map to five categories: **Chat**
  ("blip"), **Notification** ("ding"), **Connect** ("pop", shared), **Success**
  (ascending G5→C6) and **Error** (descending A4→F4). **Categories are SEMANTIC,
  not one-per-event** — eight notification kinds mapped to eight tones would be
  indistinguishable, and the installed-mods sweep can raise several at once, so
  `MainWindow.SoundForNotification` groups them: `Installed`/`UpdateFinished` →
  Success, everything else → Notification (which IS the "available/heads-up" tone,
  reused rather than duplicated under a second name). **Error is NOT a notification
  kind** — failures leave no bell item, so it hangs off `ShowProgressError`, the
  single funnel every failed operation already goes through. A finished **uninstall**
  plays Success directly with **no bell entry** (the user asked for it and is watching;
  a history row would be noise — same reasoning that keeps room notifications out).
  **`NotificationCenter.ItemAdded` carries the `NotificationItem`** precisely so the
  sound can be chosen from `Kind`; it used to fire `EventArgs.Empty`, which is what
  forced one tone for everything. New sounds are synthesized to peak at 29490 (90 % of
  scale) like the existing three, or they land louder/quieter than their siblings.
  `SoundService` is
  static/UI-free: caches each WAV's bytes once (`Application.GetResourceStream`),
  and each `Play` spins a FRESH `SoundPlayer` over a new `MemoryStream` so sounds
  overlap and any thread can call it (no `MediaPlayer` — it needs a UI-thread
  Dispatcher + first-play latency; no NAudio). Every play is best-effort
  try/caught (audio must never kill the app), no-op when `!Enabled`, and
  **throttled per category** via `Environment.TickCount64` (Chat/Notify 300 ms,
  Connect/Success/Error 900 ms — presence altas cluster, and completions deserve to
  land cleanly). Resource path + throttle live in ONE table keyed by `SoundKind`, so
  adding a sound is a single entry rather than a field plus two switch arms that can
  disagree. `Enabled` is wired to
  `LauncherConfig.EnableSounds` (default true, independent of
  `ShowToastNotifications`/`NotifyNewRooms`) at MainWindow ctor startup + re-applied
  on `LauncherSettingsDialog` save (same pattern as `MultiplayerTelemetry.Enabled`);
  the toggle is the "Sounds" checkbox in Settings (`DlgSettingsSounds*` strings).
  **Event wiring (load-bearing rules):** (1) **Notification** — `PlayNotification`
  on `NotificationCenter.ItemAdded` (the single add path, already deduped), NOT
  gated on the toast's "user is looking" rule so it plays in-window too. (2)
  **Chat** — `PlayChat` only in the LIVE frame handlers (global `OnGlobalChatFrame`
  `case "chat"`, lobby `HandleChat`), NEVER inside `AppendGlobalChatLine` /
  `AppendChatLine` / `ReplayChatRing` / `RenderGlobalChatState` (those replay
  HISTORY on join and must stay silent), and skipped when the line's `userId` ==
  `_session.CurrentUser.Id` (no sound for your own message). A lobby TAUNT (a bare number)
  replaces the blip — except on a PC that cannot play taunts (no Windows Media Player), where
  `TauntService.Play` returns false and the line falls through to `PlayChat` under these same
  rules. (3) **Connect** —
  `PlayConnect` on `HandleMemberJoined` (someone joins your room, not you), in
  `MainWindow.PollNewRoomsAsync` (a new room appears), and in `ParseOnlineUsers`
  for a genuinely-new presence `userId`. The presence path is the noisy one:
  `_presenceSeenIds` + `_presenceBaselineSeeded` seed a SILENT baseline on the
  first frame (so connecting and receiving the whole roster doesn't machine-gun
  pops), then one pop per frame for a new non-self id (the Connect throttle
  smooths the rest). Don't move the chat sound into the shared append helpers, and
  don't drop the presence baseline seed — both re-introduce a sound flood.
  **"Do not disturb" quiets the AMBIENT sounds only** (`SoundService.DoNotDisturb`, set at startup
  and by `ApplyInstantSettings`; pure rule `ShouldPlay(enabled, dnd, ambient)`): the bell's ding
  for news, a room opening (poll and push), a player coming online, the GLOBAL chat — each call
  passes `ambient: true`. A sound with no card reads like a fault, which is why the Windows setting
  of the same name does the same. Your room's chat and joins, the invite's sound (the invite still
  shows) and Success/Error of your own operations follow only the Sounds switch.

- **The Discord room announcement carries a "Join" DEEP LINK that opens the
  launcher and AUTO-JOINS the room — and this made the launcher SINGLE-INSTANCE.**
  The webhook embed (`discordAnnounce.ts`) now includes a `description` with
  `▶ [Join in the launcher](https://wol-lobby.duckdns.org/j/<lobbyId>)` (only while
  the room is joinable — dropped on `closed`). **Discord can't linkify a custom
  scheme**, so the link is HTTPS → a backend **bounce route `GET /j/:id`**
  (`index.ts`, public, no DB, validates `^[A-Za-z0-9]{1,32}$`) returns a tiny HTML
  page that redirects the browser to `wol-launcher://join/<id>`. The launcher
  registers that scheme per-user in `MainWindow`'s constructor (and again from Settings when
  the toggle changes) via
  `Services/DeepLinkService.EnsureRegistered(SelfInstallService.ResolveAutoStartExe())` (HKCU
  `Software\Classes`, idempotent, self-healing — and pointed at the SAME copy the Run key gets:
  the installed one when there is a runnable one, else the running .exe. It used to follow
  whichever copy ran last, so a loose copy in Downloads took the links over from the installed
  launcher; it now also logs what it replaced, `DeepLink: wol-launcher:// now opens 'X' (was 'Y')`);
  `DeepLinkService.TryParseJoin` treats the URI as UNTRUSTED (any web page can fire
  it) and only ever yields a validated lobby id (pinned by `DeepLinkServiceTests`).
  **Single-instance (NEW behaviour):** a deep link fired while the launcher is open
  must route into the RUNNING instance, not spawn a second window. `App.OnStartup`
  takes a per-session `Mutex` (`Local\WarsOfLibertyLauncher.SingleInstance.v1`); the
  SECOND launch forwards its intent over a **named pipe**
  (`WarsOfLibertyLauncher.DeepLink.v1`) to the primary and `Shutdown()`s WITHOUT
  showing a window; the PRIMARY runs a background pipe-server loop that marshals to
  the dispatcher. The pipe carries one of two payloads: a valid lobby id →
  `DispatchJoin` (raises `App.JoinRequested`), or the sentinel `__show__` →
  `DispatchShow`. **A plain relaunch of the .exe while the launcher sits in the
  tray now RESTORES the window** (the Steam/Discord behaviour): the second instance,
  with no deep link, forwards `__show__` (UNLESS it carried `--minimized` — a
  duplicate auto-start stays in the tray), and the primary calls the new public
  `MainWindow.BringToForeground()` → `ShowFromTray()`. Both dispatch paths now go
  through `BringToForeground()` (not a bare `Activate()`), which `Show()`s a window
  hidden to the tray — a bare `Activate()` can't un-hide a `Hide()`'d window, so a
  deep link arriving while the launcher was tray-hidden previously never surfaced it.
  The `ShowCommand`/`__show__` sentinel is deliberately an INVALID lobby id (the
  underscores) so it can't collide with a real join payload; `--minimized` is
  detected once in `OnStartup` and shared by the primary path (`StartMinimized`) and
  the second-instance branch. **Load-bearing: `StartupUri` was REMOVED from `App.xaml`** so
  the guard can suppress a second window — the primary creates `new MainWindow()`
  itself in `OnStartup` (don't re-add `StartupUri`; `ShutdownMode=OnMainWindowClose`
  still works because we set `Application.MainWindow`). A COLD-START link (this
  launch WAS the click) is stashed in `App.PendingJoinLobbyId` and drained by
  `MainWindow`'s `Loaded` handler. Both paths call `MainWindow.HandleJoinDeepLink`
  → `SwitchTopTab(Multiplayer)` + `MultiplayerTab.JoinByLobbyIdAsync(id)`, which
  ensures sign-in (opens `GitHubLoginDialog` if needed), resolves the `LobbySummary`
  from `Api.ListLobbiesAsync()` (no get-by-id endpoint), and runs the SHARED
  `JoinLobbyCoreAsync(LobbySummary)` (the extracted core of `JoinRoomButton_Click` —
  same mod-install / fingerprint / password / mod-mismatch gates). **Scope caveat:**
  only works for users who already have the launcher installed (scheme registered) +
  signed in + the room's mod installed — it's for re-joining, not onboarding. The
  mutex fails OPEN (a policy/ACL failure runs a normal instance rather than refusing
  to start). Registering a URI scheme is a standard pattern (`steam://`,
  `discord://`) but can add SmartScreen/AV friction on the unsigned binary — best
  paired with the SignPath signature.

- **THE PREREQUISITE for auto-start: the launcher runs `asInvoker` (un-elevated).
  A Run-key registration can NEVER auto-start a `requireAdministrator` binary — this
  was the real, forensically-confirmed reason "Start with Windows" did nothing.**
  Windows processes the HKCU `Run` key (and the Startup folder) at logon with the
  user's NORMAL, non-elevated token and **silently skips** any entry whose target
  requires elevation — no UAC prompt, no error, no launch. So under the old
  `app.manifest` `requireAdministrator` the whole chain below could be perfect (Run
  value present + pointing at a good exe, `StartupApproved` enabled, config seeded)
  and Windows still launched nothing. Two earlier rounds of fixes (point the Run key
  at the stable canonical copy; copy the whole framework-dependent folder so that
  copy is runnable — see the self-install bullet) were **necessary but not
  sufficient**; the manifest was the blocker. The fix flipped the manifest to
  `asInvoker` (Steam model): the client runs un-elevated so the Run key actually
  fires for everyone, there's no UAC on daily use, and privileged operations
  (any WRITE into a protected install folder) elevate ON DEMAND via
  `ElevationService.CanWriteTo` + `RelaunchElevated`. **Every write path is
  guarded** (a protected NON-Steam folder — e.g. retail/GOG AoE3 in Program Files —
  is the case that needs it; a Steam-library or user-chosen folder is already
  writable and never prompts): install (`InstallAsync`, via
  `EnsureInstallWritableOrElevateAsync`), WoL-patch update (`ApplyUpdateWithElevationCheckAsync`,
  uses `--update-now` auto-resume), uninstall (`RunUninstallAsync`), and — via the shared
  `MainWindow.EnsureInstallWritableOrElevateAsync` — **Repair / GitHubReleases update /
  version-pick** (`RepairInstallAsync`, guard placed right before each `InstallModOnlyAsync` write
  so an intact repair that skips the write never prompts), plus **applying a translation**
  (`ApplyTranslationAsync`, before the `data\`/`_originals\` write, through the folder-only
  `EnsureInstallWritableOrElevate`). A `privateSetupPath` mod's HKLM key is the one write that
  does NOT restart the launcher: see the `PrivateKeyHelper` paragraph in the UHC /
  `privateSetupPath` bullet. All of them share `RelaunchElevatedForFolder`'s themed prompt, which
  names the mod and the folder. Detection/recognition is READ-only (probes, marker,
  `data\*.xml`, HKLM/HKCU reads, `FindAllDeep`/`ModInstallScanner`, "Change folder"),
  so it never needs admin in any folder. The elevate-on-demand relaunch auto-resumes the
  WoL update (`--update-now`) and, since R10a, a Repair or a GitHubReleases update
  (`--repair-now=<modId>[:update]`, `Services/Repair/RepairResume`); install, uninstall and a
  picked version are re-triggered by hand in the elevated instance. The only ways to auto-start an *elevated* app silently are a Scheduled
  Task (highest-privilege logon trigger — the Voobly model) or a Service; both are
  heavier and a stronger AV persistence signal on an unsigned binary, so they were
  deliberately rejected. **Don't restore `requireAdministrator`** — it re-breaks
  Run-key auto-start (and everything below becomes inert again).
- **"Run in background" is ONE toggle that bundles auto-start + minimise-to-tray
  + start-to-tray, and it is now ASKED FOR on the first launch rather than seeded —
  auto-start opens straight to the tray via a `--minimized` arg, not the config.**
  **THE ORDER IS THE POINT AND IT CHANGED.** The Run key used to be written in
  `MainWindow`'s ctor from an ON-by-default seed and announced afterwards by a one-time
  tray balloon. That was defensible — the balloon is what kept it from being sneaky —
  but a notice fired *after* a registry write cannot be answered and is easy to miss
  entirely. `PlanStartup` now returns **`AskFirst`** for an unseeded config, and on that
  path `MainWindow`'s ctor calls `Apply` **not at all**: not `Apply(true)`, which is the
  old silent write, and not `Apply(false)` either, because deleting a key is a change
  too. `MaybeAskAboutBackground` (Loaded, after the account-mismatch warning) shows
  `BackgroundConsentDialog` — themed, names the exact HKCU value and where to undo it —
  and feeds the answer to `PlanAnswer` → `ExecuteStartupPlan`. **Both answers seed**, so
  the question is asked exactly once and a "no" is as final as an opt-out; only the Yes
  button sets `DialogResult`, so the X, Escape and a closed window are all "no". The
  balloon and its `TrayBackgroundSeed*` strings are **gone** — don't reinstate them
  without reinstating the silent write they were apologising for. `MaybeAskAboutBackground`
  returns whether it asked, and the Loaded handler is `_ = MaybeAskAboutBackground() ||
  MaybeOfferSelfInstall();` so the first launch still shows ONE dialog; a "no" skips the
  install offer by itself (it is gated on `StartWithWindows`) and a "yes" leaves
  `SelfInstallPromptShown` unset, so the offer returns next launch.
  Pinned by `BackgroundStartupPlanTests` — `NeverAsked_WritesNothingAndAsks` is the new
  one that matters, beside `OptedOut_NeverReArms`.
  **A hidden launch does less.** `RefreshNewsAsync` and the 5-minute `_catalogPollTimer`
  moved out of the startup path into `EnsureForegroundWorkStarted()`, called from Loaded
  when `!App.StartMinimized` and from `ShowFromTray` — both only paint a window, and an
  auto-started launcher was doing them for hours behind a hidden one. **Do NOT move the
  update checks, the presence socket or the 90-second room poll in there**: those are what
  the toggle promises, and deferring them would make the background pointless rather than
  lighter. The single `StartWithWindowsCheck`
  in Launcher Settings ("Start with Windows in the background" / "Iniciar con Windows
  en segundo plano") drives all three config flags together on save:
  `StartWithWindows` + `MinimizeToTray` + `StartMinimized` (**all three now default
  `true`**). **(The old standalone MinimizeToTray checkbox is NO LONGER
  collapsed — it was re-surfaced and rewired to the independent `CloseToTray` flag;
  see the close-to-tray bullet below. It is NOT part of this bundle anymore.)**
  `StartupRegistrationService.Apply(enabled, startMinimized)`
  appends **`--minimized`** to the HKCU Run-key command when `startMinimized` — so
  the **Windows-login** launch opens to the tray, while a **manual double-click**
  (no arg) still shows the window. `App.OnStartup` parses `--minimized` into
  `App.StartMinimized`. `App.ShowMainWindow` then PARKS the window off-screen at its
  real size (`Services/TrayStartParking`, never `WindowState=Minimized` — a minimized
  window has a 0x0 frame and the `WindowChrome` that draws the whole title bar lays out
  against it, which is what made the window come back BLACK), calls `Show()` so it
  composes once, and hides it to the tray **after that `Show()` returns**
  (`MainWindow.HideToTrayAtStartup`). The self-update preserves the exe path, so the
  registered auto-start survives updates.
  **⚠ NOTHING MAY HIDE THE MAIN WINDOW FROM INSIDE `Window.Show()`, AND THE ONE TIME IT
  DID, THE LAUNCHER COULD NEVER BE OPENED AGAIN.** WPF's `Show()` creates the HWND and
  raises `Loaded` **before** it issues its own native `ShowWindow`, so the `HideToTray()`
  that used to live in the `Loaded` handler ran a nested show-helper and then let the
  outer `Show()` fire a now-stale `ShowWindow` at a window WPF believed was hidden.
  `TrayStartParking.ForeignShowDecision` read that as a show WPF had not asked for — its
  premise, *"WPF sets `Visibility` to Visible before its own `ShowWindow`"*, holds only
  while nobody hid the window in between — and answered with a raw `SW_HIDE`. From there
  WPF's `IsVisible` stayed `true` while the HWND had no `WS_VISIBLE`, so `Show()`
  early-returned without ever reaching `ShowWindow`, and since **every** route back (the
  tray icon, the tray menu, a deep link, a relaunch, a toast's button) funnels through
  `ShowFromTray`, the tray icon stopped opening the launcher **permanently**. A user's log
  has eleven clicks over three minutes, each answered with `visible=True … native=hidden`;
  `Get-Process` agreed, reporting `MainWindowHandle: 0` on a live process. Three things
  keep it shut: the hide happens after `Show()` returns (above); every `Show()` of the main
  window is wrapped in `TrayStartParking.EnterWpfShow`, which STATES that the show is WPF's
  own instead of making the guard infer it from `Visibility`; and `ShowFromTray` calls
  `TrayStartParking.ReconcileVisibility` afterwards, so a desync from any future cause is a
  logged blip that repairs itself rather than a launcher nobody can open. Pinned by
  `TrayStartParkingTests` — `THE_THIRD_REPORT_WpfsOwnShowIsNotForeignEvenWhenItsLoadedHandlerAlreadyHidIt`
  is the regression; note the pre-existing `WpfsOwnShowIsLeftAlone` passed throughout,
  because it fed the pure function the easy value (`Visibility.Visible`) that production
  never supplied. **The real check is launching the app** — no unit test can see a real
  `WS_VISIBLE`, and `MainWindowHandle != 0` is the cheapest honest oracle.
  Don't split the toggle back into separate checkboxes (the user asked for one), and
  keep `--minimized` on the registration side (not a config field) so manual launches
  aren't affected.
  **The default-ON mechanics — three coupled facts, none optional:**
  (1) **Flipping the config defaults alone does NOTHING visible.** `LoadFromConfig`
  sets the checkbox from `StartupRegistrationService.IsRegistered()` — the **REGISTRY**,
  not the config — and the Run key is only ever written by `Apply`. A config default of
  `true` with no Run key yields the *identical* unchecked checkbox plus a silent
  divergence (`MinimizeToTray=true` keeps the tray icon resident while the checkbox
  reads off). This is the trap: the reported "why does it appear to activate?" was
  exactly the registry and the config agreeing on OFF.
  (2) **The seed is keyed off `LauncherConfig.BackgroundDefaultSeeded`, NEVER off "the
  Run key is missing".** `MainWindow`'s ctor (right before the `EnableJoinLinks` line —
  the mirror pattern) calls the pure `StartupRegistrationService.PlanStartup(seeded,
  startWithWindows, alreadyRegistered)` → `BackgroundStartupPlan(SeedNow, Register,
  ShowNotice)`, then executes it: on `SeedNow` it sets the marker **FIRST** (so a failed
  registry write — managed-PC policy, AV — can't leave the seed retrying every launch),
  **FORCES** the three flags true, saves, and `Apply`s. Keying it off the missing key
  would silently re-enable auto-start the launch after an opt-out — **a default that
  won't stay off is malware behaviour**, and it's the single worst bug this feature
  could ship. Pinned by `BackgroundStartupPlanTests.OptedOut_NeverReArms`.
  (3) **The seed FORCES the flags instead of reading them, and that's what reaches
  EXISTING users** — their config has a persisted `startWithWindows:false` that
  overrides the new `= true` default at deserialisation, so reading it would seed
  nobody. A pre-existing `false` is treated as "never chose" (the toggle used to default
  off), not "declined". Once seeded, the flag is obeyed literally and forever;
  `Apply(plan.Register)` runs every launch, which self-heals the registered exe path
  (the portable binary moves) and clears a stale key after an opt-out.
  **The Run key targets the STABLE installed copy when one exists, NOT the volatile
  running exe — this closed a confirmed "auto-start did nothing" bug.** (The
  `wol-launcher://` scheme follows the same resolver now, and both registrations log what they
  replaced — `StartupRegistrationService.DescribeChange`: "was not registered" / "unchanged" /
  "was '…'" — because three loose copies on one disk each re-registered themselves every launch
  and no log said which had been displaced. A duplicate instance's log lines name their own copy
  too: `(this copy: '<path>' <tag>)`.) The self-heal
  used to write `Environment.ProcessPath`, so launching a portable/dev build
  (`publish\`, `bin\Debug\`, a moved download) re-pointed the key at THAT path — and
  if it was gone by the next Windows login (a `build-release.ps1` that wiped `publish\`,
  a `dotnet clean`, a re-downloaded exe), login silently launched nothing (forensically
  confirmed: Run key → deleted `publish\` exe, no auto-start session logged, no crash).
  Both `Apply` call sites (the ctor self-heal at `MainWindow` ~249 and the Settings save
  `SaveButton_Click` step 1b) now pass `exePathOverride: SelfInstallService.ResolveAutoStartExe()`,
  whose pure core `SelectAutoStartExe` (unit-tested `AutoStartTargetTests`) returns
  `CanonicalExe` when `File.Exists(CanonicalExe)` else `Environment.ProcessPath`. So once
  a stable copy exists (the user did "Install on this PC", or accepted the opt-in prompt
  below), running ANY volatile build heals the key back to the durable canonical path
  instead of clobbering it. **This does NOT auto-install** — it only PREFERS an existing
  canonical copy, so a not-installed portable user is byte-for-byte unchanged. Dev
  trade-off (accepted): login opens the canonical copy (possibly an older build than the
  one you run by hand); to change what auto-starts, re-run "Install on this PC" from the
  build you want. **Enabling the toggle from a portable exe with NO canonical copy yet
  OFFERS an opt-in self-install** (`SaveButton_Click`: `MessageBox` YesNo, keys
  `DlgSettingsBgInstallPrompt{Title,Body}` / `DlgSettingsBgInstallFailed`) — Yes runs
  `SelfInstallService.Install()` and the Run key then points at the canonical copy; No
  registers the portable path as before (fragile, their choice; a failed install falls
  back the same way). The prompt is explicit consent, so it respects SelfInstallService's
  OPT-IN contract — don't turn it into a silent auto-copy.
  **Two registry facts that mislead:** Task Manager's Startup tab **disables without
  deleting** our Run value (it writes `Explorer\StartupApproved\Run`), so a TM-disabled
  entry still reads as registered by `IsRegistered()` and the checkbox shows checked —
  deliberately not parsed (Windows honours its own disable no matter what we write). And
  because `Apply` re-runs each launch, a Run value deleted by an external cleaner (NOT
  via our checkbox, which sets the flag) does come back — that's the same self-heal
  contract `DeepLinkService.EnsureRegistered` has, and the flag remains the opt-out.
  **Why offering it at all is defensible despite the old AV rule:** the observed
  Defender FP (`Win32/Injector`) came from the **compression packer**, not the Run key —
  no FP was ever traced to auto-start; Steam/Discord/Epic/OneDrive all ship a Run key;
  and the project already ships a default-ON HKCU write (`EnableJoinLinks`). The risk is
  **speculative, not measured**. What survives from the old rule is the part worth
  keeping — **it is never SILENT** — and it is now satisfied by asking instead of by
  apologising: `BackgroundConsentDialog` names the change and where to undo it *before*
  the write. The tray balloon that used to do that job afterwards is gone. **Don't put
  the silent seed back** — the balloon was the mitigation for it, and neither is needed
  now. (SignPath remains the durable mitigation for the whole unsigned-binary AV class.)
  **The Settings save no longer discards `Apply`'s return value.** It runs in
  `SaveButton_Click` **step 1b, BEFORE any `_config` mutation** (same "validate first,
  don't half-apply" shape as the catalog-repo check), and a `false` shows the red
  `DlgLauncherSettingsStartupFailed` hint + switches to the General tab + returns
  without closing. Discarding it produced a self-contradicting silent failure: config
  saying "on" while the registry-backed checkbox came back unchecked, unexplained.
  **The label/hint say what the toggle DOES (start with Windows) — don't revert them to
  the presence claim.** The old copy ("stay shown as connected even without the window
  open") described what the user ALREADY had: presence rides an always-on `/global/ws`
  socket gated only on `SignedIn`, and `CloseToTray` defaults on — so it read as "isn't
  this already happening?", which is what made the toggle look broken. Same trap in the
  tooltip: "closing the window keeps it running" belongs to `CloseToTray`, a different
  checkbox.

- **Closing the window (X / Alt+F4) hides the launcher to the tray by default —
  governed by `LauncherConfig.CloseToTray` (default TRUE), with a one-click opt-out —
  and EVERY intentional `Application.Current.Shutdown()` MUST set the static
  `MainWindow.HardExitRequested = true` first, or it hides instead of quitting.**
  `MainWindow.OnClosing` intercepts a bare user close when `!HardExitRequested &&
  _config.CloseToTray` → `e.Cancel = true; HideToTray()` + a ONE-TIME onboarding
  balloon (`MaybeShowClosedToTrayHint`, guarded by `ClosedToTrayHintShown`, fires the
  `TrayClosedHint*` balloon directly regardless of `ShowToastNotifications`). The tray
  icon's → **Exit** (`RequestHardExit`) is the way to fully quit; the minimize button
  is untouched (it never hits `OnClosing`, still goes to the taskbar). **`HardExitRequested`
  is STATIC on purpose** because two real-exit paths live OUTSIDE MainWindow —
  `LauncherUpdateDialog` (self-update relaunch) and `SelfInstallService` (self-install
  relaunch) — and must signal a hard exit before their `Shutdown()`; without it the
  relaunch would hide the old instance to the tray and the new copy would hang on the
  single-instance mutex. The invariant "set `HardExitRequested` before any intentional
  `Shutdown()`" covers all six real-exit sites: tray Exit + game-start-close (via
  `RequestHardExit`), brand-menu Exit, the two elevated relaunches (install/update),
  self-update, self-install. (`App.OnStartup`'s second-instance `Shutdown()` is exempt —
  it runs before a MainWindow exists.) **But a USER's Exit must not call `Shutdown()` at
  all — `RequestHardExit` calls `Close()`** (tray Exit, brand-menu Exit, game-start-close and
  the deferred exit after a match result all go through it). During `Application.Shutdown`
  WPF raises `Closing` but IGNORES `Cancel`, so the two things `OnClosing` exists to do — wait
  for a match result still being sent, and honour a "No" to "quit during a match?" — never
  happened for the ordinary way to quit; OnClosing's own tail calls `Shutdown()` once the close
  really proceeds. Only the relaunch paths keep `Shutdown()` (a new process is already waiting
  on the mutex). Pinned by `ExitRoutingTests`; details in `.claude/rules/multiplayer.md`.
  `CloseToTray` is **INDEPENDENT of the "Run in
  background" bundle** (it adds NO registry/persistence, so no new AV signal) and is
  toggled by its own re-surfaced "Minimize to tray on close" checkbox
  (`MinimizeToTrayCheck`, wired to `_config.CloseToTray` in `LauncherSettingsDialog`
  load/save — NOT to `MinimizeToTray`); `MinimizeToTray` now only feeds the bundle +
  `UpdateTrayIconVisibility` keepResident (which also ORs in `CloseToTray`). Don't
  re-collapse the checkbox, don't fold `CloseToTray` back into the run-in-background
  toggle, and don't add a `Shutdown()` without the hard-exit flag.

- **The portable single-file exe can self-install to a stable location —
  `Services/SelfInstallService.cs`, opt-in, NOT a return to Inno Setup.** The launcher
  ships as one signed self-contained exe; that's fragile for "run in background"
  (a Downloads-folder exe that gets moved/deleted breaks auto-start). `SelfInstallService`
  copies the running exe to `%LocalAppData%\Programs\Aoe3ModLauncher\Aoe3ModLauncher.exe`,
  creates Start-Menu + Desktop shortcuts (reusing `NativeInstallService.CreateShortcutFile`,
  now `internal`; the exe is its own `.lnk` icon source), then relaunches from there and
  shuts down the portable instance. **Single-instance handoff:** the relaunched child
  carries `SelfInstallService.FromInstallArg` (`--from-install`) and `App.OnStartup`, when
  it sees that arg and the mutex is still held by the exiting parent, **waits up to 5 s**
  (`WaitOne`, treating `AbandonedMutexException` as acquired) instead of quitting as a
  duplicate — without this the relaunch aborts. The self-update keeps swapping in place at
  the installed path. Exposed via a "Install on this PC" button in Launcher Settings →
  Maintenance, hidden when already `IsInstalled()`. Don't reintroduce an installer
  toolchain — this is the deliberate lightweight alternative.
  **Whether the install ALSO enables "run in background" (auto-start) is governed by the
  SINGLE GENERAL toggle `StartWithWindowsCheck`, NOT a separate install-time checkbox.**
  There USED to be a second, pre-checked `InstallRunInBackgroundCheck` next to the install
  button — it was REMOVED because it duplicated / contradicted the GENERAL "Ejecutar en
  segundo plano" toggle (two competing controls for the same setting, shown in disagreement).
  Now `SelfInstallButton_Click` reads `StartWithWindowsCheck.IsChecked`: if on, it enables
  the three background flags + `_config.Save()` + registers auto-start — and MUST pass
  `StartupRegistrationService.Apply(..., exePathOverride: SelfInstallService.CanonicalExe)`
  because it still runs from the PORTABLE exe, so `Environment.ProcessPath` (the default)
  would register the wrong path. If the toggle is off, the install registers NOTHING (no
  Run-key). **AV note (REVISED TWICE):** the rule was once "default OFF = no Run-key
  persistence at all", then "ON by default but never silent, because a tray balloon
  announces it". Both are dead: auto-start is now **asked for** on the first launch
  (`BackgroundConsentDialog`), which satisfies "never silent" by construction and needs no
  balloon — see the run-in-background bullet (the observed Defender FP was the compression
  packer, not the Run key). By the time the user reaches this button the question has been
  answered, so if they said yes the `exePathOverride` here is what re-points the Run key
  from the portable exe to the installed copy; if they said no there is no key to re-point
  and the toggle above is what turns it on. The durable fix for the whole self-signed-binary AV class is still the
  SignPath trusted signature. Don't re-add a second run-in-background checkbox.
  **The auto-start Run key now PREFERS this canonical copy whenever it exists, and the
  toggle OFFERS this install opt-in when it doesn't** (see the run-in-background bullet's
  Run-key-target paragraph): `SelfInstallService.ResolveAutoStartExe()` (pure core
  `SelectAutoStartExe`, pinned by `AutoStartTargetTests`) returns `CanonicalExe` when it's
  on disk else `Environment.ProcessPath`, and BOTH background `Apply` call sites (ctor
  self-heal, Settings save) feed it through `exePathOverride`. So a stable copy protects
  auto-start from being clobbered by a volatile launch, and enabling the toggle from a
  never-installed portable exe prompts (opt-in, `MessageBox` YesNo) to create one. This
  keeps SelfInstallService's "nothing runs automatically" contract intact — the copy is
  only ever made by an explicit "Install on this PC" click OR an explicit Yes on that
  prompt, never silently.
  **A THIRD entry point makes this automatic for players who never open Settings: a
  ONE-TIME first-launch offer (`MainWindow.MaybeOfferSelfInstall`, called from the Loaded
  handler right before `MaybeShowBackgroundSeedNotice`).** Auto-start is default-ON but a
  portable exe the player later moves/deletes silently breaks the Run key — the exact
  `publish\` bug the maintainer hit — and a player won't think to run "Install on this
  PC". So the first time we're running a portable build with auto-start on, the launcher
  OFFERS the same install: gated on `!App.StartMinimized && _config.StartWithWindows &&
  !SelfInstallService.CanonicalLooksRunnable() && !_config.SelfInstallPromptShown` (a
  VISIBLE/manual launch — never a `--minimized` tray launch, where a modal over a
  tray-hidden window would be wrong; auto-start on; no runnable canonical copy yet; not
  offered before). It sets `SelfInstallPromptShown = true` + `Save()` **FIRST** (same
  rationale as the seed marker — a failed/declined attempt must never re-nag), then a
  `MessageBox` YesNo reusing the SAME strings as the Settings prompt
  (`DlgSettingsBgInstallPrompt{Title,Body}` / `DlgSettingsBgInstallFailed` — zero new
  strings; that copy already reads "runs from this .exe, auto-start breaks if you move/
  delete it, install a stable copy?"). Yes → `SelfInstallService.Install()` → on success
  `RelaunchInstalledAndExit()` (hard-exits; the canonical instance self-heals the Run key
  to the canonical exe via its ctor `Apply(ResolveAutoStartExe())`), on failure a warning
  and stay portable; No → stay portable. It returns true when it showed the dialog, and
  the Loaded handler then sets `_pendingBackgroundSeedNotice = false` so the tray seed
  balloon doesn't ALSO fire — first-launch onboarding is one popup, not two. If a runnable
  canonical copy already exists (the maintainer, a returning installed user) it stays
  silent (auto-start is already durable). Still opt-in — an explicit Yes — so the
  "nothing installs itself" contract holds. Don't key the offer off the missing Run key
  (that's the `SelfInstallPromptShown` marker's job), and don't drop the `!StartMinimized`
  gate (no modal over the tray).
  **The offer is a THEMED dialog, not the white OS `MessageBox` — and the first-run UI
  language is auto-derived from the Windows display language.** The onboarding used to pop
  the raw Windows `MessageBox`, which (a) clashed with the dark "dorado imperial" theme and
  (b) showed in ENGLISH — the config default `Language="en"` didn't look at the OS, so a
  mostly-Spanish audience's very first screen was English. Two coupled fixes: **(1) the UI
  language FOLLOWS the Windows display language until the user overrides it in Settings.**
  `MainWindow.ApplyStartupLanguage()` (called in the ctor where `Strings.SetLanguage` used to
  be, ~:309): while `LauncherConfig.LanguageExplicitlyChosen` is false, it re-derives
  `Language = DefaultLanguageForCulture(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName)`
  every launch (pure, unit-tested `DefaultLanguageTests`: `"es"` → `"es"`, else → `"en"` — only
  two ship), saves if it changed, then `Strings.SetLanguage`. This applies to **fresh AND
  existing configs** (an existing config predates the flag → deserializes false → follows the
  OS), which is the whole point — a "fresh-config only" version was tried first and DIDN'T
  work, because every existing user's config already said `en` so it never applied.
  `LanguageExplicitlyChosen` flips to true ONLY in `LauncherSettingsDialog.SaveButton_Click`
  and ONLY when the picked language actually differs from the current one (saving Settings
  without touching the language must not silently lock it); after that the launcher holds the
  user's pick and stops following the OS. There is NO first-run popup (an earlier
  `FirstRunLanguageDialog` chooser was removed — the ask was "just start in the Windows
  language", silently). Use `CurrentUICulture` (the Windows DISPLAY language), not
  `CurrentCulture` (regional format); the detected culture is logged for diagnosis. Don't move
  the derivation back into `Load()` (it's centralized at startup so it covers existing configs
  and is idempotent), and don't drop the "only on actual change" guard on the explicit-choice
  flag. **(2) `SelfInstallPromptDialog`** — the themed version of the install offer (modeled on
  `PasswordPromptDialog`: `WindowStyle=None` + shared `controls:TitleBar` + `BgBase`, modal
  `ShowDialog` so `DialogResult` is valid), reusing the SAME Tarea-H strings
  (`DlgSettingsBgInstallPrompt{Title,Body}`) plus button labels
  `DlgSettingsBgInstallPrompt{Yes,No}`; `MaybeOfferSelfInstall` shows it (`ShowDialog() ==
  true` = install) instead of the `MessageBox`. The rare install-FAILURE path keeps its
  `MessageBox` (edge case). Don't re-add a first-run language popup. **Existing-user
  transition:** they get all of this via the normal self-update (the exe is swapped in place
  at their current path); their next manual launch follows the OS display language (unless
  they'd picked one in Settings) and shows the themed install offer in that language.
  **`Install()` copies the WHOLE build folder for a framework-dependent build, not just
  the exe — and auto-start only registers a canonical copy that's actually RUNNABLE.**
  A confirmed second cause of "auto-start launched nothing": `Install()` used to
  `File.Copy` only the exe, on the assumption it's always the self-contained single-file
  build. But self-installing from a dev `bin\Debug\`/`bin\Release\` build (a ~0.29 MB
  **framework-dependent apphost** that needs `Aoe3ModLauncher.dll` + the dependency DLLs
  beside it) copied only the stub → a canonical copy that fails before .NET starts (no
  log, no crash). Fix: the copy logic is the testable seam
  `SelfInstallService.CopyPayload(sourceExe, destDir)` — framework-dependent (a sibling
  `Aoe3ModLauncher.dll` sits next to the exe) copies the whole output folder recursively
  (`CopyDirectory`: exe + DLLs + `*.runtimeconfig.json` + `*.deps.json` + `runtimes\`);
  self-contained single-file (no sibling DLL, e.g. `publish\`) copies just the exe as
  before. Paired with it, `ResolveAutoStartExe` now gates on the pure
  `SelfInstallService.CanonicalRunnable(exeExists, siblingDllExists, exeLength)` (via
  `CanonicalLooksRunnable`): a canonical exe counts only when it exists AND (a sibling DLL
  is present OR the exe is ≥ `SelfContainedMinBytes`=50 MiB — the apphost is ~0.29 MB, the
  single-file ~165 MB, so it separates cleanly). A present-but-broken apphost is NOT
  registered — auto-start falls back to the running exe, and the Settings toggle's opt-in
  prompt fires (its gate is `!CanonicalLooksRunnable()`, so a broken copy re-offers the
  install). Pinned by `AutoStartTargetTests` (`CanonicalRunnable` cases + `CopyPayload`
  FD-copies-all / single-file-copies-only-exe). **Self-update caveat, and it was NOT
  harmless as this bullet used to say:** the swap replaces the single self-contained exe in
  place, so upgrading a framework-dependent canonical install left `*.deps.json` +
  `*.runtimeconfig.json` + `Aoe3ModLauncher.dll` beside the bundle for ever. The two `.json`
  are the developer-build signal `LauncherUpdateGate.IsDeveloperBuild` reads (so that copy
  stopped self-updating and gating multiplayer) and the `.dll` is what `CopyPayload` reads as
  "copy the whole folder". Two guards now: the gate also requires a stub-sized exe (see the
  dev-build bullet under *Tests & verification*), and `LauncherUpdateService.CleanupOldVersion`
  runs the pure `SelectStaleBuildFiles` at every startup — beside a bundle it deletes exactly
  those three (the `.json` by pattern, the `.dll` by the exe's own stem; the `.pdb` and the
  third-party DLLs stay), beside a stub it deletes NOTHING, so `bin\Release` is never touched.
  It lives at startup rather than in the swap because the folder it exists for was put in that
  state by a release that had none of this code. Pinned by `LauncherUpdateServiceTests`
  (`ABuildOutputIsNeverTouched` is the one that matters).
  **The counterpart is "Uninstall from this PC" — `SelfInstallService.UninstallAndExit(config,
  removeUserData, exitLauncher)` behind the themed `SelfUninstallDialog` (2026-10-28) — and a
  PORTABLE exe gets it too, as "Remove from this PC".** There is no MSI/Inno, so the launcher never
  appears in "Add or remove programs"; this is its only uninstall. It used to be a white
  `MessageBox` YesNoCancel, offered only to the installed copy, that left the temp folder, Task
  Manager's record, leftover mod keys and any redirected game folder behind — and whose script
  deleted NOTHING for a player whose user folder is not plain ASCII. The rules, all load-bearing:
  (1) **It NEVER touches an installed mod, the player's Age of Empires III or their saved games,
  and the window says so by NAME** (`InstalledModNames`: the mods with an install on disk, by
  display name, a folder name for one that left the catalogue, never an id). A mod is uninstalled
  from its own menu; mods keep their private keys, so they keep working without the launcher.
  (2) **What goes is planned by the pure `PlanRemoval`**: the installed copy's folder, the scratch
  folder `%TEMP%\WarsOfLibertyLauncher`, the self-update leftovers beside a portable exe (`.old`,
  `.new`, the CURRENT `.new.part` the startup sweep deliberately keeps, the legacy pair), and the
  data folder ONLY when its box is ticked — unticked by default; the window lists what it holds
  (settings, AI statistics, deck history, addon copies, logs, Repair backups) and warns in amber
  about recordings still waiting to upload and about Repair's backups. Every folder must exist,
  carry the name the launcher gives it (a moved data folder must hold `launcher-config.json`),
  pass `IsSafeToDeleteTree` (never a root, never a folder that IS or CONTAINS a special folder:
  profile, Documents, Downloads, Program Files, Windows…) and NOT hold the running exe — except the
  installed copy's own folder when that IS what runs. **A portable exe and its folder are never
  deleted**; the window says "this file stays — delete it yourself".
  (3) **The order keeps it safe** (`LauncherSettingsDialog.UninstallButton_Click`): blockers
  (`UninstallBlockerFor`: a game running, a match whose result is owed, an install/update/repair,
  the launcher running as ANOTHER Windows account — whose data, registry and shortcuts are that
  account's) are checked before the window, after it and after the key prompt; then
  `RestoreGameFolders` (a mod redirect left in place once the launcher is gone would keep the real
  `My Games\Age of Empires 3` or `bin\` renamed "(AoE3 vanilla)" for good — it stops with a reason
  when it cannot put them back); then the leftover keys (in this process when elevated, else ONE
  helper prompt; declining keeps them); then `UninstallAndExit`, which starts the delete script
  BEFORE removing anything, then removes the Run key, Task Manager's `StartupApproved` record
  (`ForgetStartupApproval`), `wol-launcher://` and the shortcuts, and — when the data stays —
  `ForgetOnUninstall` (auto-start off, or another copy would register itself again; the Discord
  session cleared, its token is plain text) and leaves through `RequestHardExit`. If the window
  does not close (`_windowClosed` false) the script is killed and nothing is deleted.
  (4) **The script (`BuildDeferredDelete`) names no path and waits on a LOCK FILE.** Every path
  arrives in an environment variable (`AOE3ML_DEL_n`, `AOE3ML_FILE_n`, `AOE3ML_LOCK`, `AOE3ML_SYS`,
  and the script's own via `AOE3ML_SCRIPT`) and the text is ASCII: cmd reads a script in the
  console code page, so the old one mangled `C:\Users\José` and deleted nothing, and a `%`, `&` or
  `!` in a path became syntax. It waits for `aoe3ml-uninstall-<guid>.lock`, which the launcher
  holds open (`FileShare.None` + `DeleteOnClose`, in a STATIC field so it cannot be finalized
  early) until the process ends — never for a PID, which can be reused and which a failing
  `tasklist` made read as "exited". `ping` is called by its System32 path and cmd starts IN
  System32 with `/d /v:off /s /c ""%AOE3ML_SCRIPT%""` (cmd searches the current folder first, and
  a portable exe lives in Downloads); a missing variable ends the script before any delete; after
  `MaxWaitTicks` (300 s) it gives up and deletes nothing; it deletes twice, seconds apart (an
  antivirus scanning just-released files), then itself.
  Pinned by `SelfUninstallTests` (the plan's refusals, the script, and one test that RUNS the real
  script on a folder under a `José 100% & !` path — nothing moves while the lock is held, then
  exactly the given folder and file go), `PrivateKeySweepTests`, `PrivateKeyHelperTests` and
  `DialogXamlTests.TheSelfUninstallWindowCancelsByDefaultAndListsOnlyWhatIsThere`. No test calls
  `UninstallAndExit`.

- **The launcher self-update (`LauncherUpdateService`) verifies before it
  swaps, and the swap is reversible — don't loosen either.** Detection is
  still **tag-based** (compare GitHub's `releases/latest` `tag_name` to
  `config.LastInstalledLauncherTag`, decoupled from AssemblyVersion except as
  the no-saved-tag fallback — see (1)), but the flow is now hardened in four
  load-bearing ways: (1) **SemVer guard** —
  `CheckAsync` only offers an update when the remote tag parses as a *strictly
  newer* SemVer than the installed one (`TryParseSemVer` strips a leading `v`
  and any `-rc`/`+commit` suffix). The guard compares the remote tag against an
  **effective current version**, and **the order was REVERSED after a real report**: the
  binary's own stamp first (`CurrentInformationalTag`, which carries a letter suffix),
  then the saved tag, then the numeric AssemblyVersion. **The saved tag used to win, and
  that is a claim about a FILE that may no longer be the one running.** The config lives in
  `%LocalAppData%` and is deliberately decoupled from where the `.exe` sits, so downloading
  an older release by hand reads the tag a newer one wrote: a `1.0.12e` concluded it was
  already `v1.0.13` and went quiet **permanently**. The maintainer's own log had printed the
  contradiction all along — `Current tag: 'v1.0.13', AssemblyVersion: 1.0.12.0` — and nothing
  acted on it, so that line now carries the binary's stamp AND the conclusion, which it never
  did — and the conclusion names the BINARY too: `nothing newer than 'vX'` is labelled through
  `LauncherUpdateService.EffectiveCurrentTag`, the same tag the decision runs on, where it used
  to print the saved tag and read `'—'` on every copy that never updated itself (pinned by
  `NoUpdate_IsLabelledWithTheRunningBinary`). `MainWindow.CheckForLauncherUpdateInnerAsync` also **re-stamps the saved tag from the
  binary** whenever `SavedTagContradictsBinary` says they disagree. (It used to drop the cached
  ETag with it, and that was not enough — see (4) for what replaced it.) The saved tag survives as the FALLBACK for the reason it
  was ever first — a build published without `-Version` carries no stamp and cannot say what
  it is. This closed a
  real bug: an empty saved tag used to fall through to prompt-on-any-difference,
  so a freshly-downloaded `v0.9.9` offered an "update" to `v0.9.9` and showed
  `current: —` (it hit every user the first time they opened the .exe). The
  fallback relies on `build-release.ps1 -Version` stamping the AssemblyVersion,
  so **release builds must pass `-Version`** (and use SemVer tags like `v0.9.8`)
  for both the "don't update backwards" guard and self-recognition to engage; a
  non-SemVer SAVED tag still keeps the prompt-on-difference fallback so a weird
  tag scheme can't silently hide an update. The decision lives in the pure,
  network-free `EvaluateUpdate` (saved-tag → dismissed-tag → SemVer guard),
  pinned by `WarsOfLibertyLauncher.Tests/LauncherUpdateServiceTests`.
  (2) **Integrity + authenticity verification** runs inside
  `DownloadUpdateAsync` *before* the binary is usable, and on failure deletes
  the downloaded `_new.exe` and throws `UpdateVerificationException` (the dialog
  shows a localized `DlgLauncherUpdateVerifyFailed*` message). **SHA-256**: the
  expected hash comes from GitHub's per-asset `digest` field, falling back to a
  `SHA256:`/`SHA-256:` line parsed out of the release **body**
  (`ExtractExpectedSha256`) — which is exactly the paste-ready line
  `build-release.ps1` now prints. The check is **deliberately tolerant**: a
  missing published hash logs a warning and *proceeds* (so pre-hash releases
  still self-update) rather than hard-blocking. **Authenticode**: the
  downloaded `.exe` must be signed by the **same `Subject` as the
  currently-running binary** (read at runtime via
  `X509Certificate.CreateFromSignedFile`, NOT hard-coded `CN=Gorgorito`, so a
  cert rotation needs no code change); if the running binary is itself unsigned
  it can't establish an expected signer and only warns. **Note this is a
  same-signer check, not a trust-chain validation** — the self-signed cert
  isn't in a CA chain; the guarantee is "same publisher as the binary the user
  already trusts and is running", which is the meaningful one for a
  self-updater. (3) **Atomic swap with rollback** — `RelaunchUpdated` renames
  `current → .old` then `new → current`; if the second move fails (AV lock,
  partial write) it **restores `.old → current`** and throws, so the user is
  never left with no executable at the launcher's own path. `CleanupOldVersion`
  (called early on startup) also sweeps an orphaned staged update, not just
  `.old` — see the SELF-UPDATE STAGING FILE bullet below for what it sweeps and
  the one thing it must never touch. (4) **Conditional fetch (ETag/304) — and the ETag
  travels WITH the release it fingerprints.** `CheckAsync` caches GitHub's ETag together with
  the tag that same response named (`LauncherConfig.LauncherReleaseETag` +
  `LauncherReleaseTag`) and sends `If-None-Match` **only when `ShouldSendCachedETag` says that
  release is not newer than the running binary** (`EvaluateUpdate` would not offer it here). So
  a `304 Not Modified` can only ever mean "the latest is still a release I am not older than" —
  no update, correct by construction — while still sparing the unauthenticated GitHub
  rate-limit (60 req/h per IP — a real concern behind shared NAT / Radmin). Every return path
  carries the pair (`ResponseETag` + `ResponseETagTag`: the `catch` hands the cached pair back
  unchanged, and a 200 with no `tag_name` has no tag and is not cached), and
  `MainWindow.CheckForLauncherUpdateInnerAsync` persists it after EVERY check through
  `ReleaseETagToPersist` — an update pending included, which is safe because a newer release's
  ETag is never sent — logging `cached the ETag of release vX`. **That write is BEST-EFFORT,
  and so is the saved-tag re-stamp in (1):** both run before the pill, the bell and the
  multiplayer gate are decided, and `LauncherConfig.Save` is a bare `File.WriteAllText`, so a
  config the antivirus holds open used to throw out of the method and leave that session with
  none of the three. A failed save logs `could not cache the ETag…` and keeps the values in
  memory for the next successful one. **Why the pair, from a real
  bundle:** the config is shared by every copy of the launcher on the machine, and a player
  ran a v1.0.15b copy from the Desktop, started with Windows, beside v1.0.15f. The f copy cached
  v1.0.15f's ETag in the old `launcherUpdateETag`; the b copy's startup gate sent it, got a 304
  and reported "nothing newer" — the ETag fingerprints the REMOTE release and says nothing
  about the binary asking — and b's MainWindow saved that ETag straight back, although it had
  just dropped it for the saved-tag contradiction in (1). Stuck on every launch for as long as
  v1.0.15f stayed the latest release. **The legacy `launcherUpdateETag` is blanked on EVERY
  load** (`MigrateLegacyLauncherETag` + the pure `ApplyLegacyLauncherETagMigration`), not once,
  because older copies sharing the config keep writing it and each blanking lets such a copy
  ask a real question; nothing moves to the pair, since the old value never said which release
  it was. An older copy that SAVES the config drops the pair (it does not know the keys) —
  harmless: the next check is a full one and caches it again. **The 304 shortcut originally
  rested on two claims and BOTH were false**: that the binary never moves backwards — a
  hand-swapped `.exe` does exactly that — and that anything not installed was saved as
  `SkippedLauncherTag`, which is now **dead code** (`MainWindow` passes `""` and the only
  writer sets `""`; the persistent dismissal was removed when the pill replaced the modal).
  **A check that gets NO answer says so — `UpdateCheckResult.CheckFailed`.** The catch
  (offline, the gate's 6-s cancellation, a 403/5xx) hands the cached pair back unchanged as
  before, through `LauncherUpdateService.FailedCheck`, and now also flags it: it used to be
  shaped exactly like a 304, and every reader treated "no answer" as "nothing newer" — see
  item (d) of the startup auto-update bullet for what that cost.
  **The manual button still forces a check with no `If-None-Match`** — now a backstop, since a
  304 is the truth, at one request on a path that runs once. A genuinely new release changes
  GitHub's ETag → `200` → re-evaluated. Pinned by
  `LauncherUpdateServiceTests.THE_ONE_THAT_MATTERS_TwoCopiesSharingAConfigEachGetTheTruth`
  (b, f, b, b, f, b, reading CheckAsync's own request through
  `LauncherUpdateService.BuildLatestReleaseRequest`: offered exactly on the b's, and f's launches
  still a 304 — it used to call `ShouldSendCachedETag` itself, so reverting the call site left it
  green), the `ShouldSendCachedETag` theory, `StartupUpdateStateTests` and
  `LauncherConfigMigrationTests`. Asset selection (`FindExeAsset`) prefers the exact name
  `Aoe3ModLauncher.exe`, falling back to the first `.exe` only when there's no
  exact match, and the `HttpClient` has a 15 s timeout so a slow GitHub doesn't
  stall the startup `WhenAll`. The dialog also surfaces the release `body` as a
  **"Novedades"/"What's new"** section (`ReleaseNotesSection`, collapsed when
  empty). **Publishing contract:** ship a SemVer-tagged release with the signed
  `Aoe3ModLauncher.exe` asset and paste the `SHA256:` line from
  `build-release.ps1` into the release notes (or rely on GitHub's `digest`).
  **(5) Letter versions (WoL-style: `v1.0.5a` < `v1.0.5b` < `v1.0.6`) are now
  understood, and a manually-downloaded binary recognises itself.** `TryParseSemVer`
  parses a trailing letter suffix into a base-26 rank (`LetterRank`: no letter = 0,
  `a`=1…`z`=26, `aa`=27) packed into `Version.Revision`, so `1.0.5 < 1.0.5a < 1.0.5b
  < 1.0.6` compares with plain numeric `Version` ordering — change `LetterRank` and
  you change the whole comparison. `EvaluateUpdate` gained a `currentInformationalTag`
  param and its **effective-current** priority is now `informational tag → saved tag
  → numeric AssemblyVersion` (see (1) — the binary outranks the saved tag;
  `EffectiveCurrentTag` is that rule's one definition). The informational tag comes from the new
  `CurrentInformationalTag` (reads `AssemblyInformationalVersionAttribute`, strips
  SourceLink `+commit` metadata, never null — falls back to
  `FormatVersionTag(CurrentVersion)`), which `build-release.ps1` stamps with the full
  letter string (the numeric AssemblyVersion can't hold the letter). This closed the
  letter-suffix twin of the empty-saved-tag bug: a freshly-downloaded `v1.0.5a` with
  no saved tag used to offer to "update" to `v1.0.5a` (its AssemblyVersion read
  `1.0.5`); reading the informational tag lets it recognise itself. Pinned by the
  letter-version cases in `LauncherUpdateServiceTests`.
  **(6) The update prompt is a persistent non-modal PILL, not an auto-modal — and since the
  startup auto-update below, it is the FALLBACK rather than the normal path.**
  The old flow auto-popped a modal on startup and `Cancel` saved `SkippedLauncherTag`,
  permanently silencing it. Instead `LauncherUpdatePill` (`MainWindow.xaml`, a gold
  pill in the title bar, `IsHitTestVisibleInChrome` so the drag handler doesn't eat
  the click) is shown on **every** launch a newer version exists — no permanent
  dismiss — breathes while somebody can see it (`PulseLauncherUpdatePill` /
  `StopLauncherUpdatePillPulse`, finite breaths on a timer — see the animation-clock bullet) and on click (`LauncherUpdatePill_Click`) opens the
  existing download/restart dialog. Strings `LauncherUpdatePill` /
  `LauncherUpdatePillTooltip`.
  **(7) There is a MANUAL check, in Settings -> Maintenance**, and it exists because there was no
  way to re-run one: the check fires at startup and from the offline chip, and **that chip is only
  on screen while you are offline**. Anyone whose check went quiet — the stale saved tag in (1),
  the cached ETag in (4) — had to edit the JSON by hand to recover. It reuses
  `CheckForLauncherUpdateAsync(force: true)`, which already skips `If-None-Match` and opens the
  dialog itself; the dialog reports the outcome inline through a `Func<Task<bool?>>` callback
  because it is NOT modal and the main window's status bar sits behind it (the same reason the
  mod's own "check for updates" reports inline). **`null` from that callback means no answer —
  never reached, timed out, or an HTTP error (`_lastLauncherCheckFailed`) — and it says something
  different from "up to date"** — collapsing the two is how a broken check reads as a healthy one.
  It used to test `IsOffline` alone, so a 403 or a timeout read as "up to date".
  **(8) The release notes are LINKIFIED** (`Services/LinkedText.cs`, pure + `LinkedTextTests`).
  The notes are shown verbatim from the release body, and those bodies are now a single bare URL
  pointing at a `releases/vX.Y.Z.md` in this repo — so the panel rendered a dead address the reader
  had to retype. Prose becomes `Run`s and each URL a `Hyperlink` opened through **`SafeUrl.TryOpen`,
  never `Process.Start`**: this text arrives from GitHub, so it is exactly the "a url the launcher
  did not author" case that rule exists for. (`GitHubLoginDialog` builds a hyperlink the other way
  and is NOT the model — its target is a constant of the launcher's own.) The splitter's tests are
  mostly REFUSALS, and that is the point: a body with no URL must come out byte-for-byte as it
  always did, a scheme `SafeUrl` would refuse must stay prose rather than become a link that does
  nothing, and a full stop must stay outside the address.

- **THE SELF-UPDATE STAGING FILE IS `<the running exe>.new`, AND BOTH HALVES OF THAT NAME ARE
  LOAD-BEARING — the old hardcoded `WarsOfLibertyLauncher_new.exe` was a SELF-CLOSING TRAP that
  locked a real user out of updating, permanently, with multiplayer closed behind the update he
  could not install.** The failure is worth reading in full, because nothing about it looks wrong
  in a diff and every individual piece behaved as designed.
  `GetPendingUpdatePath` built the download destination from a hardcoded filename (the stale
  pre-rename `<AssemblyName>`) in the directory of the running exe, while `RelaunchUpdated`
  refuses to swap any exe not named `Aoe3ModLauncher.exe`. So: the swap refuses → **what it
  leaves behind is a runnable, freshly-downloaded launcher sitting next to the user's launcher**
  → the user double-clicks it, which is the only sensible move and which the refusal effectively
  invites → from then on `Environment.ProcessPath` IS that file, so `GetPendingUpdatePath`
  returns **the running process's own image** and every future update downloads itself on top of
  itself. On Windows a running image can be RENAMED but not DELETED, so the finalize step threw
  `UnauthorizedAccessException` for ever. Measured in one bundle: the first attempt died after
  **4m38s** (a full ~178 MB download, then the delete at the end), every retry after that died in
  **1 second** (the `.part` was complete → HTTP 416 → the *other* unguarded delete). The two
  properties that close it: **derived from the process path**, so the collision is structurally
  impossible (there is no `s` where `s == s + ".new"`), and **not ending in `.exe`**, so a
  leftover is not double-clickable — which disarms the trap rather than moving it one filename
  over, since a refusal can still legitimately leave the file there. The `.part` inherits both.
  **Staging in `AppPaths.DataDir` was considered and REJECTED**: the swap must still write beside
  the exe, so every reason that folder could refuse a write (Controlled Folder Access on
  Desktop/Documents, an ACL, an AV policy) still applies at the swap — it would only convert a
  fast failure into a 178 MB download followed by the same failure — and a cross-volume
  `File.Move` is a ~178 MB copy at the one moment there is no rollback yet.
  **`CleanupOldVersion` sweeps `.old`, `.new`, AND the two legacy names** (`WarsOfLibertyLauncher_new.exe`
  plus its `.part`), because every launcher that ran the old code left a 178 MB runnable decoy
  behind and **the decoy, not the failed delete, is the actual trap**. Two refusals in
  `SelectStaleSelfUpdateFiles` (pure, `internal`, pinned) are the point: it **never sweeps the
  running executable** — on an affected machine that IS the legacy name, Windows refuses and the
  caller swallows it, so today it is safe only by accident, and "delete the user's only launcher"
  is the one outcome here that cannot be undone — and it **never sweeps the CURRENT `.part`**,
  which a cancelled unattended update deliberately leaves so the next launch resumes over HTTP
  Range. The legacy `.part` IS swept: nothing will ever resume it, the destination name it
  belonged to no longer exists.
  **`AutoUpdatePolicy.IsOurExecutable` now takes a LENGTH and accepts our own self-contained
  bundle under ANY filename**, gated on `SelfInstallService.SelfContainedMinBytes` (50 MiB) —
  the same constant `LauncherUpdateGate.IsDeveloperBuild` and `SelfInstallService.CanonicalRunnable`
  already draw. The name was never the property being protected: the refusal exists to stop us
  renaming a **host** aside (the documented `dotnet.exe` smoke-test disaster), and the filename
  was a cheap proxy for "ours or somebody else's host". The proxy failed and cost that user six
  sessions of refusals. A host is by construction a stub — `dotnet.exe` ~150 KB, the apphost
  ~290 KB, our bundle ~178 MB — so the size tests the real property and the disaster stays
  refused. **The canonical-name check stays FIRST and unconditional**, so the size can only ever
  widen; it is never a new way to refuse something that used to pass.
  ⚠ **The "unknown length" sentinel here is the OPPOSITE of `IsDeveloperBuild`'s, deliberately,
  and it is the pair most likely to be "fixed" by somebody later.** `LauncherUpdateService.RunningImageLength`
  is the single reader and returns `long?`; `IsDeveloperBuild` resolves an unknown to
  `long.MaxValue` (the PLAYER side — a player wrongly read as a developer stops getting updates),
  while `IsOurExecutable` resolves it to `0` (the SAFE side — never rename a binary you could not
  measure). Both call sites say so.
  **Diagnostics: the log header carries `Executable:` — the path AND its size.** The whole
  diagnosis above had to be INFERRED because `Environment.ProcessPath` was logged nowhere, and
  `Startup auto-update: not checking - NotOurExecutable.` is a verdict with its evidence stripped
  out — it fired six times out of six while naming nothing. Same reasoning that put `Version:`
  there. The size is not decoration: it is now what the decision turns on. `RelaunchUpdated` also
  **logs its refusal before throwing** (it threw above its own first log line, which is why
  `Replacing launcher executable...` appeared in no log, ever).
  **Failures are localized now.** `LauncherUpdateDialog` used to render `$"Error: {ex.Message}"`
  at both its download and restart catches — the .NET framework's ENGLISH text in a Spanish UI,
  with a dropped connection, a blocked file and a refused swap all reading identically. The typed
  `DownloadDestinationBlockedException` (carries the path) and `LauncherNotReplaceableException`
  (carries the filename) exist so the dialog can tell them apart; `InvalidOperationException`
  could not be dispatched on, since `RelaunchUpdated` throws that for three unrelated reasons.
  ⚠ **`DownloadDestinationBlockedException` MUST always carry its inner exception** —
  `DownloadService.IsTransientDownloadFailure` walks the chain for `UnauthorizedAccessException`,
  and that walk is the only reason a permission failure is not retried. Construct one bare and
  four full re-downloads come back silently. Pinned by `DownloadRetryTests`.

- **The launcher UPDATES AND RESTARTS ITSELF at startup, before the main window opens
  (`Services/StartupUpdateGate.cs` + the pure `Services/AutoUpdatePolicy.cs`). It is always on,
  there is no setting for it, and THE THREE REFUSALS ARE THE WHOLE FEATURE.**
  `LauncherUpdateGate` already declared that every release is mandatory for multiplayer, but
  installing one meant clicking the gold pill — so anybody who never clicked stayed shut out of
  multiplayer indefinitely, which is not a choice they made. `App.OnStartup` now runs the gate
  between `ApplyTextScale()` and the first window: check, download, swap, restart. Startup is
  the one moment when nothing can be interrupted (no game, no install, no window state to lose),
  and **every failure path ends in the normal launcher** with the pill offering the update by
  hand — an update must never be the reason somebody cannot open the launcher.
  **(1) It must be running as its OWN .exe.** The swap renames `Environment.ProcessPath`, and
  the smoke test this file documents is `dotnet bin/Release/net8.0-windows/Aoe3ModLauncher.dll`
  — where that path is **`dotnet.exe`**. Unattended, without the refusal, every Release smoke
  test would rename the machine's .NET host aside and drop the launcher in its place. It was a
  latent bug for as long as the update needed a click. `RelaunchUpdated` refuses it too, not
  only the policy, so the manual dialog is covered by the same rule. Verified by running the
  smoke test: the log says `not checking - NotOurExecutable` and `C:\Program Files\dotnet` is
  untouched.
  **(2) A relaunch that does not stick must never loop.** If we restart for tag X and X is
  still offered next launch — a release published **without `-Version`**, so its binary reports
  an older informational tag; the wrong asset; a download that fails verification — then every
  launch re-downloads ~170 MB and restarts, for ever, and all the user sees is a launcher that
  keeps closing itself. Writing `lastInstalledLauncherTag` does NOT protect: `EvaluateUpdate`
  deliberately trusts the running binary's own tag over the saved one. Hence
  `autoUpdateAttemptTag` + `autoUpdateAttemptCount` on `LauncherConfig`, written **before** the
  download (an attempt that dies mid-swap still has to count) and capped at
  `AutoUpdatePolicy.MaxAttemptsPerTag` = 2 — one retry for a dropped connection, then that tag
  is never applied unattended again. A verification failure burns it immediately, since the same
  bytes would fail the same way. **Both fields must stay declared properties**: `Save()`
  serialises the object, so a latch that lived only as raw JSON is dropped by MainWindow's first
  save and the guard is silently disabled on the next launch (pinned by `StartupUpdateStateTests`).
  **(3) The single-instance mutex race — which was ALREADY broken in the manual path.**
  `RelaunchUpdated` starts the child and only then does the caller `Shutdown()`, so the child
  finds the mutex still held, forwards `__show__` to a parent that is dying, and exits: **no
  launcher at all**. It survived on timing alone (a 170 MB single-file exe bootstraps slower
  than a `Shutdown()`), which is not a guarantee on a cold disk or under an antivirus. Fixed by
  `LauncherUpdateService.FromUpdateArg` (`--from-update`), which joins `--from-install` in
  `App.OnStartup`'s 5-second mutex wait. The relaunch also carries `--minimized` and any pending
  deep link, **rebuilt from the validated id** via `DeepLinkService.BuildJoinUri` — the original
  argument came from a browser.
  **Four more things are load-bearing.** (a) **`ShutdownMode` is flipped to
  `OnExplicitShutdown` for the duration of the gate** and restored inside `ShowMainWindow`: WPF
  assigns `Application.MainWindow` in the **Window constructor**, not at `Show()`, so the
  progress window *becomes* MainWindow and under `OnMainWindowClose` pressing Skip would shut
  the launcher down mid-download. (b) **`DiagnosticLog.Reset()` moved from MainWindow's ctor to
  `App.OnStartup`** — it rotates the log, so everything before it (the mutex verdict, the
  redirect self-heal, and now a whole unattended update) was landing in the PREVIOUS session's
  file and being rotated away. (c) **The gate resolves the UI language itself** from raw JSON,
  because `Strings` is still English until MainWindow's constructor and this window can be the
  only thing a user sees all launch. (d) **MainWindow CONSUMES the gate's check**
  (`App.TakeStartupUpdateCheck()`) instead of asking GitHub again two seconds later — verified:
  one request per launch, and the pill still lights from it. Never on the `force` path, which
  deliberately bypasses the ETag. **And never a FAILED check** (offline, no answer within 6 s, an
  HTTP error): `StartupUpdateGate.HandOver` returns null for one (the gate logs `could not
  check` and its outcome is `AutoUpdateDecision.CheckFailed`), so MainWindow asks itself. Handed
  over, a failed check read as "nothing newer": MainWindow cleared the pending update, collapsed
  the pill and opened multiplayer, and nothing asked again — a logon start before the network
  was up spent the whole tray session that way. MainWindow likewise leaves the pill, the pending
  update and the gate exactly as they were on a failed check of its own (`could not check - the
  pill and the multiplayer gate stay as they were`), and **asks again on the offline→online
  edge** (`OnConnectivityChanged`, ETag-conditional, only while `checkUpdatesOnStartup`, guarded
  by `_launcherCheckInFlight` because a check's own success can raise that edge). In the tray the
  edge itself waits on something touching the network — the catalog refresh, at worst every
  ~15 min. Pinned by `StartupUpdateHandoverTests` and `AFailedCheckSaysSo_AndHandsTheCachedPairBack`. The gate sends the release ETag PAIR it reads from
  `StartupUpdateState` (never the legacy key), so the answer it hands over is the truth for this
  binary and MainWindow persists the pair from it; it used to send the legacy ETag even when it
  had just corrected a contradictory saved tag, and the 304 that came back was the "nothing
  newer" that kept the v1.0.15b copy in (4) stuck.
  **Config reads/writes go through `Services/StartupUpdateState.cs`, never `LauncherConfig.Load()`**
  (its migrations and a rewrite, a second opinion about the config — the same reasoning as
  `App.ReadTextScaleSetting`), and the writes are surgical `JsonNode` read-modify-writes so a
  key a NEWER build wrote survives untouched.
  **The open launcher looks again about every 30 minutes (2026-11-18)** — the 6th tick of
  `_catalogPollTimer`, gated by `LauncherUpdateGate.ShouldCheckPeriodically` (the setting,
  online, nothing pending, no game running), ETag-conditional. A release found while the player is
  in a room, a match or a search shows the pill and the bell at once but closes multiplayer only
  once he is out (`ShouldCloseNow`, `_deferredUpdateGate`, applied beside the pending session
  rejection); create, join and rematch check the gate in code (`RefusedForLauncherUpdate`). The
  launcher still respects `checkUpdatesOnStartup` ("metered, stay off the network"), and those
  users stay covered by the server's `launcher_too_old` refusal. Pinned by `PeriodicSelfCheckTests`.
  **First-release caveat:** this ships IN release N and therefore first fires when N+1 exists —
  getting onto N is still the pill.

## Architecture

WPF MVVM-lite single project. UI is thin; the **`Services/` layer is the
engine** and the UI binds to it.

- **`MainWindow` + `Controls/`** — the shell and tabs (`MainTabs`, `StatusCard`,
  `ProgressPanel`, `ActionPanel`, `ModsBrowser`, `MultiplayerTab`, `HeroBanner`).
  Most top-level `*Dialog.xaml` files are modals opened via `.ShowDialog()`
  (install, uninstall, self-update, user-data backup/restore, translations,
  Discord sign-in, create-lobby, etc.). The four exceptions are
  `LauncherSettingsDialog`, `ModPropertiesDialog`, `LobbyWindow` and
  `ProfileWindow`, which are non-modal + resizable + single-instance — see the dedicated bullet
  under Runtime conventions for the contract.
- **`Models/`** — plain schema/DTO types: `LauncherConfig` (`launcher-config.json`,
  in `%LocalAppData%\AoE3ModLauncher\` and SHARED by every copy of the launcher on the machine —
  see the AppPaths bullet), `UpdateInfo` (`UpdateInfo.xml` schema),
  `InstallManifest` (`install-manifest.json`, drives uninstall — and now also
  carries the `KeyFileHashes`/`FileHashes`/`EngineFileHashes` + `FileFingerprint`
  integrity data for verify/repair/version-recognition; see that gotcha),
  `ModProfile` / catalog types, and `Models/Multiplayer/` wire types.
- **`Services/`** — install pipeline (`NativeInstallService`, `InstallerService`,
  `FolderCloneService`), update orchestration (`UpdateService`,
  `UpdateInfoService`, `ArchiveService`, `DownloadService`), detection
  (`AoE3Detector`, `RegistryService`), hashing
  (`HashService` = MD5 + CRC32 + SHA-256), per-file install verification
  (`VerifyService`), self-update (`LauncherUpdateService`),
  Radmin VPN assist (`RadminVpnService` = registry + NIC probe,
  `RadminLogService` = `service.log` parser for network membership,
  `RadminAssistantService` = stage classifier the overlay binds to),
  uninstall, user data, translations, mod catalog, elevation, game launch.
  `Services/Multiplayer/` is the lobby client (`MultiplayerSession`,
  `LobbyApiClient`, `LobbyWebSocket`, `ModHashService`, `ReplayUploadService`).
- **`Styles/`** + `Localization/Strings.cs` — dark-only "dorado imperial" theme;
  all UI strings are EN/ES (diagnostic logs stay English on purpose). The
  dictionaries are merged app-wide in `App.xaml`: `Tokens.xaml` (geometry + the
  `Mp*`/`Ws*`/`Set*` type families), `Colors.xaml` (palette), `Text.xaml` (the
  implicit `TextBlock` style that arms reveal-on-hover), `Buttons.xaml` (incl.
  the implicit global `Button` style — every bare button is themed by it, so
  there are no "white" buttons to chase), `Chrome.xaml`, `Inputs.xaml` (implicit
  global `ComboBox`/`TextBox`/`CheckBox`/`RadioButton` styles) and, last,
  `Controls.xaml` (the shared settings controls — see its own bullet). **A TextBox applies its OWN `Padding` — never bind it onto
  `PART_ContentHost` as well.** The shared template did
  (`Margin="{TemplateBinding Padding}"`), which counted it TWICE: measured on the
  chat composer, `Padding="11"` put the caret 22.4 DIP in, not 11. That doubling is
  why placeholder TextBlocks overlaid on these boxes never lined up — every call site
  was tuning a number that was silently multiplied, so the "fixes" were compensations
  for a bug, and an audit that read the template literally computed the wrong offsets
  for all five pairs. The idiom IS correct on a `ContentPresenter` (ComboBox, Button),
  which does not self-apply Padding; it is only wrong on a TextBox's content host.
  **A ~2 px residual is the platform floor** — `TextBoxView` has a small inherent
  inset that a sibling `TextBlock` does not, and every correctly-built field in the
  launcher shows exactly that much; don't chase it with a hand-tuned compensation.
  Give the placeholder the SAME `FontSize` as the box, or the text jumps the moment
  you type even with the insets right.
  **The focus ring is `TextBoxFocusBrush`, not a local `BorderBrush`.** The template's
  focus trigger targets its inner Border BY NAME, so it beats anything the call site
  sets — a field cannot opt out of the gold on its own. The multiplayer surfaces
  override that key to blue in their own resources.
  **Input theming is global — don't recolour inputs per-dialog.** A
  ComboBox in particular MUST be *retemplated*, not just recoloured: WPF's
  default ComboBox template paints its toggle + dropdown popup with the OS light
  theme and ignores `Background`, so colour-only styles leave a white dropdown
  (that was the original "language dropdown looks white" bug). The Multiplayer
  dialogs intentionally keep their own keyed *blue* input styles (CreateLobby's
  `MpFormCombo`/`MpFormTextBox`/`MpCheckBox`, applied explicitly — see
  `Colors.xaml`). To extend the global look in one dialog (e.g. add row spacing),
  use `BasedOn="{StaticResource {x:Type ComboBox}}"` instead of redefining the
  template.

- **Typography sizing is centralized in `App.xaml` as a semantic scale — new UI
  must bind to a token, NOT hardcode `FontSize`.** Seven role-named `sys:Double`
  resources (`FontSizeCaption=13`, `FontSizeBody=14`, `FontSizeBodyStrong=15`,
  `FontSizeSubtitle=16`, `FontSizeTitle=18`, `FontSizeHeading=24`,
  `FontSizeDisplay=34`) live next to `DisplayFont`/`BodyFont`. Bind via
  `FontSize="{DynamicResource FontSizeBody}"` in XAML, or — in code-behind that
  builds elements — `(double)FindResource("FontSizeBody")` from an instance
  method (cache it; see `ModsBrowser`'s ctor `_fsCaption`/`_fsBody`/
  `_fsBodyStrong`) **or `(double)Application.Current.FindResource("FontSizeBody")`
  from a `static` builder/helper** (instance `FindResource` won't compile there —
  `MultiplayerTab`'s `BuildBadge`, `MpAlertOverlay`, and `MainWindow`'s static card
  builder all use the `Application.Current` form).
  **`DynamicResource`, and this REVERSES what this bullet used to say** ("StaticResource
  on purpose — app-lifetime constants, no runtime text-scale feature"). There is one now:
  `Services/TextScale.cs` + the "Tamaño del texto" setting in Settings → Interface
  (Automatic / 100 / 105 / 110 / 115 / 125 %; 105 and 115 exist because `Recommend`
  already produces 1.05 and 1.15, so the launcher was recommending itself two sizes the
  dropdown refused to offer), which multiplies every size token in
  `Application.Current.Resources` and **nothing else** — no transform, no padding, so the
  layout is unchanged at any setting and ClearType survives. A `{StaticResource}` is
  resolved when the XAML is PARSED and baked into the Setter, so it would simply never see
  that value: the ~90 code-behind `FindResource` sites (runtime lookups) would scale and the
  ~390 XAML ones would not. **A new font size MUST be a `{DynamicResource}`** — a
  `StaticResource` that slips through does not fail the build and does not throw, that one
  piece of text just silently stops scaling, which is why
  `TextScaleTests.NoFontSizeTokenIsStillAStaticResource` walks the XAML looking for them.
  **Two chrome tokens are the deliberate exception and stay `StaticResource`:**
  `TitleBarTitleSize` and `TitleBarGlyphSize` sit in a bar whose height is a fixed token
  that `App.ApplyWindowChrome` also derives `WindowChrome.CaptionHeight` from — text growing
  inside a caption region that cannot grow with it is the documented silent-breakage zone.
  **That conversion also fixed a blind TEST, and the finding is worth keeping:** with
  `StaticResource`, `MpSecondaryButton`'s font size did not resolve inside `DialogXamlTests`'
  harness, so the rooms toolbar's buttons measured at the WPF default 12 while the app
  painted them at 14 — `TheRoomsTopBarFitsAtTheNarrowestWindow` was passing over a bar that
  really was ~22 px too wide and painting over the subtab strip. The captions were taken down
  to `MpLabelSize` (locally, not on the shared styles) to pay for it.
  **THREE SCALES SHIP, and which one a surface is on is a decision, not an accident.** The
  app-wide `FontSize*` set (13/14/15/16/18/24/34) dresses the Library, every dialog and the
  shared styles. The multiplayer surface has `Mp*Size` and the Workshop has `Ws*Size`, both
  smaller and holding the SAME values — separate tokens on purpose, because pointing one at
  the other chains two surfaces together and the next person tuning one moves the other
  without knowing (pinned by `TextScaleTests`). The Workshop only joined them on a report that
  it read a size and a half heavier than the multiplayer tab beside it.
  **Nothing inside the Workshop is on the app scale any more.** The one exemption used to be
  the community-link pill, whose two MDL2 glyphs were sized off the caption token so they sat
  optically with a label coming from the shared `ModLinkPill` style. `SPEC-3` turned those
  pills into plain text links — they are external DESTINATIONS, not actions of the screen —
  so they left `ModLinkPill` behind for the local `WsCommunityLink` style and the exemption
  went with them, along with `_fsPillGlyph`. `ModLinkPill` still dresses the support links in
  half a dozen dialogs and is unchanged. The Workshop's own family gained `WsMonoSize` (11)
  and `WsBadgeSize` (9) for the row's version line and its status chip.
  Still exempt: the decorative `⋮`/`⋯` glyphs and the monograms that FILL a fixed tile —
  geometry, not type.
  **Floor is 13, body
  14 — calibrated to Steam's client** (its comfortable body ≈14px); 10-11px
  secondary text was unreadable on 125/150% displays (the original "text is too
  small" report). **The MULTIPLAYER scale is the documented exception to that floor and
  went BACK below it** — `MpLabelSize` 11.5, `MpSectionLabelSize` 9.5 and the rest are the
  design handoff's own values again, on the fourth turn of that argument. What changed is
  not the taste but the lever: every earlier round could only answer "the text looks small"
  by moving those six tokens, and the text-size setting above answers it without touching
  the reference's proportions (Automatic puts a 32" desktop — where the reports came from —
  at 110 %, i.e. 11.5 × 1.10 = 12.65). The full history is in `Styles/Tokens.xaml`. **The whole launcher is migrated** — every surface (dashboard
  chrome, Workshop, MultiplayerTab, LobbyWindow, all the `*Dialog`s, the shared
  `Buttons.xaml`/`Inputs.xaml` implicit + keyed styles) reads the tokens. **Two
  deliberate classes of non-adopter stay literal:** (1) the **dashboard hero
  subtree** (`HeroContentGrid` in `MainWindow.xaml`, ~lines 742-1019) — it scales
  as a unit via the shared `UiScale` transform, so its title/PLAY/progress sizes
  are hand-tuned literals (see the hero bullet), never per-element
  tokens; and (2) **icon glyphs / disc-geometry**: anything with
  `FontFamily="Segoe MDL2 Assets"` (chrome ✕/min/max/chevron/checkmark), large
  decorative symbols sized to a fixed square/circle (the lobby `⚔` at 28, the
  rooms `★` fallback, the `MpIconButton` style), and avatar/icon **monograms** (a
  single letter filling a fixed circle — Workshop card icon `18`, the MP avatar
  initials, the dashboard mod-icon letter). These are sized to their container or
  are pictographic, not typographic. **Don't tokenize a hero element or an
  icon-glyph, and don't hardcode a FontSize on ordinary text.**

### Three core flows (detailed diagrams in docs/ARCHITECTURE.md)

1. **Install** — detect AoE3 → download multi-part payload ZIP → clone AoE3 into
   a standalone mod folder → flatten Steam-layout `bin\` into root → overlay mod
   files (capturing per-file SHA-256 fingerprints during the copy — or, for a
   `DirectPayloadInstall` mod like WoL, extracting the payload straight onto the
   clone in one pass instead, with no `%TEMP%` staging) → shortcuts +
   uninstall registry entries + `install-manifest.json` (with the hash maps). After
   a fresh install that's recognised but behind the latest version,
   `MaybeAutoContinueUpdateAfterInstall` auto-continues into the update flow
   (`WolPatcher` only, valid install, pending patches, not pinned) so install→update
   is one click (`StatusContinuingUpdate`).
   **`InstallFolderDialog` hard-requires an AoE3 source: the OK/"Install" button
   stays disabled until `Aoe3SourcePath` is set** (auto-detected, picked via the
   in-dialog AoE3 Browse button, or *inferred live* when the chosen destination
   sits inside a folder that `AoE3Detector.LooksLikeAoE3`). The mod overlays a
   full AoE3 clone, so installing with no source would produce an unplayable
   mod-only folder — `NativeInstallService` still has a mod-only branch
   (`aoe3SourcePath == null`, the `InstallModOnlyAsync` path / the inline
   `isModOnly` weights in MainWindow), but it's now **unreachable from the
   dialog** and kept only as defensive plumbing. Don't re-enable a path that
   lets the dialog confirm without AoE3 (the old `InstallAoe3NotDetected` copy
   used to say "or the mod will install without copying AoE3 files" — that was
   misleading and was rewritten to "AoE3 is required").
   **`InstallFolderDialog` also carries a low-disk-space WARNING (warn-but-allow,
   never a block), and Repair has a smaller one.** `Services/DiskSpaceService.cs`
   (pure + unit-tested, `DiskSpaceServiceTests`) holds the conservative,
   network-free estimate: `EstimateInstallRequirement(cloneBytes) = max(0,cloneBytes)
   + InstallExtraAllowanceBytes` (4 GiB fixed for payload download + extraction +
   overlay + headroom), `SafeFreeSpace(path)` (→ -1 on error, never throws),
   `IsShort(free,req)` (-1 is NEVER short — don't cry wolf when unmeasured). The
   dominant, variable cost — the AoE3 clone (~10 GB) — is measured EXACTLY via the
   new `FolderCloneService.CountCloneableBytes` (same enumeration + exclusions as
   `CountCloneableFiles`, `Sum(f=>f.Length)`); everything else is the fixed
   allowance (no HEAD/API calls). `InstallFolderDialog` measures the clone
   OFF-THREAD (`MeasureCloneSizeAsync`, cached per source, "Calculating…" transient)
   whenever the AoE3 source changes, then `UpdateDiskSpace()` compares free space on
   BOTH the destination drive (against the full estimate) and, if `%TEMP%` is on a
   different volume, the temp drive (against the payload allowance) — amber warning
   line + `_spaceWarning`; on OK, `_spaceWarning` triggers a Yes/No confirm but never
   blocks. Repair (`MainWindow.ConfirmRepairSpaceOk`) measures the REAL payload
   (`MeasurePayloadBytesAsync`: the release listing's size, else a HEAD per part) and asks
   `DiskSpaceService.RepairTempRequirement` — 2× the payload for a direct extraction, 3× staged,
   because the parts and the concatenated zip briefly coexist — falling back to the fixed
   `RepairAllowanceBytes` (3 GiB) only when the size is unknown. The fixed guess could never warn
   for WoL (~5.3 GB) and over-warned small mods. It is checked **once the payload is known and
   right before each `InstallModOnlyAsync` re-download** (NOT at the top) so a "plain repair
   intact" (no download) never false-warns; declining throws `OperationCanceledException`
   (caught as a clean cancel). Strings `DiskSpace{Calculating,WarningLine,ConfirmTitle,
   ConfirmInstallBody,ConfirmRepairBody,ConfirmDownloadBody}`. Load-bearing: the estimate
   is deliberately conservative (exact clone + fixed slack), unknown free space never
   warns, and it NEVER blocks — it's a protective heads-up for low-space users.
   **EVERY download the launcher makes is now covered — seven sites — and the shared decision
   lives in `DiskSpaceService.Check(destPath, destRequired, tempPath, tempRequired)`, with the
   shared PROMPT in `Controls/DiskSpacePrompt.ConfirmOrCancel`. The reason `Check` exists as ONE
   function is the same-volume case.** When both paths resolve to the
   same volume root the two requirements are **ADDED**, not compared separately: two
   independent checks each pass on a drive with 4 GB free and 3 GB needed on each side,
   and the operation still fills the disk — which is exactly what the two hand-rolled
   callers that predate it could not get right. It returns a `DiskSpaceShortfall(Drive,
   Required, Free)` so the message can **NAME the volume** ("3 GB short on C:" is
   actionable when the user was looking at D:), or null when there's room **or when a
   volume is unmeasurable** (the `IsShort` rule — never cry wolf). Unknown on one side
   must still fall through to the other; pinned. Wired at three sites, all
   warn-but-allow through the shared `MainWindow.ConfirmLowSpace`: (1) **the WoL patch
   chain** (`ConfirmUpdateSpaceOk`, at the TOP of `ApplyAsync`) — the heaviest download
   the launcher does and it had NO check at all; it spans two volumes (the `.tar.xz`
   stage in `AppPaths.InstallTempRoot` while each patch's rollback backup is written
   INSIDE the install folder) and the requirement is **exact, not estimated** —
   `DownloadInfo.Size` is already in the manifest, temp doubled for the extraction. It
   sits in `MainWindow`, not `UpdateService`, because a service must not open dialogs.
   (2) **Repair**, which used to check the install folder — where a repair barely writes
   — and now checks `InstallTempRoot` too (`OverlayHeadroomBytes` 1 GiB on the install
   side, the measured requirement above on temp); with the game on D: and `%TEMP%` on a small C:
   there was previously no warning at all. (3) **The launcher self-update**
   (`LauncherUpdateDialog`, before the download) against a THIRD volume nothing else
   looks at — the one holding the running `.exe`, via the new public
   `LauncherUpdateService.GetPendingUpdatePath()`; size exact (GitHub reports it) and
   **doubled**, since the new binary sits beside the old one until the swap. (4) **The
   GitHubReleases DELTA patch** — see the paragraph below, it was a BUG not a gap. (5) **The
   Radmin MSI** (`RadminVpnService.InstallSilentAsync`) — it already read `ContentLength` to
   drive its progress bar and never compared it to anything; returning false from its
   `confirmSpace` lands on the documented "fall back to the browser download page", which is
   where someone who cancelled for lack of space should end up. (6) **Translations**
   (`TranslationApplyDialog`) — `%TEMP%` once, install TWICE (extracted into
   `translations\<id>\` AND copied over `data\`). (7) **Addons** (`HeavenDownloader`, checked at
   the `ResponseHeadersRead` point before the body is pulled) — `AppPaths.DataDir` for the
   archive + NSIS unpack, install for the extracted files + their `_originals` backups.
   **Two rules the four new sites share:** a size of 0 (no `Content-Length`, or the
   translation registry's folder path which hard-codes `Size = 0`) means unmeasurable and
   **never warns** — the same `IsShort` rule, needing no special case because `Check` already
   returns null for `required <= 0`; and declining is the USER's choice, so it must not be
   reported as a failure (the addon path needed its own `catch (OperationCanceledException)` →
   neutral `AddonCancelled`, or the generic handler painted it red).
   **The delta patch was a genuine HOLE, not a missing nicety, and the shape is worth
   remembering.** `RepairInstallAsync` calls `ConfirmRepairSpaceOk` only inside its
   `if (!deltaApplied)` branch, so a delta that SUCCEEDED downloaded, backed up and extracted
   with the space check never having run — the guard existed and the code simply walked past
   it. The fix can't live at the call site: the download is INSIDE
   `DeltaPatchService.TryPrepareStepAsync`, so a caller-side check could only run after the bytes
   were already written. Hence the `confirmSpace` callback, invoked once `payloadAsset` resolves
   (its `.Size` was always there and simply unused, so this costs no extra request) and BEFORE
   the download. **Declining THROWS `OperationCanceledException` rather than returning false**:
   returning false means "no usable delta" and would fall through to the FULL path, which needs
   MORE room — offering that to someone who just declined for lack of space is nonsense.
   It is also **the one requirement here that is an estimate**: the descriptor records per-file
   hashes but no size, so only the compressed figure is known, hence the documented
   `DeltaTempFactor` (3) / `DeltaInstallFactor` (2) — temp is charged more because it holds the
   zip AND the rollback backup while the install only receives the extracted result. A `size`
   field in the descriptor would make it exact. `DiskSpaceServiceTests` pins that every factor
   is **> 0**, because a 0 makes `required` zero, which `Check` reads as "nothing to check" and
   silently disables that flow's warning with a green build and no visible symptom.
   Still deliberately NOT covered: `upd_backup_<id>` (`UpdateService`) is written INSIDE the
   install folder and its size isn't measured — `ConfirmUpdateSpaceOk` approximates it with the
   compressed download size, a refinement of an existing check rather than a gap.
   **Uninstall is a blanket recursive delete** of the install folder, gated only
   by a probe/manifest check that it looks like a mod install — it ignores the
   manifest's file list and has **no per-file base-game protection**. AoE3 base
   files survive only because `IsolatedFolder` mods are a separate clone; an
   `InPlaceOverlay` mod's underlying AoE3 files *would* be deleted. The lone hard-coded
   exception is the stock-game profile: `UninstallService.Plan` refuses any
   `IsStockGame` profile outright (its "install folder" is the user's real AoE3
   install — see the `IsStockGame` gotcha).
   **The blanket delete is gated by the pure `UninstallService.ShouldRemoveOverlayOnly`, where a
   real AoE3 root VETOES the manifest — it does not merely stand in for it** (pinned by
   `UninstallSafetyTests`). It used to read `manifest != null ? !ClonedAoe3 : IsUserAoe3Root(path)`,
   so `IsUserAoe3Root` was consulted ONLY when there was no manifest — leaving the worst case
   open, because older builds stamped `clonedAoe3: true` on EVERY install (see the
   `InPlaceOverlay` gotcha), including overlays laid straight into the player's game folder.
   Anyone still carrying such a manifest lost their Age of Empires III to one Uninstall click.
   The no-manifest branch is deliberately unchanged: a launcher-made clone whose manifest went
   missing still gets a normal folder removal, which is the correct uninstall for it.
   **A folder that CONTAINS an AoE3 root, or a drive root, is refused by `Plan` itself
   (`NotAValidInstall`, `UninstallPlan.ContainsBaseGame`), before any other check.** That gap
   was real and untested: the exact AoE3 root already went overlay-only, but an owned,
   probe-matching PARENT of the game (a Steam library, `steamapps\common`) got the blanket
   delete. `ContainsAoe3Root` compares whole path segments (`…\Age Of Empires 3 Mods` does not
   contain `…\Age Of Empires 3`) and is FALSE for a path that is itself a root — Steam's mod
   root holds its own `bin\` game folder, and that exact case must stay overlay-only. `Plan`
   takes an optional `aoe3Roots` list so tests run the real plan against a fake AoE3
   (`UninstallSafetyTests`, where the files-still-there assertion is the point).
   **Any registered copy can be uninstalled, through the SAME plan, dialog and service —
   `MainWindow.RunUninstallAsync(profile, path, copyInstallId)`.** "Uninstall…" on an inactive
   copy (Mod Properties → LOCAL FILES) calls `UninstallCopyAsync`, which only looks the copy up;
   on success it `RemoveInstall(id)`s and never touches the active copy's state. Two rules keep
   a copy from reaching the active one: `UninstallOptions.AllowProfileFallbacks = false` (with
   no manifest, the shortcut and registry cleanup used to fall back on `{DisplayName}.lnk` and
   `profile.EffectiveProductGuid` — which every copy of a mod shares), and the saved-games option
   is hidden for a copy (all copies share one My Games folder). **There is no "reset launcher
   settings" option any more**: it deleted the whole config and the uninstall tail then saved
   the in-memory config straight back, so it reset nothing while saying it did.
   **UninstallDialog shows nothing it cannot back up:** refused plans hide every action (Close
   only, 49d); "your other copies are not touched" appears only when there are some; an
   in-place overlay says "the mod's files are removed from this folder", never "this folder is
   deleted". Counts use `N0` in the LAUNCHER's language. Pinned by `FilesAndAntivirusDialogTests`.
   **Uninstall ELEVATES ON DEMAND:** since
   the launcher runs `asInvoker`, deleting an install under a protected folder
   (Program Files) needs admin, so `MainWindow.RunUninstallAsync` probes
   `ElevationService.CanWriteTo(InstallPath)` before it starts and, if it can't
   write, prompts (`RelaunchElevatedForFolder`, over the window the uninstall was opened from)
   → `RelaunchElevated()` → hard-exit, the
   SAME guard install uses (a Steam-library folder is usually already user-writable,
   so this won't fire for it). The registry-cleanup step is best-effort per hive
   (`RemoveRegistryEntries` swallows an `UnauthorizedAccessException` on HKLM), so a
   non-elevated cleanup of an old HKLM entry just logs and continues.
2. **Update** — 100% compatible with the original Java updater: fetch
   `UpdateInfo.xml`, MD5 three key files (`data/protoy.xml`, `techtreey.xml`,
   `stringtabley.xml`) to identify the installed version (falling back to the
   install manifest's baseline when the byte-faithful payload matches no UpdateInfo
   version — see the manifest-recognition gotcha), then download `.tar.xz`
   patches (resume + retry + mirror fallback), CRC32-verify, back up, and extract — then
   re-fingerprint the touched files into the manifest so the patched install stays
   verifiable.
3. **Multiplayer** — Discord sign-in (JWT cached in config) → REST/WebSocket to a
   self-hosted Node/Fastify backend (`wol-lobby.duckdns.org`) for lobbies + chat,
   gated by a mod fingerprint (`ModHashService`) → players join a shared **Radmin
   VPN** network manually for the actual LAN; the host's game launch appends
   `OverrideAddress="<radmin-ip>"` plus skip-intro flags. Match history is wired as
   a host-only match report (players + duration + mod + date + map, and — for a
   clean human 1v1 whose recording can be read — the real winner; see the
   History-subtab and result-wiring gotchas in `.claude/rules/multiplayer.md`).
   Everything the recording can't answer stays a 0.5 draw, which the History row
   renders as no badge at all rather than as "Draw". The recording of a COMPETITIVE match
   is uploaded by the reporter's launcher straight to an S3 bucket (Oracle Object Storage)
   through a presigned URL — the bytes never pass through the lobby server — and any
   signed-in player downloads it from History; opt-out in Settings → Games. See the
   competitive-recordings bullet in `.claude/rules/multiplayer.md`.
   **RATING V3 (design handoff 55, `docs/design/design_elo/`) changed the ladder's model**: one
   continuous ladder per mode with NO seasons, placement (10 rated matches in 1v1, 5 in Teams)
   before a player is on the table, the table ordered by rating, streaks, a server-side anti-farm
   discount, refunds after a ban, the month's highlights, and teams CHOSEN IN THE ROOM. The rules
   are the ELO V3 section of `.claude/rules/multiplayer.md`; the player guide is `docs/ELO.md`.
   **A 2v2/3v3 RATES, on a SEPARATE team ladder** (`player_ratings` mode `team` since v3; 2v2 and
   3v3 share it). **The sides are chosen in the room and frozen at Start (`teams_at_start`); the
   recording's map-setup string must agree or the match is stored `teams_mismatch`, and the losing
   side is the one every member of which was a RESIGN TARGET** — read from the whole stream, because the
   outcome block is only the last resignation. The first competitive 2v2s scored nothing because
   neither was read (`teamid` was -1 for all four); see the team-match bullet in
   `.claude/rules/multiplayer.md`, which also covers the in-game names each launcher publishes
   (`set_ingame_name`, now resent until the server confirms it) and the confirmation that needs
   none of them. It rates
   only with **one reading from each side that agree, on the same game** — so a team match is
   stored `awaiting_confirmation` and released when the opposing side's reading lands. The 1v1
   ladder is untouched. **A player has two rank badges** (`RankBadgeChoice`, design handoff 51):
   the room decides which one shows when it can (1v1 room → 1v1, 2v2/3v3 → team), the player's
   server-stored choice decides everywhere else, and the ELO beside a badge is that badge's
   ladder's — see the team-badge bullet under RANK BADGES in `.claude/rules/multiplayer.md`. Related and
   load-bearing: the trailer was being sought in the last **8**
   bytes of a recording and the block routinely sits further back, which was silently losing
   **one competitive 1v1 in five**; it now scans 512 and validates each candidate (20 of 20
   measured, none changed, and confirmed again over 50 later recordings — two of them at slack
   78, which the old bound would have lost). See the trailer bullet in `.claude/rules/multiplayer.md`. See the identity-bridge and ELO bullets in
   `.claude/rules/multiplayer.md`.
   **Rating is opt-in per ROOM, and a competitive room declares a FORMAT** — 1v1 / 2v2 / 3v3,
   which also fixes its size (2 / 4 / 6 seats) and is DERIVED from that size rather than stored;
   the server refuses any other size for a competitive room. The format decides which of the
   competitive promises apply: walking out is a forfeit **only in 1v1**, because the server
   refuses to decide a team game that way. Only a room created with the *competitive* box
   ticked can score, and in one the launcher ticks Record Game for the host (asking
   only when that failed or the last match went unrecorded), keeps the host a member of
   the room until the result is sent (the window itself closes at once), and looks harder
   for the recording. Walking out of one after five minutes is a forfeit, decided by the
   server — and **walking out means leaving the room or closing the LAUNCHER, never closing
   the game**: AoE3 has no reconnection, so every launcher reports its own exit
   (`game_exited`) and the server stores it, but it deliberately decides nothing on that — in
   a 1v1 both games end together, so the timestamp looks identical after a dodge and after an
   ordinary ending. What closes the dodge is the opponent's recording, which names the quitter
   the loser; a recording that names a winner always outranks the inference. Both the
   competitive gate and the abandonment rule have their own bullets
   in `.claude/rules/multiplayer.md` — read them before touching either; the second
   is the only rule in the project that moves rating from an absence of evidence.
   ("Host-only" above now has one narrow, documented exception: the player the room
   promotes mid-match in a competitive room, or a host could dodge by closing his
   launcher.)

### Multi-mod profile system

Each mod is a `ModProfile` (branding, paths, payload URLs, update server).
`ModRegistry` holds built-in profiles (`_builtIn` — the two first-party entries:
WoL and the detect-only stock `aoe3-tad`) and merges in community mods fetched
from a remote catalog repo (`RefreshFromCatalogAsync`). **Do not add community
mods to `ModRegistry._builtIn`** — they go to the catalog repo (the in-app
"Publish my mod" wizard opens a PR there). The two first-party built-ins are the
deliberate exception; both are *also* mirrored in the catalog (`mods/wol/`,
`mods/aoe3-tad/`) for the public listing, and the built-in shadows the catalog
entry on id collision so a community PR can't redirect them.

**A `mod.json` can also be loaded straight off DISK — Settings → DEVELOPER → "Choose a
mod.json…" — so a manifest can be tried before it is published.** That tab is gated by
**`LauncherConfig.DeveloperMode`** (default false), which also holds the translation
packager and the delta-patch generator — all three already told the reader "normal users
can ignore this section", so they were costing every user a tab.
**THE SWITCH IS GONE FROM GENERAL AND THE WHOLE BLOCK IS HIDDEN.** It used to be a loose
row at the bottom of GENERAL, and the DEVELOPER card stayed on screen in ADVANCED whatever
the switch said, folded shut, reading "turn on developer mode" — which told every player
the tools existed and exactly how to get them. Now `ApplyDeveloperVisibility` collapses
`TranslationsPanel` (the DEVELOPER block) entirely when the mode is off, the switch moved
INTO that block's header, and the only way in is
`LauncherSettingsDialog.RailVersionText_MouseLeftButtonUp`: **seven clicks on the version
line in the rail footer**, with the run reset after 1.5 s (`CountUnlockTap`, pure, pinned by
`DeveloperUnlockTests` — the RESET is the half that matters, or an idle clicker opens it by
accident). `RailVersionText` needs `Background="Transparent"` or it is not hit-testable at
all. The old objection to putting the switch inside the section it governs ("it could never
be switched back on") is answered by the gesture; `DevOffHint` survives, repurposed, and is
shown **only** to somebody who just switched it off in that window, never on a cold open.
The settings SEARCH decides visibilities of its own, so `ApplyDeveloperVisibility` is
re-asserted after `SectionSearch.Apply` — without that, typing "developer" reveals the
block to somebody who never unlocked it.
**A config that already had it ON is retired ONCE**, or hiding the block would have done
nothing for the very people who had opened it: `LauncherConfig.ApplyDeveloperModeResetMigration`
(pure, called from `Load()` behind `MigrateDeveloperModeReset`, which owns the `Save`) flips
`developerMode` to false and sets the new `developerModeRetired` marker. **The guard is that
MARKER and never "the flag is true"** — read from the flag it would run every launch and the
seven-tap gesture would buy exactly one session, which is the mirror of
`OptedOut_NeverReArms` (there a default that will not stay off, here a setting that will not
stay on). The marker is set even when the flag was already false, so it never looks again. It
touches `developerMode` and nothing else — `LocalCatalogModPaths` stays, per the TOOLS/content
rule above. No notice: telling the affected people the gesture would hand the door straight
back to the group it is being taken from. Pinned by `LauncherConfigMigrationTests`
(`THE_ONE_THAT_MATTERS_ReUnlockingSurvivesEveryLaunch`).
**Say what this is: hiding a door, not locking one.** `DeveloperMode` is a boolean in the
player's own `launcher-config.json`; anybody who knows it exists can set it in a text
editor. What it gates is author tooling that no server treats differently — the lobby has
no role column anywhere, deliberately (`src/middleware/auth.ts`). Don't describe it as
access control, and don't add a passphrase to make it look like one.
`SetActiveTab` falls back to GENERAL when the tab is hidden while displayed, or the content
pane goes blank. **Developer mode gates the TOOLS, never the content: local manifests stay
merged when it is off** — a test mod can be INSTALLED, and dropping it from the listing
would orphan that install. The Workshop's header button was REMOVED (its copy promised a
different, never-implemented feature: registering an already-installed folder); the row
badge and the detail panel's "stop using this file" stay. `LauncherConfig.LocalCatalogModPaths`
stores only PATHS (`ModCatalogService.LoadLocalEntry` re-reads the file on every merge,
which is what makes "edit + Refresh catalog" show the change; caching a copy would defeat
the feature). Three rules are load-bearing: (1) **they are injected INSIDE
`ModRegistry.ApplyMerged`, never at its call sites** — it is reached from four (cache
prime, fresh cache, stale cache, cold fetch), so per-caller injection means a local mod
that appears or vanishes depending on how the refresh entered; (2) **a local entry
replaces a CATALOG entry of the same id** (you copy an existing manifest to edit it, so
seeing the published one instead would be useless) but **built-ins still win over both** —
that is the security property above, so a local `wol` is ignored and logged; (3) assets
resolve to files beside the `mod.json` through `ResolveLocalAsset`, which repeats
`ResolveAssetUrl`'s traversal guard — **being on disk does not make a manifest trusted**,
and without it a declared `../../secret.png` would be read and rendered. A manifest that
stops loading mid-session is skipped with a log line, never auto-dropped: the user is
editing it exactly when that happens. Rejections must NAME the cause
(`LocalManifestException` carries the JSON line / missing field) — learning the manifest
is wrong before opening the PR is the whole point, since the catalog CI only answers
after. Removing forgets the path and touches no file. Pinned by `LocalManifestTests`
(the rejection + traversal cases are the point); documented for modders in
`docs/MODDING.md` §1.5.

Switching the active mod at runtime swaps `MainWindow._updateService` for a new
instance bound to the chosen profile (no process restart). `CheckAsync` results
and AoE3 detection are cached per session (`_checkResultCache`,
`_aoe3DetectedCache`) and invalidated on install/uninstall/update, so a
state-changing action forces a fresh check.

**`docs/REPLAY-DATA.md` is the inventory of what a `.age3Yrec` yields** — what the launcher
reads today, what else is in the file and varies (so it is information), the fields whose
NAMES promise data their values never deliver (`gamefreeforall` does not identify a
free-for-all; two dozen others are constant across every recording measured), and what cannot
be obtained at all. **Read it before adding a field to the match report** — most of the
tempting ones are in the traps section, measured. The format itself stays in
`.claude/rules/multiplayer.md`; that file is the reference for what to DO with it.

**`docs/MODDING.md` is the authoritative `mod.json` spec** — read it before
touching profile/catalog code. It defines install types (`IsolatedFolder` is
the default, `InPlaceOverlay`), update mechanisms (`GitHubReleases` recommended,
`WolPatcher` for the legacy `UpdateInfo.xml`+`.tar.xz` pipeline,
`DelegatedExternal`, `Manual`), and the tier-based auto-merge + SHA-256 security
model enforced by the catalog repo's CI. The JSON schema lives at
`aoe3-mods-catalog-template/schema/mod.schema.json`.
**It is split in two since 2026-11-12:** `MODDING.md` is the reference (every field, what it
is, when to set it, short), and `docs/MODDING-TROUBLESHOOTING.md` goes the other way, from a
symptom a modder sees to the field that fixes it, with the real incident behind each field that
exists because of a problem (marker, privateSetupPath, supersedeCompiledXml, userDataPayload…).
A field that comes out of an incident gets a short row in `MODDING.md` and its why in the
troubleshooting page; change both in the same edit. `MODDING.md`'s section numbers are cited
from this file, the code and `package-mod-payload.ps1` — don't renumber them.

**Per-mod OWNERSHIP gate in the catalog CI (governance, not consumed by the
launcher).** The catalog's `classify_pr.py` now decides auto-merge by WHO opens
the PR, not just WHAT changed: each `mod.json` carries a `maintainers` array of
GitHub logins (read from the BASE manifest, so a PR can't self-authorize), plus a
repo-wide `REPO_MAINTAINERS` set. An **owner** of a mod (its maintainer or a repo
maintainer) auto-merges ANY change to THEIR folder — including `install`/`update`
download URLs (a deliberate full-autonomy trust grant); a **non-owner** editing a
mod's cosmetic/release fields is BLOCKED (`classify` exits 1 → the required check
fails), and a non-owner's critical/unknown change goes to manual review. This
closed the "anyone could change any mod's look & feel" hole. `maintainers` is a
tier-3 field (no self-granting), the workflow pins the classifier to the base ref
(a fork can't rewrite the gate), and it passes `PR_AUTHOR`. **The launcher IGNORES
`maintainers`** (`ModCatalogManifest` deserializes with S.T.Json's default
skip-unknown, so the field is safe to ship in live manifests). Keep the catalog
repo (`aoe3-mods-catalog`) and this template's `classify_pr.py`/`auto-merge.yml`/
`mod.schema.json` in sync (only `REPO_MAINTAINERS` differs — real `gorgorito12`
vs template `your-username`). Owner-fork auto-merge additionally needs the repo's
"send write tokens to fork PRs" toggle; the ownership BLOCK works regardless.

## Runtime conventions

- **Runtime-generated files live in `%LocalAppData%\AoE3ModLauncher\`, NOT next
  to the `.exe` — centralized in `Services/AppPaths.cs`.** `AppPaths.DataDir` is
  the per-user data dir (the same base `ModAssetCacheService`'s `mod-assets` cache
  uses); `ConfigFile` / `LogFile` / `TelemetryFile` / `SnapshotFile(name)` resolve
  the four generated files there. They USED to sit next to the `.exe` (via
  `AppContext.BaseDirectory`), which cluttered whatever folder the user ran it from.
  `App.OnStartup` calls `AppPaths.EnsureReady()` FIRST (before any config/log
  access) — it creates the dir and does a one-time migration: if the new
  `ConfigFile` doesn't exist but a legacy next-to-exe `launcher-config.json` does,
  it COPIES it over (not move — a rollback to an older build still finds its
  config). `LauncherConfig.Load()/Save()`, `DiagnosticLog` (log + `SaveSnapshot`),
  `MultiplayerTelemetry`, `UninstallService.ResetLauncherConfig`, and MainWindow's
  "View logs" all read through `AppPaths` now — don't reintroduce a raw
  `AppContext.BaseDirectory` path for these. The user opens this folder via
  **Launcher Settings → Maintenance → "Open data folder"**
  (`OpenDataFolderButton`). The self-update still writes `.old` / `.new` NEXT
  to the running `.exe` (correct — that's the executable, not user data; and see
  the SELF-UPDATE STAGING FILE bullet for why staging in `DataDir` was rejected), and
  decoupling the config from the exe location actually makes self-update more
  robust (the new exe finds the config regardless). **Not an antivirus concern:**
  writing benign data to `%LocalAppData%` is the standard Windows pattern and
  doesn't touch the binary — unrelated to the single-file compression packer
  heuristic.

- **Everything the launcher and the game write is keyed to the WINDOWS ACCOUNT THE
  PROCESS RUNS AS, so opening the launcher elevated with a SECOND account silently
  splits a player's data in two — `Services/RunningAccount.cs` detects it and says
  so, and that is deliberately all it does.** Measured on a real machine (two
  diagnostic bundles from the same player, same evening): three competitive
  recordings under `C:\Users\a-admin\…\Savegame` and three casual ones under
  `C:\Users\Miro\…\Savegame`, each folder internally consistent, neither aware of
  the other; his launcher settings were split the same way, so the `Miro` session
  came up with a **blank config** (`seeding the ON default`, empty `modInstallPath`,
  no catalog cache). **Three separate mechanisms, one cause:** AoE3 resolves its
  Documents from ITS token and inherits the launcher's, so recordings / saves /
  `HomeCities` follow the launcher's account (the decks loading fine is the PROOF
  of this, not a counter-example — they are that account's decks); `AppPaths.DataDir`
  comes from `SpecialFolder.LocalApplicationData`, so the config does too; and
  `StartupRegistrationService` writes **and reads** `Registry.CurrentUser`, so under
  the wrong account the Settings checkbox reads "on" while Windows, reading the
  signed-in user's hive at logon, starts nothing — **a lie that confirms itself**.
  **Why the launcher only informs:** actually redirecting it means launching AoE3
  under the interactive user's token. Via the shell (asking Explorer) there is no
  PID back, and without a PID `LaunchAndWatch`, `GameExitWatcher`, the recording
  read and the match report all fall over; via `CreateProcessWithTokenW` there is a
  PID but it is the borrowed-token pattern AV heuristics punish, in a binary that
  already carries Defender history. Maintainer's call: **nothing invasive** — no
  file is moved, nothing is written into another account's profile or registry, the
  launcher never relaunches itself as somebody else, and the game's token is
  untouched. **`Evaluate` is pure and pinned by `RunningAccountTests`, where the
  REJECTION cases are the point** (`PC\Miro` vs `Miro`, case, a UPN suffix, blanks
  and a bare `PC\` on either side all mean "no mismatch") — a false negative changes
  nothing, a false positive is an alarming message that is also wrong. Two details
  are load-bearing: the signed-in account comes from **the SESSION**
  (`WTSQuerySessionInformation` with `WTS_CURRENT_SESSION`), because "run as
  different user" leaves the process in the same Terminal Services session and
  because the exe's own path proves nothing about who launched it; and the other
  account's folder is resolved **exactly** (name → SID → `ProfileImagePath`, then
  `Directory.Exists`) or not shown at all — `C:\Users\<name>` is wrong for Microsoft
  accounts, and a plausible wrong path sends the player looking in the wrong place.
  Surfaces: a one-time themed `CrossUserAccountDialog` (it **shows the paths as selectable
  text, never opens them** — launching
  `explorer.exe` from the elevated process opens the shell as that account again),
  which runs FIRST in `MainWindow`'s `Loaded` and **suppresses both the self-install
  offer and the tray seed balloon**, because a durable install under the wrong
  account would copy the launcher into ITS `%LocalAppData%\Programs\` and re-register
  auto-start in ITS hive — making the broken thing sturdier (skipping it leaves
  `SelfInstallPromptShown` unset, so it returns once the account is sorted); an amber
  warning beside the Start-with-Windows checkbox (**`IsRegistered()` is NOT changed**
  — it reports truthfully about its own hive, what was missing was the context); and
  the other account's folder in Properties → USER DATA beside the existing
  divergence warning. **`DiagnosticLog` now records the process account, the session
  account and elevation on EVERY launch, matching or not** — `ElevationService.IsRunningAsAdmin()`
  existed and was never logged, which is exactly why a bundle could not tell "two
  Windows accounts" from "elevated with someone else's", and why one real report took
  an hour to read. **This does NOT explain a recording the player cannot FIND inside
  the right folder** — that is AoE3 naming every file `Record Game N` and renumbering
  them, answered by the reveal button on the result card.
- **Crash capture is a global net — an unhandled exception is PERSISTED, and
  UI-thread throws are survived, not fatal.** `App.OnStartup` subscribes the three
  global hooks (`DispatcherUnhandledException`, `AppDomain.CurrentDomain.UnhandledException`,
  `TaskScheduler.UnobservedTaskException`) → each calls `DiagnosticLog.WriteCrash(source, ex)`,
  which writes a timestamped **`crash-<yyyyMMdd-HHmmss>.log`** in `AppPaths.DataDir`
  (full `ex.ToString()` + version/OS), mirrors a marker into the debug log, and
  `Flush()`es. The dispatcher (UI-thread) handler sets **`e.Handled = true`
  (log-and-survive)** — most UI-thread throws leave the app usable, so staying up
  beats a hard crash; the AppDomain handler just logs (terminal), and the task one
  `SetObserved()`s. **Why this exists:** before it, a crash left ZERO trace — no
  global handler wrote anything, `launcher-debug.log` is truncated each launch, and
  there was no crash file, so a user-reported crash was undiagnosable (a shared
  diagnostic bundle showed a clean session because the crash was in a PRIOR,
  overwritten run). Two coupled changes make a crash survive into the next bundle:
  (1) `crash-*.log` is **persistent** (not rotated; capped at the newest 5 via
  `PruneOldCrashLogs`) and (2) `DiagnosticLog.Reset()` now **rotates** the old
  `launcher-debug.log` → `launcher-debug.prev.log` BEFORE truncating, so even a
  hard/native kill that never trips the .NET net leaves the crashed run's full log
  behind. **`ExportBundle` needs no change** — both `crash-*.log` and every rotated
  generation end in `.log`, so its existing glob picks them up.
  **⚠ THAT ROTATION WAS ONE GENERATION AND ONE IS NOT ENOUGH FOR A BUG REPORT.** A
  player sent a bundle for two matches that had gone wrong FOUR DAYS earlier; he had
  opened the launcher many times since, so both logs in the bundle described that
  morning and the evening in question had been overwritten on the second launch after
  it. The whole investigation had to be done from the three `.age3Yrec` files instead.
  Nobody reports a multiplayer problem within one restart — they finish the session,
  sleep, and write it up when they next have the launcher open. It is a ring of
  `DiagnosticLog.KeepPreviousLogs` (**5**) now, the same depth the crash logs already
  keep: generation 1 keeps the name `launcher-debug.prev.log` (this file names it,
  `DiagnosticLogTests` asserts on it, and players have been asked for it by name) and
  the rest are `launcher-debug.prev2..5.log`. Measured on that player's own files a
  session is ~58 KB, so the ring costs a few hundred KB in the bundle. `Reset()`
  shifts it **from the back**, so nothing is overwritten before it has been moved. Load-bearing: `WriteCrash` must never throw (it runs while the app
  may be dying — whole body try/caught). Specific hardening that pairs with the net:
  the game-monitor `DispatcherTimer.Tick` (`MainWindow`, every 2 s on the UI thread
  for the whole game session) and the `Process.Exited` handlers
  (`GameLauncher.LaunchAndWatch`, thread-pool) are now individually try/caught +
  the monitor disposes the `Process[]` it enumerates — the monitor tick was the
  strongest crash vector (an unguarded throw there killed the launcher WHILE the
  game ran, since the game is launched detached and survives).
- **Logging:** call `DiagnosticLog.Write(...)` (or `WriteSection`). It's a
  non-blocking queued logger that **rotates** at each launch (`Reset()` shifts a ring
  of `KeepPreviousLogs`=5 generations back one — `launcher-debug.prev.log`, then
  `launcher-debug.prev2..5.log` — then truncates) and writes `launcher-debug.log`. Log messages are **always English** (they're for bug
  reports), even though the UI is localized.
  **Only the PRIMARY instance rotates** — `Reset()` runs in `App.OnStartup` after the
  single-instance decision, and so do the two redirect self-heals. A duplicate launch used to
  rotate the RUNNING launcher's log on its way to forwarding "show yourself" and exiting, so a
  player double-clicking the .exe because the launcher "would not open" destroyed the very log
  a bundle is for (measured: a 69-line session cut off mid-start). A duplicate now appends its
  one line to the running launcher's file. Pinned in `LayoutStormDetectorTests` by source order.
  **A slow TIMER TICK names its timer**: every tick used to read
  `DispatcherTimer+<>c.<Restart>b__21_0` — the same line for ~25 timers of ours plus WPF's own
  tooltip and menu timers — so `DescribeOperation` now reads the timer out of the operation's
  private `_args` and appends `→ timer every N: Type.Handler [tag]` (`DescribeTimer`, interval
  printed invariant; pinned by `UiThreadAttributionTests`, whose real-tick test is what proves the
  private field still holds). **Both lines carry the GC pause** (`(GC n ms)` from 20 ms up —
  `GC.GetTotalPauseDuration()` sampled per operation and per stall tick), which separates a memory
  problem from a slow handler. The multiplayer ticks are timed whole (`SLOW  MP radmin tick` /
  `lobby` / `in-game` / `rooms-ping` / `rooms-list`, `Radmin assistant refresh`, `layout storm
  tick`), and so is the startup `MainWindow.Show` and `HideToTrayAtStartup` — a v1.0.15b bundle has
  a single 148-s operation right after "window shown" that nothing named. **Opening a room window
  is timed per step** (`SLOW  MP OpenLobbyWindow: build` / `paint before Show` / `Show (layout +
  Loaded)`): the 16-s room open in a real bundle was ONE operation — the first session pass —
  and was paid inside the window's synchronous `Show()`, which runs the thread's whole layout
  queue. `PerfCounters` count `OpenLobbyWindow`, `RefreshFromSession` and `RenderRoomPanel`, so a
  `LAYOUT STORM` line can name a re-render loop. The Radmin assistant's auto-open runs at
  ApplicationIdle (it used to run inside the startup Show when Multiplayer was the first tab).
  **⚠ `UI OP` keeps the operations in flight in `Services/InFlightOperations` — a STACK, never a
  `ConditionalWeakTable` (2026-11-13).** The table took one add and one remove per dispatcher
  operation, hundreds a second while anything animates, and a weak table does not reuse a removed
  slot: it resizes into new internal containers and leaves the old ones behind. Measured on the
  testbed's 30-minute tab-switching soak, private memory climbed 213 → 339 MB (~235 MB/h, a heap
  diff showed 90,000 such containers gained in ten minutes) in every launcher from v1.0.14h on;
  with the stack it stays flat at 210-237 MB. Operations on one dispatcher only NEST, never
  interleave, so a stack is exact; one that never completes is dropped with the one below it, and
  `Capacity` bounds the rest. Pinned by `InFlightOperationsTests` (a million operations leave
  nothing, and the real hooks on a real dispatcher). **The 60-s `idle` scenario cannot see a leak
  like this; `perf soak` (30 min) can — run it after touching anything that runs per operation or
  per frame.**
  **The UI thread is watched three ways**, all started there: `UI STALL` (the dispatcher could
  not run for N ms), `UI OP` (which operation held it), and **`LAYOUT STORM`**
  (`StartLayoutStormWatch` → the pure `Services/LayoutStormDetector`). The first two only see an
  operation of 250 ms or more, so on a fast PC a storm of 3-ms frames left no trace at all; the
  storm watch COUNTS layout passes and redraws per second instead, so it reads the same on every
  machine. A storm is sustained layout passes (an idle page runs none) or redraws nobody can see
  (hidden, minimized, launcher in the background) or far above the badges' 30-fps cap; it is
  logged once a minute plus an `over after N s` line, and names the elements changing size, the
  `Services/PerfCounters` that moved, the gauges (badges animating), the window and tab state,
  the focused element and **the running animation clocks** (`DescribeActiveClocks`, read from
  WPF's time manager by reflection — its root keeps its children in a WEAK list, `_rootChildren`;
  the public `Children` is always empty). **That description — window, focus, clocks — is built
  only for a line that is WRITTEN**, and the counters are read only for the storm's baseline and
  its line (`LayoutStormDetector.Observe` takes them as `Func`s): it used to be built on every hot
  second, ~59 times a minute for nothing, on the UI thread the storm was saturating. The gauges
  stay eager because the effects governor reads them every second. **Few but expensive frames are a storm too**
  (`SlowRenderMsPerSecond`, 500 ms of a second drawing, line marked `slow frames` with the cost
  per frame): the first version only counted HOW MANY, and a laptop drawing two or three 300-ms
  frames a second — its UI thread busy 101 s of 104 — produced no storm line at all. **A storm
  in which, for a MAJORITY of its seconds (and at least two), no layout pass completed while
  each redraw saw ≥ 50 size changes is a layout that never completes, and the line leads with it:
  `LAYOUT STORM  NON-CONVERGING: no layout pass completed in N of M s, …`**
  (`LayoutStormDetector.IsNonConverging`, applied to each second on its own,
  `NonConvergingSizeChangesPerRedraw`). It used to be applied to the whole storm, so a single
  completed pass in any one second — often the ordinary first layout of the second the loop
  began — hid the verdict for the rest of a storm that can last hours (pinned by
  `ACompletedPassAtTheStormsStartDoesNotHideNonConverging`). The line also names the
  busiest SINGLE element and its count — counted in `TickLayoutStorm` before the elements are
  grouped by name, which is the only way to see one element resizing hundreds of times a second.
  WPF's layout loop gives up after 153 rounds without raising `LayoutUpdated`, which is what
  counts as a pass, so a handler that moves the size it reacts to reads as `0/s layout passes`
  beside thousands of size changes; the v1.0.15 line said exactly that and, read alone, pointed
  away from the cause (see the `SizeChanged` gotcha). A redraw-only storm — animations, VS's
  WpfTap — changes no size and is never called that. The same
  1-second tick feeds `EffectsGovernor`, whose one `EFFECTS REDUCED` line says the lights went off
  and why. The log header also records `Rendering: WPF tier N`
  (0 = software, every redraw paid for by the CPU), and the start is marked with `TIMING` lines
  (`MainWindow constructed`, `multiplayer tab attaching`, `first tab chosen`, `MainWindow
  constructor finished, showing it`, `window Loaded`, `window shown`) because the whole
  construction and show is ONE dispatcher operation, which the stall watch can only report as a
  total. **`TAB  <tab>[/<subtab>]` is written whenever the page on screen changes**
  (`Services/ScreenTrace`, only on a change): a player's lag bundle showed nothing but slow
  redraws from the moment the multiplayer data arrived and could not say which page was showing.
  **⚠ A `LAYOUT STORM` of redraws "driven by animations" with `no active animation clocks` while
  the launcher runs FROM VISUAL STUDIO is not the launcher.** VS's XAML diagnostics inject
  `Microsoft.VisualStudio.DesignTools.WpfTap.dll`, which subscribes to
  `CompositionTarget.Rendering` — and that forces WPF to draw every frame, measured at 63 a second
  for 23 minutes with the window in the tray. The launcher's own assembly never touches
  `CompositionTarget`. Measure CPU and storms on a build started OUTSIDE the debugger (the Release
  `.exe`, or `dotnet …dll`). **Bug-report bundle:**
  `DiagnosticLog.ExportBundle(zipPath)` zips the shareable diagnostics — every
  top-level `*.log` and `*snapshot*` file in `AppPaths.DataDir`, copied to a temp
  **staging** folder first (so a concurrent log write can't corrupt the zip) — and
  it **NEVER includes `launcher-config.json`** (it holds the Discord session token;
  this privacy exclusion is load-bearing — `AppPaths.ConfigFileName` was made
  `internal` precisely so ExportBundle can name and skip it). The user triggers it
  from ModProperties' **"📤 Share diagnostics"** button (`shareDiagnostics`
  callback → `MainWindow.ShareDiagnostics`: Save dialog defaulting to the Desktop
  → `ExportBundle` → reveal in Explorer, ready to drag into Discord). Strings
  `ModPropShareDiagnostics*`. **Nothing in the export blocks the UI thread:** the install snapshot
  is AWAITED (`TryWriteInstallSnapshotAsync`, its hashing and probing inside a `Task.Run`, the
  file written there too) — it used to block ~2 s on `.GetAwaiter().GetResult()`, every time a
  player did what support asks, usually because the launcher was already freezing — and
  `_sharingDiagnostics` stops a second click from starting a second export over the first. **The bundle ALSO folds in the active mod's GAME
  user-data OOS/sync artifacts — this is what makes an in-game OUT-OF-SYNC report
  diagnosable.** `ShareDiagnostics` resolves
  `UserDataService.GetUserDataFolder(profile.UserDataFolder)` (`My Games\<folder>`;
  null for the stock game / any profile with no managed user-data folder → no-op)
  and passes it as `ExportBundle`'s 3rd param `gameUserDataDir`. `ExportBundle` then
  copies that folder's **top-level** small OOS/sync/text-log files into a
  `game-userdata/` subfolder and writes a `game-userdata-listing.txt` snapshot of
  the whole top level (so we can learn the real AoE3 dump names even when nothing
  matched). The include rule is the pure, unit-tested
  `DiagnosticLog.ShouldIncludeGameFile(name, size)`: name matches `*oos*`/`*sync*`/
  `*.txt`/`*.log` (case-insensitive) AND size ≤ `GameFileMaxBytes` (2 MiB), capped at
  `GameFileMaxCount` (40) files — so recorded games (`.age3Yrec`), savegames
  (`.age3Ysav`), configs and binaries are never swept. It's **READ-ONLY** (copies to
  staging, never touches the game folder) and whole-operation best-effort (a failure
  can't abort the bundle). **Why:** a sim desync (the "OOS at 8 min" report) is
  written by the GAME, not the launcher log, and file-mismatch OOS shows "within
  seconds" (see `ModFingerprint`) — so a mid-game OOS is a simulation desync the
  3-file MP fingerprint can't catch, and these artifacts are the only in-bundle
  evidence. Recorded games (ideal for replay-diffing) stay a manual ask — too large
  to auto-bundle. Pinned by `DiagnosticLogTests`.
  **The bundle also carries `install-snapshot.txt` — an INTEGRITY summary of the
  active install (`Services/InstallSnapshot.cs`, written by
  `MainWindow.TryWriteInstallSnapshot` right before `ExportBundle`).** It exists
  because a real report — "the launcher says 1.2.0e but the game's menu shows
  1.2.0c2" — was **unclosable from a bundle**: the log only ever carried the
  `_originals` MD5, never the LIVE `data\stringtabley.xml`, which is the file the
  game actually reads for that string (`_locID='18459'` / `cStringAoMVersion`), and
  nothing recorded whether a manifest-tracked file was simply GONE. It reports:
  manifest version + counts, `KeyFileHashes` baseline **vs the live MD5s** (drift is
  what makes recognition distrust the baseline), live **vs** `_originals`
  stringtabley, the active translation, the engine files, and **how many
  manifest-tracked files are missing**. Three rules are load-bearing: (1) the file
  NAME must keep containing `snapshot` — `ExportBundle`'s `*.log`/`*snapshot*` glob
  is the only thing that stages it, so a rename silently drops it from every bundle
  (pinned in `DiagnosticLogTests`); (2) the missing-file sweep is **existence-only
  (`File.Exists`), never hashing** — a real verify re-reads multi-GB and takes
  minutes while the user waits, and a quarantined file IS a deleted file, so
  existence already catches the Defender class this is for (measured ~2.1 s over
  43k paths on a real WoL install); (3) `TryWriteInstallSnapshot` wraps the call in
  **`Task.Run`** — it runs on the UI thread and blocking on a Task whose awaits
  capture the WPF SynchronizationContext **deadlocks**; unit tests would NOT catch
  it (no context there). The config stays excluded (token) — never add it.
  `DetectCurrentVersionAsync` additionally logs the live stringtabley MD5 alongside
  the snapshot one when they differ, and `ResolveInstallPath` logs the active
  translation id/version (`ModState.ActiveTranslationId`, which the bundle otherwise
  has no way to see since the config is excluded). Pinned by `InstallSnapshotTests`.
  Separately, `MultiplayerTelemetry`
  appends a plaintext `multiplayer-events.log` next to the `.exe`. It is now
  **opt-in and OFF by default** (`LauncherConfig.MultiplayerTelemetryEnabled`,
  wired to `MultiplayerTelemetry.Enabled` in `MainWindow`'s ctor at startup and
  re-applied on `LauncherSettingsDialog` save) — a fresh install writes nothing
  until the user enables it in **Launcher Settings → Privacy**. Disclosed in
  `PRIVACY.md` (a SignPath Foundation OSS requirement: collected data must be
  both disclosed and disableable). The policy is also linked from the Discord
  sign-in dialog (`GitHubLoginDialog`) — the point where multiplayer data
  collection begins — and `LauncherConfig.PrivacyPolicyUrl` is the single source
  for that URL (used by both the settings button and the sign-in hyperlink).
- **A literal on an element with NO `x:Name` can never be localized, and nothing will tell
  you** — pinned by `LocalizationGuardTests.NoVisibleTextIsStrandedOnAnUnnamedElement`.
  The dashboard's progress strip shipped `VELOCIDAD` / `TIEMPO RESTANTE` / `PROGRESO`
  written straight into `MainWindow.xaml`, so an English launcher showed Spanish captions
  over English values. It was not a missing translation: with no `x:Name` WPF generates no
  field, so `ApplyLanguage` — or anything else — had nothing to assign to. The build is
  green, nothing throws, and the only way to see it is to run the launcher in the other
  language and look. Three more were found the same way (`Estado:` on the legacy
  `StatusCard`, and the English mirror of the bug in the lobby chat's `Insert emoji`
  tooltip, which HAS a name and simply nobody assigned).
  **The guard's rule is "no name", not "looks Spanish"** — an unnamed literal is
  unreachable BY CONSTRUCTION whatever language it is in, and it cannot false-positive on a
  design-time default, because a default is only worth writing on an element something
  later overwrites, and overwriting needs a name. Exactly three literals are allowlisted:
  `English` / `Español` in the language picker (a language is named in its own language)
  and the `AoE3 Mod Launcher` wordmark. **`Title="…"` is deliberately out of scope** — all
  sixteen are design-time values a constructor replaces. So is the named-but-never-assigned
  case: catching it means cross-referencing every `x:Name` against every `.cs`, where
  assignments happen in loops, through `TooltipHelper.Wrap` and from other files, and a
  guard people learn to ignore is worth less than a narrow one they believe.

- **Localization is mandatory for user-facing strings.** Add every UI string to
  the `Table` in `Localization/Strings.cs` with both `en` and `es` entries, and
  read it via `Strings.Get(key)` / `Strings.Format(key, args)` — never inline a
  literal in XAML/code. A missing key renders as the key itself (a visible
  signal). `Strings.SetLanguage` raises `LanguageChanged` for live refresh.
  **Dates, month names and clock times are formatted in `Strings.Culture` — the
  launcher's language — never `CultureInfo.CurrentCulture`, which follows WINDOWS.**
  The Profile's history printed "29 AGO" and "7:09 p. m." in an English launcher on
  a Spanish Windows because three sites asked `CurrentCulture`; `ChatTimeFormat`,
  `LocalGameCards` and the chat day divider had each spelled the right rule out by
  hand, which is why it is one property now.
  **The `es` register is NEUTRAL LATIN-AMERICAN (es-419): TUTEO** (`tú`, `tienes`,
  `haz clic`) — **never voseo** (`vos`, `tenés`, `Descargá`, `Instalalo`) and
  **never peninsular** (`Pulsa`, `Ajustes`, `ordenador`, `fichero`, `rellenar`).
  Prefer `Configuración` over `Ajustes`, `PC` over `equipo` (the computer sense —
  `PublishFieldAuthorHint` legitimately means *team*), `aquí` over `acá`, `clic`
  over `click`, `Verificar`/`Consultar` over `Comprobar`. This is a real, twice-repeated
  drift: the table shipped MIXED (a large voseo minority inside a tuteo majority) until
  it was unified, because the maintainer writes Rioplatense — so a new string in voseo
  reintroduces exactly the bug that was fixed. Note the trap that made the mix invisible:
  **the tuteo majority is what a Rioplatense ear misreads as "Spanish from Spain"**, even
  though `instálalo`/`inténtalo` are standard in MX/CO/PE; the actual peninsular tells were
  only ~5 strings. **Audit with STRUCTURAL patterns, never a word list** — voseo is
  generative, so every closed list leaks (a "complete" 45-line inventory missed `Descargá`,
  `empezá`, `Mantené`, `Indicale`, `subila`, `cancelala`, `Apagalo`, `Reanudalas`…). Use
  the **Grep tool (ripgrep)**, NOT bash `grep`: under locale C, `á` is multibyte so `\b`
  **fails after an accented final vowel** (`\busá\b` never matches `usá`). Two patterns,
  eyeballed — the false positives are a closed, recognisable set:
  `\b\w+(ás|és|ís)\b` (FPs: `más`, `después`, `través`, `inglés`, `estás`/`Estás` = valid
  tuteo, and tuteo futures `podrás`/`recibirás`) and `\b\w+[áéí]\b` (FPs: `está`, `aquí`,
  `así`, `qué`, `caché`, `Sé` = tuteo of *ser*, and 3rd-person futures `será`/`aparecerá`).
  Beware: filtering `-rás$` to drop futures also **eats legitimate voseo** whose stem ends
  in `r` (`borrás`, `enterás` are present, not future). Unaccented enclitics
  (`Instalalo` → `Instálalo`) are invisible to BOTH patterns and need their own
  sweep — and they come in three separate classes, each needing its own grep, or
  you will miss one: accusative `-alo/-ala/-elo/-ela` (`Apagalo`, `subila`,
  `Reanudalas`), reflexive `-ate/-ete/-ite` (`conectate`, `unite`), and dative
  `-ale/-ele/-ile` (`Indicale` — this one hid the longest, because the first two
  sweeps don't cover it). FPs for the dative are the plural nouns
  (`portapapeles`, `temporales`, `perfiles`). Mind the tilde moving with the
  stress (`Mantené` → `Mantén`, `Desactivalo` → `Desactívalo`).
  **This includes hover TOOLTIPS — they are localized too, never hardcoded.** A
  newcomer-onboarding pass gave the interactive controls in Settings, the dashboard
  mod buttons, the gear menu / Mod Properties, and the Workshop a clear label + a
  benefit-first hint + a hover tooltip with the detail. The pattern is a local
  `static void SetTip(FrameworkElement el, string key) => el.ToolTip = Strings.Get(key);`
  helper inside each dialog's `ApplyLanguage`/`ApplyStrings` (see
  `LauncherSettingsDialog` and `ModPropertiesDialog`), with keys named `*Tip`
  (`DlgLauncherSettings*Tip`, `TipCta*`/`TipGear*` dashboard, `TipMp*` Mod
  Properties, `TipWs*` Workshop). The dashboard primary CTA tooltip is **dynamic**
  (set per-state in `SetPrimaryAction`: Play/Install/Update/Stop). Some MainWindow
  tooltips were previously **hardcoded English** ("Mod actions", "Pause/Resume",
  "Cancel") — those were migrated to localized keys; don't reintroduce a literal
  tooltip. `ModsBrowser` doesn't import the Localization layer, so its tooltips are
  fed as **properties/methods** from MainWindow (`RefreshCatalogTooltip`,
  `SetFilterTooltips(...)`, `*Tooltip` setters) — same pattern as its labels.
  Adding a new control ⇒ add its `*Tip` string + a `SetTip`/property call.
  **No emojis in labels** — the maintenance/packager button labels used to carry
  💾/📂/📦/🧩 prefixes; those were removed on request. Don't re-add emoji to labels.
  **Tooltips WRAP — the dark ToolTip style is APP-WIDE (`App.xaml`), not
  `MainWindow.Window.Resources`.** It had to move: a `ContextMenu` (the gear menu)
  renders in a SEPARATE popup that resolves implicit styles against
  `Application.Resources`, NOT a Window's — so MainWindow's old `MaxWidth` never
  reached the gear tooltips and long descriptions clipped to one line (reported
  bug). Two coupled rules: (1) **string tooltips must be wrapped by the caller** via
  `TooltipHelper.Wrap(text)` (a `TextBlock{TextWrapping=Wrap, MaxWidth=340}`) —
  `TextBlock.TextWrapping` is NOT an attached property, so it can't be forced on the
  template's `ContentPresenter`; every `SetTip` helper (Settings, Mod Properties) and
  every direct `X.ToolTip = <string>` (dashboard buttons, `ModsBrowser` setters) go
  through `Wrap`. (2) **rich-content tooltips** (`MainWindow.BuildMenuTooltip`, the
  gear menu) set `MaxWidth` + `TextWrapping=Wrap` on their OWN `TextBlock`s. The gear
  `MenuItem` style also sets `ToolTipService.Placement="Right"` so the description
  shows beside the item instead of covering the menu. Don't re-add an implicit
  `ToolTip` style to a single Window, and don't assign a raw long string to
  `.ToolTip` (use `TooltipHelper.Wrap`).
  (3) **`TooltipHelper.Wrap` pins a LOCAL `FontFamily`/`FontSize` on its TextBlock —
  load-bearing, and the ToolTip style's font setters are NOT enough on their own.** A
  WPF `ToolTip` INHERITS its font from the control it's attached to. The title-bar
  caption buttons (`TitleBarButton` in `Chrome.xaml`) use `FontFamily="Segoe MDL2
  Assets"` — an ICON font with no letter glyphs — at the tiny `GlyphSize` (8-10px), so
  a raw-string tooltip on min/max/close rendered its WORDS ("Maximizar"/"Restaurar")
  as missing-glyph boxes ("tofu"). Setting `FontFamily` on the app-wide `ToolTip`
  *style* did NOT fix it (font inheritance into the ToolTip's CONTENT is unreliable —
  the owner's icon font still leaked through); the reliable fix is a **LOCAL**
  `FontFamily`/`FontSize` on the content TextBlock (a local value beats any
  inheritance). So `Wrap` sets them (`BodyFont` / `FontSizeBody`, via
  `TryFindResource`), and `TitleBar.RefreshChrome` routes its caption-button tooltips
  through `Wrap` instead of assigning the raw string. Rule: a tooltip on a control
  that carries an icon font MUST go through `Wrap` (or bring its own TextBlock with a
  local font); don't assign a raw string there. The `ToolTip` style keeps its font
  setters as a harmless default for non-Wrapped tooltips.
  (4) **A tooltip goes on the whole AREA a person can aim at, never on the small thing
  painted inside it — and that area needs a non-null `Background`, because `null` is not
  hit-testable and `Transparent` is.** Rules (1)-(3) are all about a tooltip's CONTENT;
  this one is about whether it can be reached at all, and it has now cost two silent
  failures. WPF hit-tests an element only over the rectangle it actually paints, and
  resolves a tooltip by walking UP from whatever was hit — never down into children. So
  a tooltip hung on a small painted child inside a large cell is unreachable across most
  of that cell, and the miss falls through to an ancestor that has no tooltip, which
  shows nothing rather than erroring. **The measured case, and it is an UNSOLVED
  one — do not read it as a recipe that worked:** the multiplayer peak-hours histogram
  put its tooltip on each bar; on real data a quiet hour's bar is 1-3 px tall in a 34-px
  cell and ~6 px wide, so 91-97 % of every column was dead and the pointer had to hold
  still inside those pixels for the default `InitialShowDelay`, which is **1000 ms** — measured
  off the property's own metadata, and NOT the 400 ms this file said for months (400 is
  `SystemParameters.MouseHoverTime`, which governs something else). Reported as
  "hovering does nothing". Wrapping each column in a full-cell
  `Background = Brushes.Transparent` host carrying the tooltip took the target from
  12×3 px to 12×34 — **and it still did not fire on the reporter's machine, so it was
  reverted on his instruction.** Everything else was ruled out with evidence (see
  `.claude/rules/multiplayer.md`); the suspect left standing is the remaining ~8-12 px of
  WIDTH. The lesson to take is the rule above, not that recipe. The same recipe IS what
  makes the rooms table's PLAYERS cell work ("or the gaps between children swallow the
  click") — a full-size cell, where width was never the problem — and it lived only as a
  code comment, which is why it did not stop the second case. **The related trap is
  in the chrome**, where a control in the caption region can never fire a tooltip at all
  (see the TitleBar bullet). None of this is visible in a build, a screenshot or a diff:
  if a tooltip's target can be smaller than roughly a finger, assert its geometry in a
  test the way `DialogXamlTests.EveryHourOfTheHistogramIsHoverableOverItsWholeColumn`
  does.
  (5) **TEXT THAT ENDS IN AN ELLIPSIS REVEALS ITSELF ON HOVER, launcher-wide, and no call
  site opts in — `Controls/RevealText.cs`.** 65 places trim with `CharacterEllipsis` (38 built
  in code, 27 in XAML, none with `WordEllipsis`) and until now not one offered any way to read
  what was cut; the report was the community strip's totals line ending "ESOC Fertile…", where
  the map is last precisely so it is lost first. An implicit `TextBlock` style arms an attached
  property from a trigger on `TextTrimming`, which reaches the code-built blocks too because a
  style trigger reads the property's CURRENT value whatever set it. On hover it measures with
  `FormattedText` — **never `DesiredSize`**, which `Measure` clamps to the constraint it was
  given, so an overflowing block reports that it fits — and shows the full text in a tooltip
  placed `Relative` to the block, offset back by its own border and padding so the first glyph
  lands on the first glyph underneath. Riding under the tooltip service is what buys the delay,
  the close-on-exit and the focus behaviour for free; what is overridden is the look
  (`RevealTooltip`, no drop shadow — an `Effect` over text disables ClearType, and this text is
  edge to edge with the original) and the placement.
  **Four things are load-bearing.** (a) **It lives in its own `Styles/Text.xaml`, merged BEFORE
  `Buttons.xaml`**, because `SidebarNavLabel` — the only NAMED TextBlock style in the repo that
  trims, and a named style does not inherit an implicit one — needs
  `BasedOn="{StaticResource {x:Type TextBlock}}"`, and a `StaticResource` in a merged dictionary
  cannot see a dictionary merged after it. Any future named style that trims needs the same
  `BasedOn`. (b) **An element whose ANCESTOR already has a tooltip is left alone**: WPF resolves
  tooltips upward, so ours would cover a sentence somebody wrote (the rooms table's PLAYERS
  cell, the end-of-match stat cards, every gear `MenuItem`) with a repeat of what is already on
  screen. (c) **THE TOOLTIP IS ARMED AT LAYOUT (`SizeChanged` + `Loaded`), NEVER ON HOVER — the first
  version did it on hover and did nothing at all.** WPF's tooltip service inspects an element
  from a CLASS handler when the mouse ENTERS it, class handlers run before instance handlers,
  and that version withdrew its tooltip again on the way out — so at the one instant the
  service ever looked there was nothing there, every time, for ever, with nothing thrown and
  nothing visibly wrong. `MouseEnter` re-evaluates (a block whose TEXT changed without its
  width changing, like a room's age ticking in a fixed column), which works precisely because
  layout has already put a tooltip there for the service to find.
  **What those events cost is ONE comparison, not a measure.** The content width is cached under
  a key of the text, fonts, brushes and pictures (`MeasureCache`, `ContentKey`) and measured in the
  block's OWN `TextFormattingMode` and DPI — Display in the launcher, Ideal under `UiScale`'s
  shrink; the old measure was always Ideal and decided cuts a few pixels off what was drawn. A
  resize re-decides "is it cut?" from the cached width, and **a line that stays cut keeps the SAME
  tooltip object** — it used to withdraw, measure, clone and rebuild on every `SizeChanged` and
  `Loaded`, for every cut line. `InlineFlagFit` keeps its widths the same way (`FitCache`) and
  returns at once on an unchanged width. Pinned by `TextMeasureCacheTests` and by the flagged-rows
  sweep, which now runs with the reveal ON and asserts the shown line's tooltip is never rebuilt.
  (d) **`TextBlock.Text` is NOT the text a block shows.** It reports only content assigned
  through that property; a block built by adding `Run`s answers the empty string, so an
  emptiness guard written on it refuses exactly the run-built totals line this feature exists
  for. `RevealText.PlainTextOf` is the reader.
  (e) **A line with PICTURES in it is revealed with its pictures, and only inert ones.** The
  community match row puts each player's flag inside line 1 as an `InlineUIContainer`, and
  `CloneText` used to refuse any inline that is not a `Run` — so the one line most likely to be
  cut was the one line that could never be read on hover (reported). It now restates a `Border`
  with NO child (a flag chip: size, corners, fill, rim) or an `Image` (source, size, stretch) as a
  NEW element, always visible and with no tooltip of its own, keeping the container's
  `BaselineAlignment`; anything else in an inline — a `Hyperlink`, a `Button`, a `Border` holding
  content — still refuses the whole reveal, because a copy that drops it would be a reveal that
  lies about what the line says. The overflow measure counts each picture at its NOMINAL width
  (`Width + Margin`, `RevealText.NominalWidth`), visible or not. Its sibling is
  `Controls/InlineFlagFit`, which HIDES the pictures past the "…" — WPF trims runs but goes on
  drawing embedded elements after the ellipsis — and shares `MeasureOne` and `OverflowSlack` with
  this class so the two cannot disagree about where the cut is. **It hides with
  `Visibility.Hidden`, NEVER `Collapsed`:** it runs from the line's own `SizeChanged`, and
  Collapsed changes the line's measure — the non-converging layout that froze the Rooms page from
  v1.0.15 to v1.0.15f (see the `SizeChanged` gotcha). Hidden keeps the flag's width on the line,
  which is also what the NOMINAL-width decision already assumed. Pinned by
  `DialogXamlTests.ACutLineWithFlagsRevealsWithItsFlags`, whose `Button` case is the refusal.
  **Deliberately out of scope, and it is a limit rather than an oversight: a WRAPPING block.**
  Such a block is cut by HEIGHT and no width measurement can see it — so the rooms table's
  two-line room name keeps the hand-written `TooltipHelper.Wrap` it already had, and is the one
  trimmed block in the launcher with a tooltip of its own. Also untouched: paths shortened by
  `PathDisplay.CompactPathMiddle`, where the ellipsis is in the STRING and there is no trimming
  to detect. Pinned by `RevealTextTests` (where the refusals are the point) and
  `DialogXamlTests.TheRevealBuildsInPlaceAndOnlyWhenTheTextIsActuallyCut`, whose load-bearing
  assertion is that the tooltip is present after a LAYOUT with no mouse involved — the shape of
  the bug above. Note what did NOT catch it: a test calling the builder directly passed
  happily, because the builder was never the broken half.
  The lobby window (`LobbyWindow`) splits its localisation across **two**
  methods in `MultiplayerTab.xaml.cs`: `ApplyLobbyStaticLabels()` for static
  labels (section/field headers, button captions, chat placeholder, copy
  tooltip, empty-chat hint) and `RenderRoomPanel()` for the dynamic,
  state-driven text (status line, player count, ready toggle, password value,
  title). Both run from `OpenLobbyWindow()` **before** `Show()` (so there's no
  English/empty flash on open) and again from `ApplyStrings()` on a mid-room
  `LanguageChanged`. The two match-phase overlays (`CountdownOverlay` /
  `InGameOverlay`) are localised the same way — their static labels (countdown
  label/hint/cancel, in-game title + the MATCH TIME / TRAFFIC / CONNECTION / ROOM
  stat headers) through `ApplyLobbyStaticLabels()`, and their state-driven text
  plus every `AppendChatSystem(...)` message through `Strings.Get` /
  `Strings.Format` — so the whole multiplayer surface is localised now.
  (Diagnostic logs stay English on purpose, as everywhere.) **Countdown +
  in-game layout (load-bearing) — the chat is ALWAYS reachable:** both
  match-phase surfaces are deliberately scoped so the right-hand chat panel
  stays visible and interactive through the whole flow (countdown AND live
  match), because the maintainer's explicit rule is "chat siempre
  accesible". Neither is a full-content scrim anymore (an earlier iteration
  had a top glowing bar + a full-room InGame cover; both are gone).
  **(1) The countdown is a single LIVE LINE INSIDE the chat.**
  `CountdownOverlay` (the name is kept so the code-behind visibility toggle
  + `CountdownLabel` / `CountdownNumber` wiring need no change — despite no
  longer being an overlay) is a `Border` sitting at **`Grid.Row="2"` of the
  chat panel's inner grid**, between the chat log (Row 1) and the input bar
  (Row 3). The row is `Height="Auto"`, so `Collapsed` = **0 px** (chat looks
  normal); during "Starting…" `ApplyMatchPhaseUi` flips it `Visible` and
  `UpdateCountdownTick` rewrites `CountdownNumber` in place (5→4→3…). It's a
  compact `⏱ + label + number` line — **no hint, no button** (the old
  `CountdownHint` TextBlock and its `ApplyLobbyStaticLabels` line were
  removed; don't re-add a `CountdownHint` reference or it won't compile).
  **If you add/remove a row in the chat grid, update these `Grid.Row`s** (the
  chat grid is now header=0 / log=1 / countdown=2 / input=3).
  **(2) The big left-column `StartButton` doubles as the countdown's
  Cancel.** During Starting, `ApplyMatchPhaseUi` swaps its Style to
  `MpDangerButton` (red), caption "✕ Cancel", shown + enabled for
  **everyone** (host AND joiner) so anyone can abort; `StartButton_Click`
  early-returns to `CancelCountdownByUser()` whenever
  `_matchPhase == Starting`. Outside the countdown, ownership returns to
  `RenderRoomPanel`, which **only touches `StartButton` while
  `_matchPhase == Lobby`** (blue "Start game", host-only) — load-bearing
  guard: without it a `room_state` refresh mid-countdown would stomp the red
  Cancel back to "Start game". The Style swap is safe because `StartButton`'s
  `Padding`/`FontSize`/`HorizontalContentAlignment` are **local XAML
  attributes** (precedence over Style setters), so the button keeps its size
  when the brush changes. There is **no separate countdown-cancel button or
  `OnCountdownCancel` callback anymore** — both removed; don't reintroduce
  them. **Do NOT re-add a `StartCountdownGlow()` call to `ApplyMatchPhaseUi`** —
  that method was **removed**; only a comment at `MultiplayerTab.xaml.cs` (next to
  the `StartCountdown` definition) documents why it must not come back.
  The in-chat `CountdownOverlay` Border uses a shared **frozen**
  `DynamicResource` (`MpBlue`) BorderBrush and has **no `Effect`**, so
  `StartCountdownGlow` (which animates the brush colour + a DropShadowEffect)
  threw `InvalidOperationException` on the frozen Freezable. Because the glow
  call sat in `ApplyMatchPhaseUi` *between* the overlay-Visibility line and
  the Start→Cancel button-swap — and inside the `StartCountdown` call chain
  *before* the tick timer started — that throw produced a nasty triple
  symptom: the countdown line appeared but **froze at the XAML-default
  number** (timer never armed), the Start button **never turned into
  Cancel**, and the **"starting in N" chat line never posted** (the throw
  unwound past it into `OnRoomFrame`'s catch). Fixed by removing the glow
  calls. If you ever want the chat line to glow, FIRST give its Border a
  **local unfrozen `SolidColorBrush`** + a `DropShadowEffect` (pill-glow
  recipe) — only then re-add the call.
  **(3) The `InGameOverlay` is CONFINED to the left column, not a full
  cover.** When the countdown hits 0 and AoE3 launches (`EnterInGamePhase`),
  the room controls must be blocked — but the chat stays live. So
  `InGameOverlay` is a `Border` at **`Grid.Column="0"` INSIDE the two-column
  body grid** (it's a sibling of the left column and the chat, NOT a
  top-level cover), while the chat in Column 2 is untouched and fully usable.
  **It no longer relies on covering that column — `ApplyMatchPhaseUi` COLLAPSES
  `LobbyLeftColumn` for the `InGame` and `Result` phases.** Covering is not
  hiding, and the difference showed: the left column is one `*` row over three
  `Auto` rows, so a short window shrinks the star to zero and the `Auto` rows
  lay themselves out PAST the bottom of the grid — WPF does not clip — where the
  overlay, sized to the cell, is not covering anything. The Ready/Leave pair drew
  in a band under "Abort match" (reported). Collapsing leaves nothing to leak,
  through the overflow, the overlay's rounded corners, or a hairline seam, and
  stops rendering a panel nobody can see for the length of a match; the column
  also carries `ClipToBounds="True"` for the same overflow in the LOBBY phase,
  where no overlay is up. Renaming `LobbyLeftColumn` would break the hiding
  SILENTLY — pinned by a `NotNull` on it in `DialogXamlTests`. To fit the 340 px
  column its stats were relaid out from a 4-wide row into a **2×2 grid**
  (MATCH TIME / TRAFFIC over CONNECTION / ROOM) with a stacked header; all
  the `InGame*` x:Names are preserved so `RefreshInGamePanel` needs no
  change. Don't move it back out to a top-level full-content cover — that
  re-hides the chat and breaks the "chat siempre accesible" rule.
  **(4) Countdown duration is SERVER-DRIVEN (no launcher floor) — the backend's
  `LobbyRoom.COUNTDOWN_MS` is the single source of truth — and the countdown
  auto-starts when everyone is ready.** `game_countdown`'s handler OBEYS the server's
  `duration_ms` as-is (`StartCountdown(durationMs)`, no `Math.Max(10000,…)` floor — only
  StartCountdown's 500 ms sanity floor), so redeploying the backend changes the countdown
  everywhere with no launcher change. The backend `LobbyRoom.COUNTDOWN_MS` is set to
  **5000** in the SEPARATE repo `wol-launcher-lobby-node` (`src/lobbies/LobbyRoom.ts`) →
  a live room counts **5 s once that backend is redeployed** (`git pull` +
  `systemctl restart wol-lobby`); an OLD backend still sending 10000 counts 10 s (the
  launcher obeys either). The `game_countdown` missing-`duration_ms` default (10000) and
  the two offline-host fallbacks (`StartCountdown(10000)`) are LOCAL safety values only
  (the backend always sends `duration_ms`); the chat-line's XAML default `CountdownNumber`
  is "10" (a placeholder repainted on the first tick to the real remaining seconds).
  Backend + launcher stay coupled by the abort-grace window (`COUNTDOWN_MS + 60s`).
  (A launcher-side 5 s CAP was tried and reverted — the maintainer wanted the countdown
  tied to the server value, i.e. controlled from the backend, not forced by the client.)
  Bump the launcher default + XAML + backend `COUNTDOWN_MS` together if
  you change the duration.
- **The dashboard hero title stacks `"Game: Subtitle"` names onto two lines.**
  Where `DashboardTitleText.Text` is set, the name renders as
  `DisplayName.ToUpperInvariant().Replace(": ", ":\n")` — so "Age of Empires III:
  The Asian Dynasties" shows as two lines (the colon stays on the first). Names
  without a "colon + space" (WoL, Improvement Mod) stay one line, and the hero
  copy column is capped at `MaxWidth=640` (down from 900) so text reads
  vertically instead of sprawling / clipping. Render-only — the canonical
  `DisplayName` is untouched.
- **WPF threading:** long-running work (download/install/check) is `async` and
  reports progress via `IProgress`/events; marshal UI updates back to the
  dispatcher. Periodic UI work uses `DispatcherTimer`.
- **HiDPI text crispness is set globally — don't add it per-XAML.**
  `App.OnStartup` registers a class handler for `Window.Loaded` that sets
  `UseLayoutRounding = true` plus the `TextOptions` trio
  (`TextFormattingMode.Display`, `TextRenderingMode.ClearType`,
  `TextHintingMode.Fixed`) on every `Window` instance. Without these, text on
  125% / 150% DPI displays (the modern default) renders visibly blurry because
  WPF positions elements at sub-pixel coordinates that ClearType smudges. The
  class handler catches every `Window` subclass uniformly, current and future,
  so **don't add these as XAML attributes on new Windows** — they're applied
  globally. **A hot-path window may apply them EARLIER** — `App.PrepareBeforeShow(this)` in its
  constructor, after `InitializeComponent` — so the SAME values exist before its first measure
  (they are AffectsMeasure and inherited, so arriving at Loaded throws the first layout away).
  `LobbyWindow` does: it was measured up to three times inside its own `Show()`. Loaded then
  re-applies identical values, a no-op. Pinned by
  `DialogXamlTests.THE_ONE_THAT_MATTERS_TheRoomWindowIsDressedBeforeItsFirstLayout`. Three legacy Windows (`MainWindow`, `RadminAssistantWindow`,
  `ModPropertiesDialog`) still carry redundant `TextOptions.*` XAML attributes
  from before this was centralised; harmless (the values match) but not the
  pattern to copy.
- **UI scaling is automatic and native — don't write DPI-detection code; route
  any window-size zoom through `UiScale` (its own bullet below).** The app
  declares **PerMonitorV2** DPI awareness (`app.manifest`
  → `<dpiAwareness>PerMonitorV2</dpiAwareness>`, wired via `<ApplicationManifest>`
  in the `.csproj`), and WPF measures everything in **DIPs** (1/96"), which are
  already relative to the display scale. So the entire UI — fonts, buttons, icons,
  margins, sidebar, cards, **and modals** — scales proportionally and crisply at
  100/125/150/175/200% with zero per-element code, and WPF recomputes the layout
  automatically on window resize (reflow) and on DPI/monitor change
  (`WM_DPICHANGED`, handled natively under PerMonitorV2). There is **no** manual
  scale picker and none is needed; the consistent base scale is the App.xaml
  typography tokens. **Web concepts do not apply** (this is not a WebView): there
  are no `rem`/`em`/`clamp`/`vw`/`vh`, no `devicePixelRatio` — the WPF
  equivalent of a "relative unit" is the DIP itself. **On TOP of DPI there is now
  a window-size *zoom* layer** (`Controls/UiScale.cs`, see its bullet): it
  generalises the old hero-only transform to every main surface (Library hero,
  Workshop, Multiplayer, the lobby, the settings/properties dialogs), shrinking
  content to fit windows smaller than each surface's default footprint (capped at
  1.0 so the default + larger render unchanged, floored at 0.82). DPI and the
  window-size zoom compose; neither needs per-element code. **DPI
  scaling is uniform** (it scales text and its container by the same factor), so
  DPI alone never clips text — the only real clip vector is a longer **localized**
  string (ES > EN) in a fixed-width single-line label. **Robustness convention:** a
  one-line `TextBlock` with dynamic/localized text living in a fixed-width context
  (a fixed `Width`/`ColumnDefinition`) must carry `TextTrimming="CharacterEllipsis"`
  so the worst case is an ellipsis, never a hard clip or overflow (e.g. the rooms-
  table `ColHeader*`, `RoomPasswordText`). Don't fix a fixed-`Height` **image**
  strip (e.g. `ModsBrowser`'s `DetailBanner`) to `Auto` — it holds no wrapping text
  and `Auto` would collapse it.
- **Window-size UI scaling is centralised in `Controls/UiScale.cs` — don't roll a
  per-view transform.** `UiScale.Attach(scaled, sizeSource, refW, refH, kind,
  origin)` installs a `ScaleTransform` on a FOREGROUND content root, driven by
  `sizeSource`'s footprint over a fixed reference, clamped to **`[0.82, 1.0]`**
  (never grows past design size: the default window and larger render at the
  crisp 1.0 ClearType path; only smaller windows shrink). Each caller passes its
  OWN default content footprint as the reference, so a default-sized window is
  exactly **1.0 — zero regression** vs the pre-scaler build; the scaler only ADDS
  "shrink to fit" below that. Crispness rides the hero's recipe
  (`SetTextCrispForScale`: Ideal/Grayscale/Animated below 1.0,
  Display/ClearType/Fixed at 1.0).
  **RAISING THE 1.0 CEILING WAS TRIED AND REJECTED — don't re-propose it when
  somebody says the text is too small.** The diagnosis behind it is correct and worth
  keeping: every reference sits near the default window (1100x560 for the tabs), so on a
  maximised 2048-DIP window the natural factor is ~1.7 and it is flattened to 1.0 — the
  same 1100-wide layout drawn in twice the space, the surplus spent on whitespace. The
  remedy is what failed. It was shipped at `MaxScale = 1.25` and the verdict, on sight,
  was "se ve gigante". **Enlarging is not the same as making the text bigger:** a
  LayoutTransform scales the air too — paddings, gutters, the 58-px room row, the chat
  column's 300-px cap — so over a table holding one room and a lot of empty space it
  reads as a zoom rather than as more readable text. The ask was type size; the answer is
  the type tokens (`MpLabelSize` and friends), which is where it went.
  **The top of the range is a DEAD BAND — `SnapToOneAbove` (0.97) — and removing it
  re-opens a real bug.** Because the crispness recipe flips at `scale < 0.999`, the
  clamp alone put that decision two pixels away from a normal window resize: the
  Multiplayer tab is `min(W/1100, H/560)` against a window that is 1100 wide by default,
  so the WIDTH term sat at exactly 1.0 with ~2 px of slack while the height had ~50.
  Narrowing the window **three pixels** turned ClearType off for every glyph on the tab —
  reported as the text looking blurry — to buy a 0.2% shrink that fits no extra content,
  since these surfaces are star-column + scroll. Anything ≥ 0.97 now snaps flat to 1.0;
  below it the transform still does its job. Pinned by `UiScaleTests` (the
  `AHairNarrowerThanTheReferenceStaysAtOne` cases are the regression).
  **Measured and REJECTED, so don't re-propose it:** switching the formatting mode to
  `Ideal` + `Auto` hinting at fractional DPI (125/150%), on the theory that `Display`
  snaps glyph advances to a non-integer device grid. Captured both builds at the same
  1100x700 window on a 125% display and measured the text band: `Display` scored a mean
  edge gradient of **2.260** with **3.63%** partially-covered pixels against `Ideal`'s
  **2.176 / 3.74%** — i.e. Display is slightly SHARPER, not blurrier. The theory was
  plausible and wrong. **Two load-bearing rules:** (1) attach only to
  a foreground content root — NEVER a full-bleed background (it must keep filling
  the window) or an alert-overlay host; (2) `sizeSource` must be a container the
  transform does NOT resize (the element's parent / the window) — a
  `LayoutTransform` changes the scaled element's own ActualWidth, so
  `sizeSource == scaled` oscillates. `Kind.Render` (RenderTransform, no reflow) is
  the bottom-pinned **hero only**; everything else uses `Kind.Layout` (reflows,
  fills the slot, feeds the enclosing ScrollViewer). Wired: hero (`PlayView`, ref
  1500x760, Render); `MultiplayerTab` (sizeSource = the UserControl, ref 1100x560);
  `LobbyWindow` (ref 900x600). `RadminAssistantWindow` + `CreateLobbyDialog` are
  `NoResize` → not scaled.
  **THREE surfaces have come OFF this list — and a FOURTH was never put on it — and the reason
  generalises.** This
  transform is a ZOOM — it shrinks padding, gutters and row heights along with the type, and
  any scale under 1.0 costs the subtree its ClearType — and it existed only because there was
  no other way to keep a small window readable. `Services/TextScale.cs` is now that other way,
  so a surface that can simply REFLOW should reflow: the Workshop's body is `58*`/`42*` with a
  `MinWidth` on the detail column, its list is one column of full-width rows that trim and
  wrap, and it now keeps ClearType at every width (it also used to shrink on HEIGHT, so a
  1920x620 window drew the whole tab at 94% with width to spare).
  **`LauncherSettingsDialog` and `ModPropertiesDialog` followed, and their numbers say why
  the rule is not fussiness.** The WIDTH term binds in both and the margin was tiny: settings
  shrank below `800 x 0.97 = 776` — 44 px from its 820 default, against its own `MinWidth` of
  760 — and properties below 834 (66 px, `MinWidth` 780). So dragging either window a finger's
  width narrower dimmed every glyph in it, beside a multiplayer tab still on the crisp path.
  Both hand their width straight to a section panel that is one full-width column and
  reflows on its own, so the transform bought nothing at all.
  **`ProfileWindow` is the one that was never attached, and it is worth stating because it
  LOST a transform it used to inherit.** The profile page lived inside `MultiplayerTab`, so it
  was scaled by that tab's `UiScale.Attach(mpRoot, this, 1100, 560)`; moving it into a window
  of its own drops that silently, and it is deliberate. The page is the reflow case
  structurally — one full-width column in one `ScrollViewer` with no `MaxWidth`, a middle row
  that is a star card beside a fixed 295, three star stat cells, and a `WrapPanel` for the
  decks whose whole job is to stack the grid and its detail card when the width runs out. Its
  own reference would be its own default (1040), so the WIDTH term would bind with about 30 px
  of slack before `SnapToOneAbove`: drag the window a finger narrower and every glyph on the
  page leaves the ClearType path, to buy a 3 % shrink that fits no extra content. That is the
  settings dialog's 44 px and the properties dialog's 66 px a third time. **Don't attach it
  "for consistency with `LobbyWindow`"** — the lobby has a two-column body with a fixed 340 px
  side, which is the property that earns a transform.

  **`MultiplayerTab` keeps
  its transform because something on it cannot give ground**: the rooms toolbar needs ~1045 px
  and a 900-px window offers 880, which is the budget
  `DialogXamlTests.TheRoomsTopBarFitsAtTheNarrowestWindow` is written against. That is a
  property of that surface, not a house style — don't re-attach the Workshop "for
  consistency", and don't detach Multiplayer to "finish the job".
  **Removing it exposed a bug the pinned width had been hiding, and the SHAPE is worth
  recognising**: a `* | Auto` row whose star column holds items that cannot trim. The `Auto`
  side takes its width first and the star side is arranged at its own desired size and then
  clipped, with the `Auto` content painting over the same pixels — and `Measure` clamps
  `DesiredSize` to its constraint, so the overflow reports as a fit and no test that measures
  can see it. It has now appeared twice: the rooms toolbar, and the Workshop's filter chips
  (fixed by making that strip a `WrapPanel`, pinned by
  `TheWorkshopFiltersRowFitsAtTheNarrowestWindow`, whose load-bearing assertion is the panel
  TYPE rather than any number). `UiScale.Track(ContentHost, 1100, 604)` publishes
  `UiScale.Current` (the general content factor) for the two code-built popups
  (brand, mod-switch), which live in their own visual tree and read it via
  `ApplyPopupScale`; the gear `ContextMenu` + `ComboBox` dropdowns stay base-size
  (a transient menu over scaled content is an accepted minor mismatch).
- **Launcher-wide text legibility: the rules that came out of measuring it, and the two
  outright bugs the measurement found.** The palette itself was fine — `TextPrimary`
  14.55:1, `TextSecondary` 8.63:1, the nav tabs 6.59:1 — so nothing was repainted
  wholesale. The failures were concentrated, and the size of every string was left alone
  on the maintainer's call (no text was enlarged; nothing reflows).

  **(a) Disabled state is a COLOUR, never an `Opacity` layer — `TextDisabled` (#989898).**
  Eight styles each wrote their own `#666`/`#888`/`#aaa` AND stacked an `Opacity` of
  0.4-0.5 on the Border that contains the caption. `#666` alone is 2.26:1 on `BgNeutral`;
  with the layer it lands at **1.57:1**, i.e. you cannot read what the button you cannot
  press says — and the layer turned ClearType off for the caption as a bonus. WCAG exempts
  inactive controls, so this is not a compliance box; it is that the state was illegible.
  One brush now, 4.51 / 5.69 / 6.13:1 on the three surfaces it lands on, and it still reads
  as disabled because it is flat grey against near-white enabled text. This is the SAME
  rule the multiplayer notes already state for a BUSY control ("say it with the word, not
  with opacity"); it is now launcher-wide. The `ComboBox` was already right by accident —
  its `Opacity` falls on an empty sibling Border — and that is the shape to copy.

  **(b) `PrimaryButton` painted WHITE ON GOLD: 1.94:1, and 1.65:1 on hover.** The worst
  pairing in the launcher, on the button every dialog confirms with. The fix was already in
  the codebase: PLAY uses the same gold with `#261900` at **8.86:1**. Gold is a LIGHT fill
  and wants dark text. Also fixed: the bell popup's "·" separator was painted with
  `MpDivider`, a BORDER brush, used as a foreground — **1.16:1**, invisible.

  **(c) The halo-sibling pattern now covers PLAY and the toasts.** An `Effect` on an
  ancestor of text disables ClearType for every glyph underneath (the rule written next to
  the multiplayer room cards). `SidebarPrimaryButton` hung a permanent `DropShadowEffect`
  on the Border wrapping the **PLAY** caption — the largest button in the app, its text
  composited all the time — and `AppToast` did the same over every toast's title and body.
  Both now put the glow on a sibling underlay (`halo` / `shell`) and keep the content
  Border clean. When you retarget this, move the `IsPressed` and `IsEnabled=False` Effect
  setters to the halo too, or the triggers put the Effect straight back on the text.

  **(d) The hero's two `TextBlock.Effect`s became a scrim, and the first attempt at that
  scrim left a visible seam.** The 48px title and the 14px description each carried their
  own `DropShadowEffect`. That shadow was NOT decoration — the copy sits over whatever hero
  art a mod ships — so it was replaced, not dropped: a `Rectangle` behind the copy block,
  sized off it by binding and blown outward with a `ScaleTransform` (no layout maths, and a
  transform on a Rectangle costs nothing because there is no text under it). Measured on a
  real capture, contrast went **11.98 -> 13.35:1** and the right half of the image is
  untouched (mean luminance delta 0.0).
  **The lesson worth keeping: a `RadialGradientBrush` whose transparent stop lies OUTSIDE
  its own bounds ends on a hard cut.** The first version used Center 0.42 / RadiusX 0.72,
  so the fill was still ~30% opaque at the Rectangle's right edge and drew a soft vertical
  seam across the sky. Centre 0.5 + radius 0.5 puts the zero stop exactly on the edge
  midpoints; the scrim then has to be about twice the block for its core to still cover the
  text. Verified by scanning for the largest column-to-column luminance jump in a strip of
  sky: identical (5.88 at x=563) before and after, i.e. no discontinuity introduced.
  **The sharpness half of this only pays MAXIMIZED, and that is worth knowing before
  re-litigating it:** at the default 1100x700 the hero subtree is already under
  `SetTextCrispForScale`'s sub-1.0 branch, so ClearType is off there for an unrelated
  reason and removing the Effect changed the fringing not at all (17.8 -> 16.5). At scale
  1.0 the same paragraph measures **121.5**. So the Effect removal buys contrast at every
  size and sharpness only at 1.0.

  **(e) THE BUG WORTH REMEMBERING: `ClearValue` restores a STYLE setter, and there was no
  style setter — so "Ready for operations" rendered BLACK ON BLACK at 1.05:1.**
  `RefreshIdleProgressPanel` reset the dashboard progress strip with
  `DashboardProgressLabel.ClearValue(TextBlock.ForegroundProperty)`, with a comment saying
  it "falls back to the style setter". Their gold is a LOCAL value written on the element in
  `MainWindow.xaml`, and the app's implicit `TextBlock` style paints nothing — so
  `ClearValue` removed the only thing painting them and let `Foreground` fall back to WPF's
  default, **Black**, on the darkest corner of the hero. (That sentence used to read "this
  app has no implicit `TextBlock` style", which was true when it was written. There is one
  now — `Styles/Text.xaml`, which arms the reveal-on-hover behaviour — and it has NO setters
  at all, only a trigger on `TextTrimming`, so the diagnosis is unchanged. Anyone who gives
  that style a `Foreground` setter changes it, and should reread this.) The icon and label are now ASSIGNED
  `AccentBrush` instead; the ProgressBar keeps its `ClearValue` because its gradient really
  does come from `ShimmerProgressBar`. Contrast **1.05 -> 10.30:1**.
  **How it hid for so long, and how to catch the next one:** the strip renders, the string
  is right, UI Automation reports the element with its text and a normal bounding box, and
  nothing throws — the text is simply the same colour as what is behind it. It was found by
  measuring a screenshot, and confirmed by temporarily painting the label pure red and
  finding **zero red pixels anywhere in the window**, which is what proved the local value
  was gone rather than merely dark. Before using `ClearValue` to "reset" a brush, check
  whether the value you expect to reappear is a style setter or the XAML attribute you just
  erased.

  **(f) How this was measured, and where the metric is invalid.** Contrast is computed from
  real screen captures (sRGB linearisation, `(L1+0.05)/(L2+0.05)`), never eyeballed, and
  never with `PrintWindow` — it draws onto an opaque DC and cannot be used to judge
  antialiasing. ClearType leaves colour fringes on glyph edges and greyscale AA does not, so
  the mean `|R-B|` over edge pixels is a usable proxy for "is ClearType on here". **It is
  only valid for GREY text on a GREY background:** over the hero photo, or on the gold
  title, R and B differ by the colours themselves and the number means nothing (the gold
  title scores 103 with the Effect still attached). The capture harness gates on
  `WindowFromPoint` at the window centre returning OUR pid before it saves anything — an
  earlier run without that gate captured an unrelated window that happened to be on top.

  **(g) The transparent popups are UNCHANGED, and here is the number the decision needs.**
  `AllowsTransparency="True"` makes a window layered and WPF turns ClearType off for all of
  its content. That covers the bell popup, the brand and mod-switch popups, every `ComboBox`
  dropdown and the tooltips. Measured, same grey-on-dark text family, same capture: inside
  the bell popup the mean edge `|R-B|` is **20.8-32.7**; in the ordinary window it is
  **70.1-103.1** — about a 3x difference, so they really are losing it. It was NOT changed,
  because the transparency is what buys the rounded corners and the two-tone rim, and
  dropping it squares them off. That is a look decision, not a correctness one, so it is
  the maintainer's to make. All of that popup text passes AA as it stands (12.34 / 6.64 /
  5.70 / 5.70:1).

  **Left alone on purpose:** enlarging any text; the ~21 hardcoded sub-13px `FontSize`
  literals (mostly multiplayer, each with a token holding the identical value — tidiness,
  not legibility); the gear `ContextMenu`, which lives inside the `Collapsed`
  `LegacyPlayContent` and is unreachable; and `WarnBrush`, a brush key that does not exist
  and always falls through to a literal (`ModPropertiesDialog.xaml.cs:896`) — a real bug,
  but not a contrast one. **Also spotted and not fixed:** `DashboardProgressLabel` shows
  the ENGLISH "Ready for operations" while the rest of the strip is Spanish, so the idle
  label is populated before the language is applied and never refreshed.

- **Geometry tokens mirror the FontSize scale — bind a token, don't hardcode a
  size. They live in `Styles/Tokens.xaml`, merged FIRST in `App.xaml` (a
  load-bearing placement, see below).** The dictionary defines (all
  `StaticResource`): spacing `Thickness` tokens (`SpaceXs`..`SpaceXl`,
  `CardPadding`=14,12, `SectionPadding`=24,16); corner-radius `CornerRadius`
  tokens (`RadiusSm`=4 / `RadiusMd`=6 / `RadiusLg`=10, plus the two-tone popup-rim
  pairs `RadiusPopupInner/Outer`=6/7 and `RadiusPopupSubmenuInner/Outer`=4/5);
  icon-disc sizes (`DiscSizeSm/Md/Xxl`=24/36/72 with paired `DiscRadius*`); and
  button-padding `Thickness` tokens (`BtnPad{Compact,Default,Row,Roomy,Cta}`).
  Circular discs use the `IconDiscSm/Md/Xxl` Border styles (in `Buttons.xaml`) so
  radius can't drift from size/2. Same StaticResource rationale as the FontSize
  scale — the window scaler transforms the RENDER, not these VALUES, so static
  stays correct. **WHY a SEPARATE dictionary merged FIRST, not inline in App.xaml
  like the FontSize tokens (this bit the build once — a startup
  `XamlParseException` "cannot find resource 'RadiusMd'"):** a `{StaticResource}`
  used INSIDE a `ControlTemplate` body in a merged dictionary (the button / input
  corner radii in `Buttons.xaml` / `Inputs.xaml`) resolves only against
  dictionaries merged BEFORE it — it canNOT see `App.xaml`'s inline resources
  (those are added after the `MergedDictionaries` block, so a template-body lookup
  never finds them and throws at load). The FontSize tokens survive inline only
  because they're referenced exclusively from Setters (deferred) + direct element
  attributes, never from a merged-dict template body. Geometry tokens ARE used in
  template bodies, so they must be merged ahead of Buttons/Inputs (same reason
  Colors.xaml is merged early — its brushes resolve inside those templates too).
  If you add a token used in a template, put it in `Tokens.xaml`, not inline.
  Code-behind card builders (`ModsBrowser` rows, MP cards/badges) use numeric
  literals that MATCH these token values on purpose (a hot per-card path;
  `FindResource` per card would crash on a typo'd key). **Load-bearing exemptions
  stay literal:** the popup-rim radii are a paired set (outer = inner + 1, NOT
  folded into the Radius scale), the gold brand-popup rim keeps its own value, and
  the hero subtree / Segoe MDL2 glyph + monogram sizes / intentional fixed widths
  (chat 380, lobby left 340, hero icon 64, `RadminAssistant` 430x540) are NOT
  tokenised.
- **`Styles/Controls.xaml` is the shared settings-control set — the switch, the group card,
  the setting row, the status badge, the notice boxes, the fixed-width action button and the
  sidebar nav entry. Build a new settings surface out of THESE; a second copy of any of them
  is the bug this file exists to prevent.** It comes from
  `docs/design/design_handoff_ajustes_y_taller`, whose central instruction is "make the shared
  controls ONCE — if you end up with two switch styles, something went wrong". Before it, the
  only `Border` styles in the whole `Styles/` folder were the three `IconDisc*`: every card,
  row and badge in the launcher was hand-built in code-behind with literal `CornerRadius(6)` /
  `Padding(14,12)`, which is precisely why the settings, mod-properties and Workshop screens
  read as three different applications.
  **Merged LAST in `App.xaml`**, because its TextBlock styles are `BasedOn` the implicit one in
  `Text.xaml` and it reads the `Set*`/`Ui*` tokens; nothing merged earlier references it, so
  last is both safe and the most flexible. (The `{StaticResource}`-in-a-template-body trap the
  Tokens.xaml header documents still applies — anything it needs must be merged before it.)
  **Two platform deviations from the reference, both forced and both worth knowing:**
  (a) **no letter-spacing** — the handoff asks for .4-.6px tracking on group labels and badges,
  WPF's `TextBlock` has none at all, and faking it with thin spaces breaks `CharacterEllipsis`
  on localized text; the labels ship untracked. (b) **no inset box-shadow** — the handoff rings
  a card with `inset 0 0 0 1px` and separates its rows with `inset 0 -1px 0`, "never with
  margin". WPF has no inset shadow but it has the exact primitive: a `Border`'s own
  `BorderThickness` draws INSIDE its bounds, so a card is `BorderThickness=1` and a row is
  `"0,0,0,1"` — same pixels, same colours — and the last row uses `SetRowLast` to drop the line
  rather than a negative margin. Don't "fix" either with an `Effect` or a `DropShadow`.
  **Disabled state is a colour here too** (`SetToggle`, the solid buttons), never an `Opacity`
  layer — the launcher-wide rule. **The ONE exception is the secondary buttons** (`SetActionButton`
  and everything derived from it that is not solid): since `docs/design/design_botones_secundarios`
  (variant 52a — the maintainer's pick over the handoff's 52b) they carry a fill of their own,
  `UiButton*`, and a disabled one keeps that fill at `Opacity` 0.5 so it does not fall back to an
  empty rim. Maintainer's call, and it costs ClearType on the caption while disabled. ⚠ That
  setter lives in the BASE style, so **every solid style derived from it must reset `Opacity` to
  1 in its own disabled trigger** (`SetActionButtonPrimary` does, and `SetSolidButton`,
  `SetDiagButton` and the footer primaries inherit it; `SetInlinePillButton` does its own) —
  forget it and a disabled Verify or Save dims with nothing to explain why. Pinned by
  `SecondaryButtonFillTests.ADisabledSecondaryButtonDimsAndASolidOneDoesNot`, verified to fail
  without the reset. "Uninstall from my PC" uses `SetActionButtonDanger`; a red caption written
  as a LOCAL value on a neutral button beats the style's triggers and keeps the neutral fill.
  `SetActionCard` — the two large LOCAL FILES card-buttons, Install another copy and Add a folder
  you already have (52d) — wears the same fill, rim, pressed and 0.5 disabled, and its
  `SetIconTile` steps one shade lighter so the icon still stands out on it.
  **State lives in each Style's own triggers on `Background`/`BorderBrush`, which the templates
  `TemplateBind`** — never in a `TargetName` setter, so `SetActionButtonSm/Lg/Primary` and
  `SetFooter*Button` can derive from `SetActionButton` and still override it. That is the trap
  that left the gold and red hovers dead in ~15 dialogs; these styles are written not to repeat
  it. Pinned by `DialogXamlTests.EverySharedSettingsControlAppliesAndItsBrushesResolve`, where
  the assertions that matter are the ones a dead `{DynamicResource}` would fail silently: the
  toggle must LOOK different on and off, each badge variant must actually change the fill, and
  the same button style must measure the same with a long and a short caption.

- **The launcher palette is now ONE palette, and the `Mp*` brushes are no longer "the
  multiplayer set" — new shared brushes take the neutral `Ui*` prefix instead.** The third
  handoff moves the settings windows and the Workshop off the gold-on-grey scheme onto the blue
  one multiplayer already used, with **gold reduced to a single job: the identity of a mod** —
  its name in a title bar, its version pill, and the version figure in its General header — and
  nowhere else. The discovery that made this cheap: **the handoff's token table already IS the
  `Mp*` set, hex for hex** (`#0f1c2e`=`MpAppBg`, `#233648`=`MpTitleBar`, `#12213a`=`MpPanel`,
  `#101d31`=`MpPanelDim`, `#0d1828`=`MpField`, `#2f7fe0`=`MpAction`, plus the whole text, green,
  amber, red and purple ramps), so this was never a new colour system — only its reach changed.
  The `Mp*` NAMES are kept because renaming ~200 brushes for no visual change is a large risky
  diff; what is new is `Ui*` (`UiTextDim`/`Faint`/`Ghost`/`Icon`, `UiToggleTrackOff`/`ThumbOff`,
  `UiRimSeam` .08 and `UiRimOutline` .20 continuing the `MpRim*` ladder, `UiDangerBadgeBg` and
  `UiRimDanger`). **Don't add a misleadingly-named `Mp*` brush for a surface that isn't
  multiplayer**, and don't mass-rename the existing ones.

- **`Set*Size` is the THIRD type family, after `Mp*` and `Ws*`, and like them it duplicates
  values on purpose.** It dresses the two settings windows (17 · 12.5 · 12 · 11.5 · 11 · 10.5 ·
  9, all the handoff's own numbers). Pointing one family at another chains two surfaces together
  so the next person tuning one moves the other without knowing — the call `Ws*` already
  documents. Consume them as `{DynamicResource}`: a `{StaticResource}` font size is resolved at
  parse time and silently stops following the launcher-wide Text-size setting, which is what
  `TextScaleTests.NoFontSizeTokenIsStillAStaticResource` walks the XAML looking for. The
  geometry beside them (`SetDescMaxWidth`, `SetRailWidth`, the three
  `SetActionWidthSm/Md/Lg`, the toggle's 34/20/16) is `{StaticResource}` like every other
  geometry token.
  **⚠ A new font size needs TWO things, and the second one is what got missed: the
  `{DynamicResource}`, and its name in `TextScale.ScaledKeys`.** This whole family shipped
  with only the first. Every token was declared right, bound dynamically in all 42 places,
  and sat under a comment promising it followed the setting — and none of them ever moved,
  because `TextScale.Apply` walks that hand-written array and nothing else, skipping a name
  it does not find. The result was reported as "the settings text looks smaller than
  multiplayer", and it was exactly that: the two families are equal rung for rung, so on a
  32" desktop (Automatic → 110 %) multiplayer rendered at 110 % and both settings windows at
  100 %. **The `{StaticResource}` guard could not see it** — that test builds its regex FROM
  `ScaledKeys`, so a token absent from the list is outside the alternation and can never be
  an offender. Every check in that file ran list-first.
  `TextScaleTests.EveryFontSizeTokenTheXamlBindsIsScaled` now walks the other way: it
  collects every key the XAML binds to a `FontSize` **and** every
  `(double)FindResource("…")` in the code — a cast that in this repo only ever reads a font
  size, which is what catches a token used from code alone, as `WsMonoSize` is — and demands
  each one be in `ScaledKeys` or in the short, explicit `TextScale.UnscaledChromeKeys`
  (`TitleBarTitleSize`, `TitleBarGlyphSize`, `ChromeVersionSize`; all three live in a caption
  region whose height cannot grow). `TheWorkshopAndMultiplayerScalesAreSeparateButEqual` also
  asserts the `Set*` rungs equal their `Mp*` twins AND their membership, because equal values
  alone were never the guarantee they looked like.
  **THE WIDTH OF A LAUNCHER CONTAINER MAY NEVER DEPEND ON A DATUM FROM OUTSIDE IT — and the
  half of that trap this file kept missing is the `Auto` COLUMN.** The `StackPanel` half is
  written down in four places ("a horizontal `StackPanel` measures its children with INFINITE
  width so `CharacterEllipsis` never fires"). **A `Grid` column of `Width="Auto"` measures at
  infinity too**, which is how three separate surfaces swapped a StackPanel for a Grid
  *precisely to escape the trap* and landed back in it — `ModsBrowser.BuildRow`'s comment still
  said the Grid cured it while both of its columns held catalogue text. The corollary is the
  part that reads as a defence and is not: **`TextTrimming` does not bound a measure.** It acts
  at arrange time on a width something else already decided, so in an `Auto` column it never
  fires at all — the mod window's rail footer carried `CharacterEllipsis` throughout the entire
  life of this bug. Only a `MaxWidth`, an explicit `Width`, or a star/bounded parent bounds
  anything.
  **And that `MaxWidth` goes on the TEXT, never on the `ColumnDefinition` — they look
  interchangeable and are not.** A column's `MaxWidth` is applied to a child that has already
  been measured at its full width, so it CLIPS: the name comes out sliced mid-letter with no
  ellipsis, which reads as a rendering fault rather than as a long name. Only a constraint the
  TextBlock itself sees during measure lets `TextTrimming` do anything. Measured on the room
  roster, where the column version shipped and had to be moved one line up.
  **What the rule allows, because it is the whole reason the rails are `MinWidth`:** growing
  with the launcher's OWN strings — nav labels, section titles, button captions, translated by
  us and bounded at design time. What it forbids is growing with a mod name, an author, a URL,
  an install path, or a display name somebody else typed on the server; those are **shortened
  and trimmed inside the room they are given, never the thing that decides it**.
  **The instance that produced the rule:** `ModPropertiesDialog`'s rail is an `Auto` column and
  its footer shows the mod's `officialWebsite`, so the rail measured 200 / 296 / 336 px for
  three real mods and the `*` content column was left with 699 / 603 / 563 — **136 px of the
  page decided by a string nobody here wrote**, which is why one mod's paragraphs wrapped
  differently and its version dropdown clipped. Fixed with `SetModRailTextWidth` (a ceiling on
  the footer, derived: 206 rail − 1 border − 24 margins) plus `SafeUrl.CompactForDisplay`, which
  shortens by WHOLE PATH SEGMENTS and falls back to the bare host rather than stacking a second
  ellipsis — measured, `moddb.com/…/knights-and-barbarians` wants 190 px of the 181 there are.
  The geometry is the ceiling's job; the shortener is only readability.
  **Pinned by `ModWindowFitsTests.TheRailIsTheSameWidthForEveryMod`, and note how it has to
  measure:** at `double.PositiveInfinity`, with a FRESH dialog per case. `Measure` clamps
  `DesiredSize` to the constraint it is given, so a finite width reports the overflow as a fit;
  and mutating one dialog and measuring again returns the first answer, because WPF
  short-circuits an unchanged constraint. The first draft of that test did both and passed over
  the bug it was written for.
  **The same shape, fixed in the same pass:** the Workshop detail title (an `Auto` column that
  pushed the INSTALLED/UPDATE badge clean off the panel), the Workshop row's name+author pair,
  the account login in the nav bar, and `TitleBar.TitleMaxWidth` — an opt-in DP, because
  `PART_Title` sits in an `Auto` column of a template roughly fifteen windows share and only
  the mod window feeds it a mod's name. The audit that found them, and the cases it cleared,
  is `docs/design/design_simetria/`.

  **A knock-on the scaling exposed: the rails are `MinWidth`, not `Width`.** 216 / 206 fit
  their longest label exactly at 100 %, so the first size above it trimmed "Mods y
  actualizaciones" to "Mods y actualizacio…". The reference number is the size at the
  reference text size; above it the rail grows by what the label needs. Not `Width="Auto"`
  alone — that would let the rail SHRINK below the reference on a short-labelled language.
  **A settings section is ONE column at the FULL width of the window, and the road there is
  the whole point of this entry: FOUR shapes were shipped and the first three were each
  rejected on sight.** The design handoff's own rule is "MaxWidth + Left", and maximised on a
  2560 panel that put the page against the left edge with half the monitor blank. Centring
  the capped column was the second try: *"nada más lo pusiste en el medio"* — it fills
  nothing, it moves the empty half into two quarters. The third was splitting into COLUMNS
  (`Controls/CardColumns.cs`, a `Panel` that laid the page out in as many columns as the
  width honestly allowed): on a wide window that drew two UNEQUAL columns — 4 rows against 7
  in the maintainer's screenshot — with half a panel blank underneath. All three are gone,
  along with `CappedCenter` and `CardColumns` themselves.

  **Full width was the tempting answer all along and this file argued against it TWICE, on a
  reason that turned out to be false.** The argument was that a row is `* | Auto`, so a
  2300-px row puts the toggle two thousand pixels from its label and `SetRowDesc` wraps with
  no cap, "which turns every description into a 250-character line". The first half is real
  and is simply accepted — it is the Windows 11 Settings pattern, and each row is a bounded
  card, which is what associates a control with its text. The second half was **never checked
  against the actual strings**: the longest description in the launcher is 85 characters,
  about 460 px at `SetDescSize` 11.5, which does not wrap even at the old width. A measured
  objection would have settled this three shapes earlier.

  **The layout is now an ABSENCE, which is what makes it fragile.** Nothing on the chain from
  either window's `ScrollViewer` down to a section panel sets a `MaxWidth` or an alignment —
  that is the entire mechanism. Putting one back throws nothing, builds clean, and reads in a
  diff as an ordinary style choice; the only symptom is that the settings go quietly narrow
  again on a wide monitor. So `DialogXamlTests.TheSettingsSectionsFillTheWindowAndNothingCapsThem`
  walks that chain for all 13 section panels in both windows and asserts each step still hands
  the width down. (When you write that kind of assertion: an unset `MaxWidth` is positive
  **infinity**, not `NaN` — `Width` is the one that defaults to `NaN`, and mixing them up
  fires the assertion on a perfectly good page. It did.)

  **The one width limit left is on the TEXT, and it is deliberately generous.** `SetRowTitle`
  and `SetGroupLabel` TRIM, so they are safe at any width; `SetRowDesc` WRAPS, so it carries
  `SetDescMaxWidth` (**840**) of its own. That number is chosen, not round: under the old
  900-px column a description had about 824 px to work with, so 840 **cannot change a line
  break that exists today** and only ever acts above the width that used to be the maximum.
  A typographically ideal measure (~500 px, near 90 characters) would re-wrap real strings
  now; that is a separate decision nobody has asked for. Pinned by
  `TheRowDescriptionKeepsItsOwnWidthLimit`, because removing the setter would look like
  tidying away a redundant cap.

  **`AdvancedExtrasPanel` outlived its reason and is kept for a different one.** It exists in
  the XAML because PRIVACY and DEVELOPER held one block each and, as two separate panels, each
  took a column and left the other blank. They simply stack now — but the wrapper stays,
  because `ShowSection` then toggles ADVANCED's second half once instead of twice, and because
  the section SEARCH is pointed at the WRAPPER rather than the two panels inside it
  (`AllSectionPanelsWithId`): `FilterRows` treats each direct child as one group and `RowsIn`
  descends, so yielding them separately would make `FilterRows` read each PANEL as a single
  group and hide or keep it entire.

  Still unmigrated, and unrelated to width: IDIOMA in the mod window is the last panel never
  moved onto the `Set*` card system — no cards, no group labels — and ESTADÍSTICAS still
  carries hand-written `FontSize` in `BuildLanguageCard` / `BuildVersionedLanguageCard`. What
  they want is the shared styles, not a layout change.

- **BOTH settings windows have a search, and the rule behind it lives in ONE place —
  `Controls/SectionSearch.cs`.** It was private inside `LauncherSettingsDialog` until the mod
  window (six sections, no way to find anything in them) needed one too. It is `internal static`
  and takes a `Panel` plus a query, which is what finally makes it testable — it shipped with no
  tests at all.

  **A ROW is identified by the reference of its Style** — one of the four app-level `SetRow` /
  `SetRowLast` / `SetActionRow` / `SetActionRowLast` resources and nothing else. Each DIRECT
  CHILD of a section panel is one GROUP: a child holding rows keeps the ones that match and
  collapses when none do (a card that lost every row takes its label with it, or the search
  leaves a heading over nothing); a child holding NO rows is matched on its own flattened text,
  which is what keeps a group label or a notice findable. Text comes from the **logical** tree
  and from `TextBlock`s only, so a Button whose Content is a TextBlock is read while a ComboBox's
  items are not.

  **Consequence in the mod window, and it is a decision: IDIOMA, ADDONS and ESTADÍSTICAS
  contribute no rows.** Their contents are built at runtime with hand-written styles, so the
  search finds those sections through their static labels and hints but never filters a language
  pack, an addon, an AI game or a deck. Those cards are content, not settings. Widening it means
  either restyling the builders or giving `RowsIn` an opt-in marker — the second is the smaller
  change if it is ever wanted.

  **⚠ `Restore` puts an element back to what it WAS, never to Visible, and that distinction is
  the whole reason this is not a copy.** The launcher's original set every direct child to
  Visible on a cleared query and got away with it because `ShowSection` ran immediately after
  and re-decided the handful that are collapsed on purpose. `ModPropertiesDialog.SetActiveTab`
  re-decides nothing — so the same code there reveals six elements hidden deliberately
  (`VersionSection`, `GameSettingsSection` and the four `*EmptyHint`s): the "no backups yet"
  line beside an actual list of backups. It throws nothing and builds clean; text just appears
  that should not. The visibility is snapshotted into an attached property on the first
  keystroke. Pinned by
  `DialogXamlTests.SearchingTheModWindowAndClearingLeavesTheHiddenThingsHidden`.

  **Two fixes went in with the extraction, both to behaviour the launcher had shipped.**
  (1) A query matching nothing anywhere used to empty the page in silence, so a search that
  found nothing looked exactly like one that had broken; there is a "no matches" line now, owned
  by the CALLER (the class touches no UI it was not handed). (2) Matching ignored case but NOT
  diacritics — in a Spanish-first UI, typing `actualizacion` found nothing. It is
  `CompareInfo.IndexOf(… IgnoreCase | IgnoreNonSpace)` now. **`Ñ` is deliberately still NOT
  reachable by typing `n`**: Spanish collation treats it as its own letter rather than an n
  carrying a mark, and a general strip-every-diacritic pass would also make *cañón* and *canon*
  the same word. Measured, and pinned by `SectionSearchTests.NIsNotAWayToTypeEnye`.

  **Not done, and worth knowing before anyone "adds" it:** per-section match counts. The pills
  are already in both XAMLs (`TabModsCount`, `TabAddonsCount`) and **nothing has ever touched
  them** — dead markup, not a feature to re-enable. Also absent: Escape-to-clear, a clear button,
  and any debouncing (it filters every panel's logical tree on each keystroke, which is fine at
  this size).

  **`SectionSearch.Keywords` — how an element whose caption is a PLAIN STRING becomes findable
  (`docs/design/design_share_diagnostics`, 50a-50c).** Players could not find *Share diagnostics*, and
  the search could not either, for two independent reasons: its caption is a string `Content`,
  which `TextOf` never reads, and `Matches` looks for the whole query — `diagnostico` is not
  inside "diagnostics". Keywords are an attached string property that `TextOf` appends for the
  element AND every logical descendant, so `Matches` is unchanged and the launcher's settings
  window (which sets none) behaves exactly as before. **Load them through
  `SectionSearch.KeywordsFor(captionKey, keywordKey)`**, which joins the English AND Spanish
  values of every key: the player types in their own language, not the UI's, and passing the
  CAPTION key is what makes the element's own name findable — reading string `Content` in
  `TextOf` instead would have changed what the settings window matches. A card with no rows
  (the trouble card sits in `LocalTopRow` beside the active copy) is still matched whole through
  the keywords of a button inside it. Pinned by `SectionSearchKeywordsTests`, with every query
  run against both UI languages.
  **The mod window adds a RESULTS LIST on top of the filter** (`ModPropertiesDialog.SearchResults.cs`):
  a popup under `ModSearchShell` with up to five entries from a short declared table
  (`SearchTargets` — element, section, title, glyph, group, ring target), the keyword that
  matched (`SectionSearch.MatchingKeyword`), ↑↓/↵/Esc in the box's `PreviewKeyDown`, and a
  "found it" ring drawn by an `Adorner` for ~3 s (no transition with the system's animations
  off). Two things are load-bearing: the popup is **not** tracked by `ChromePopups` — `App`
  closes tracked popups whenever a secondary window is activated, which is this dialog — and it
  opens **only while the dialog is visible and the box has focus**, so a test that builds the
  window never throws a popup window onto the desktop. The count beside the heading
  (`ModSearchCount`) follows the same hits. Pinned by `ShareDiagnosticsVisibilityTests`.
  **The diagnostics card itself is two steps** (Verify, then a TEAL block whose solid
  `SetDiagButton` is the one deliberate second solid button in a card) **plus a fixed
  `RailDiagBox` in the rail** that runs the same `_shareDiagnostics` from every section. Teal
  (`UiDiag*`) is reserved for diagnostics alone. The rail box carries `MaxWidth =
  SetModRailTextWidth` for the reason the footer does — the rail is an `Auto` column measured at
  infinity — and `ShareDiagnosticsVisibilityTests.TheRailBoxNeverWidensTheRail` measures it there.

- **Launcher settings is FIVE sections, not seven, and a section can show more than one panel —
  `LauncherSettingsDialog.ShowSection`.** General · Interface · **Games** (new) · **Mods and
  updates** (the old Updates + Catalog & Sources) · **Advanced** (the old Maintenance + Privacy
  + Developer). Maintenance, Privacy and Developer were three rail entries that between them
  filled half a screen; Updates and Catalog explained each other, since the update channel sat
  apart from the catalog the mods come from. **The merge deliberately did NOT move any control
  between panels** — the panels kept their names and their contents, and only the grouping
  moved — which is why not one line of `LoadFromConfig` or `SaveButton_Click` had to change.
  The one thing that DID move is the pair of game-recording settings, from the middle of the
  General column into GAMES: they decide whether a match can be rated at all and were the least
  findable things on the page.
  Two things are load-bearing: the UPPERCASE `DlgLauncherSettingsSection*` keys that used to be
  rail labels now serve as the GROUP labels inside the merged sections (only General and
  Interface went to sentence case, because they are still names), and **the DEVELOPER block is
  the one panel whose visibility the section alone does not decide** — it also needs the
  developer-mode switch, and both halves of that rule live in `ShowSection` so they cannot
  drift. The switch itself stays in GENERAL: inside the section it governs it could never be
  turned back on. Pinned by
  `DialogXamlTests.TheSettingsWindowLoadsAndItsFiveSectionsMapToTheRightPanels`.
  **Because a section can show several panels, they are stacked in a `StackPanel`, NOT laid
  out in a `Grid`** — and that is a shipped bug, not a style note. Sibling panels in one Grid
  cell occupy the same space; it looks correct for as long as exactly one is ever visible,
  which was true of the old seven-section layout, and the day MODS showed two and ADVANCED
  three it drew text on top of text. **No test caught it and none could**: the test asserts
  that the right panels are `Visible`, which is exactly what was happening. This is the class
  of defect that is only visible by opening the window and looking at it — which is now the
  documented way to verify a change to these three screens.

- **Settings APPLY INSTANTLY, except the two that can be refused — and the footer says
  exactly that.** `RefreshFooter` does both halves of `SPEC-1` rule 8: it calls
  `ApplyInstantSettings` the moment any setting outside `DeferredSettingKeys` differs from
  the snapshot (write into `_config`, live side effects, `Save()`, `ChangesSaved = true`,
  and the snapshot moves with it so nothing is counted twice), and it counts only the
  deferred ones. `DeferredSettingKeys` is `startWithWindows` + the two catalog keys, because
  those are the two that can be REJECTED — a repo that fails `RepoRegex`, a Run key that
  policy or an AV blocks — and a setting that can fail cannot honestly claim to apply the
  instant you touch it. So the footer reads "Changes apply instantly." with a lone Close
  until one of those two is dirty, and switches to the amber dot + "N unsaved changes" +
  Discard/Save while it is. Save is HIDDEN rather than disabled: a disabled button invites a
  click that will not come.
  Three things are load-bearing inside `ApplyInstantSettings`: `_applyingInstant` guards
  re-entry (`Strings.SetLanguage` re-runs `ApplyLanguage`, which rebuilds the text-size combo,
  which raises `SelectionChanged`, which lands back here); the dialog re-pulls its OWN strings
  after a language change, because applying a language everywhere except the window you chose
  it in is worse than not applying it; and `DeepLinkService.EnsureRegistered` is called only
  when `EnableJoinLinks` actually changed, since this method now runs on every keystroke and
  a registry write per keystroke is pure churn.
  ⚠ **A test that constructs this dialog and flips a control now WRITES A CONFIG FILE.**
  That is why `AppPaths.DataDir` honours `AOE3ML_DATA_DIR` and the test assembly sets it from
  a `ModuleInitializer` (`WarsOfLibertyLauncher.Tests/TestDataDirectory.cs`). Without it the
  suite saves a fresh `LauncherConfig` over the developer's real
  `%LocalAppData%\AoE3ModLauncher\launcher-config.json`, destroying their installed mods and
  their multiplayer sign-in. It has happened once. Pinned by
  `DialogXamlTests.TheTestRunNeverWritesToTheRealLauncherDataDirectory`.
  **The count compares against a snapshot taken when the dialog opened** (`SettingsFingerprint`
  / `_openedWith`), so a switch flipped twice reports as nothing — it IS nothing. The change
  handlers are attached to the content root as CLASS handlers on `ToggleButton.Checked` /
  `Unchecked` / `Selector.SelectionChanged` / `TextBoxBase.TextChanged` with
  `handledEventsToo: true` (a ComboBox marks its SelectionChanged handled on the way up), so
  four subscriptions cover every input on all five sections including ones added later — wiring
  them per control is how a new setting silently stops counting. The two list-backed settings
  (tab order, extra translation repos) live in fields rather than controls, so their `Render*`
  methods call `RefreshFooter` themselves. Pinned by
  `DialogXamlTests.TheSettingsFooterAppliesInstantlyAndOnlyCountsWhatCanStillBeRefused`.

- **The stored-but-unread settings are gone (2026-11-18): the useful ones are real, the rest
  were removed.** `AutoUpdateMods` (off by default) updates installed mods by itself through
  `MainWindow.AutoUpdateMods.cs` and the pure `Services/ModAutoUpdatePolicy` — never a window:
  anything that would need an answer (administrator rights, a private key, disk) is refused, it
  never starts beside a game (by process, launched by us or not), in a room, a match or a search,
  or while another operation runs, and gives up on a version after two attempts. The mod on screen
  first; then, one per tick, the mods the notification sweep found behind
  (`NoteBehindForAutoUpdate`), each through its OWN `UpdateService` passed as the target of the
  same `ApplyAsync` / `RepairInstallAsync` (`target:`; inside, every read goes through that
  service, `_operatingService` feeds the shared progress, pause and bell code, and only the mod on
  screen re-checks the screen afterwards). **While it runs `Services/Unattended` answers for the
  player**: a question owned by the main window is "no" and a notice is a toast — the antivirus
  window included, as a toast whose button opens it later (`AvBlockedToast*`). Triggers: an Update
  CTA appearing (5 s), the sweep (30 s), 90 s after a game. Not automated: installs, repairs,
  version picks, an install of unknown version, a pinned version. Pinned by `UnattendedTests` and
  `OtherModAutoUpdateTests`. `DownloadLimitKbps` is real
  (`Services/DownloadThrottle`: one token bucket shared by every download, read per chunk; the
  startup self-update is exempt through `LauncherUpdateService.DownloadUpdateAsync(throttled:
  false)`). `DeltaDownloadsOnly` governs granular repair and patching (see the repair bullet).
  `ShowMyElo` mirrors the server's `rating_private` (see multiplayer.md). **The Beta channel and
  "Verify the signature" rows were removed**: there is no beta channel, and GitHub's per-asset
  digest is ALWAYS verified now (`Services/GitHubDigest`, the one parser; mod payloads, split parts
  and fresh-install baselines carry it into the per-part SHA check) — integrity, not authenticity;
  the catalog pins remain the authenticity layer. The two config fields stay, marked "no longer
  shown". Pinned by `RemovedSettingsRowsTests`, `DownloadThrottleTests`,
  `ModAutoUpdatePolicyTests`, `GitHubDigestTests`.
- **`--update-now[=fresh|copy]` and `--repair-now=<id>:update[:fresh|:copy]` carry the install
  context through the elevated relaunch** (`Services/UpdateNowArg`, `RepairResume.ContextOf`), so
  the bell after an install that needed administrator rights says "installed". `App.OnStartup`
  uses `UpdateNowArg.IsPresent`, never an exact match, or the startup self-update would restart
  out from under the job. Pinned by `UpdateNowArgTests`.

- **Maximize-respects-taskbar is set globally — don't roll your own per-Window.**
  The same `App.OnStartup` class handler that wires HiDPI crispness also
  installs a `WM_GETMINMAXINFO` WndProc hook on every Window whose
  `WindowStyle="None"`. Currently that's eight Windows: `MainWindow`,
  `LauncherSettingsDialog`, `ModPropertiesDialog`, `RadminAssistantWindow`,
  `LobbyWindow`, `ProfileWindow` (all `ResizeMode="CanResize"`, so they actually
  use the fix when the user maximises), plus `CreateLobbyDialog` and
  `TranslationApplyDialog` (both `ResizeMode="NoResize"`, so the hook
  attaches but never fires — listed for completeness so future contributors
  know the inventory). Without the hook, maximising
  the resizable ones would expand them over the **entire monitor rect
  including the Windows taskbar** — a classic side-effect of opting out
  of OS chrome via `WindowStyle="None"` + `WindowChrome`. The hook
  responds with the current monitor's *work area* (monitor minus taskbar),
  so maximise stops at the taskbar's edge and the system tray / clock stay
  visible. Works correctly on multi-monitor setups and side-mounted
  taskbars because `MonitorFromWindow` + `GetMonitorInfo` resolve per-HWND.
  The hook is no-op for Windows with native chrome (`WindowStyle=SingleBorderWindow`
  / `ThreeDBorderWindow`) — Windows already maximises those correctly on
  its own. Don't replicate the interop boilerplate in individual Windows.
- **Rounded window corners are set globally — don't roll your own per-Window.**
  The same `App.OnStartup` class handler also calls
  `DwmSetWindowAttribute(DWMWA_WINDOW_CORNER_PREFERENCE, DWMWCP_ROUND)` on
  every Window whose `WindowStyle="None"` — the same eight-window inventory
  as the maximize fix above. Chromeless WPF Windows paint hard 90-degree
  corners that look dated next to every native Windows 11 window (which the
  OS rounds automatically), so this call asks DWM to clip the window surface
  — and its drop shadow — to a rounded rectangle at the compositor. No
  `AllowsTransparency="True"` (which would kill hardware-accelerated
  rendering and Aero Peek), no XAML changes, no extra paint cost; the OS
  desktop shows through the corner cut-outs exactly like any native Win11
  window. **Graceful degradation:** the attribute id (33) is unknown on
  Windows 10 and earlier, so `DwmSetWindowAttribute` returns an error
  HRESULT and the call is a silent no-op (we ignore the return) — corners
  just stay square on legacy OSes. The `WindowChrome.CornerRadius` on
  `MainWindow` stays `0` on purpose: the DWM rounding clips at the OS layer
  *outside* the WPF render surface, so the chrome's own hit-test rectangle
  should remain square — setting both creates a ~1-2 px hit-test mismatch
  at the corners. Don't add per-XAML `CornerRadius` to the outer Border of
  any Window to fake this — DWM owns the outer shape now.
- **The custom title bar is ONE global component — `Controls/TitleBar`. Don't
  hand-roll a title bar per window.** Every launcher Window (all 16: MainWindow,
  LobbyWindow, the settings/properties sheets, the install/update/translations/
  maintenance/room dialogs — formerly some had a per-window dark bar and seven
  used the white OS chrome) now drops a single `<controls:TitleBar .../>` into
  `Grid.Row="0"` instead of building its own header. It is a **templated
  `ContentControl`** (NOT a UserControl — a UserControl owns a namescope, so
  naming elements inside consumer-supplied content throws MC3093; a ContentControl
  hosts named content like a `Button` does). The template lives in
  `Styles/Chrome.xaml` (implicit `Style TargetType="controls:TitleBar"`), the
  caption-button styles (`TitleBarButton` / `TitleBarCloseButton`) are there too,
  and ALL geometry — bar height, button size, glyph + title sizes, gutters — comes
  from the `TitleBar*` tokens in `Styles/Tokens.xaml`. **Secondary windows use a slim
  28px bar; the main launcher header is the deliberate EXCEPTION at 36px.**
  `TitleBarHeight=28` is the single height knob for every secondary window (change it
  once and they all follow); `TitleBarHeightMain=36` pins MainWindow's brand-bar
  header so the compact secondaries never shrink it. **Bar height and title size are
  SEPARATE tokens, but the rule INVERTED** — the bar is the fixed dimension now and the
  title fits IT: `TitleBarTitleSize=16` sits centred in the 28px bar (gold
  DisplayFont). The old "title size wins, the bar grows to hold a 24px title" rule is
  GONE (as is the earlier 18px-unify experiment). Button geometry is compact too
  (`TitleBarButtonWidth=40`, `TitleBarGlyphSize=8`); all four compact values are
  DPI-clean at 125/150% (whole pixels, no sub-pixel blur). The control exposes the
  geometry as DependencyProperties (`Height`, `ButtonWidth`, `GlyphSize`, `TitleSize`)
  whose defaults are the compact tokens, and the template TemplateBinds the buttons +
  title to them; **MainWindow opts out by setting
  `Height="{StaticResource TitleBarHeightMain}"` +
  `ButtonWidth="{StaticResource TitleBarButtonWidthMain}"` (46) + `GlyphSize="10"`
  locally** (local values beat the implicit-style setters). In the compact layout
  `ApplyCompactHeader` swaps the first two to resource references on
  `TitleBarHeightMainCompact` (34) and `TitleBarButtonWidthMainCompact` (44). The 44 is
  DPI-clean; the 34 is NOT at 125 % (42.5 px) — the handoff's value, kept knowingly, the
  same property the wide nav's 54 already has. Per-window config is
  **only** via DependencyProperties — `Title`,
  `TitleIcon` (ImageSource), `Content` (extra bar content: MainWindow's brand
  dropdown button, ModProperties' version badge, PublishMod/Radmin subtitle),
  `ShowMinimize` / `ShowMaximize` / `ShowClose`, the geometry DPs above — plus the
  window's own `ResizeMode`/`SizeToContent`. **No window-name conditions anywhere**
  (MainWindow's height opt-out is a plain local property value, not a name check). Button
  policy (property-driven, no name checks): **resizable non-modal** windows
  (`MainWindow`, `LobbyWindow`, `LauncherSettingsDialog`, `ModPropertiesDialog`)
  show **min+max+close** — and those must be `ShowInTaskbar="True"` so minimize
  goes to a real taskbar button instead of the unstylable desktop stub (the same
  reason `LobbyWindow` is True; `LauncherSettingsDialog` was flipped False→True
  for this); **resizable modal wizards** (`PublishModDialog`,
  `TranslationPackagerDialog`) show **max+close, NO minimize** (a modal must not
  minimize away from its blocked owner); **NoResize / SizeToContent dialogs**
  (`CreateLobbyDialog`, install/update/translations-apply/uninstall/user-data/
  password/login, `RadminAssistantWindow`) are **close-only**. Maximize auto-hides
  when the window can't actually maximize (NoResize/CanMinimize or
  SizeToContent≠Manual), so a misconfig can't show a dead button. **WindowChrome is applied CENTRALLY**
  in `App.OnAnyWindowLoaded` (`ApplyWindowChrome`) to every `WindowStyle=None`
  window — CaptionHeight = the window's own bar-height token (the slim
  `TitleBarHeight` for secondaries, `App.MainTitleBarHeightKey(mw.IsCompactChrome)` for
  MainWindow, branched by qualified type) so the whole bar is the native drag region,
  ResizeBorderThickness = 6 if resizable else 0 (the same `ApplyWindowChrome` may run EARLIER
  through `App.PrepareBeforeShow` — `LobbyWindow` does; **MainWindow must not**, its tray parking
  depends on when its chrome attaches) — so **no
  window declares `<WindowChrome>` in XAML anymore**, and drag / double-click-
  maximize / restore-on-drag / min-size / DPI / multi-monitor all come free and
  native (no DragMove/OnStateChanged code per window). The buttons wire to
  `SystemCommands.Minimize/Maximize/Restore/CloseWindow`; close = `Window.Close()`
  so each window's `Closing`/`Closed` cleanup (LobbyWindow leave-room, settings
  refresh, modal DialogResult=cancel) runs unchanged. Caption-button tooltips are
  localized (`TitleBar*` keys in `Strings.cs`). A new window needs zero chrome
  code: set `WindowStyle="None"`, add `<controls:TitleBar .../>` in Row 0, done.
  **MainWindow header alignment + crispness:** the brand button is the TitleBar's
  `Content` and carries NO own left `Padding` (and no stray `Grid.Column`), so it
  sits flush at the TitleBar content gutter (`TitleBarContentPadding.Left` = 12);
  the nav strip's `NavTabButton` uses **left** padding 12 to match (right padding
  22 for spacing), so the brand and the LIBRARY/WORKSHOP/MULTIPLAYER tabs share
  one consistent left gutter snug to the corner — don't reintroduce a per-button
  left margin to "fix" alignment, keep the shared 12 gutter. The main tabs are sized via the dedicated
  `NavTabTextSize` token (14 = `FontSizeBody`, Steam-like; icons 16) in a 38px nav
  strip row (the main header's title bar stays 36 via `TitleBarHeightMain`; only the
  secondary windows' bars are the slim 28). **Crispness:** the TitleBar template root sets
  `SnapsToDevicePixels="True"` + `UseLayoutRounding="True"` (both INHERITED) so the
  brand's bitmap icon + wordmark pin to whole device pixels — without it the icon
  landed on a sub-pixel X at 125/150% DPI (18 DIP × 1.25 = 22.5 px) and looked
  blurry. The blur is NOT from any transform (the header is never scaled —
  `UiScale.Attach` is hero-only, `Track` doesn't transform); don't "fix" it with
  scaling or by shrinking text.
  **Don't re-add a per-window `WindowChrome`, a per-window close/min/max style, or
  an `OnStateChanged` glyph swap — the component owns all of it.** (The two
  formerly-floating dialogs `CreateLobbyDialog` / `TranslationApplyDialog` were
  de-transparency'd — `AllowsTransparency` removed, opaque `BgBase`, DWM rounds the
  corners — so they're ordinary chrome windows like the rest.)
- **Settings / Properties / Lobby dialogs share a non-modal + resizable
  + single-instance pattern.** `ModPropertiesDialog`, `LauncherSettingsDialog`
  and `LobbyWindow` are all `WindowStyle="None"` + `ResizeMode="CanResize"`.
  **(Chrome update: the title bar itself is now the shared `Controls/TitleBar`
  component — WindowChrome is applied centrally and the old per-window
  `DialogCloseButton`/`TitleBarChromeButton` styles + `OnStateChanged` glyph swap
  are GONE; see the global TitleBar bullet above. The rest of this bullet — the
  non-modal / single-instance / DialogResult lifecycle — still holds.)**
  Title-bar buttons diverge via the TitleBar's `ShowMinimize`/`ShowMaximize`/
  `ShowClose` DPs: `LauncherSettingsDialog` and
  `ModPropertiesDialog` show only the close ✕ (they're settings sheets —
  minimise/maximise would be unusual there), while `LobbyWindow` shows the full
  **minimise / maximise / close** trio — it's a `ShowInTaskbar="True"`, ownerless,
  independent window (see its dedicated bullet above), so minimise goes to its
  own Windows taskbar button like any normal app window.
  The maximise glyph swap + the WM_GETMINMAXINFO maximise-respects-taskbar bound
  are handled by the TitleBar component + the App.OnStartup hook respectively.
  `LobbyWindow` keeps the rich room info in its own
  sub-header strip below the chrome: a `RoomTitleText` + `RoomMetaText`
  status/P2P meta line, then `PLAYERS` and `ROOM ID` stat blocks where the
  `ROOM ID` carries a `CopyRoomIdButton` (📋, flashes ✓ for ~1.4 s on copy —
  that handler is the lone bit of lobby UI logic that lives in
  `LobbyWindow.xaml.cs` directly rather than forwarding to a `MultiplayerTab`
  callback, since it's pure clipboard with no session coupling). The old
  `HOST` stat was dropped (the roster already badges the host), and the room
  info card was renamed `ROOM & NETWORK INFO` → `ROOM INFO` and trimmed from
  four cells to `RoomInfoCard` = Mod + Password only (Connection duplicated the
  header's P2P status, Max players duplicated the PLAYERS stat); the card
  collapses when neither field has data. The two settings dialogs use the shared
  `controls:TitleBar` like everything else. They add an **auto-width** left rail of
  `SidebarNavButton` buttons (from `Styles/Buttons.xaml`): the rail
  `ColumnDefinition` is `Width="Auto"` clamped to the `SidebarRailMin/MaxWidth`
  tokens, so WPF sizes it to the WIDEST nav item (this fixed "CATÁLOGO DE MODS"
  clipping at the old hardcoded 200px). Label size is its OWN token
  `SidebarNavTextSize` (16, the size the style was designed around — independent
  of `FontSizeBody` and of the rail width: the rail grows to fit the text, the
  text is never shrunk to fit the rail). The labels use the keyed
  `SidebarNavLabel` style (`TextTrimming=CharacterEllipsis`) so a label past the
  max ellipsises instead of clipping silently. The `Tag="active"` trigger is
  white text + **bold** + gold stripe (the original emphasis); because the rail is
  `Width="Auto"`, selecting the LONGEST label can widen the rail by a few px —
  an accepted minor trade-off for keeping the bold. A `SetActiveTab(button)` helper toggles `Tag="active"` on the
  chosen button while flipping `Visibility` on the matching content `StackPanel`;
  the gold right-rail accent is driven entirely by the style's
  `Tag="active"` trigger — no per-dialog colour code. Tab labels reuse the
  same uppercase section strings (`GENERAL`, `UPDATES`, etc.) the in-content
  section headers used before the refactor.
  **The SECTION HEADING above the content is read off the rail label, not from a
  second table of string keys** — `ModPropertiesDialog.SetActiveTab` does
  `ModSectionTitle.Text = LabelOf(activeBtn)?.Text`, so the heading and the item you
  clicked cannot drift apart, and it is already localized by the time that runs
  (`ApplyStrings` fills the rail labels first, in the constructor). That element existed
  for a long time with NOTHING ever assigning it, which is the shape of bug this repo
  keeps meeting: the build was green, nothing threw, the TextBlock laid out — it simply
  painted nothing, so GENERAL, LOCAL FILES and USER DATA showed no name at all and every
  section carried an empty line where the heading belonged. It is pinned now by
  `DialogXamlTests.TheModWindowLoadsAndItsSectionsAreColumnsWithARealHeading`, which is
  also the first thing in the suite to CONSTRUCT `ModPropertiesDialog` — the largest
  XAML in the launcher, previously parsed for the first time when a user opened the gear.
  Panels that used to carry their own copy of the section name (IDIOMA, ADDONS) had it
  removed; the two titles left in ESTADÍSTICAS name its GROUPS, not the section.
  `LobbyWindow` doesn't have sidebar tabs (single content view) but follows
  the same chrome and lifecycle. Its body XAML used to live as a Canvas
  overlay (`RoomPanel`) inside `Controls/MultiplayerTab.xaml`; the popup is
  gone and the entire lobby UI moved to `LobbyWindow.xaml`. The window
  exposes `Action` callback properties (`OnLeaveRoom`, `OnReady`,
  `OnSendChat`, etc.) that `MultiplayerTab` populates on construction; the
  XAML `Click="…"` handlers in the window are tiny forwarders, while the
  lobby business logic (rendering, chat send, match-phase transitions)
  stays in `MultiplayerTab.xaml.cs` and accesses the window's UI elements
  directly through `_lobbyWindow!.X` (the field-modifier-internal x:Name
  fields auto-generated for the Window are reachable across the same
  assembly). Every Render*/Apply* method guards on `if (_lobbyWindow == null)
  return;` because session events can fire after the window has already
  closed (host disconnect race, RoomLeft frame on the wire, etc.).
  All three dialogs are opened from their parents via `.Show()` (not
  `.ShowDialog()`) so the user can keep clicking the main window while
  they're open. **They are also all OWNERLESS — none sets `Owner = MainWindow`,
  and `WindowStartupLocation="CenterScreen"`.** This is load-bearing, not an
  oversight: a `WindowStyle="None"` window that is BOTH owned AND
  `ShowInTaskbar="True"` (WPF sets `WS_EX_APPWINDOW`) **minimizes its owner when
  it's closed** — that was the "closing Settings/Properties minimizes the
  launcher" bug. LobbyWindow was always ownerless (its own dedicated bullet);
  LauncherSettings + ModProperties were switched to match (the construction sites
  dropped `{ Owner = this }` and now call `dialog.Activate()` after `Show()` so the
  window still comes to front on first open). The trade-off — they alt-tab
  independently and the launcher can sit on top of them — is accepted (same as
  LobbyWindow). **Don't re-add `Owner` to any of the three**, and don't set
  `ShowInTaskbar="False"` to "fix" something (that reintroduces the desktop-stub
  minimize bug). That has three further implications: (1) **never set `DialogResult`
  in these dialogs** — it throws `InvalidOperationException` when the
  window wasn't shown modally; use a custom field (`ChangesSaved` on
  LauncherSettings) or nothing at all. (2) Callers track each dialog in
  a single-instance field (`_launcherSettingsDialog`, `_modPropertiesDialog`,
  `_lobbyWindow`) and either `Activate()` the existing window or `Close()`
  it before opening a new one, so re-clicking the gear / re-entering a
  room doesn't stack windows. The race-safety pattern is the same in all
  three: clear the field FIRST, then `Close()`; the `Closed` handler uses
  `ReferenceEquals` before nulling so a freshly-opened replacement doesn't
  get clobbered. (3) The post-dialog refresh runs on `dialog.Closed += …`
  instead of after the `ShowDialog()` call returns. For `LobbyWindow`,
  the `Closed` handler also triggers `_session.LeaveCurrentLobbyAsync()`
  if we're still session-tracked as InLobby/InGame, so closing the
  window is equivalent to "leave the room" regardless of dismiss path
  (✕, Esc, Alt+F4, our own `CloseLobbyWindow()`).
  **`ModPropertiesDialog`'s action buttons close the dialog SELECTIVELY,
  by design — don't make them uniform.** A handler closes the Properties
  window *only* when its flow lands on the **main window**: Verify / Repair
  (their progress runs on the main-window progress strip, which a non-modal
  Properties window would otherwise cover). **Uninstall no longer closes it** (maintainer's
  call): the uninstall window is opened with the Properties window as its OWNER
  (`MainWindow.UninstallActiveAsync` / `UninstallCopyAsync` take an `owner`, threaded into
  `RunUninstallAsync` for the dialog and the elevation prompt), so it appears over it rather
  than behind it, and the tail calls `_modPropertiesDialog?.RefreshData()` so the stale view
  refreshes itself. The LOCAL FILES cards are always side by side (1 : 1) and the window opens
  at 1040 wide; see the design_archivos_antivirus notes in the handoff index. The path pickers (Change mod
  folder / Change AoE3 folder) and the backup/restore dialogs **used to
  close too, but no longer do** (the maintainer found the vanishing window
  jarring): those are modals that appear **on top** with nothing to uncover,
  so the handlers now **stay open and refresh the displayed paths / version /
  user-data state in place** via the public `RefreshData()` method
  (`LoadGeneral` + `LoadLocalFiles` + `LoadUserData`, deliberately NOT
  `LoadLanguage` so the language combo / active tab aren't disturbed).
  `RefreshData()` is called right after the callback returns (backup/restore
  callbacks are synchronous, so the final state is visible immediately); for
  the folder pickers the new path is written to config before the callback's
  `await CheckAsync()`, so the in-handler call shows the path and **MainWindow
  additionally calls `_modPropertiesDialog?.RefreshData()` after the async
  re-detection completes** (in `BrowseButton_Click` / `BrowseAoE3Button_Click`)
  so the re-detected version catches up. Handlers that merely shell out to
  Explorer/Notepad with **no covering window** — Open folder, Open AoE3
  folder, Open user-data folder, View logs — also **stay open** (they always
  did), because closing left the user staring at the main window unsure
  anything happened. **"Buscar actualizaciones" (`CheckUpdatesBtn_Click`) is the
  special case:** it is `async`, does NOT close, disables itself, shows a
  "Comprobando…" line, awaits the real check on the main window (the
  callback is a `Func<Task<UpdateService.CheckResult?>>`, not a fire-and-
  forget `Action`), then paints the outcome **inline** via `SetCheckResult`
  — accent "update available" / green "up to date" / red "failed" / neutral
  "not installed" (`ModPropChecking` / `ModPropUpdateAvailable` /
  `ModPropUpToDate` / `ModPropCheckFailed` / `ModPropCheckNotInstalled`
  strings) and re-runs `LoadGeneral()` to refresh the version labels. The
  earlier version closed the dialog and fired an `Action`, which is exactly
  the "I clicked Actualizar and nothing seems to happen, and the menu just
  closed" report — the close + lack of feedback were the bug, fixed in
  commit `21c0062`. `LauncherSettingsDialog` has **no** close-on-action
  controls at all (its "Limpiar caché/iconos/temporales" buttons report
  via an inline coloured hint and stay open; only Cancel / Guardar close)
  — so if a build still closes Launcher Settings on a checkbox/clear click,
  it predates this fix and needs a rebuild. None of these selective closes
  set `DialogResult` (same non-modal rule as above).
  When adding a new multi-section settings surface, copy this pattern
  instead of rebuilding navigation, chrome and tab visuals from scratch
  — the gear-menu modals (Aoe3Picker, CreateLobby, etc.) still use the
  default white WPF chrome and `.ShowDialog()` and are next in line for
  the same treatment.
- **A yes/no question is `ThemedConfirmDialog.Ask(owner, title, body, confirm, cancel, tone)` —
  not a new single-purpose prompt window and not a white `MessageBox`.** It exists because there
  was no generic one: every themed prompt (`SelfInstallPromptDialog`, `BackgroundConsentDialog`,
  `RemoveFromCollectionDialog`…) hardcodes its strings, so the repair's download-cost question and
  the low-disk-space warning straight after it (`DiskSpacePrompt`, five callers) stayed white in a
  dark flow. Only the confirm button answers yes; Cancel, ✕ and Escape are all no, which is the
  `MessageBox` contract those callers were written against. The only `MessageBox` calls left are the
  two in `MultiplayerTab` that MUST stay one (they run synchronously inside `MainWindow.OnClosing`,
  which needs the answer before it returns). Pinned by
  `DialogXamlTests.TheThemedConfirmLoadsInBothLanguages_AndNeverAnswersOnItsOwn`.

## Conventions

- **Two texts on one line never touch.** Keep at least 8 px between them, 10 in a data row, and the
  one that can grow ends in an ellipsis instead of running into its neighbour. It is a rule because
  it kept happening: on the account menu "Descubrimiento" ran straight into "Sin clasificar", and the
  profile had the same fault. In a `* | Auto` row the gap is a `Margin` on the star text, which also
  carries `TextTrimming`; a space inside the string is not a gap. Check the longest Spanish string at
  the narrowest width on a real capture, because a measure cannot see it: both texts report a fit.
- File-scoped namespaces, `Nullable` enabled, `ImplicitUsings` enabled.
- Doc-comments explain **why** code exists, not what it does. Don't add comments
  that restate the code.
- **DCO sign-off is required on every commit** — `git commit -s` (adds
  `Signed-off-by:`). PRs with unsigned commits get bounced.
- One topic per PR; keep refactors out of feature PRs. Apache-2.0 licensed.
