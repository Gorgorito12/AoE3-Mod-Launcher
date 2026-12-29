# 2. Cada cosa lleva a su sitio

Leído en `9b5b391`. Rutas dentro de `WarsOfLibertyLauncher/`. Prototipo: `Todo conectado.dc.html`.

La regla es una: **lo mismo lleva siempre al mismo lugar**, esté en la pantalla que esté.

| Se pulsa | Abre | Con qué, que ya existe |
| --- | --- | --- |
| Un jugador | Su perfil | `AttachProfileLink`, `OpenProfileOf` |
| Una partida | El historial, con esa partida desplegada | `OpenHistoryMatch` |
| Un torneo | Su página | `SelectTournamentAsync` |
| Una civilización | Su ficha en Estadísticas | `OpenStatsCiv` |
| Una insignia | La guía de rangos | `ShowRankGuide` |
| Un puesto | La clasificación, en esa fila | `ShowRanking` |
| Un mod | Su página en la Biblioteca | `_openModInLibrary` |
| Un mapa | Partidas con ese mapa | Nuevo, parte I |

**Cómo se ve.** Nada cambia de aspecto en reposo. Al pasar el mouse: manita, y el texto subrayado o el fondo un poco más claro si es una fila. Todo se alcanza con Tab, abre con Enter y tiene su nombre para el lector de pantalla. El borde ámbar del prototipo es solo para señalar lo nuevo.

**Cuándo no.** Si no hay a dónde ir, no se pulsa y no lleva manita: un jugador sin id, un mod que no está en el catálogo, sin sesión iniciada, o en las vistas de ejemplo. Nunca un clic que no hace nada.

## A. El aviso de la partida puntuada (un fallo)

`NavigateToNotification` con `MatchRated` llama a `ShowHistory()`, que es `OpenProfileWindow()`: abre el perfil donde estuviera, no la partida. El aviso ya trae el id en `TargetId`.

- Abre **tu** perfil en Historial, con esa partida desplegada y a la vista. También si la ventana estaba enseñando a otro jugador.
- Si el historial todavía no cargó, la abre al llegar.
- Si ya no está entre las 50 que manda el servidor, abre el Historial sin nada desplegado.
- Un aviso guardado sin `TargetId` abre el Historial.
- Haz un solo método, «abrir la partida X en el perfil de Y», porque lo usan también las partes C y F. Ojo: `OpenProfileOf` llama a `ResetProfileChoices`, así que la partida se elige **después**.

## B. Jugadores

Hoy no se pulsan, o solo a medias:

| Dónde | Hoy | Queda |
| --- | --- | --- |
| Tarjeta de resultado, «Rival» (`MatchResultCard`) | Texto | El nombre abre su perfil. La tarjeta es estática: pásale la acción en `Actions`. `Cell` ya sabe pintar uno que se pulsa |
| El cruce elegido de un torneo (`BuildPickSide`) | Texto | Cada lado. Por equipos, cada jugador; el nombre del equipo no |
| Inscritos de un torneo | Solo desde «⋯» | La foto y el nombre. «⋯» se queda para lo demás |
| Quién organiza (cabecera del torneo) y los ayudantes | Texto | El nombre |
| «Mis equipos» (`MyTeamsWindow.MemberRow`) | Nada | La foto y el nombre |
| La lista de la sala | Solo la foto | También el nombre. Sin quitarle el clic a lo que ya hay para cambiar de equipo |

En una sala o un torneo **no** se abre la guía desde la insignia de otro: el clic es de su perfil.

## C. Partidas

- **Tarjeta de resultado:** un enlace «Ver en tu historial» abajo a la izquierda, frente a «Revancha». Solo cuando la partida ya quedó guardada y se sabe su id.
- **Un cruce terminado:** botón «Ver la partida» en su recuadro. `TournamentMatch.MatchId` ya llega. Sin id (pase directo, descalificación) no sale.
- **La mayor sorpresa del mes** (Destacados): «Ver la partida». `HighlightUpset.MatchId` ya llega.

**¿En qué historial?** En el tuyo si jugaste. Si no, en el de quien ganó; por equipos, el primero de ese lado. Si no está entre sus 50 últimas, se abre su Historial y dice, en una línea, que es más vieja de lo que se guarda.

## D. Torneos

El nombre del torneo abre su página, con ese cruce elegido si se sabe cuál es. En:

- la segunda línea de cada partida (`BuildRankingMatchRow`: Partidas y las últimas de la comunidad),
- la partida desplegada del Historial.

`MatchTournamentRef.Id` ya llega. Esa segunda línea se arma con textos seguidos: marca el nombre con un `Tag` y engánchalo como hace `LinkPlayerNames`, sin convertir la línea en botones. Si el torneo ya no existe o no lo puedes ver, un aviso corto y te quedas donde estabas.

## E. Civilizaciones

Abre su ficha en Estadísticas desde:

- las banderas de `BuildRankingMatchRow`,
- la bandera y el nombre en la partida desplegada del Historial. **En la fila cerrada no**: toda la fila es un botón que la despliega,
- las dos mitades de «La civilización del mes» (`BuildCivBody`),
- el perfil, en Civilizaciones: un enlace «Ficha» al final de cada fila. **El clic en la fila se queda como está**, que lleva a tus partidas con esa civilización.

Antes de abrirla, Estadísticas tiene que estar en el mod de esa partida, y en 1v1 o Equipos según lo que fue. Si ese mod no tiene Estadísticas, la bandera no se pulsa.

## F. «Volver»

Con tanto enlace, hace falta poder regresar.

- Después de un salto que cambia de página, sale un botón **«‹ Volver a Partidas»** a la derecha de la fila de pestañas: 28 de alto, el gris azulado de los botones secundarios.
- Vuelve a la misma página, con sus filtros, lo que estaba abierto y la altura a la que ibas.
- Recuerda hasta 8 saltos. Pulsar una pestaña los olvida, igual que cerrar sesión.
- Si no cabe junto a las pestañas (900 de ancho, o con el texto al 125 %), queda solo «‹» con el texto en el globo.
- También con el botón de atrás del mouse y con Alt + ←.
- Entrar a una sala, o que empiece una partida, los olvida.

**El perfil es otra ventana**, así que la principal no se mueve al abrirlo y ahí no hace falta «Volver». Sí hace falta dentro del perfil: si del de Kaiser pasas al de Halcón, sale «‹ Kaiser» donde hoy está «‹ Mi perfil». Un enlace del perfil que lleva a la ventana principal la trae al frente.

La lógica (qué se apila, qué se olvida, qué dice el botón) va aparte de la ventana y con pruebas.

## G. Tu insignia y tu puesto, en el perfil

- La insignia grande de la cabecera abre la guía, en 1v1 o Equipos según cuál sea. En el perfil de otro, igual.
- «Puesto 8 de 24 en 1v1» abre la clasificación con esa fila a la vista y encendida 1,5 s. Si no está en lo que cargó, abre la clasificación y ya.
- Sin puesto (en posicionamiento, inactivo o ELO privado) no se pulsa.

## H. Los mods

- El icono del mod en cada fila de Salas y la etiqueta del mod en un torneo abren su página en la Biblioteca. En Salas, el resto de la fila sigue abriendo la sala.
- **En la Biblioteca**, debajo de los botones, hasta tres recuadros de ese mod:

| Recuadro | Dice | Lleva a |
| --- | --- | --- |
| Salas | «2 salas abiertas» y «1 partida en curso» | Salas, con el nombre del mod en el buscador (`RoomSearchFilter` ya busca por mod) |
| Torneo | El nombre y su estado. Uno abierto o en curso; si no, el último, hasta 7 días | El torneo |
| Medallas | «31 de 101 medallas» | Tu perfil en Logros, en ese juego (`ShowAchievements`) |

- El que no tenga nada que decir no sale. Sin ninguno, no hay ni título. Sin sesión, tampoco.
- Usa lo que ya se pidió. Si la lista de salas tiene más de un minuto, pídela **una vez** al abrir la página. No agregues un temporizador.

## I. Los mapas (necesita el servidor)

- Abren Partidas con ese mapa: cada fila de «Mapas del mes», el mapa en cada partida, y el de la partida desplegada.
- Desde «Mapas del mes» va además con el mod y los 30 días de la página, para que el número coincida.
- En Partidas sale una etiqueta azul «Mapa: Florida ✕» junto al buscador. La ✕ lo quita. Agrega `Map` a `MatchBrowseQuery`.
- Haz lo mismo con la civilización, que el servidor ya filtra: en la ficha, «Ver sus partidas» abre Partidas con la etiqueta «Argentinos ✕».
- Si el servidor no dice que aplica `map`, los mapas no se pulsan.

## Pruebas

- Cada enlace, en su pantalla, abre lo que dice la tabla. Los casos sin destino no llevan manita.
- El aviso: con el perfil cerrado, abierto en Resumen, abierto en el de otro jugador, y con una partida que ya no está.
- «Volver»: ida y vuelta por cuatro pantallas, con filtros puestos y a media lista.
- Los que ya se podían pulsar siguen igual: nombres en Partidas, filas de la clasificación, rivales, cartas y casillas de Estadísticas.
- En español y en inglés, a 900 × 620 y a 1280 × 1010, con el texto al 125 % y solo con el teclado.
