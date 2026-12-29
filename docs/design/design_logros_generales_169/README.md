# 169 · Logros generales y de cada mod

Las medallas que valen para cualquier mod pasan a una sola lista, **Generales**, que suma las partidas de todos. Cada mod se queda con las suyas. Además, cada medalla enseña si hay que grabar la partida para ganarla.

Escrito leyendo el launcher en `b531431` y el servidor en `493c6d3`. Parte de `design_logros_157` (los juegos a la vista) y de `design_mis_logros_159` (el aviso de lo que cuenta), que ya están hechos.

## Por qué

- Hoy las medallas van por mod: 50 partidas en uno y 50 en otro no dan «Veterano» en ninguno.
- El ELO es uno solo para todos los mods, pero sus medallas quedan en el mod de la última partida.
- «Graduado» solo se puede ganar en el mod donde terminó el posicionamiento, así que en los demás es imposible.
- Una sola partida casual en The Asian Dynasties no da nada, porque ahí no existe «Bautismo de fuego».

## Cómo quedan las listas

| Lista | Hoy | Queda |
| --- | --- | --- |
| Generales | no existe | **67** |
| Wars of Liberty | 101 | **39** (34 suyas + 5 nuevas) |
| The Asian Dynasties | 61 | **21** (16 + 5) |
| Cualquier otro mod | 59 | **9** (4 + 5) |

**La regla:** si la medalla pide una civilización, un mapa o una regla de sala, es del mod. Todo lo demás es general.

**Las cinco nuevas**, iguales en cada mod:

| Id | Español | Inglés | Pide | Metal | Icono |
| --- | --- | --- | --- | --- | --- |
| `mod_first` | Recién llegado | Newcomer | Jugar la primera partida en este mod | bronce | `flag` |
| `mod_regular` | De la casa | House Regular | Jugar 25 en este mod | bronce | `shield` |
| `mod_banner` | Estandarte propio | A Banner of Your Own | Ganar 25 en este mod | plata | `sword` |
| `mod_soul` | Alma del mod | Soul of the Mod | Jugar 100 en este mod | oro | `star` |
| `mod_complete` | Colección completa | Complete Collection | Ganar todas las demás de este mod | platino | `crown` |

## El orden

| Paso | Qué | Dónde | Servidor |
| --- | --- | --- | --- |
| 1 | La marca de grabar en cada medalla | `specs/2-launcher.md`, A | No |
| 2 | Las listas nuevas y el paso de lo ya ganado | `specs/1-servidor.md` | **Es el servidor** |
| 3 | «Generales» en el launcher | `specs/2-launcher.md`, B a F | **Sí**, ya desplegado |

El paso 1 se puede publicar solo. Con el 2 desplegado, los launchers instalados siguen viendo sus listas de siempre; lo único distinto es que el progreso de las generales ya suma todos los mods.

## Lo que no puede pasar

- **Que alguien pierda una medalla.** No se borra ninguna fila. La misma medalla en dos mods pasa a ser una, con la fecha más antigua.
- **Que un launcher sin actualizar se rompa o cuente doble.** Sigue recibiendo sus listas de 101, 61 y 59.
- **Una lluvia de avisos al desplegar.** Lo que ya estaba ganado aparece en el perfil sin celebrarse.

## Qué decir en las novedades

A quien tenga la misma medalla en varios mods le baja el número total. Conviene decirlo antes de que pregunten:

> **Los logros ahora suman todos tus mods.** Las medallas de jugar, ganar, rachas, rangos y torneos están en una lista nueva, «Generales», que cuenta tus partidas de todos los mods. Cada mod tiene las suyas, con cinco nuevas. No pierdes ninguna: si tenías la misma en dos mods, ahora es una sola, así que tu total puede ser menor.

> **Achievements now add up across your mods.** Medals for playing, winning, streaks, ranks and tournaments are in a new "General" list that counts your matches in every mod. Each mod keeps its own, with five new ones. You lose none: a medal you held in two mods is now one, so your total may be lower.

## Los archivos

| Archivo | Qué es |
| --- | --- |
| `specs/1-servidor.md` | El catálogo, la cuenta, el paso de lo ganado y las respuestas |
| `specs/2-launcher.md` | La pestaña de Logros, los avisos y los textos |
| `specs/servidor/0042_general_achievements.sql` | La migración, ya probada |
| `specs/servidor/general.test.ts` | Ocho pruebas de lo delicado |
| `PROMPT.md` | Los textos para pegar en Claude Code, uno por sesión |
| `Logros generales.dc.html` | Prototipo: hoy y la propuesta. Los botones de arriba cambian de jugador |
| `capturas/` | Cómo queda cada caso |

En el prototipo, los totales salen del catálogo del servidor. Los jugadores y las medallas ganadas son de ejemplo. Solo cambia la pestaña Logros: las demás están ahí de fondo.
