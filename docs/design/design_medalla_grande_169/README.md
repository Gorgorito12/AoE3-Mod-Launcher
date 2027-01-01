# 169 · La medalla en grande y su pintura

Al pulsar una medalla se abre en grande y dice lo que en la pequeña no cabe. En las guerras, además, se puede ver la pintura entera.

Escrito leyendo el launcher en `0586b48` y el servidor en `8737279`. Continúa `design_logros_generales_169`, que ya está hecho: las listas, los filtros y la marca de grabar no cambian.

## Qué se ve en grande

| Medalla | Qué dice además |
| --- | --- |
| Ganada | El día completo, contra quién y en qué mapa, y «Ver la partida» |
| Por ganar, con cuenta | «Llevas 85 de 100» y «Te faltan 15», con su barra |
| Por ganar, con grabación | Que hay que grabar, y por qué |
| Por ganar, sin grabación | Que suma aunque no grabes |
| Por rangos | Los cinco rangos con su fecha |
| De una guerra | La pintura detrás, con su título, su autor y sus años |

En el perfil de otra persona: lo suyo («Lleva 84 de 100»), sin la nota de grabar y sin «Usar de portada».

## El orden

| Parte | Qué | Servidor |
| --- | --- | --- |
| A | La medalla en grande | No |
| B | La pintura | No |
| C | «Ver la partida», contra quién y en qué mapa | **Sí**, un dato más |

A y B se pueden publicar solas. Mientras no esté C, la fila dice solo el día.

## Los archivos

| Archivo | Qué es |
| --- | --- |
| `specs/launcher.md` | A y B, y lo que hace el launcher con C |
| `specs/servidor.md` | C: el dato que falta |
| `PROMPT.md` | Los textos para pegar en Claude Code |
| `Logros generales.dc.html` | Prototipo. Pulsa cualquier medalla en 169b, 169c o 169d |
| `capturas/` | Cada caso |
