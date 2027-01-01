# La medalla en grande · launcher

## Lo que hay hoy (`0586b48`)

- `Controls/MultiplayerTab.ProfileAchievements.cs`: `BuildAchvTile` dibuja cada ficha, que no se puede pulsar.
- `Controls/Medal.cs`: `Medal.Build(look, 64)`.
- `Controls/AchievementPictures.cs`: `Scene(id, earned, alto)`. Los archivos miden 600 px de alto.
- `Services/Multiplayer/AchievementArt.cs`: `Of`, `CreditOf`, el foco de cada pintura.
- `Services/Multiplayer/MedalRecording.cs`: si necesita grabación.
- `Controls/MultiplayerTab.ProfileCustomize.cs`: `ChooseCoverAsync`, y el velo con su cierre, que sirve de modelo.

## A. La medalla en grande

**Abrir.** Toda la ficha se puede pulsar, también con Intro o Espacio, y se llega a ella con el tabulador. Al pasar el ratón sube 2 px y se aclara un poco. «Usar de portada» sigue siendo su propio botón y no abre la medalla.

**La vista.** Un velo sobre la ventana del perfil (`#A8050A12`) y la medalla en el centro: 400 de ancho, esquinas de 16, márgenes 18 / 24 / 16. Entra en 200 ms, desde el 90 %.

De arriba abajo:
1. La medalla, 1,75 veces la de la ficha. Constrúyela a ese tamaño, no la estires.
2. El nombre (21, seminegrita) y debajo el metal y el grupo: «Medalla de bronce · Primeros pasos», del color del metal.
3. La condición (14).
4. Las filas que correspondan, separadas por una línea.

**Las filas**, en este orden y solo si aplican:

| Fila | Cuándo | Qué dice |
| --- | --- | --- |
| Barra | Por ganar y con una meta mayor que 1 | «Llevas 85 de 100» · «Te faltan 15» y una barra de 8 px |
| Rangos | Medallas por rangos | Los cinco, con su fecha o «Sin ganar» |
| Ganada | Ganada | «Ganada el 4 mar 2026» y, con C, «Contra Lautaro, en Texas» y «Ver la partida» |
| Grabar | Por ganar, tuya y necesita grabación | «Hay que grabar la partida / De la grabación salen quién ganó, la civilización y el mapa.» |
| No hace falta | Por ganar, tuya y no la necesita | «Suma aunque no grabes la partida» |
| Pintura | De una guerra con pintura | Miniatura, título, autor y años, y «Usar de portada» o «Es tu portada» |

La de un ELO no cuenta partidas: «Lo más alto: 1612 ELO». Con el ELO oculto o en posicionamiento, lo que ya hace la ficha.

**Pasar de una a otra.** Flechas a los lados y las del teclado, en el orden en que se ven, con el filtro puesto, y dando la vuelta al llegar al final.

**Cerrar.** La ✕, Escape o pulsar fuera. El foco vuelve a la ficha de la que saliste.

## B. La pintura

**Abrirla.** En la medalla de una guerra, la pintura va detrás de la medalla (212 de alto, como en la ficha), con un botón «Ver la pintura» arriba a la izquierda. Se abre pulsando **la pintura, ese botón, la miniatura o el título de abajo**.

**La vista.** Ocupa toda la ventana del perfil, sobre `#070D17`. La pintura entera, sin recortar, con 44 arriba y 64 a los lados. Debajo, el título y el autor; más abajo, la guerra y sus años; a la derecha, «Usar de portada» o «Es tu portada», y «Volver».

- Se ve **en color aunque la medalla no esté ganada**. Usarla de portada sí pide ganarla.
- Las flechas pasan entre las 16 pinturas y se saltan las medallas que no tienen.
- «Volver», pulsar la pintura o Escape regresan a la medalla **de la pintura que estás viendo**.

**El movimiento, que es lo importante.** La pintura no aparece de golpe: crece desde donde está.

- Sale de la franja (o de la miniatura, si se pulsó abajo) y llega a su tamaño final en **340 ms**, curva `cubic-bezier(.3,.7,.2,1)`. Empieza recortada como estaba y acaba entera.
- Si la medalla no está ganada, pasa de gris a color mientras crece. WPF no tiene ese filtro: funde las dos versiones de `AchievementPictures.Scene`, la gris y la de color.
- El fondo oscuro, el texto y las flechas entran a la vez, en 300 ms.
- Al volver hace el camino contrario, hasta la franja de la medalla actual, y se desvanece en el último tercio.
- Mientras se mueve, no atiende más clics ni teclas.
- Con efectos reducidos (`RankBadge.ReducedEffects` o `ClientAreaAnimation` apagado), cambia al instante.

Mueve una copia de la imagen por encima de todo, con transformaciones. No animes tamaños que obliguen a medir la ventana en cada paso.

## C. La partida que la dio

Con `match` en la medalla (ver `servidor.md`): «Contra Lautaro, en Texas» y «Ver la partida», que cierra la medalla y abre esa partida en Historial. Sin `match`, solo el día. En equipos: «Con Valkiria, contra Kaiser y Tordo, en Texas».

## Textos

| Español | Inglés |
| --- | --- |
| Medalla de bronce / plata / oro / platino | Bronze / Silver / Gold / Platinum medal |
| Llevas {0} de {1} · Te faltan {0} · Te falta 1 | {0} of {1} · {0} to go · 1 to go |
| Lleva {0} de {1} · Le faltan {0} · Le falta 1 | {0} of {1} · {0} to go · 1 to go |
| Lo más alto: {0} ELO | Highest: {0} ELO |
| Ganada el {0} | Earned on {0} |
| Contra {0}, en {1} | Against {0}, on {1} |
| Ver la partida | See the match |
| Hay que grabar la partida | The match has to be recorded |
| De la grabación salen quién ganó, la civilización y el mapa. | The recording says who won, the civilization and the map. |
| Suma aunque no grabes la partida | Counts without a recording |
| Ver la pintura · Volver | See the painting · Back |
| La anterior · La siguiente | Previous · Next |

Si ya hay una clave que dice lo mismo, usa esa.

## Pruebas

- Qué filas salen en cada caso, en una clase pura: ganada, por ganar, rangos, ELO, de otra persona, con y sin `match`.
- El orden de las flechas con cada filtro, y entre pinturas.
- Escape desde la pintura vuelve a la medalla y no cierra el perfil.
- La memoria: al cerrar, las pinturas grandes se sueltan (la caché ya las guarda con `WeakReference`).
