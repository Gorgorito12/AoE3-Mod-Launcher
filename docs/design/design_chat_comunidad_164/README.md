# 164 · Chat, insignias y comunidad

Sale de las notas del documento del 28 de diciembre. Escrito leyendo el launcher en `9b5b391` (v1.2.0g) y el servidor en `a251dfa`.

## Lo que ya está hecho

No hay que tocarlo. Solo comprobar.

- **Dos meses para salir de la clasificación.** El servidor ya usa 60 días en las dos tablas (`LADDER_INACTIVE_DAYS` y `LADDER_INACTIVE_DAYS_TEAM`, desde el 21 de diciembre). Revisa el `.env` del servidor: si todavía dice `30`, ese valor gana. Ponlo en 60 o borra la línea, y reinicia.
- **La insignia en las salas por equipos.** Desde la v1.2.0f, una competitiva 2v2 o 3v3 enseña a cada jugador su insignia **de equipos**, y a quien sigue en posicionamiento, la I. La captura del documento es de la versión anterior: tiene el escudo de rayas, que ya no existe.

## Lo que hay que hacer

| Nota | Qué se hace | Dónde |
| --- | --- | --- |
| El avatar del chat no hace nada | La foto y el nombre abren el menú del jugador | Launcher, B |
| Hay que bajar para ver lo nuevo | El chat sigue lo último; si subiste a leer, avisa | Launcher, A |
| El chat no carga las insignias | Sí es porque no están conectados. El servidor las manda también para ellos | Servidor, y launcher C |
| Todo el panel del nombre abre el perfil | El recuadro entero, con la insignia. La guía solo desde Clasificación | Launcher, D y E |
| La clasificación de Salas no hace nada | Cada fila abre el perfil | Launcher, F |
| A veces no carga bien al iniciar | Reintenta pronto, no borra lo que tenía y guarda lo último | Launcher, G |
| Amigos y la campana casi no se notan | Se encienden en azul, con el número en rojo, cuando hay algo pendiente | Launcher, H |

| Archivo | Qué es |
| --- | --- |
| `specs/1-servidor.md` | Un campo nuevo en el chat |
| `specs/2-launcher.md` | Todo lo demás |
| `PROMPT.md` | Los textos para pegar en Claude Code |
| `Chat y comunidad.dc.html` | Prototipo que se puede pulsar (página 164) |
| `capturas/` | Cómo queda cada caso |

Los jugadores, los mensajes y los números son de ejemplo.
