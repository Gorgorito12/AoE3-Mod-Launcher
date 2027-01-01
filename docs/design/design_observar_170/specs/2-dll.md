# Observar · el DLL (`things-new`)

La fuente del DLL de ayuda, `avifil32.dll`, está en la rama `claude/lan-helper` (`997f69e`): `src/lanhelper.cpp` y `src/features/lanautostart.cpp`. No está en `main`.

El launcher la instala con permiso, una vez, y siempre está activa en las competitivas. **Se amplía esa misma.** Un DLL nuevo necesitaría otro nombre, otro permiso y otra vuelta con los antivirus.

## A. El equipo de los observadores

Hoy `uhcLanTeam` acepta 1 o 2 y cualquier otra cosa se ignora (~722). Para observar hace falta un tercero.

- `uhcLanTeam=3`: el jugador se pone en el equipo 3, con las mismas reglas de hoy: una vez, solo sobre «?», y sin tocar a nadie más.
- **El orden.** Los puestos van por orden de llegada, y el observador tiene que quedar el último. Lo decide el launcher, que hace entrar a los observadores cuando ya están los jugadores. El DLL no mueve puestos: `docs/observer-mode.md` no encontró cómo.
- Comprueba que el lobby de Wars of Liberty permite un tercer equipo con la casilla «Observer mode» puesta y las reglas normales.
- «Observer mode» la marca el launcher en el perfil del anfitrión. En `GameSettings` es el índice `37h`. En la sección de partidas de un jugador ese mismo índice se llama `gamecampaignshownhcnote`: **confirma cómo se llama en `MultiplayerGameSettings`** guardando un lobby con la casilla puesta y otro sin ella.

Versión nueva, su SHA-256, y la anterior a `KnownSha256` del launcher.

## B. La prueba de lectura

**Es una prueba, no la función.** Tiene que contestar una pregunta: ¿se pueden leer estos datos durante una partida multijugador, sin tocar el juego ni frenarlo?

**Una compilación aparte**, que no se publica ni se mete en el launcher.

### Qué leer

Todo sale de `docs/engine-symbols.md`. Los que ya están:

| Dato | Dónde |
| --- | --- |
| Tiempo de juego | `[world+108h]`, en ms |
| Jugadores | `[world+58h]`, cuántos en `[world+5Ch]`; equipo `[player+10h]` |
| Edad | `[player+50h]` |
| Población y límite | `0x45805C` y `0x4581A1`, con el jugador en ECX |
| Recursos | lista en `[player+230h]`, lectura con `0x44EFFF` |
| Unidades | `[world+0Ch]`, cuántas en `[world+10h]`; dueño `[unit+44h]`, proto `[unit+5Ch]`, posición `[unit+14h]` |

La **puntuación** no la encontré. Búscala, pero no te atasques: si no aparece, la ventana enseña la población.

### Las reglas

- **Solo leer.** No escribe un byte del juego ni engancha Direct3D.
- Solo si el launcher lo pide, con su propio argumento (por ejemplo `uhcLanWatch=1`). Sin él, no arranca nada.
- Solo en el ejecutable que se conoce, por su SHA-256. En otro, no lee nada y lo dice en el registro.
- **Solo el jugador local.** En la prueba puede leer a los dos, para comparar. En lo que se publique, nunca al rival.
- Lee en un punto seguro del bucle, no desde otro hilo mientras el juego cambia la lista de unidades.
- Cada 5 segundos. Lo deja en memoria compartida o en una tubería con nombre, de la que lee el launcher.

### Qué enseñarme

1. Un registro con los datos de una partida de 10 minutos entre dos copias (`docs/developer-guide.md`, sección 2), y al lado lo que se veía en pantalla en tres momentos.
2. **Que no se desincroniza,** con las herramientas que ya hay en el repo.
3. Cuánto tarda cada lectura, y los FPS con ella y sin ella.
4. **Cuánto ocupa** una partida de 30 minutos, comprimida.
5. Qué dice VirusTotal de esa compilación frente a la de hoy.

Con eso decido si se sigue. No empieces el servidor ni la ventana antes.
