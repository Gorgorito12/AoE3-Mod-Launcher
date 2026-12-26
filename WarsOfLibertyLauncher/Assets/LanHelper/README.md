# LAN helper

`avifil32.dll` is the launcher's own build of things-new's lanAutoStart steps (`Gorgorito12/things-new`,
target `LanHelper`, Win32 Release, `src/lanhelper.cpp`; 0.7.0, built 2026-12-26).
The game imports `AVIFIL32.dll`, so it loads this file from its own folder, and the file forwards
every call to the system's. It reads the launcher's `+uhcLanHost` / `uhcLanJoin="<address>"` /
`uhcLanRules=N` and presses the LAN screen's own buttons, and with `uhcLanTeam=1` or `2` it puts its own
player in that team once the lobby is open.

It acts as soon as the main menu is up, and it stops for good when the player goes on by hand (another
menu, Host, Connect, Back). Until 0.6.0 it did not look: a host who pressed Host before it did was thrown
out of the game 15 s later, when it tried again.

The team (0.7.0) is written once, through the call the lobby's Team dropdown makes, and read back. It never
touches another player's slot, never marks Ready and never starts the match. A team picked by hand, a player
already Ready, "Free for All" or a lobby it does not recognise leave it to the player, with a line in
`lan-helper.log`. The lobby's seats are not its business: the launcher writes them in the host's profile
(`Services/Multiplayer/HostedGameSettings.cs`), which works without this file.

It is a file of its own on purpose. It has no cfg, writes no byte of the game and hooks nothing of
Direct3D, so it sits beside a mod's own `UHC.dll` and a mod's own `dinput8.dll` whatever they bring.
Without an action on the command line it starts nothing: a game opened by hand is the game without
this file. When a cfg of the folder already turns `lanAutoStart` on, it leaves the entry to that DLL.

Until launcher v1.1.0 the helper was `dinput8.dll` (things-new's EngineExt, 0.4.0) plus two marked
lines in `engine-ext\engine-ext.cfg`. That name and that cfg are the mod's now. The launcher takes
the earlier pair away when it installs this file, and only when the DLL's hash is in
`LanHelperService.LegacySha256`; the real 0.4.0 file is kept as a test fixture
(`WarsOfLibertyLauncher.Tests/Fixtures/lan-helper-0.4.0-dinput8.dll`).

The launcher embeds it (`LanHelper.avifil32.dll`) and installs it only when the player agrees:
`Services/Multiplayer/LanHelperService.cs`.

To replace it: build things-new (`cmake --build build --config Release --target LanHelper`), copy
the new `avifil32.dll` here, put its SHA-256 in `LanHelperService.CurrentSha256` and keep the old
hash in `KnownSha256` (that list is how an installed older copy is recognised as ours and updated
or removed). Keep that old file as a test fixture too. `LanHelperServiceTests.TheEmbeddedDllIsTheOneTheHashNames` fails when the two disagree.
