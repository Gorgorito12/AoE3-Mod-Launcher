# Destacados de cualquier mes (160)

Copia de la página «Destacados por mes» de Claude Design, traída el 2026-12-25. 160a es el launcher de
ese día; 160b (1600 de ancho) y 160c (1180) son lo nuevo.

Construido el 2026-12-26 (`MultiplayerTab.RankingMonths.cs`, `HighlightMonths.cs`). Para verlo:
`--demo-elo=160a` a `160e`. El servidor tiene que estar desplegado: `GET /stats/highlights` envía
también `months` (los meses con partidas puntuadas y cuántas), y con `?month=2026-10` envía solo ese mes,
en `month`. Si la respuesta no trae `months`, el servidor es anterior y el launcher deja los dos botones
de siempre.
