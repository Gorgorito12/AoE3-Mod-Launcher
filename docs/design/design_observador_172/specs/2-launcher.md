# 2 · Launcher

Proyecto `WarsOfLibertyLauncher/`, leído en `e0815f2`. Los números de línea son aproximados. Los textos nuevos van en español e inglés.

La **A** no necesita nada del servidor. La **B** necesita `1-servidor.md` desplegado.

---

# A · Los cuatro arreglos

## A1 · La entrada automática sale siempre

`Controls/MultiplayerTab.LanHelper.cs`.

**La causa.** `OpenLobbyWindow` encola `MaybeOfferLanHelper` una vez (~15713). Pero la ventana se abre con la sesión en `Joining`, y `JoinLobbyAsync` no pone `CurrentLobbyId` hasta que contesta el servidor y se abre el socket. Si la cola se vacía antes, `lobbyId` es null, sale en el primer `return` y nadie la vuelve a llamar. `_roomLanEntry` se queda en `Unknown`, la tarjeta en `Hidden`, y no hay ni franja ni pregunta.

La segunda causa es segura y fácil de repetir: `HandleLobbyWindowClosed` devuelve `_roomLanEntry` a `Unknown`, pero no borra `_lanHelperCheckedLobby`. Al salir y volver a entrar en la misma sala, se da por revisada.

**Lo que hace falta:**
- Revisar cuando la sala ya se conoce: con el primer `room_state` de esa sala, además de al abrir la ventana.
- Borrar `_lanHelperCheckedLobby` en `HandleLobbyWindowClosed`.
- Si `_matchPhase` no es `Lobby`, no preguntar, pero **sí** leer el estado y pintar la franja.
- La pregunta sigue saliendo una vez, y nunca encima de una cuenta atrás.

**La franja, para quien observa:** el mismo sitio y los mismos estados. Cambia la frase corta cuando está encendida: «Tu juego entra solo, después de los jugadores.» En una competitiva: «Siempre activa en las competitivas: tu juego entra solo, después de los jugadores.»

**Pruebas:** entrar con el servidor lento (que la cola se vacíe antes de que haya sala), y entrar, salir y volver a entrar. Las dos tienen que fallar antes del arreglo.

## A2 · Las dos cuentas

`StartCountdown` y `UpdateCountdownTick` (`MultiplayerTab.xaml.cs`, ~16175 y ~16273).

**Los tiempos no cambian:** los jugadores a los 5 s, quien observa 12 s después. Solo cambia lo que se ve.

| | Número | Título | Debajo |
| --- | --- | --- | --- |
| Primero | 5 a 1 | La partida empieza en {0} segundos | Primero se abre el juego de los jugadores y después el tuyo. |
| Después | 12 a 1 | Tu juego se abre en {0} segundos | Los jugadores están entrando. Quien observa entra de último. |

- El chat, a quien observa: «La partida empieza en {0} segundos. Tu juego se abre {1} segundos después, para que entres de último.» Los números salen de la duración del servidor y de `ObserverOpensLaterMs`, no escritos a mano.
- Para los jugadores, el número, el título y el chat quedan como hoy.
- En la competitiva por equipos va en `TeamCountdownOverlay`. `RenderTeamCountdown` hoy le pone «Elijan estos equipos en el juego» y nada debajo. Queda «Elige el equipo {0} en el juego», con el motivo debajo, y el rótulo pasa de «ABRIENDO EL JUEGO DE LOS JUGADORES» a «TU JUEGO SE ABRE DE ÚLTIMO».
- Mientras corre la segunda cuenta, los jugadores dicen «Entrando» en su fila.
- Cuida los plurales: «1 segundo».

## A3 · Dice que observas

**La franja de Salas** (`QuickCardView.cs`, caso `Inside`, ~180; los datos salen de `QuickCardFactsNow`). Añade a `QuickCardFacts` si quien mira observa.

| | Título | Debajo |
| --- | --- | --- |
| Esperando | Observas la sala de {0} | {0} empieza la partida. Tú no te marcas listo. |
| Esperando, competitiva | Observas la sala de {0} | Empieza sola cuando estén listos. Tú no te marcas listo. |
| Cuenta atrás | Observas la sala de {0} | Va a empezar: tu juego se abre en {1} segundos. |
| En partida | Observas la partida de {0} | Tu juego está abierto como observador. |

El icono del mod lleva un ojo en la esquina.

**La fila de la lista:**
- La etiqueta «Estás dentro» pasa a «Observas», con el ojo (`RoomRows.cs`, ~698). `RmLineInside`, en la fila abierta, tiene el mismo problema.
- **Quién observa sale junto a los jugadores**, después de una raya, con un ojo en la foto. Cada plaza libre es un círculo punteado con el ojo. Debajo: `2/2 · 1 observa`, `4/4 · 1 observa, cabe 1 más` o `2/2 · se puede observar`.
- `RoomPeople.Of` los descarta (`m.Role != "spectator"`). Hay que guardarlos aparte: `Players`, `Seated` y `Free` no cambian. El servidor ya los manda con su papel (`listMembers.ts`). `WithRoster` también: la sala propia se pinta con lo que dice su ventana.
- Con un servidor que no manda los miembros, se cuentan sin foto (`SpectatorsPresent`).
- Se quita la etiqueta «Observadores 1/1» (~725), que diría lo mismo.
- **Una sala llena de verdad**, sin sitio para jugar ni para observar, hoy dice «Llena» sin botón y la campana está dentro de la fila abierta. El aprobado es un botón «Avisarme» en la fila, con la campana que ya existe (`RoomAlertKind.SeatFrees`, `DressTellMe`). La sala se queda en su grupo de hoy.

**El pie** (`RoomFooterState.Evaluate`):
- En `InGame`, con `Watching`: título «Observas la partida», y debajo «Tu juego está abierto. El resultado lo envían los jugadores: aquí te avisamos cuando termine.» El botón es «Salir de la sala», no «Salir de la partida».
- En `GameClosed`, con `Watching`: quien observa no manda resultado. Revisa el texto y que pueda volver a abrir su juego.
- En una competitiva que espera, el texto de hoy dice «{0} empieza la partida», y ahí empieza sola: «Observas: no juegas ni te marcas listo. La partida empieza sola cuando {los dos, los cuatro, los seis} estén listos.»

**Su fila en la sala** (`MemberState`, ~3800): «Observa», y durante la partida «Observa la partida» en verde. Hoy dice lo mismo siempre.

**El aviso de los equipos.** Una línea dentro del panel, encima de «Observadores», cuando hay alguien observando:
- Quien observa: «En el juego, elige el equipo {0}. Los jugadores también eligen el suyo.»
- Un jugador: «Hay un observador: en el juego, elige el equipo {0}.» En la competitiva por equipos se añade «Si alguien queda en otro, la partida no cuenta.»
- En una casual por equipos sin equipo marcado: «… elige el equipo 1 o el 2.»

El número sale de `PickTeamWithObservers` / `ObserverTeams.For`. No lo calcules otra vez. En la competitiva por equipos ocupa el sitio de `BuildTeamNotice`, para que no salgan dos. La línea del chat al empezar se queda.

**«Para que cuente»**, a quien observa: «Que observes no cambia nada: cuenta igual para el ELO de quienes juegan, y tú no ganas ni pierdes puntos.»

## A4 · Con qué copia juegas

Hoy `RenderRoomPanel` (~5035) escribe `RoomCopyText`, pero vive en el `Grid Visibility="Collapsed"` de `LobbyWindow.xaml` (~661). Pasa a `RoomVersionChip` y quita lo que ya no se use.

- **Una sola copia:** la pastilla queda como hoy.
- **Varias:** «Wars of Liberty 1.2.0e | Copia **WoL normal** ⌄». Al pulsarla se abre la lista. Vale para el anfitrión, los jugadores y quien observa.
- Los nombres salen de `BuildCopyInfo`, que ya distingue dos carpetas que se llaman igual.

Cada copia dice su nombre, su versión, su carpeta y una línea:

| Parte | De dónde |
| --- | --- |
| Con o sin modo observador | Algún mapa de `RM4` contiene `if (rmIsObserverMode() == true) {`. El original trae `if (false == true) {` (`things-new`, `wol-fixes/observer/observer_maps.py`). Es lectura: no se escribe nada. Solo en Wars of Liberty |
| Entrada automática lista o sin preparar | `LanHelperService.Probe` con el ejecutable **de esa copia**. El DLL va en cada carpeta |

**Al elegir otra:**
1. Calcula la huella de esa copia **antes** de cambiar. Si no es la de la sala, sale apagada con «Otra versión: no sirve para esta sala.» El servidor solo la compara al entrar, así que nadie más lo va a detectar.
2. Cambia con `_switchActiveCopy`, que ya avisa si hay una operación en curso o el juego está abierto. Trabaja sobre el mod activo: comprueba que sea el de la sala.
3. Vuelve a pasar por A1 con la carpeta nueva. Si ya aceptó la entrada automática una vez, se prepara sola, como al entrar. En el prototipo sale «Preparar» para poder enseñarla.
4. Solo se puede con la sala esperando. Con la cuenta atrás o la partida, la pastilla queda sin flecha.

Para el anfitrión es igual: solo copias con la misma huella. Cambiar a otra versión sería otra sala.

---

# B · La plaza y el permiso

Necesita que `room_state` traiga `room_roles: true`. Sin eso, la sala queda como después de la A.

- Añade `room_roles` a `LobbyWebSocket.HelloFeatures`.
- `member_role` cambia `Role`, `Team` y quita `Ready`. Después, lo mismo que en `HandleMemberReady`: repintar y `MaybeAutoStartOnAllReady`.
- Si el que cambió eres tú, también cambian el pie, la franja de Salas, la entrada automática y lo que le dices a la sala (`TellRoomLanEntry`).
- En el chat: «{0} pasó a observar.» y «{0} pasó a jugar.»

## B1 · La plaza se pulsa

`AddObserverGroup` (~3651) hoy no dibuja nada si no hay nadie observando. Ahora el grupo sale siempre que se pueda observar en esa sala:

| Caso | Qué sale |
| --- | --- |
| Hay plaza y juegas | «Plaza libre para observar · Dejas tu lugar de jugador» y «Observar». Por equipos: «Dejas tu lugar en el equipo {0}» |
| No hay plazas | «No hay plazas para observar · {0} puede abrir una para ti» y «Pedir permiso» |
| Están ocupadas y cabe otra | «La plaza está ocupada · {0} puede abrir otra» y «Pedir permiso» |
| Ya hay dos, o la sala tiene 8 | Solo quién observa, sin botón |
| Eres el anfitrión | La plaza libre, sin botón |
| Torneo o partida rápida | Como hoy |

- **Toda la fila se pulsa**, no solo el botón. Con Tab y Enter también.
- Quien observa ve igual el lugar libre para jugar, con «Jugar». En la competitiva por equipos sale en el equipo que tenga hueco, y manda ese `team`.
- El grupo no cambia de alto al pulsar: no puede moverse lo que está debajo del ratón.
- Pulsar bloquea la fila hasta la respuesta. Un rechazo se dice en el chat, como los de los equipos.

## B2 · El permiso

**Quien pide:** «Le pediste permiso a {0} · Espera su respuesta 0:27» y «Retirar». Si dice que no: «{0} prefiere que juegues». Si se acaba el tiempo: «{0} no respondió». En los dos casos puede volver a pedirlo, cuando el servidor lo deje.

**El anfitrión** lo ve dentro de «Observadores», en azul, con la foto: «{0} pide observar. Si aceptas, deja su lugar de jugador y se abre una plaza para observar.», el tiempo, «No» y «Aceptar». Por equipos: «deja su lugar en el equipo {1}».

- Con varias peticiones, una a la vez y la más antigua primero.
- Si la ventana no está delante, avisa como cuando te piden cambiar de equipo (`FlashRoomIfAway`).
- Al aceptar llega `room_settings_changed`, y `TakeRoomSettings` escribiría en el chat que la sala cambió de tipo. Aquí basta con «{0} abrió una plaza para observar.»
- El mismo mensaje pone `_roomChange` a los demás, como si hubiera que volver a marcarse listo. Aquí no: viene con `ready_cleared: false`.

---

# Pruebas y reglas

- Las que cubren esto hoy: `RoomLanEntryViewTests`, `LanHelperServiceTests`, `ObserverTeamsTests`, `RoomFooterStatesTests`, `QuickCardViewTests`, `RoomActionRuleTests`, `RoomTeamNoticeTests`, `RoomFormatTests` y `EarlyHostLaunchTests`.
- Las salas de muestra (`--demo-room=…`, `RoomDemoData`) necesitan un caso de quien observa por cada tipo de sala, y uno del permiso a cada lado.
- **Sin nadie observando, la sala, los argumentos y el perfil quedan exactamente como hoy.**
- `.claude/rules/mp-rooms-lobby.md` dice «There is no changing role inside». Cámbialo al terminar la B.
- En la casual 1v1 mínima (900 × 600) la columna izquierda ya se desplaza: comprueba que «Observar» se alcance.
