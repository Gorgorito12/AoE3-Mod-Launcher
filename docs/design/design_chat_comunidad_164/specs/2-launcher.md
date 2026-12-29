# 2. El launcher

Leído en `9b5b391`. Rutas dentro de `WarsOfLibertyLauncher/`.

## A. El chat sigue lo más nuevo

Vale para los tres: el global, el de la sala y el privado. Los tres usan `Controls/ChatSelection.cs`, así que se hace ahí, una vez.

| Dónde estás | Qué pasa |
| --- | --- |
| Abajo | Sigue cada mensaje nuevo, como hoy |
| Subiste a leer, y llega algo | No te mueve. Sale «3 mensajes nuevos ↓» |
| Subiste, y no llega nada | Sale una flecha redonda para volver abajo |
| Envías un mensaje | Baja siempre |

Además, **siempre se abre abajo**: al iniciar, al volver de Jugadores, al desplegarlo y al cambiar el tamaño de la ventana o del texto.

**Hoy**

- El global y el de la sala bajan con cada línea, aunque estés leyendo arriba. El privado ya lo respeta (`SocialWindow.Receive`, con 40 px de margen).
- `ShowPanelTab` esconde el chat al ir a Jugadores. Lo que llega mientras tanto pide bajar con el chat sin medir, y al volver puede quedarse corto. **Es lo que parece por el código; no está comprobado con el launcher abierto.** Escribe primero la prueba que lo repita.

**Cómo**

- `ChatSelection` recuerda si está siguiendo. Solo lo cambia un movimiento de la persona: un `ScrollChanged` con `VerticalChange` y sin cambio de alto. Sigue si le faltan 12 px o menos.
- Si está siguiendo y cambia el alto del contenido o el del hueco, vuelve abajo. Eso cubre todos los casos de «se abre abajo».
- Separa dos cosas que hoy son la misma llamada: «llegó un mensaje» (cuenta si no está siguiendo) y «ve al final» (tu propio mensaje, el aviso, la flecha).
- Tu mensaje del chat global vuelve del servidor como una línea más: se reconoce con el `own` de `HandleGlobalChatLine`.
- Con texto seleccionado se queda quieto, como hoy, y lo que llega se cuenta.
- No cuenta a los bloqueados ni las líneas de la carga inicial.
- **Al quitar líneas viejas** (200 en el global, 500 en la sala), si estás leyendo arriba, resta lo que medían para que el texto no salte.
- El número del chat plegado sigue como está.

**Cómo se ve**, encima de la lista y sin moverla:

- El aviso: centrado, a 8 px del borde de abajo, 28 de alto, radio 14, el azul de los botones principales, letra blanca de 12 en seminegrita y una flecha de 13.
- La flecha: 30 × 30, a la derecha, fuera de la barra, fondo `#1A2C48` y borde `#4D82AFFF`.
- Son botones: se llega con Tab. Nunca salen los dos.

## B. La foto y el nombre abren el menú

En el chat global, la foto (con su insignia) y el nombre; en el de la sala, el nombre. Un clic abre el menú de `PersonMenu`: enviar un mensaje, ver perfil, agregar, bloquear, y lo de la sala cuando toca.

- **La foto y el nombre son un solo botón.** Al pasar por cualquiera de los dos se encienden los dos, y el espacio entre ellos también cuenta. La hora y «Reply» quedan fuera.
- Que sea un `Button`: `ChatSelection.IsControl` ya deja pasar los botones. Un `Border` no recibiría el clic, porque el panel toma el mouse para seleccionar.
- Se cuelga con `HangMenu`, pero alineado a la **izquierda** de la foto. Hoy solo sabe alinear a la derecha.
- Clic derecho en la foto o el nombre, el mismo menú. Sobre el texto sigue el de copiar y traducir.
- Al pasar, a la vez: un aro de 2 px `#5AA2F5` en la foto, y el nombre subrayado y en blanco.
- **El aro no se corta.** La foto está pegada al borde izquierdo de la lista, y un `ScrollViewer` recorta lo que se sale. Mete 6 px de espacio a la izquierda dentro de la lista y quítalos por fuera, para que los mensajes no se muevan de sitio.
- En tus mensajes abre tu perfil.
- Sin amigos en el servidor (`_social == null`), abre el perfil.
- Con el teclado, una sola parada por mensaje, con el aro alrededor de los dos. En la sala, el nombre.
- Las líneas seguidas de la misma persona no repiten nada, como hoy.
- El nombre para el lector de pantalla es `FrMoreFor`.

## C. La insignia de quien no está

`ChatAuthorBadge` busca en `_globalOnlineUsers`. Agrega un segundo lugar: los autores que manda el servidor (`authors` en `global_state`, `author` en una línea), leídos igual que un conectado.

- Primero la lista de conectados, luego ese.
- Quien estaba y se va se guarda ahí, para que no pierda la insignia si el chat se vuelve a dibujar.
- Esos autores **no** entran en Jugadores, ni en las menciones, ni en el número de conectados.
- Con un servidor que no los mande, queda como hoy.

## D. La guía de insignias, solo desde Clasificación

Hoy la abre un clic en casi cualquier insignia, y tapa el clic del perfil. Se queda en:

- la página Clasificación (`MultiplayerTab.Ranking.cs` y `RankingPodium.cs`);
- «Cómo funcionan los rangos», en el menú de tu cuenta.

En el resto la insignia deja de tener clic propio y vale lo que valga su recuadro: salas, sala abierta, Partida rápida, chat, Jugadores, la clasificación pequeña de Salas y torneos. **El texto al pasar el mouse se queda** en todas. En las filas de sala y en Jugadores, la insignia abre el perfil igual que la foto.

`opensGuide` e `inLobby` quedan sin uso: quítalos si nada más los necesita.

## E. El recuadro del jugador, entero

`BuildPersonBox` (`MultiplayerTab.RoomOpen.cs`). Hoy solo abren el perfil la foto y el nombre.

- Todo el recuadro abre el perfil: insignia, corona y número incluidos.
- Al pasar: fondo `#335AA2F5` y borde `#8C5AA2F5`.
- Clic derecho, el menú del jugador.
- Se llega con Tab y se abre con Enter.
- En «Libres ahora», el botón «Invitar» sigue siendo suyo; el resto del recuadro abre el perfil.
- El clic no abre ni cierra la fila de la sala.

## F. La clasificación de Salas

`BuildStripLeaderboardRow`. Cada fila abre el perfil de ese jugador, y la tuya, el tuyo. Clic derecho, el menú. Al pasar, un borde fino `#998CBCF5` y un poco más de luz.

La fila mide lo mismo y no recorta nada: el brillo de Soberano sale de ella a propósito.

## G. La actividad de la comunidad, al iniciar

La captura del documento enseña el bloque ya cargado, así que el fallo exacto **no está confirmado**. Leyendo el código hay cuatro cosas que lo pueden causar:

1. `RefreshActivityStripAsync` apunta la hora en `_activityFetchedUtc` **aunque la petición falle**. Si falla la primera, no se vuelve a intentar en un minuto. El comentario de al lado dice lo contrario.
2. Con un fallo, `_communityStats` pasa a `null` y borra lo que ya estaba en pantalla.
3. Mientras carga no se ve nada, y si falla desaparecen las partidas y la clasificación sin decir por qué.
4. Las banderas: si todavía no se sabe dónde está instalado el mod, o si otra página lo está leyendo, `EnsureRankingCivArtAsync` no repite. Como `ActivityPaintKey` no cambia, siguen faltando hasta que cambie algún dato.

**Queda así**

- Un fallo no borra nada. Se reintenta a los 5, 15, 30 y 60 segundos, y después cada minuto. Con `rate_limited`, directamente al minuto.
- La última respuesta buena se guarda en disco y se pinta al abrir, mientras llega la nueva. Si el archivo está dañado, se ignora. Al cerrar sesión se borra.
- Sin nada guardado: tres filas grises mientras carga.
- Sin nada guardado y con fallo: en la tarjeta de partidas, el aviso con «Reintentar ahora». Sustituye al que hoy sale en Horas punta.
- Las banderas se vuelven a pedir cuando se conoce la carpeta del mod y cuando termina quien las estaba leyendo.
- Cada fallo queda en el registro con su motivo, como hoy.

## H. Amigos y la campana, más visibles

Los dos botones de la barra de arriba: `NotificationBellButton`, `BarTileBadge` (`Styles/Buttons.xaml`) y `DressBarTile` (`MainWindow.Social.cs`). Hoy se ven igual haya algo o no, y solo cambia un número en un círculo azul.

| Estado | Fondo | Borde | Brillo | Número |
| --- | --- | --- | --- | --- |
| Nada pendiente | `#1782AFFF` | `#3382AFFF` | no | no |
| Algo pendiente (`news`) | `#6B2F7FE0` | `#BF5AA2F5` | azul, 12 px, `#802F7FE0` | blanco sobre rojo `#E5383B` |
| Al pasar o abierto | como hoy, `#29FFFFFF` encima | el que tenga | el que tenga | el que tenga |

- Al leerlo todo, vuelve a quedar tranquilo.
- El icono y la palabra van en blanco con algo pendiente, como hoy.
- El tamaño, el punto verde con los conectados y la palabra «Amigos» no cambian.
- El brillo va en un borde aparte, **detrás** del botón: un `DropShadowEffect` sobre el botón emborrona la letra. Con «Efectos y animaciones» en «Reducidos», sin brillo.
- Cuando llega algo, el icono de Amigos se mueve una vez, igual que ya hace la campana (`PulseNotificationBell`). Nada se queda moviéndose.
- El número rojo es solo para estos dos. En el resto del launcher el rojo sigue siendo para borrar o para un fallo.

## Textos

| Clave nueva | Inglés | Español |
| --- | --- | --- |
| `ChatNewOne` | 1 new message | 1 mensaje nuevo |
| `ChatNewMany` | {0} new messages | {0} mensajes nuevos |
| `ChatToNewest` | Go to the newest | Ir a lo más nuevo |
| `MpActivityLoadFailed` | Couldn't load the matches | No se pudieron cargar las partidas |
| `MpActivityRetryIn` | Trying again in {0} s | Se vuelve a intentar en {0} s |
| `MpActivityRetryNow` | Try now | Reintentar ahora |

## Pruebas

- **`ChatSelectionTests`**: abajo sigue; arriba no se mueve y cuenta; al bajar, el número se borra; tu mensaje baja; escondido, crece y al enseñarlo queda abajo; al quitar líneas viejas no salta; con selección, espera.
- **Insignias del chat**: conectado, desconectado con `authors`, y sin `authors`.
- **`RoomBadgesTests` y `RankBadgeContextTests`**: fuera de Clasificación, ninguna insignia abre la guía. `design_conexiones_168` agrega después dos excepciones: la cabecera del perfil y la de una conversación de Amigos. Es probable que alguna prueba de hoy pida lo contrario: dímelo antes de cambiarla.
- **Actividad**: los tiempos de reintento en una función pura; un fallo conserva lo anterior; un archivo dañado no rompe nada.
- **`CompactRoomsLayoutTests`**: las filas miden lo mismo.
- **Los botones de la barra**: con algo pendiente y sin nada, abierto y cerrado, y que el número se vea con uno, dos y tres caracteres.

A mano: español e inglés, 900 × 620 y 1280 × 1010, texto al 125 %, solo con el teclado, y abrir el launcher sin internet y conectarlo después.

Actualiza `.claude/rules/mp-rooms-lobby.md` (chat, `ChatSelection`) y la parte de insignias donde diga que un clic abre la guía.
