# 2 · El launcher

Leído en `b531431`. La parte A no necesita servidor. De la B a la F, sí.

## A. La marca de grabar en cada medalla

Hoy solo se sabe al pasar el ratón. Ahora se ve en la medalla. Capturas `02`, `05` y `06`.

**La marca** va en `BuildAchvTile` (`MultiplayerTab.ProfileAchievements.cs`), encima de todo lo demás de la ficha, también de la pintura de una guerra:

| | Necesita grabar | Suma sin grabar |
| --- | --- | --- |
| Color | `#F5BD76` | `#7FE0A8` |
| Dibujo | círculo con un punto dentro | círculo con una raya cruzada |
| Borde | el color, al 50 % | el color, al 50 % |

- Un círculo de 22, a 8 del borde de arriba y a 8 del de la derecha, con fondo `#0A1321` al 78 % y borde de 1.
- El dibujo mide 12, sobre una cuadrícula de 14: círculo de radio 5,6 y trazo 1,5; punto de radio 2,7; raya de (3,1 · 10,9) a (10,9 · 3,1), con las puntas redondas.
- No recibe el ratón (`IsHitTestVisible = false`): el tooltip de la ficha ya lo dice y tiene que seguir saliendo.
- El nombre accesible de la ficha suma esa misma frase.

**Quién la lleva** lo decide `MedalRecording.NoteKey`, como el tooltip:

- `AchvRecordingNeeded` → ámbar.
- `AchvNoRecordingNeeded` → verde.
- `null` («Leyenda viva», «Historiador», «Erudito») → sin marca, porque dependen de otras medallas y no de una partida.

Sale en todas las medallas, ganadas o no. **Solo en el perfil propio:** en el de otro jugador no está el aviso que las explica.

**La explicación** va en el aviso ámbar (`MedalNoticeCard`). La segunda línea, «Casi todas necesitan grabar la partida», se cambia por las dos marcas con su cuenta:

> (ámbar) 88 necesitan grabar la partida   (verde) 10 suman sin grabarla

- Las mismas marcas de 22, con 7 hasta el texto y 20 entre una y otra. Si no caben, bajan de línea. Margen de 4 por arriba.
- Texto `StatsBodySize`, `#E4EBF5`.
- Se cuentan medallas, como en el total: «Ascenso» vale 5.
- `MedalNoticeSub` deja de usarse.

Las cuentas tienen que dar:

| Lista | Necesitan | Suman sin grabar | Sin marca | Total |
| --- | --- | --- | --- | --- |
| Hoy, Wars of Liberty | 88 | 10 | 3 | 101 |
| Hoy, The Asian Dynasties | 56 | 4 | 1 | 61 |
| Hoy, los demás | 51 | 7 | 1 | 59 |
| Con el servidor nuevo, Generales | 55 | 10 | 2 | 67 |
| Con el servidor nuevo, Wars of Liberty | 34 | 3 | 2 | 39 |
| Con el servidor nuevo, The Asian Dynasties | 17 | 3 | 1 | 21 |
| Con el servidor nuevo, los demás | 5 | 3 | 1 | 9 |

## B. «Generales» en la fila de juegos

Capturas `02`, `03`, `04`, `11` y `12`.

El servidor la manda con el id `*`. Ponle un nombre en un solo sitio, por ejemplo `ProfileMedalsView.General`.

- **Es la primera ficha y nunca se esconde.** Va igual que las otras, con el icono del launcher (`AppIcon.png`) y el nombre «Generales».
- Detrás lleva una raya vertical de 1 × 30, blanco al 16 %, centrada y con 4 más de aire a cada lado.
- El máximo sigue siendo 4 fichas, y 3 en la ventana estrecha, **contando esta**. Los mods van detrás, del que más medallas tiene al que menos.
- El número de la pestaña sigue siendo la suma de todas las fichas.
- **La pestaña abre en Generales.** Con un servidor que no la mande, abre como hoy: en el juego con más medallas.
- Desde el aviso de una medalla o desde la Biblioteca, abre en la lista de esa medalla.

**Lo que hay que tocar:**

- `ProfileMedalsView.Games` descarta lo que el launcher no conoce. `*` tiene que pasar y quedar primera.
- `ProfileMedalsView.OpeningGame`: `*` si está; si no, como hoy.
- `LobbyApiClient.GetAchievementsAsync` manda siempre `general=1`.
- **La primera petición de un perfil va sin `mod`.** Un servidor nuevo responde la general y uno viejo, el mod más jugado, así que la respuesta se guarda con el `mod` que trae. No pidas `mod=*` hasta haber visto `*` en `mods`: un servidor viejo contestaría una lista vacía.
- `LobbyWebSocket.HelloFeatures` suma `achievements_general`, sin quitar `achievements`.
- `MaybeCheckUnseenAchievements` ya no depende de que haya un mod en la Biblioteca.

**`*` no es un mod.** No puede salir en `ModRegistry`, en los filtros, al crear una sala, en Mazos ni en la Biblioteca. `ResolveModDisplayName`, `ModName` (`MainWindow.Achievements.cs`) y `ResolveRoomModIcon` no la conocen, y sin cuidado escribirían un asterisco.

## C. La tarjeta de arriba y los grupos

- En Generales, el título es «24 de 67 medallas generales». Debajo, «Suman tus partidas de todos los mods.»
- En un mod, el título es el de hoy. Debajo, «Solo cuentan las partidas en este mod.»
- En el perfil de otro, «Suman sus partidas de todos los mods.»
- Esa línea va entre el título y los metales, en `StatsNoteSize` y con el color de las notas. Con un servidor viejo no sale.
- Los grupos se dibujan como llegan. Solo falta el nombre de `this_mod`.

`MedalRecording` suma las nuevas: `mod_first`, `mod_regular` y `mod_soul` no necesitan grabación; `mod_banner` sí; `mod_complete` depende de otras medallas.

## D. Resumen y Biblioteca

- **Resumen:** la tarjeta «Medallas» enseña Generales, con su cuenta y las tres mejores. No cambia de forma.
- **Biblioteca:** el cuadro de medallas de un mod enseña las de ese mod («10 de 39 medallas») y abre esa lista. La fecha de «La última, ayer» sale de `latest_at` en `mods`, porque al abrir el launcher ya no se piden las del mod.

## E. Los avisos

- **La campana:** «Matagigantes · Generales». Varias juntas: «3 medallas generales nuevas». Su icono es el del launcher.
- **La celebración:** «Medalla de oro · 24 de 67 generales».
- Al pulsar cualquiera, se abre la lista donde está la medalla.
- `AchievementCelebration.KeyOf` ya lleva el mod en la clave, así que `*` funciona sin cambios.

## F. Textos, muestras y pruebas

| Clave | Español | Inglés |
| --- | --- | --- |
| `MedalNeedCount` (A) | {0} necesitan grabar la partida | {0} need the match recorded |
| `MedalFreeCount` (A) | {0} suman sin grabarla | {0} count without a recording |
| `AchvGeneralName` | Generales | General |
| `AchvInGeneral` | {0} de {1} medallas generales | {0} of {1} general medals |
| `AchvGeneralNote` | Suman tus partidas de todos los mods. | Your matches in every mod add up. |
| `AchvGeneralNoteThem` | Suman sus partidas de todos los mods. | Their matches in every mod add up. |
| `AchvModNote` | Solo cuentan las partidas en este mod. | Only matches in this mod count. |
| `AchvGroup_this_mod` | En este mod | In this mod |
| `NotifAchievementsGeneralBody` | {0} medallas generales nuevas | {0} new general medals |
| `AchvCelebrationGeneral` | {0} · {1} de {2} generales | {0} · {1} of {2} general |
| `AchvCond_living_legend` | Gana tres de cada cuatro medallas generales | Earn three in four of the general medals |
| `AchvCond_mod_first` | Juega tu primera partida en este mod | Play your first match in this mod |
| `AchvCond_mod_regular` | Juega 25 partidas en este mod | Play 25 matches in this mod |
| `AchvCond_mod_banner` | Gana 25 partidas en este mod | Win 25 matches in this mod |
| `AchvCond_mod_soul` | Juega 100 partidas en este mod | Play 100 matches in this mod |
| `AchvCond_mod_complete` | Gana todas las demás medallas de este mod | Earn every other medal of this mod |

Los nombres (`Achv_mod_first`…) están en el README.

**Muestras.** `AchievementsDemoData` copia el catálogo del servidor: pon la lista general y las de cada mod, y agrega un estado `achievements-general` a `--demo-elo=profile:`. Que `ManyGames` y `NoMedals` también la lleven.

**Pruebas que cambian de resultado.** En `MedalsByGameTests`: `TheyOpenOnTheGameWithTheMostMedals`, `TheSummaryReadsTheSameGameAndNamesIt` y `THE_ONE_THAT_MATTERS_TheLibrarysGameNeverHidesTheMedals`. La última sigue siendo la importante: la Biblioteca nunca decide qué medallas se ven. En `MedalNoticeTests`: `TenMedalsOfWarsOfLibertyDoWithoutTheRecording`.

**Pruebas nuevas:**

- Generales es la primera, no se esconde con 7 mods y cuenta en el máximo.
- Con un servidor sin `*`, la pestaña abre y se ve como hoy.
- `*` nunca sale escrita en la pantalla, la campana ni la celebración.
- Las cuentas de la tabla de A.
- La marca no sale en el perfil de otro jugador.

**Reglas.** En `.claude/rules/mp-elo-replays.md` hay que cambiar en qué juego abre la pestaña, la cuenta de la pestaña y los totales de medallas, y agregar la marca.
