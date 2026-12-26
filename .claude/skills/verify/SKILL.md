---
name: verify
description: Check a launcher change in the real running app with the testbed - build, open the changed screen, look at a capture, press the control, and prove the maintainer's machine was left alone. Use after changing XAML, a window, a dialog, a flow or anything a player sees, and before committing it.
---

# Verify a change in the running launcher

The goal is evidence that the change works in the real app: a capture you looked at, and a log line
or a changed control for each thing you pressed. A green build proves neither, because a missing
`{StaticResource}` only fails when the window opens.

A change with nothing to see (a parser, a rule, a service) is verified by its tests instead: follow
"Done means" in `CLAUDE.md` and say that the app was not opened.

The testbed runs beside the maintainer's own launcher, on a Windows desktop of its own where it cannot
take their mouse, keyboard or focus, with its own data folder, and turns every
install, update and game launch into a `HARNESS BLOCKED` log line. Windows only.
`tools/testbed/README.md` has every command, and the two-account rig for multiplayer.

## Steps

From the repository root:

```
python -I tools/testbed/testbed.py build
python -I tools/testbed/testbed.py safety record
python -I tools/testbed/testbed.py launch --size 1366x768 -- --preview-dialog=achievement:card
python -I tools/testbed/testbed.py shot tools/testbed/out/check.png
python -I tools/testbed/testbed.py log --grep "UNHANDLED|Unhandled exception|CRASH"
python -I tools/testbed/testbed.py close
python -I tools/testbed/testbed.py safety check
```

1. **Open the screen that changed.** Swap the argument after `--`: `SCREENS` in
   `tools/testbed/sweep_screens.py` lists the preview argument of every screen and dialog. If the
   new state has no preview, reach it with `uia`.
2. **Open the capture and look at it.** Compare it with the design in `docs/design/design_*` when there is one.
3. **Press what changed** with `uia invoke -Id NAME` (`uia tree` lists the names) and check its
   effect in the log or in a second capture.
4. **Try what should not work**: a long name, an empty list, no session, the other language
   (`--lang en`), a small window. `audit` finds text that is cut or overlapping.
5. **Close, then `safety check`.** It has to say the player's machine is as it was.

## What has gone wrong here

- **A test in the maintainer's way.** They work on this PC meanwhile. The testbed keeps its windows out of
  sight by itself; send anything else that opens one, such as `dotnet test`, through
  `python -I tools/testbed/desk.py COMMAND`, and never use `launch --front` without telling them first.
- **Two windows open.** `shot` without `--title` takes the first window it finds, and `--screen`
  copies whatever is on top: a capture of the profile once showed the main window over it. Name the
  window: `shot FILE --title Perfil`. `--screen` needs `launch --front`.
- **An empty white window** with `PERF 0 redraws` in the log is the graphics card busy with a game in
  full screen, not the launcher. Use `launch --software`.
- **No monitor with the expected name.** Set `AOE3ML_TEST_MONITOR` to part of the name of one that
  `monitors` lists.
- **`close` is the only way to close it.** Never end `Aoe3ModLauncher.exe` or `age3y.exe` by name:
  the maintainer's own launcher and game have the same names.

## Report

Say what you opened and pressed, what you saw, and what was not checked. Send the capture when the
change is visible. If `safety check` complains, report that first.
