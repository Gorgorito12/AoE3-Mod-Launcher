# 1. El servidor: la insignia de quien ya no está

Repo `wol-launcher-lobby-node`, leído en `a251dfa`. Archivo: `src/global/GlobalChatRoom.ts`.

Hoy el launcher busca la insignia de cada mensaje en la lista de conectados (`onlineUsers`). Quien escribió y se fue no está en esa lista, así que su mensaje sale sin insignia.

## Qué cambia

1. **`global_state` lleva `authors`**: una entrada por cada autor del `history` que **no** esté en `onlineUsers`. Tiene los mismos campos que una entrada de `onlineUsers`, **sin** `status` y **sin** `lobbyId`.
2. **El frame `chat` lleva `author`**, con esa misma forma, solo cuando quien escribe no sale en la lista porque aparece desconectado. Sin eso, sus mensajes no tienen insignia para nadie.

## Reglas

- Sale de lo mismo que `onlineUsers`: separa de esa función la parte que arma los datos de un grupo de jugadores y úsala en las dos. `ladderRanks` y `effectiveRatings` una vez por tabla para todos, nunca una consulta por autor.
- Pasa por `presenceFor`, igual que la lista: el número de quien está en posicionamiento no sale, y un ELO privado tampoco.
- Son los datos de **ahora**, no los de cuando escribió.
- Si la consulta falla, `authors` no va. El chat nunca deja de abrirse por esto.
- `online`, `onlineUsers` y el aviso de presencia no cambian. `authors` no dice que alguien esté conectado.
- Un launcher anterior ignora los dos campos.

## Pruebas

- Un autor conectado no se repite en `authors`; uno desconectado sale, y una sola vez aunque tenga diez mensajes.
- Uno en posicionamiento sale sin número. Uno con el ELO privado, sin puesto.
- Uno que aparece desconectado: su línea lleva `author`, y `onlineUsers` sigue sin él.
- Con la base de datos fallando, `global_state` llega igual y sin `authors`.
- `npm run typecheck` y `npm test`.

Anótalo en `DEPLOY.md`. No hay migración.
