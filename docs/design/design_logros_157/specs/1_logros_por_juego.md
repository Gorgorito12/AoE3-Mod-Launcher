# 1 · Las medallas, por juego

Capturas: `1-hoy`, `1-fichas`, `1-fichas-otro-juego`, `1-fichas-otros-juegos`, `1-fichas-un-juego`, `1-fichas-siete-juegos`, `1-fichas-sin-medallas`, `1-fichas-780-perfil-de-otro`, `1-resumen`.

## Por qué

Cada juego tiene sus propias medallas, pero la pestaña abre en el mod de la Biblioteca (`AchvModId()`) y la única pista de que se puede cambiar es una flechita al final del título. Jeison tenía 31 medallas en Wars of Liberty, abrió la pestaña con The Asian Dynasties en la Biblioteca y creyó que los logros no funcionaban.

## En qué juego abre

1. El que se elija, mientras la ventana siga abierta en ese jugador.
2. Si se llega desde el aviso de una medalla (`ShowAchievements(modId)`), el juego de esa medalla.
3. Si no, **el juego en el que ese jugador tiene más medallas**. En empate, el que más ha jugado: es el orden en que llega `AchievementsResponse.Mods`.
4. Si no tiene ninguna, el de la Biblioteca, como hoy.

Va en una función pura, por ejemplo `ProfileMedalsView.OpeningGame(mods, library)`.

La primera lectura se sigue pidiendo con el mod de la Biblioteca: trae las medallas de ese juego y las cuentas de todos. Si el juego que toca es otro, se pide ese y mientras tanto se ve «Cargando medallas…» debajo de las fichas. No se enseñan antes las del juego equivocado.

**Dos cosas del código de hoy que hay que cambiar para que esto funcione:**

- `_achvModPick` no se borra al pasar al perfil de otro jugador. Tiene que borrarse en `ResetProfileChoices()`.
- `ShowAchievements` guarda la elección **antes** de abrir la ventana, y tanto `OpenProfileOf` como `OpenProfileWindowCore` llaman a `ResetProfileChoices()`. Con el cambio de arriba se perdería el juego del aviso. Pásaselo a los dos, para ponerlo después de borrar y **antes** de `RenderProfileTab()`; si no, la ventana pide y dibuja primero otro juego.

## Las fichas

Una fila encima de la tarjeta de «31 de 101 medallas», con 8 entre fichas y 12 hasta la tarjeta. Si no caben, bajan a otra línea.

**Una ficha por cada juego de `Mods` que el launcher conozca**, ordenadas de más a menos medallas:

- 52 de alto, esquinas de 11, 9 a la izquierda y 14 a la derecha.
- Icono del mod de 32, esquinas de 7 (`ResolveRoomModIcon`). A 10, dos líneas separadas 5.
- Arriba, el nombre, 13 semibold.
- Abajo, «31/101» en monoespaciada de 12, `#F3D995`, o `#8C9CB1` si son cero. A 8, una barra de 56 × 4 con `ShareBar` y el degradado dorado del Resumen, `#D3A24A` → `#F3D995`.
- Sin elegir: fondo `#0DFFFFFF`, borde de 1 `#1CFFFFFF`, nombre `#DCE7F5`.
- Elegida: fondo `#332F7FE0`, borde `#5AA2F5`, nombre blanco.
- Con el ratón encima, un poco más clara. Se llega con el teclado y se nota el foco. El lector de pantalla dice el nombre, cuántas y si está elegida.

**Se ven cuatro como mucho, y tres con una columna** (`ProfileShape.OneColumn`). Si el juego elegido queda fuera, ocupa el lugar de la última.

**La última ficha abre los demás juegos.** Mismo alto, borde de rayas `#4782AFFF`, texto `#C3D2E5` 13 semibold y la flecha de siempre:

- «Otros juegos» si todos los que ha jugado ya están a la vista.
- «3 más» si alguno no cupo.

Abre `ModSearchPopup`, el de hoy, con los juegos que no tienen ficha a la vista: primero los que tienen medallas, después el resto. Debajo de cada nombre, «1 de 59 medallas» o «Sin medallas todavía»; el popup necesita un texto opcional por mod. Los juegos de la lista son los de hoy: `StatsModOptions()` más los de `Mods`. Al elegir uno sin medallas, sale su ficha con «0/59» mientras se esté viendo.

**Las fichas no desaparecen al cambiar de juego.** Hoy, mientras llega la respuesta, la sección entera es «Cargando medallas…». Las cuentas salen de la última respuesta de ese jugador, sea del juego que sea; solo cambia lo de abajo. Lo mismo si la lectura falla: fichas arriba, el error y «Reintentar» debajo.

## La tarjeta de arriba

Igual, sin la flecha: «31 de 101 medallas en Wars of Liberty» pasa a ser solo texto. `BuildAchvGamePicker` y su botón se van. El filtro Todas / Ganadas / Por ganar no cambia, y se conserva al pasar de un juego a otro.

Si es tu perfil y no tienes ninguna medalla en ningún juego, a 12 debajo de la tarjeta: «Tu primera partida en línea de cualquier juego te da la primera medalla de ese juego.», 13, `#A8BCD2`.

## El número de la pestaña

Hoy es el del juego que se ve, «3/61», y cambia al cambiar de juego. Pasa a ser **el total de medallas ganadas en todos los juegos con ficha**, sin barra: «Logros 35». Con cero no sale. En el perfil de otro con una columna sigue escondido, como los demás números.

Ojo: `AchvRailCount()` también lo usa la tarjeta del Resumen. Allí sigue siendo «31/101».

## El Resumen

La tarjeta «Medallas» usa el mismo juego que la pestaña y lo dice: «Medallas», a su lado el nombre del juego en 12 `#8C9CB1`, la barra, «31/101» y «Ver todas». Si falta sitio, el nombre se corta con puntos suspensivos y la barra no baja de 40.

## Casos

| Caso | Qué se ve |
| --- | --- |
| Medallas privadas de otro jugador | Lo de hoy. Sin fichas |
| El servidor no manda `mods` | Una ficha con el juego de la Biblioteca y «Otros juegos». El número de la pestaña, el de ese juego |
| Un juego de `Mods` que el launcher no conoce | Sin ficha, y no suma en la pestaña |
| Sin internet, con datos guardados | Lo guardado, como hoy |

La vista de ejemplo responde siempre con el mismo juego (`_achvPreview`). Que responda según el elegido: `AchievementsDemoData` ya tiene Wars of Liberty y The Asian Dynasties.

## Textos

| Clave | Español | Inglés |
| --- | --- | --- |
| `AchvOtherGames` | Otros juegos | Other games |
| `AchvMoreGames` | {0} más | {0} more |
| `AchvGameCount` | {0} de {1} medallas | {0} of {1} medals |
| `AchvGameNone` | Sin medallas todavía | No medals yet |
| `AchvFirstHint` | Tu primera partida en línea de cualquier juego te da la primera medalla de ese juego. | Your first online match in any game earns that game's first medal. |

`AchvInGame` se queda. `AchvChooseGame` pasa a ser el aviso de «Otros juegos».

## Pruebas

- `OpeningGame`: el de más medallas, empate, todos en cero, sin `mods`.
- Qué fichas se ven con 1, 3, 4, 5 y 7 juegos, con una y dos columnas, y con el elegido fuera de las primeras.
- El total de la pestaña no cambia al pasar de un juego a otro.
- El aviso de una medalla de The Asian Dynasties abre en ese juego: con la ventana cerrada, con la ventana abierta y viendo el perfil de otro.
- Al pasar de un perfil a otro no se arrastra el juego elegido.
- Las fichas siguen ahí mientras carga y cuando falla.
