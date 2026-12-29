# 1 · El servidor

Leído en `493c6d3`. Todo está en `src/achievements/`, más una migración y los comandos de `scripts/adminAchievements.ts`. Los nombres nuevos son una propuesta.

Esto se probó en una copia del repo: compila, y las ocho pruebas de `servidor/general.test.ts` pasan.

## A. El catálogo (`catalog.ts`)

**La lista general** se guarda con la clave `GENERAL_KEY = '*'` en `player_achievements.mod_key`. No es el id de ningún mod.

**Quién va dónde** lo decide lo que pide la medalla, no una lista escrita a mano. Son del mod las de estos tipos (`rule.kind`), y todas las demás son generales:

`distinct_civ_wins` · `every_civ_win` · `same_civ_wins` · `family_civ_wins` · `matchup_win` · `mirror_win` · `civ_set_wins` · `civs_with_wins` · `distinct_maps_played` · `map_list_wins` · `distinct_maps_won` · `same_map_wins` · `rules_win` · `whole_group`

**Las generales** salen de `WOL_SET`, que las tiene todas:

| Grupo | Medallas |
| --- | --- |
| `first_steps` | 8 |
| `streaks_ranking` | 14 (10 logros; «Ascenso» vale 5) |
| `competitive_1v1` | 7 |
| `competitive_teams` | 8 |
| `formats` | 7 |
| `community` | 13: las 12 de hoy y «Viejos conocidos» (`old_acquaintances`), detrás de `cosmopolitan`, porque su grupo se queda en el mod |
| `feats` | 10 |

Lo que pide «Leyenda viva» (`living_legend`) pasa a ser *Earn three in four of the general medals*: 50 de las otras 66.

**Las de cada mod**, en este orden:

1. Un grupo nuevo, `this_mod` (*In this mod*, esmalte 0), con `mod_first`, `mod_regular`, `mod_banner` y `mod_soul`. La tabla con textos, metal e icono está en el README.
2. Los grupos de hoy de ese mod, solo con las suyas. Un grupo que se queda vacío no sale.
3. `feats`, con `virtuoso` y, al final, `mod_complete`.

`mod_complete` es un tipo nuevo, `whole_mod`: todas las demás medallas de ese mod. Se resuelve como `whole_group` y **después** de ella, porque también cuenta «Historiador».

**La lista vieja se conserva.** Lo que hoy devuelve `catalogFor` pasa a llamarse `legacyCatalogFor`, sin cambios. Es lo que verán los launchers que ya están instalados (D).

Los totales tienen que dar **67, 39, 21 y 9**.

## B. La cuenta (`evaluate.ts`)

`evaluate` hace una pasada más, con la clave `*` y las partidas de todos los mods. En `evaluateMod`, todo lo que hoy compara `modKey` pasa por una sola función:

```ts
const ours = (k: string) => modKey === GENERAL_KEY ? k !== '' && k !== GENERAL_KEY : k === modKey;
```

Son las filas del principio y estos tipos: `perfect_placement`, `the_return`, `big_tournament`, `every_round_won`, `tournaments_in_a_row`, `month_highlight`, `host` y los de torneo.

- `positionMod` ya no hace falta. «Ascenso» y «En la cima» son generales, así que el puesto cuenta sin mirar el mod de la última partida.
- **El tope de 3 victorias al día contra el mismo rival** se aplica en cada lista por separado. En la general, las de todos los mods van juntas.
- **Las rachas generales** siguen el orden de todas las partidas: perder en un mod corta la racha aunque la siguiente sea en otro.
- **Una sala con `mod_id` igual a `*`** no puede llegar a la lista general. `mod_id` es texto libre, así que `modsOf` tiene que saltarse esa clave.

## C. Lo que ya se ganó

`servidor/0042_general_achievements.sql` copia cada medalla general a la clave `*`. Usa el siguiente número libre si el 0042 ya está ocupado.

- La misma medalla en varios mods queda en **una** fila, con la fecha más antigua, su partida y su torneo.
- Si ya se había enseñado en un mod, cuenta como enseñada.
- Una medalla retirada (`revoked_at`) sigue retirada, salvo que otro mod la tenga vigente.
- **No borra ni cambia nada.** Las filas por mod se quedan para los launchers instalados.

La lista de ids del SQL tiene que ser la del catálogo. Hay una prueba para eso.

**Sin lluvia de avisos.** `achievementsEpochMs` tiene que usar la fecha de esta migración, no la de `0036`. Así, lo que se gane con partidas anteriores al despliegue («Recién llegado», o un «Veterano» que sale al sumar) nace ya visto.

Después de desplegar hay que pasar el comando que ya existe, porque el perfil de otro jugador solo enseña lo que está guardado:

```
npm run admin -- achievements:backfill
npm run admin -- achievements:backfill --apply
```

## D. La respuesta (`rest.ts`, `payload.ts`)

`GET /users/:id/achievements` acepta `general=1`. Es lo que distingue a un launcher nuevo.

**Con `general=1`:**

- Sin `mod`, responde la lista general: `mod: "*"`.
- Con `mod=wol`, responde solo las de ese mod.
- `mods` lleva `*` siempre en primer lugar y luego los mods, del más jugado al menos jugado.
- Cada entrada de `mods` lleva además `latest_at`, la fecha de su última medalla, o nada si no tiene. La Biblioteca la usa.
- `unseen` trae `mod: "*"` en las generales.

```json
{ "mod": "*", "total": 67, "earned": 24,
  "mods": [ { "mod": "*", "earned": 24, "total": 67, "latest_at": "2026-12-20T18:04:00Z" },
            { "mod": "wol", "earned": 10, "total": 39, "latest_at": "2026-12-11T02:40:00Z" } ],
  "groups": [] }
```

**Sin `general`, como un launcher ya instalado:** la lista de siempre de ese mod, con `legacyCatalogFor`.

- Las medallas salen de las filas por mod, que siguen ahí.
- Una general ganada después del despliegue solo existe en `*`. Se enseña en **un** mod, el que más ha jugado, para que no se cuente varias veces.
- El progreso de una general es el de la lista general.
- `mods` no lleva `*`, y los totales son 101, 61 y 59.
- Las cinco nuevas no salen, tampoco en `unseen`. Se quedan sin ver hasta que actualice.

Un ELO privado sigue escondiendo todo a los demás, también la lista general.

## E. El aviso y lo visto (`hooks.ts`, `store.ts`)

Un launcher nuevo dice `achievements_general` en su saludo, además de `achievements`. `sendToFeature` ya devuelve si pudo enviar, así que basta con:

1. Intentar `achievements_general`, con `mod: "*"` en las generales y los totales nuevos.
2. Si no se pudo, enviar a `achievements` lo mismo como lo entiende el viejo: el mod más jugado en vez de `*`, sus totales de siempre y sin las cinco nuevas.

`markSeen`: un launcher viejo marca una general con el id de un mod. Si la medalla es general, hay que marcar también la fila de `*`.

## F. Los comandos (`scripts/adminAchievements.ts`)

- `--mod general` y `achievements:revoke <jugador> general <id>` tienen que servir para la lista general. Un `*` lo cambiaría la terminal.
- Retirar una general la retira también de las filas por mod, para que un launcher viejo no la siga enseñando.

## G. Las pruebas

`servidor/general.test.ts` va a `src/achievements/` y hay que agregarlo a la lista de `npm test` en `package.json`.

De las pruebas de hoy fallan 53, porque buscan cada medalla en su mod. Casi todas se arreglan en un solo sitio: que la función que busca la medalla mire en `*` cuando es general. Las que dicen algo que ya no es verdad cambian de texto y de resultado, por ejemplo *Graduate goes to the game of the match that finished placement* y *a place on the ladder is credited to the game of the latest rated match*.

Falta cubrir con pruebas nuevas: `general=1` con y sin `mod`, el aviso a un launcher nuevo y a uno viejo, `markSeen` desde un launcher viejo, `latest_at`, y retirar una general.
