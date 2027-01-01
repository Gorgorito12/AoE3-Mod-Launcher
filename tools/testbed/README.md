# Launcher testbed

Runs the real launcher beside your own, on the CORSAIR XENEON, so a change can be seen, pressed
and measured. Adapted from `tools/testbed.py` in `Unharcoded-AOE3- NEW`: small commands an agent
runs one at a time. A run passes on the log, UI Automation answers and frames somebody looked at.
Nothing here decides "looks right".

```
python -I tools/testbed/testbed.py build
python -I tools/testbed/testbed.py safety record
python -I tools/testbed/testbed.py launch --size 1366x768 -- --open-tab=workshop
python -I tools/testbed/testbed.py shot tools/testbed/out/workshop.png
python -I tools/testbed/testbed.py uia tree
python -I tools/testbed/testbed.py uia invoke -Id TopTabPlay
python -I tools/testbed/testbed.py keys "Wars of Liberty" "TAB*20" FIND:CreateRoomButton ENTER
python -I tools/testbed/testbed.py log --grep "TAB |HARNESS BLOCKED"
python -I tools/testbed/testbed.py close
python -I tools/testbed/testbed.py safety check
```

`npm install` here once, for `reference.mjs`. It needs Edge and the network.

```
node tools/testbed/reference.mjs design_base_launcher "Inicio de sesion v2.dc.html" 97b out.png \
     --props '{"transparencia":"Media"}'
python -I tools/testbed/testbed.py sidebyside out.png tools/testbed/out/shot.png tools/testbed/out/cmp.png
```

## What keeps it safe

- **`AOE3ML_HARNESS=1`** needs a developer build and an `AOE3ML_DATA_DIR` that is not yours
  (`Services/HarnessMode.cs`). A published launcher ignores it.
- **In that mode** the launcher has its own mutex and pipe, writes no Run key or `wol-launcher://`,
  heals no junction, and every process it would start, plus install, repair, update, uninstall and
  game launch, becomes a `HARNESS BLOCKED <what>` log line. That line is how a button is proved.
- **`launch`** seeds a data folder from the public catalog cache and answers every first-run
  question. It never reads your config, which holds a Discord token.
- **Backups, restores and imports** run for real on `out/documents` (`AOE3ML_DOCUMENTS`), copies of a
  few of your files made once. **Repair** runs for real only on an install inside `out/sandbox`
  (`AOE3ML_SANDBOX`): `launch`, `close`, `python -I repair_fixture.py`, `launch --keep`. That script
  downloads a real mod, records its files and damages one.
- **A running game is never asked about or closed:** the launcher's check goes by name, and the
  `age3y.exe` on this machine can be another project's.
- **`close`** only touches the process it started, proved by its exe path.
- **`safety`** compares the Run key, `wol-launcher://`, your launcher's pid and the settings a stray
  run could move.

## It never gets in the way of whoever is using the PC

- **Everything with a window runs on a Windows desktop of its own** (`desk.py`, named `aoe3ml-tests`).
  The mouse, the keyboard and the foreground belong to one desktop at a time, so a test launcher
  cannot take a click, a key or the focus, and is not seen. `testbed.py` sends itself there; UI
  Automation, captures and the sweeps work as usual.
- **Anything else that opens windows goes through it too**, the unit tests above all:
  `python -I tools/testbed/desk.py dotnet test WarsOfLibertyLauncher.Tests -c Release --no-build`.
- **`guard.py` goes along by itself.** About once in a thousand programs started, Windows takes the
  keyboard from the window in front and hands it to nobody; the guard gives it back in a quarter of a second.
- **The clipboard is still shared.** `sweep_controls.py` skips the copy buttons; do not press them by hand.
- **`launch --front`** opens on the visible desktop, for the few things that need it (`shot --screen`,
  `shot --top`, what an animation costs). It does get in the way: say so to the person first.
- **There, launchers draw by software**: Windows composes only the visible desktop, and a window drawn
  by the graphics card photographs black. The difference is under 0.1 of 255. `perf` keeps the card, and
  its GPU figures are only comparable with others taken on the same kind of desktop.
- **`launch --in-sight`** opens on the visible desktop too, over the test monitor's windows and never outside it,
  without focus or mouse: to film how a window comes up (`ffmpeg`, `ddagrab`). It covers what the person has
  there and the film can catch it, so ask first and delete the film.
- **On either desktop a test launcher keeps its hands off** (`Services/HarnessHandsOff.cs`, harness
  only): behind the other windows, on the test monitor, deaf to the mouse and out of the taskbar.

## Pictures

- **`shot`** uses `PrintWindow`, which works while the window is covered and falsifies antialiasing.
- **`shot --screen`** (with `launch --front`) copies the screen and refuses if another window is on top. Use it to judge text.
- **A blank white window with `PERF 0 redraws` in the log is the GPU, not the launcher:** a game in
  exclusive full screen (another project's `age3y.exe`, which is never closed) leaves WPF's hardware
  path drawing nothing. `check --software` renders the same layout; measure `perf` only with no game
  running.
- **Edge and WPF never match pixel for pixel.** WPF has no letter-spacing and the blur is emulated,
  so `sidebyside`'s percentage is a guide. Geometry is asserted in xUnit; the picture is for looking.

## Text that cannot be read, and buttons that do nothing

- **`audit [FILE] [--all]`** asks the running launcher for its layout probe
  (`Services/LayoutAudit.cs`, harness only): in every open window, a one-line text narrower than
  its text with no ellipsis (`CUT`), a panel, card or button over another that is not its parent (`PANEL`), a
  panel over a text of another one (`COVER`), text drawn past the edge of a panel that clips it
  (`OUTSIDE`), a card, chip or button that loses one of its sides, with what cuts it (`EDGE`), a rank
  badge whose crown, laurel or rays are cut off (`BADGE`), two texts on a line over each other or
  under 8 px apart (`OVERLAP`, `TOUCH`), and, with `--all`, every text that ends in an ellipsis right now (`TRIM`). Leads, not verdicts: look
  at each in a capture.
- **`launch --text 125 --effects low --max`** set the text size, "Effects and animations" and a
  maximized window for one run; the sweeps take the same three. `AOE3ML_WORKAREA=1366x728` makes
  every window believe that is the screen: a laptop's dialogs on a big monitor.
- **`sweep_screens.py OUTDIR [--size] [--lang] [--glass] [--text] [--effects] [--max] [--only NAME…]`** opens every screen and
  dialog the launcher paints on its own (every `--demo-*`, `--preview-*`, `--open-*`) and keeps,
  for each, a capture of every window and the probe's report.
- **`sweep_controls.py NAME [--size] [--lang] -- LAUNCH ARGS`** presses every button, link, toggle
  and menu item UI Automation lists on that screen, one at a time, and records what each did (a
  window, a log line, the controls changing). `NOEFFECT` is a lead; an exception or a launcher that
  closes is a failure.
- **`--as d`** on the sweeps and `leak_loop.py` runs them in a launcher with its own folders, and
  `sweep_screens.py --part 1/3` takes a third of the screens: three at a time finish in a third of
  the time. Never beside a `perf` run.
- **Set `AOE3ML_LOBBY_URL=http://127.0.0.1:8799` before a sweep that presses buttons.** Without `--mp` a
  launcher talks to the real lobby server, and pressing "Sign in" again and again uses up the
  sign-in limit of the maintainer's own address for the day.

## What it sends to the server
- **`traffic.py`** is a relay in front of the local server that counts requests by route, with their
  size: `serve LOG` (port 8800), then `launch` with `AOE3ML_TESTBED_LOBBY=http://127.0.0.1:8800`,
  `mark LOG NAME` at each change of state, `report LOG`. Minimized and in the tray the answer is none.

## Leaks

- **`memory`** asks the running launcher (harness only) for its managed heap after a full
  collection, private memory, handles, GDI and USER objects, threads and open windows, as JSON.
- **`leak_loop.py NAME --open ID… [--rounds 30] -- LAUNCH ARGS`** opens a window by pressing those
  controls, closes it, and reads `memory` every few rounds. One warm-up round is left out: the first
  open loads what is kept for good. A window that is never freed shows as the same step every round.
  `--mp` signs in to the local server first, for the windows that need an account.
  Read `opened` too: it has to be the same every time, or the window is not being closed and the figures
  say nothing. A script that sends window messages itself calls `desk.come_here()` first, because Windows
  drops them between desktops.

## Performance

`perf <scenario> --label baseline` measures one scenario in a new process each run, because
`EFFECTS REDUCED` lasts a session. `compare current.json baseline.json` fails on a broken budget.

| Scenario | What it does |
|---|---|
| `coldstart` | five starts, for `window shown` |
| `coldstart-checks` | three starts of 20 s WITH the update checks on (`launch --checks`), so the start's network work is in the measure |
| `idle`, `tray` | 60 s doing nothing, visible and in the tray |
| `workshop`, `multiplayer`, `settings`, `modsettings` | a screen left open |
| `tabs`, `scroll`, `resize` | the launcher made to work |
| `soak`, `soaktray` | 30 min switching tabs, and 30 min in the tray: what only time shows (a leak, a creeping CPU); read the per-second rows, not the summary alone |
| `pill`, `tournaments` | 60 s on the update pill breathing and on a running 32-place bracket (its beating dots) |

**In harness mode the log says more:** `PERF` each second (layout passes, redraws), `CLOCKS` names the
animations still running while anything is redrawn, and `BINDING` names a XAML binding that found
nothing (the sweep reports those). `WINDOW <type> <ms>` is how long a window took from the press
that opened it until it was drawn; one that opens by itself counts from the last press, so skip it. A launcher minimized or in the tray must say `0 redraws`.

**A looping light runs only while the launcher is the foreground application**, and `perf` does not
bring it to the front (`launch --front` does): measured that way, the pill and the bracket show 0 redraws a second, which
proves nothing. Raise the window first (the `SetForegroundWindow` trick `shot --top` uses) when the
question is what an animation costs. Measured so on 2026-11-14, hardware rendering: the bracket
2.2 % CPU, the Rooms page 2.5 %, the pill 0.8 %. The `redraws` figure counts dispatcher render
operations, about 1.5 per frame, so a 30-fps light reads ~44 a second; compare it against another
screen, never against 30.

An A/B against an older commit: build it apart (`git archive <commit> WarsOfLibertyLauncher | tar -x`
in a scratch folder, `dotnet build -c Release`) and run the same scenario with `AOE3ML_TESTBED_EXE`
pointing at that exe, alternating the two builds so the machine's noise lands on both.

Run the same scenario with `--software` to reproduce a weak PC. Close Visual Studio's XAML tools
first: they force a frame every refresh.

## Two accounts: a whole multiplayer match on one machine

A local lobby server, two or three launchers each signed in as its own test account, and a
simulated game that lasts a set time and leaves a REAL recording, so everything after the game
(reading the recording, the host's report, the guest's confirmation, both civilizations, the
result card, rematch) runs the production code. Nothing leaves the machine: the server's Discord
and recording-storage settings are emptied, and it runs on a throwaway database in `out/server`.

```
python -I testbed.py server start --fresh       # Node 20 through npx (nothing installed), port 8799
python -I testbed.py --as a token --name "El Taita"
python -I testbed.py --as b token --name skibidi
python -I testbed.py --as c token --name Miron   # a third account, watching from outside the room
python -I testbed.py --as a launch --mp --half first --software
python -I testbed.py --as b launch --mp --half second --software
python -I testbed.py --as c launch --mp --half third --software
python -I testbed.py players <recording>         # who is in it, by slot
python -I testbed.py --as a fakegame <recording> --slot 1
python -I testbed.py --as b fakegame <recording> --slot 2
python -I testbed.py --as a uia invoke -Id CreateRoomButton   # then Segment:OneVOne, CreateButton
python -I testbed.py --as b uia invoke -Id RoomAction:<lobby id>
python -I testbed.py --as a uia invoke -Id ReadyButton        # and b: the countdown starts by itself
python -I testbed.py admin match:show <match id>              # the backend's own view
python -I testbed.py close --all && python -I testbed.py server stop
```

Every per-run command takes `--as`: `log`, `shot`, `uia`, `windows`, `close`. Without it the
testbed is exactly what it was. How it stays inert outside: the launcher reads
`AOE3ML_LOBBY_URL`, `AOE3ML_GITHUB_URL` (a fake GitHub API, for updates and test versions) and `AOE3ML_FAKE_GAME` only in harness mode (plain http to this machine for the
first, a recording dropped only inside the run's own Documents for the second), and
`scripts/dev-token.ts` refuses unless the server runs with `DEV_AUTH_BYPASS=true`.

`scenario_tell.py` plays one more ranked 1v1 while c presses "Tell me" on its Rooms row, and
leaves `out/tell-asked.png` and `out/tell-told.png`, the notice that says who won. `launch -- --open-profile=<user id>`
(harness only) opens another player's profile once signed in, since its links are text that UI
Automation cannot press.

`scenario_switch.py` takes three launchers from room to room (alone, as a guest, as a host with people
inside, refused by the new room, during the countdown, creating another) and starts its own server. Two
minutes; the captures stay in `out/switch/`. `scenario_switch_ways.py` does the other ways in: a link, an
invitation, and the questions of a quick match and a tournament (two minutes). `scenario_server_down.py [--match]`
stops and starts the server with two people in a room, or in the middle of a ranked match. `scenario_watch.py` plays a ranked 1v1 with two people
watching, one with the game open at the end and one who closed it before (five minutes, `out/watch/`).
`scenario_roles.py [--match] [--old EXE]` goes from playing to observing inside the room and asks the host for a seat
(two minutes, `out/roles/`); `--old` puts a fourth person there with another build.

**The simulated game lasts 190 s**: a match shorter than three minutes is not reported, by the
launcher or by the server. `fakegame` names the account's AoE3 profile after that slot of the
recording (read from the header, not from the file name), which is how the launcher finds itself
in the file. One recording per match: the server flags a recording reported twice.

**What only two real PCs over Radmin prove** (a checklist for the maintainer):

1. Both on the AoE3 Radmin network; each room row shows the other's ping.
2. The room's automatic-entry card is green on both; the first room asked once about the helper.
3. The host's log says `+uhcLanHost`, the guest's `uhcLanJoin="<host's 26.x>"` and
   `LAN auto-start enabled in <cfg>`.
4. The host lands in the hosted LAN lobby with Record Game ticked (competitive room), and the guest
   connects by Direct IP unaided, also when the guest's game starts first.
5. With the card's switch off, no `uhcLan` argument is passed and entering by hand works.
6. A real match: the result card on both, both civilizations in History, the recording uploaded.
7. A rematch between two real accounts; the invitation reads as the rematch.
8. Walking out after five minutes of a competitive 1v1, and separately a host who closes the
   launcher mid-match.

## Done means

1. The markup of the prototype was read, not only its README.
2. Each variant was compared side by side, at 1366x768, 1920x1080 and maximized, in the three
   transparencies, in both languages, and with reduced effects.
3. A frame from the middle of the video was looked at.
4. `uia tree` lists every interactive control and each one was pressed, its effect checked.
5. `dotnet test` is green and its total did not drop.
6. `compare` passes against the baseline.
7. `safety check` passes.

The report says what works, what was tested, what was not, and what is inferred.
