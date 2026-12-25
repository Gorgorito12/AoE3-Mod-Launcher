# CLAUDE.md

Guidance for AI coding agents working in **AoE3-Mod-Launcher**. Subsystem invariants are split into path-scoped files under `.claude/rules/` so they load only when relevant — update them in their own file whenever behavior changes, and add a file a rule governs to that rule's `paths:` (a path that matches nothing switches the rule off silently; `AgentRulesTests` catches it).

## Git synchronization requires explicit permission

- Never run `git pull` without explicit user permission for that synchronization.
- Do not substitute `git fetch` + `merge`/`rebase` or advance a local branch to remote state without permission. The maintainer handles synchronization in GitHub Desktop.
- Never commit or push without explicit user request. Every commit requires **DCO sign-off** (`git commit -s`).
- `.claude/settings.json` backs this up: pull and push ask the maintainer each time, and commands that throw away uncommitted work are denied. It only reads the command's text, so the rules above still hold for a script or any other form. When a denied command is really needed, ask the maintainer to run it.

## What this is

A native Windows WPF (.NET 8, `net8.0-windows`) launcher for *Age of Empires III* total-conversion mods (built-in **Wars of Liberty** + Workshop catalog mods) plus a built-in **detect-only** entry for stock **Age of Empires III: The Asian Dynasties** (`aoe3-tad`, `ModProfile.IsStockGame`: launches single-player + Radmin multiplayer, **never** installs/updates/uninstalls). Includes a Voobly-style multiplayer tab (Discord OAuth, self-hosted Node/Fastify lobby backend, Radmin VPN assistant, optional `LanHelper` `avifil32.dll`, Quick Match, ELO v3, tournaments, competitive replay uploads, achievements).

Also in this repo: `aoe3-mods-catalog-template/`, `aoe3-translations-template/`, `tools/testbed/`, `docs/MODDING.md`, `docs/ARCHITECTURE.md`, `docs/BUILDING.md`, `releases/`.

## Platform constraint

Windows-only (`net8.0-windows` + `UseWPF`). Never claim a build/test you did not run. (On PCs with only .NET 10/11 x64 runtimes installed, run tests with `$env:DOTNET_ROLL_FORWARD='Major'`.)

## Done means

Each row adds to the ones above it, except the first.

| Change | Done when |
| --- | --- |
| Rules or docs only | `AgentRulesTests` passes |
| Logic | `dotnet build WarsOfLibertyLauncher -c Release` and the area's tests pass, and a new test pins the bug that was fixed |
| XAML or resources | `DialogXamlTests` passes or the launcher was opened: a green build does not resolve `{StaticResource}` |
| Something visible | The `verify` skill was followed: a testbed capture was looked at, against the design when there is one |
| About to commit | The full suite ran once, on the final code |

## Build, publish & signing

Run from `WarsOfLibertyLauncher/` (or root wrapper `.\publish.ps1`):

| Goal | Command |
| --- | --- |
| Dev build | `dotnet build -c Release` → `bin/Release/net8.0-windows/Aoe3ModLauncher.exe` |
| Release single-file `.exe` | `.\build-release.ps1 -Version X.Y.Z[a]` → `publish/Aoe3ModLauncher.exe` |
| Unit tests | `dotnet test ..\WarsOfLibertyLauncher.Tests` |

- **Always pass `-Version` on release builds.** Regex `^\d+\.\d+\.\d+[A-Za-z]?$`. Numeric core goes to `Version`/`FileVersion`/`AssemblyVersion`; full string with optional letter goes to `InformationalVersion` (read by `LauncherUpdateService.CurrentInformationalTag`). Omitting `-Version` breaks self-update recognition and causes an update loop.
- **Single-file compression stays OFF (`EnableCompressionInSingleFile=false`, ~165–190 MB).** Turning it on triggers Defender's `Win32/Injector` packer FP. Re-enable only once signed by a real trusted cert (SignPath). `SatelliteResourceLanguages=en;es` saves ~14.7 MB; `PublishReadyToRun=true` stays ON; `IncludeAllContentForSelfExtract` stays OFF; `PublishTrimmed` is unsupported on WPF/.NET 8.
- **Every `.ps1` stays ASCII-only** (no UTF-8 em dashes/smart quotes without BOM, or Windows PowerShell 5.1 misparses 0x94 as a quote). Pinned by `PowerShellScriptsTests`.
- **Signing:** Local builds sign via MSBuild targets using `Cert:\CurrentUser\My\<SignCertThumbprint>` (`CN=Gorgorito`, timestamp `http://timestamp.digicert.com`). Self-signed `UnknownError` status is expected locally; `NotSigned` is fatal in `build-release.ps1`. CI (`.github/workflows/release.yml`) passes `-p:SignOutput=false` for **SignPath review only** — never attach an unsigned CI artifact to a GitHub release (installed launchers check same-signer `CN=Gorgorito` and reject unsigned updates).
- **`AssemblyName` ≠ `RootNamespace` on purpose:** binary is `Aoe3ModLauncher.exe`, every C# namespace is `WarsOfLibertyLauncher`. Do not rename namespaces.
- **Special launch args:** `--update-now[=fresh|copy]`, `--repair-now=<id>:update[:fresh|:copy]`, `--write-private-key "<key>" "<folder>"` (elevated helper), `--minimized`, `--no-update-gate`, `--from-install`, `--from-update`, `--remove-lan-helper`, plus dev previews (`--demo-tournaments`, `--demo-stats`, `--demo-elo=...`, `--demo-room=...`, `--preview-dialog=...`, `--preview-toasts`).

## Testbed & unit tests

- **`tools/testbed/`** runs the real launcher safely on the CORSAIR XENEON (`build`, `launch`, `shot`, `uia`, `audit`, `perf`, `memory`, `safety`, `sweep_screens.py`, `sweep_controls.py`). Read `tools/testbed/README.md` before UI verification.
- **`Services/HarnessMode.cs`** requires all 3 conditions (`AOE3ML_HARNESS=1`, dev build, non-player data dir) and is ignored by published builds. **Every `Process.Start` must go through `HarnessMode.Start`** (`HarnessModeTests.THE_ONE_THAT_MATTERS_EveryProcessGoesThroughTheFunnel`). In harness mode `EnsureGameNotRunning` answers yes without inspecting running `age3y.exe` processes.
- **Unit tests (`WarsOfLibertyLauncher.Tests/`):** Any test class calling `Strings.SetLanguage` carries `[Collection("wpf-and-language")]` so it doesn't race parallel tests.
- **Smoke-launch:** A green build does not prove runtime `{StaticResource}` resolution works. When touching XAML resources, smoke-launch `Aoe3ModLauncher.exe` or run `DialogXamlTests`.

## Design handoffs: follow the reference 100%

- When implementing a design handoff (`docs/design/design_*`), match the HTML prototype's exact numbers, layout, and states — do not keep old elements or substitute "close enough" tokens. Read the `.html` prototype as well as the `README.md`.
- Check `docs/design/design_handoff_README.md` for every handoff's status and deliberate maintainer overrides before treating any handoff as current spec.

## Global conventions

- **Adding a mod is a DATA change, never a code change.** Everything resolves by profile ID via `ModRegistry` / `ResolveModDisplayName` / `ResolveRoomModIcon`. Catalog artwork must reuse original mod material (never AI-invented scenes).
- **Localization is mandatory:** Every user-facing string goes in `Localization/Strings*.cs` (`en` + `es`), read via `Strings.Get`/`Format` — never inline literals in XAML/code (`LocalizationGuardTests`). Diagnostic logs stay **English**.
- **URL & dialog safety:** Every external or mod-supplied URL goes through `Services/SafeUrl.cs`. Every yes/no confirmation uses `ThemedConfirmDialog.Ask(...)` (or `MpAlertOverlay` in-window on Multiplayer) — never raw white `MessageBox`.
- **Layout spacing rule:** Two texts on one line never touch (keep >= 8 px gap, 10 px in data rows; growing text uses `CharacterEllipsis`).
- **C# style:** File-scoped namespaces, `Nullable` and `ImplicitUsings` enabled. Doc-comments explain *why*, not *what*. One topic per PR; Apache-2.0.

## Subsystem rules map (`.claude/rules/`)

| File | Scope |
| --- | --- |
| `.claude/rules/install-update.md` | Install/clone/overlay pipeline, `UpdateInfo.xml`, `UpdateVerdict`, `VerifyService`/Repair, delta patches, self-update & startup gate, safe folders, `IsStockGame`, catalog/assets |
| `.claude/rules/ui-layout.md` | Unified Library, design handoffs, glass/accent theme, `TitleBar`/chrome/dialogs, animation clocks, ClearType, layout storms, `UiScale`, `Controls.xaml`, settings & notifications |
| `.claude/rules/runtime-userdata.md` | `AppPaths`, `RunningAccount`, crash capture, `DiagnosticLog`, `GameLauncher`/re-parenting, AppCompat UAC, translations, `UserData`/redirects, decks/card art, offline mode, auto-start/tray, self-install, sounds, deep links |
| `.claude/rules/addons.md` | Community addon engine, `AddonRisk`, `AddonOwnership`, `HeavenDownloader`, `NsisExtractor` |
| `.claude/rules/multiplayer.md` | Multiplayer index (mod-as-data rule + links to the 3 split multiplayer rule files) |
| `.claude/rules/mp-rooms-lobby.md` | Auth/JWT refresh, rooms browser, `LobbyWindow`, `CreateLobbyDialog`, Radmin VPN, `LanHelper` (`avifil32.dll`), `OverrideAddress`, global chat, taunts, Discord webhooks, host migration & abort window |
| `.claude/rules/mp-elo-replays.md` | ELO v3 (Glicko), placement privacy, `.age3Yrec` parser, match reporting/confirmation/abandonment, S3 replay upload/download, rank badges, profiles, statistics, highlights, achievements/logros |
| `.claude/rules/mp-tournaments-qm.md` | Tournaments (brackets, teams, permissions, demo/simulator) and Quick Match (hybrid server queue + phase 0 fallback + Rival Found) |

> **Deep forensic & historical reference (on-demand only — never auto-loaded):** if you need byte-level `.age3Yrec` format details, GameRanger/AoE3 config-var RE notes, Repair phase 0/1 post-mortems, UHC `setuppath` deep dives, backend SQL migration history, or catalog-mod provenance hashes, grep [`docs/reference/forensic-notes-core.md`](docs/reference/forensic-notes-core.md) or [`docs/reference/forensic-notes-multiplayer.md`](docs/reference/forensic-notes-multiplayer.md). Where those archives conflict with `.claude/rules/*.md`, `.claude/rules/*.md` wins.
