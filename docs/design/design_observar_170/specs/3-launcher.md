# Observar · launcher

Leído en `0586b48`. La **A** es para observar en el juego. La **B** espera a la prueba de lectura.

## Lo que hay hoy

- Los observadores existen, escondidos en el modo desarrollador: `ObserversUnlocked` (`MultiplayerTab.xaml.cs`), `_observersUnlocked` y `MaxObservers = 2` (`CreateLobbyDialog.xaml.cs`).
- `RoomPlayers()` separa a los jugadores (`MultiplayerTab.RoomTeams.cs`).
- `HostedGameSettings` escribe en el perfil del anfitrión los asientos, la grabación y «Free for All».
- `LanAutoStartArgs` pasa `uhcLanHost`, `uhcLanJoin`, `uhcLanRules` y `uhcLanTeam`.
- `RoomAlerts` es «Avisarme». La regla de `mp-rooms-lobby.md` dice que la partida de un amigo nunca ofrece verla: **esa regla cambia con la B.**

## A. Observar en el juego

### A1. Arreglar la cuenta

`MatchContext.Capture` recibe `_roomMembers.Keys`: tiene que recibir solo a los jugadores. La grabación sí trae al observador, así que al leerla hay que saber quién lo era y apartarlo **antes** de contar jugadores, equipos y ganador. Usa la grabación del paso 0 como prueba, no una inventada.

### A2. El botón «Observar»

En tu fila de Jugadores. Abre dos opciones (`02-elegir-como-observar.jpg`):

| Opción | Texto | Al lado |
| --- | --- | --- |
| En el juego | Ves la batalla completa, sin retraso. Entras con los jugadores, desde el principio. | 1 de 2 |
| Desde el launcher | Ves el mapa y los datos, con 3 minutos de retraso. Tu juego no se abre. | 1 de 10 |

La que no se puede va apagada y dice por qué. Hasta que exista la B, la segunda no sale, y el botón pasa a observar en el juego directamente.

**En un mod sin mapas de observador** no sale «En el juego». Cada mod dice los suyos en el catálogo: la lista de mapas y la de resoluciones. Hoy, solo Wars of Liberty con el paquete puesto.

### A3. La sala

- **Jugadores** arriba. **Observadores** abajo, en dos grupos: «En el juego · 1 de 2» y «Desde el launcher · 1 de 10 · 3 min de retraso».
- Tu ficha lleva «Cambiar», que ofrece la otra forma. Para volver a jugar: «Jugar» en el hueco, o «Quiero jugar» en el pie.
- Quien observa no tiene «Estoy listo». Nadie lo espera.
- Se va lo de «Van aparte de las plazas» al crear la sala: los lugares se ajustan solos.

El pie:

| Caso | Título | Debajo |
| --- | --- | --- |
| Todo bien | Entras con ellos cuando empiece | Los jugadores van primero y tú en el último puesto. |
| Falta algo | Te falta una cosa | Si no está al empezar, la sigues desde el launcher. |
| Cuenta atrás | Abriendo el juego | Entras después de los jugadores. Tarda unos 12 segundos más. |
| En partida | Observas en el juego | Cuando termine, el resultado sale aquí. |

Sin la B, el segundo caso dice: «Si no está al empezar, te quedas en la sala.»

### A4. La revisión

La hace el launcher de quien observa, al elegir y otra vez al empezar. Solo se enseña lo que falla, con su botón (`03-en-el-juego-falta-algo.jpg`):

| Qué | Cómo se sabe | Si falla |
| --- | --- | --- |
| El mapa | El de la sala está en la lista del mod | «Este mapa no admite observadores», y lo cambia el anfitrión |
| La resolución | `GameOptions` del perfil (busca ahí el nombre del ajuste) | «Cambiar a 1920 × 1080», la mayor compatible que quepa en su pantalla |
| La interfaz minimizada | `optionminimizedui` en `GameOptions` | «Activar» |
| El nombre | Solo ASCII | Lleva a cambiarlo. **También el de los jugadores**: uno solo deja el mapa sin panel |

Los cambios en su perfil se deshacen al terminar la partida. Recuerda que `GameOptions` se comparte entre mods (`GameSettingsSync.SharedSections`): que no se cuele en los demás.

### A5. El mapa

El anfitrión lo elige en Ajustes de la sala (`18-el-mapa.jpg`), y el launcher lo escribe en su perfil, como los asientos. Con alguien observando en el juego, solo se pueden elegir los compatibles. Si el elegido no lo es, se avisa y **no se puede empezar**.

Dentro del juego el anfitrión todavía puede cambiarlo a mano. Mira si se puede saber al terminar, por la grabación, y dilo en el registro.

### A6. Al empezar

En el perfil del anfitrión: los asientos (jugadores más observadores que pasaron la revisión), el mapa y la casilla «Observer mode», que se **quita** cuando no hay observadores. El nombre de esa casilla en el perfil lo confirma `2-dll.md`, A.

El orden:
1. Entran los jugadores, con `uhcLanTeam=1` o `2`. En un 1v1 también, porque los equipos tienen que ir en orden.
2. Cuando el servidor dice que ya están, entran los observadores, de uno en uno, con `uhcLanTeam=3`.
3. Si un observador no entra en 30 s, se avisa en el chat y los demás siguen.

El anfitrión pulsa Start en el juego, como hoy.

### A7. El permiso

El chip de la cabecera (`05-permisos.jpg`): «Se puede observar», «Observar: solo en el juego», «Observar: solo desde el launcher» o «No se puede observar». Al pulsarlo, dos interruptores para quien juega; quien observa solo lo lee. Nunca se dice quién lo apagó. En una competitiva, «En el juego» empieza apagado; el prototipo lo enseña encendido para que se pueda probar.

## B. Observar desde el launcher

**No empieces hasta que la prueba de lectura salga bien y el servidor B esté desplegado.**

### B1. Quien juega

- La primera vez, una pregunta (`16-la-primera-vez.jpg`): «¿Dejas que vean tus partidas?». Una sola vez, y también en Ajustes.
- El launcher lee **solo a su jugador**, lo guarda y lo sube cuando el servidor le dice que alguien mira.
- En el pie de la sala, cuántos miran y «Dejar de compartir» (`17-mientras-juegas.jpg`).
- Nada de esto puede retrasar el resultado ni la subida de la grabación.

### B2. Dónde se entra

- En la lista, una partida empezada: «Observar» y al lado la campana de siempre. Sin permiso, «No se comparte»; con diez dentro, «Sin lugar»; en los primeros minutos, «Se ve en 2 min».
- En Amigos, la franja de encima de la conversación (`15-amigos.jpg`).

Cambia la regla de `mp-rooms-lobby.md` sobre «Avisarme».

### B3. La ventana

`09-ventana.jpg` y `10-ventana-2v2.jpg`. Tamaño 1180 × 760.

- **Arriba**, cada jugador: civilización, edad, población y puntuación. En equipos, por equipo.
- **En el centro, el mapa**: un rombo, como el minimapa del juego. Un punto por unidad y un cuadro por centro urbano, azul `#4A90E8` y rojo `#E5646C`. A los lados, unidades por tipo y recursos sin gastar.
- **A la derecha**, la gráfica y «Lo que ha pasado» o el chat.
- **Abajo**, la línea de tiempo: pausa, retroceder y «Ir a lo último». Pulsar un momento de la lista o de la gráfica lleva ahí.

El fondo del mapa puede ser el del minimapa de ese mapa, si el mod lo trae. Si no, un fondo liso.

| Caso | Qué se ve |
| --- | --- |
| Primeros 3 minutos | Una cuenta atrás, y por qué hay retraso (`12`) |
| Faltan las posiciones | La gráfica ocupa el sitio del mapa (`11`) |
| No hay puntuación | La gráfica enseña la población, y se llama así |
| A un jugador le falta el DLL | Su lado dice «Sin datos de Tordo» |
| Se cortan los datos | Un aviso, y lo último en gris |
| Dejan de compartirla | Un aviso, y se puede repasar lo visto |
| Terminó | «Te quedan 3 min por ver» y «Ver el final» (`13`) |

**No adelantar el resultado.** Mientras quede algo por ver, ni la ventana, ni la sala, ni la gráfica, ni la campana dicen quién ganó. Se dice al llegar al final o al pulsar «Ver el final» o «Decirme quién ganó».

**El chat.** Durante la partida, los que observan desde el launcher tienen el suyo. A quien juega no le llega nada, ni un número: lo lee al terminar.

### B4. Si no se puede leer en vivo

La misma ventana, abierta desde Historial con una partida terminada, y con lo que dice la grabación. Durante la partida solo queda «Avisarme», como hoy.

## Textos

| Español | Inglés |
| --- | --- |
| Observar · Jugar · Quiero jugar · Cambiar | Watch · Play · I want to play · Change |
| En el juego · Desde el launcher | In the game · From the launcher |
| Lugar libre · Sin lugar | Free seat · Full |
| Se puede observar · No se puede observar | Can be watched · Can't be watched |
| Un jugador no quiere observadores en el juego. | A player doesn't want watchers in the game. |
| Falta activar la interfaz minimizada | The minimized interface is off |
| {0} la sigue desde el launcher: le faltaba {1}. | {0} is watching from the launcher: {1} was missing. |
| ¿Dejas que vean tus partidas? | Let others watch your matches? |
| Ahora no · Sí, dejar ver | Not now · Yes, let them |
| Dejar de compartir · Volver a compartir | Stop sharing · Share again |
| Falta poco para verla | Almost there |
| La partida ya terminó. Te quedan {0} min por ver. | The match is over. {0} min left to see. |
| Ver el final · Decirme quién ganó | Jump to the end · Tell me who won |
| Viendo lo último · Ir a lo último | Up to date · Jump to latest |

Los demás salen del prototipo. Si ya hay una clave que dice lo mismo, usa esa.

## Lo que hay que contar a los jugadores

`PRIVACY.md`, `docs/AUDIT.md` y el README del DLL dicen hoy lo que hace. Con la A cambia poco. Con la B **salen datos de la partida del PC**: qué datos, cuándo, a dónde, cuánto se guardan y cómo se apaga. Va en la misma versión, no después.

## Pruebas

- Un 1v1 competitivo con observador: participantes, equipos, ganador y puntos, con la grabación real.
- La revisión, en una clase pura: cada fallo, varios a la vez y ninguno.
- Los argumentos: los jugadores primero, `uhcLanTeam=3` solo para quien observa, y nada nuevo cuando no hay observadores.
- La casilla «Observer mode» se quita en la partida siguiente sin observadores. **Es la más importante:** si se queda puesta, el último jugador pierde su ciudad.
- B: el resultado no se escapa por ningún sitio, con el servidor diciendo ya quién ganó.
