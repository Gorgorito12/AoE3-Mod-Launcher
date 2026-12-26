# 3. El dll: cada quien en su equipo, y los huecos abiertos

Repo `things-new`, comparado con `ff1bacb`. Archivo principal: `src/features/lanautostart.cpp`.

Hoy `lanAutoStart` llega hasta crear la partida LAN o conectarse, y ahí se detiene. Falta el paso siguiente, ya dentro de la sala del juego.

**Antes de empezar:** el archivo que usa el launcher es `avifil32.dll`, target `LanHelper`, con `src/lanhelper.cpp`. En `main` de GitHub **no están ni ese archivo ni ese target** (solo `UHC` y `EngineExt`). Deben de estar en tu PC sin subir. Búscalos primero: sin ellos no se puede compilar.

## Qué tiene que hacer

Dos argumentos nuevos en la línea de comandos, con la misma sintaxis que `uhcLanRules=N`:

| Argumento | Quién lo recibe | Qué hace |
| --- | --- | --- |
| `uhcLanTeam=1` o `2` | Todos, también el anfitrión | Pone **a este jugador** en ese equipo |
| `uhcLanSlots=2` a `8` | Solo el anfitrión | Deja la partida con exactamente esos huecos abiertos |

**Reglas**

- **Nunca toca el equipo de otro jugador.** Aunque el anfitrión pudiera, no lo hace.
- El anfitrión abre los huecos en cuanto existe la sala, antes de que lleguen los demás. En un 3v3, seis. Si la partida anterior dejó huecos cerrados o con IA, quedan abiertos; si dejó de más, se cierran.
- Quien se une espera a tener su hueco y entonces pone su equipo.
- Lo hace **una vez**, lee el valor de vuelta y termina. Si no quedó, lo intenta de nuevo unas pocas veces durante unos segundos y lo escribe en el registro. No se queda vigilando.
- **Si el jugador ya eligió equipo a mano, o ya está en «Ready», no lo toca.**
- Si se sale de la sala o entra al juego, se detiene.
- Sin esos argumentos, todo funciona como hoy.
- Un valor fuera de rango se ignora y se anota, como hace `uhcLanRules`.

## Lo que ya se sabe del juego

De `docs/engine-symbols.md` y de las features que ya tocan esa sala (`randomciv.cpp`, `lobbydecks.cpp`):

- La página de la sala guarda sus ajustes en `[page+538h]` y el hueco local en `[page+544h]`.
- Los ajustes de cada hueco empiezan en `52h + 18h·hueco`: +0 nombre, +3 color, +4 civilización, +5 tipo, +15 «Ready».
- Leer un entero: `0xA2639F`. Escribirlo: `0xA26321`, que además lo manda a todos.
- La tabla de ajustes está en `0xD840E4`, 88h por entrada, con el nombre en UTF-16. El número de la entrada es su ID.
- El manejador de clics del hueco, `0x776702`, ya atiende el control del equipo.
- En la lista de equipos de un jugador (`teams.cpp`, `FUN_007A0628`), el equipo 1 vale 0, el 2 vale 1 y «?» vale -1. En las grabaciones, `gameplayerNteamid` vale -1 cuando nadie lo tocó, así que parece la misma numeración.

## Lo que hay que averiguar antes de escribir código

1. **El ID del equipo de un hueco.** Búscalo en la tabla por su nombre; en las grabaciones sale como `gameplayer1teamid`. Sigue lo que hace el clic en `0x776702` y haz lo mismo.
2. **Los valores del tipo de hueco**: abierto, cerrado, IA. Solo se sabe que 1 es IA.
3. **Si quien se une puede cambiar su equipo** con esa escritura, o si el juego se lo pide al anfitrión.
4. **Si los huecos se pueden abrir sin el dll.** Al crear la partida, el juego copia los últimos ajustes que guardó en `MultiplayerGameSettings` del perfil (`0x704D7E`); así marca hoy el launcher «Record Game». Prueba a escribir ahí `gamenumplayers` y los tipos de hueco. **Si funciona, es mejor**: sirve también para quien no tenga el dll, y `uhcLanSlots` sobra. Dime qué salió antes de elegir.
5. **Con Wars of Liberty.** Las notas dicen que su `UHC.dll` cambia las clases de la página y de los huecos por otras suyas (`MPGameSetupPage`, `MPPlayerSlot`). Hay que comprobar que las direcciones de arriba valen también ahí, porque es el mod principal. Si no se reconoce la página, no hagas nada y anótalo.

Si algo no se puede hacer de forma segura, para y dímelo. Es preferible que el jugador elija a mano a que el dll escriba donde no debe.

## Cómo comprobarlo

Con el juego de verdad, en Wars of Liberty y en el juego base:

1. El anfitrión solo, con `+uhcLanHost uhcLanSlots=6 uhcLanTeam=1`: seis huecos abiertos y él en el equipo 1.
2. Lo mismo después de una partida de 2 y después de una de 8 con IA.
3. Dos juegos: quien se une con `uhcLanTeam=2` queda en el 2, y el anfitrión lo ve.
4. Quien se une sin el argumento no cambia nada, y nadie le cambia el equipo.
5. Quien se une cambia su equipo a mano enseguida: se respeta.
6. Una partida de cuatro, con su grabación: los equipos de la cadena de preparación son los de la sala.
7. Sin argumentos, el juego se comporta como hoy.

Cada dirección nueva entra en `VerifyAll`, como las demás. Actualiza `docs/how-it-works.md`, `docs/engine-symbols.md` y el README de la feature, y sube la versión.
