# 1. El launcher

Escrito leyendo `78a6a27`. Lo que cambia está en `Controls/MultiplayerTab.Social.cs`, `Controls/MultiplayerTab.xaml.cs` (`RenderPlayersPanel`), `Controls/SocialActions.cs`, `Services/Multiplayer/FriendsView.cs` y `Controls/MultiplayerTab.SocialHost.cs`.

## A. El botón

En la columna de la derecha de cada fila, en lugar de elegir entre `BuildMessageIconButton` y `BuildInviteIconButton`, va siempre el mismo botón.

- **Tamaño y lugar, los de hoy:** 28 × 22, radio 5, margen `4,0,2,0`. La fila no crece.
- **Los puntos:** `SocialParts.Icon(SocialParts.MoreIcon, 14, "#DCE7F5", 3.4)`. A 14 px, con el 2.4 de la ventana de Amigos, se ven débiles.
- **Es un `Button`**, no un `Border`: se llega con Tab y se abre con Enter o Espacio. Necesita su propia plantilla, para no heredar el botón dorado.
- **Colores**, como claves nuevas en `Styles/Colors.xaml`:

| Estado | Fondo | Borde | Puntos |
| --- | --- | --- | --- |
| Reposo | `#1782AFFF` | `#3382AFFF` | `#DCE7F5` |
| Al pasar, o con su menú abierto | `#6B2F7FE0` | `#BF5AA2F5` | blanco |
| Con el foco del teclado | el que tenga | `#8CBCF5` | el que tenga |

El reposo es el de los botones de Amigos y la campana de la barra (`NotificationBellButton`). El azul, sobre el panel, da el `#1C4679` del engranaje de Amigos abierto. **Los dos son translúcidos a propósito**: el de hoy usa `MpRowHighlight`, que es opaco y no acompaña la transparencia. Son claros con alfa fijo sobre el panel, así que no van en `GlassTheme.Followers`.

- **Mientras el menú está abierto**, el botón se queda azul y la fila se marca con `#12FFFFFF` y radio 7. Así se sabe de quién es el menú.
- La fila propia sigue con «· tú» y sin botón.
- **Sin amigos en el servidor** (`_social == null`) no hay menú: ahí se queda `BuildInviteIconButton` como está.

`BuildMessageIconButton` y la cadena `DmWriteTo` quedan sin uso: bórralos si nada más los usa.

## B. Abrir el menú

Es el de `PersonMenu`, el mismo del clic derecho, que sigue funcionando.

- Se abre debajo del botón, separado 4 px, **con su borde derecho en el borde derecho del botón**. Si no cabe abajo, se abre arriba.
- Usa `PlacementMode.Custom` con las dos posiciones. Con `Bottom` y un desplazamiento, Windows lo pone al otro lado en equipos con la opción de mano derecha de los menús (`SystemParameters.MenuDropAlignment`).
- Hoy se llena en `Opened`, ya abierto. Desde el botón, llénalo **antes** de abrir, o la medida para decidir si cabe sale mal.
- Volver a pulsar el botón lo cierra. Ojo: el clic fuera ya cierra el menú, y ese mismo clic no debe volver a abrirlo.
- Escape lo cierra y el foco vuelve al botón.
- **La lista no se rehace con un menú abierto.** `RenderPlayersPanel` reconstruye todas las filas cuando alguien entra, sale o cambia de estado, y el menú se quedaría sin su botón. Déjalo pendiente y rehazla al cerrar. El número de la pestaña sí se actualiza.

## C. «Invitar a mi sala»

`FriendsView.Actions` ya la pone cuando hay sala propia y el jugador no está en partida. Falta decir por qué no sale en los demás casos. Agrega una función pura a `FriendsView` que conteste cuál de estos es:

| Caso | En el menú |
| --- | --- |
| No tienes sala, o tu partida ya empezó | Nada |
| Él ya está en tu sala | Nada |
| Está en partida | «Invitar a mi sala», apagada, con «está jugando» a la derecha |
| Lo invitaste hace menos de 60 s | «Invitado», apagada |
| Los demás | «Invitar a mi sala» |

- Va en el mismo lugar en los tres casos en que sale: antes de «Enviar un mensaje».
- **No cambies `Actions` ni `CanInvite`.** De ahí salen también el botón principal del perfil (`Main`) y la ventana de Amigos, y una invitación apagada no puede acabar siendo ese botón. La opción apagada se agrega al llenar el menú (`SocialActions.Fill`).
- **Los 60 s** son los de `InviteCooldownMs`: durante ese minuto, el launcher del otro descarta una segunda invitación sin enseñarla. Después se puede volver a invitar, como hoy. Para saberlo, guarda la hora en `MarkInvited` y bórrala en `UnmarkInvited`. `WasInvited`, que usa la ventana de Amigos, sigue igual.
- Si empieza su partida con el menú abierto, el clic avisa en lugar de enviar. `InviteFriend` ya lo hace.
- «está jugando» va en `InputGestureText`, que hoy usa letra de código porque ahí van atajos. Para esta opción usa la letra normal.

Como el menú es compartido, esto sale también en el chat, el perfil y la ventana de Amigos.

## D. Textos

| Clave | Inglés | Español |
| --- | --- | --- |
| `FrMoreFor` (nueva) | More options for {0} | Más opciones para {0} |
| `FrInvitePlaying` (nueva) | playing | está jugando |
| `FrInviteSent` (ya existe) | Invited | Invitado |
| `FrDoInvite` (ya existe) | Invite to my room | Invitar a mi sala |

`FrMoreFor` es el texto al pasar el mouse y el nombre para el lector de pantalla.

## E. Pruebas

- **`FriendsTests`**: los cinco casos de la tabla de C, con 59 y 61 s; que `Main` nunca devuelva invitar a alguien en partida; y el orden del menú.
- **Lista de jugadores**: todas las filas menos la propia tienen el botón, con sala y sin sala; sin `_social`, sigue el de invitar.
- **`ActivityPaintKeyTests`**: con un menú abierto no se rehace; al cerrarlo, sí.
- **`RoomBadgesTests`**: la fila mide lo mismo.
- `InviteTargetTests` tiene que seguir pasando sin tocarla.

A mano: ventana de 1100 × 700, texto al 125 %, español e inglés, Windows al 100 y al 150 %, los tres niveles de transparencia, «Efectos y animaciones» en «Reducidos», el último jugador de la lista (se abre hacia arriba) y solo con el teclado.

Actualiza «Friends, private messages & blocks» en `.claude/rules/mp-rooms-lobby.md`.
