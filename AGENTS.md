# AGENTS.md

This repository's canonical agent guidance lives in [`CLAUDE.md`](CLAUDE.md) and its path-scoped rule files under `.claude/rules/`. Read `CLAUDE.md` first, then open whichever `.claude/rules/*.md` file covers the subsystem you are touching.

## Hard rules (read before doing anything)

- **Git synchronization requires explicit permission.** Never run `git pull`, `git fetch` + `merge`/`rebase`, or advance a local branch to remote state without explicit user permission. The maintainer reviews incoming changes and handles synchronization in GitHub Desktop.
- **No commits or pushes without explicit permission.** DCO sign-off (`git commit -s`, adding `Signed-off-by:`) is required on every commit when the user asks you to commit.
- **Windows-only project (`net8.0-windows` + WPF).** On Windows, verify builds with `dotnet build WarsOfLibertyLauncher -c Release` and run relevant unit tests (`dotnet test WarsOfLibertyLauncher.Tests`) before declaring done. Off-Windows, do not claim build/test verification.
- **Every `Process.Start` must go through `HarnessMode.Start`** (pinned by `HarnessModeTests.THE_ONE_THAT_MATTERS_EveryProcessGoesThroughTheFunnel`), and every external/mod-supplied URL must go through `Services/SafeUrl.cs`.
- **Rule files live in `.claude/rules/`:**
  - `.claude/rules/install-update.md` — Install, clone, update, verify/repair, self-update, catalog, safe paths.
  - `.claude/rules/ui-layout.md` — Library, design handoffs, chrome/titlebar, animation clocks, ClearType, layout storms, settings UI.
  - `.claude/rules/runtime-userdata.md` — Game launch, translations, UserData/redirects, offline mode, tray/auto-start, UAC, logging, localization.
  - `.claude/rules/addons.md` — Community addon engine, risk gate, Heaven downloader, NSIS extraction.
  - `.claude/rules/multiplayer.md` — Multiplayer index (points to `mp-rooms-lobby.md`, `mp-elo-replays.md`, `mp-tournaments-qm.md`).
