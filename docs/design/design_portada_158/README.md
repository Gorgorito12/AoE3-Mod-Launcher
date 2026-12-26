# La portada del perfil · 25 de diciembre

Bajado de Claude Design («Perfil portada», 158). El prototipo es `Perfil portada.dc.html`: ábrelo con un servidor local
(`python -m http.server` en esta carpeta) y con internet. **Es referencia de diseño, no código para copiar.**

| Lámina | Qué es |
| --- | --- |
| **158c** | Lo que se construyó, a 1100 × 760: la imagen baja por detrás de la página y solo se oscurece donde hay texto |
| **158d** | Lo mismo a 780 × 640, y por debajo de 620 de alto |
| 158a | Cómo estaba ese día. Sirve para comparar |
| 158b | El Historial con la portada elegida |

- `capturas/`: las láminas ya dibujadas.
- `portadas/`, `logros_arte/`, `insignias_r/`: las imágenes que usa la página. Las del launcher son las suyas; la página
  dibuja la Triple Alianza con `war_triple_alliance_alt.jpg`, que es la que lleva el launcher.
- `specs/velos.txt`: los cuatro velos que calcula la propia página, imagen por imagen y tamaño por tamaño
  (`imagen|ANCHOxALTO|cabecera|nombre rango pestañas página`). `ProfileCoverTests` compara los del launcher con estos.

Qué se cambió a propósito está en `docs/design/design_handoff_README.md`.
