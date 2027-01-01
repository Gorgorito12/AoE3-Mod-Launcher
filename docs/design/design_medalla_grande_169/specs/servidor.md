# La partida que dio la medalla · servidor

Leído en `8737279`. Es solo un dato más en una respuesta que ya existe.

## Lo que hay

- `player_achievements.match_id` ya se guarda (`migrations/0036_achievements.sql`, `src/achievements/store.ts`).
- `GET /users/:id/achievements` manda `earned_at` y no la partida (`src/achievements/payload.ts`).

## Lo que falta

En cada medalla ganada que tenga `match_id`, y en cada rango de las que van por rangos:

```json
"match": {
  "id": "…",
  "map": "ESOC Arizona",
  "with": ["Valkiria"],
  "against": ["Kaiser", "Tordo"]
}
```

- `map` igual que en el historial, o ausente si no se sabe.
- `with` y `against` con el nombre que se enseña hoy. En 1v1, `with` no va.
- Sin `match_id`, o si la partida ya no existe, `match` no va.
- La general que se creó en la migración 0042 puede no tener partida, o tener la de otro mod: manda la que haya.

**Privacidad.** Nada que el historial de esa persona no enseñe ya a quien pregunta. Si su historial no se puede ver, `match` no va.

**Coste.** Una sola consulta con todos los `match_id` de la respuesta, no una por medalla.

## Pruebas

- Con partida, sin partida, con la partida borrada, por rangos y en equipos.
- Un launcher de hoy recibe el campo nuevo y no cambia nada.
- El perfil de otra persona, si su historial no se puede ver: no sale `match`.
