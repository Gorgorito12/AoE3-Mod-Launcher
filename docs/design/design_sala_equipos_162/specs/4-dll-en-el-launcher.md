# 4. El dll nuevo dentro del launcher

Repo del launcher, cuando la parte 3 esté probada con el juego. Archivos: `Assets/LanHelper/`, `Services/Multiplayer/LanHelperService.cs`, `Services/Multiplayer/LanAutoStartArgs.cs`, `Controls/MultiplayerTab.LanHelper.cs`, `Controls/MultiplayerTab.xaml.cs` (`BuildMultiplayerLaunchArgs`).

1. **El archivo.** Cambia `avifil32.dll` y sigue `Assets/LanHelper/README.md`: el SHA-256 nuevo en `CurrentSha256`, y el de ahora **se queda** en `KnownSha256`. Sin eso, las copias ya instaladas cuentan como de otro programa y no se actualizan nunca. Guarda el archivo viejo como fixture.
2. **Los argumentos**, en `LanAutoStartArgs.For`:
   - ` uhcLanTeam=N`, solo en una sala por equipos competitiva, con el equipo que el servidor congeló al empezar (`_countdownTeams`), no el que se ve en la lista.
   - ` uhcLanSlots=N`, solo el anfitrión y en cualquier tipo de sala: las plazas de la sala, observadores incluidos. Si en la parte 3 se vio que basta con el perfil, va al lado de `EnsureLobbyRecordGame` y este argumento no existe.
   - Con la entrada automática apagada no va ninguno, como hoy.
3. **Avisar a la sala.** `set_lan_auto` lleva `team: true` solo si el juego puede entrar solo, el interruptor está encendido y lo que está instalado es **este** dll. Una copia vieja (`Outdated`) o un mod que trae el suyo (`EnabledByMod`) manda `false`: nadie sabe si pone el equipo.
4. **Los textos** de la parte 2, sección D, ya están. Con esto empiezan a salir los verdes.
5. **«Partida lanzada…»** no cambia.

## Pruebas

`LanAutoStartArgsTests`: anfitrión y unido, con y sin equipo, 2 a 8 plazas, con observadores, casual, y todo apagado. `LanHelperServiceTests`: una copia de la versión anterior se reconoce como nuestra y se actualiza. `RoomLanEntryViewTests`: cuándo se avisa que pone el equipo.

Actualiza la sección de `LanHelper` en `.claude/rules/mp-rooms-lobby.md`.
