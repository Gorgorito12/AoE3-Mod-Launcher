# Medallas en relieve, guerras con pintura y logros nuevos (diseños 124, 125, 126 y 139)

Manda **«Medallas v3» (125)**, con cinta. De «Medallas v2» (124) quedan las medidas de la moneda, que
v3 hereda. **«Logros nuevos» (126)** propone treinta logros más para Wars of Liberty. Las páginas
necesitan `support.js`, `logros_arte/`, `laureles/` y `mods/wol/hero.jpg`, que van en esta carpeta.

**«Laurel opciones» (139)** cambia solo la corona de laurel. La elegida es la 1, el laurel pintado de la
insignia Imperial; las otras cuatro quedan de referencia. v3 y «Logros nuevos» ya la llevan.

Sustituye el dibujo de la medalla de `docs/design/design_logros/` (121). Lo demás de aquella lámina (la
vitrina, los grupos, los avisos) sigue igual.

## Qué se construyó

- **La medalla** (`Controls/Medal.cs`): moneda con bisel, ranura, perlas y pictograma en relieve,
  colgada de una cinta de rayas. **La forma dice el metal**: bronce liso, plata con laurel, oro con
  cruz de orden, platino con estrella de ocho puntas y corona. «Ascenso» lleva el laurel con los
  colores de su edad. Sin ganar: cinta al 30 % y metal gris.
- **El laurel es una imagen** (`Assets/Achievements/Laurels/`, los mismos dibujos que
  `laureles/laurel_*.png` con el nombre en inglés): plata, una por edad y la gris de lo que está en
  curso o sin ganar (`Medal.LaurelOf`). Mide 1,24 veces la caja de la medalla y va detrás de la moneda.
- **Las guerras con pintura** (`Services/Multiplayer/AchievementArt.cs`): la escena arriba de la ficha,
  el detalle dentro de la moneda y los años en una placa. Título, autor y año salen en la ayuda de la
  ficha, en la tarjeta de logro y en Ajustes › Avanzado › Créditos. Un logro sin pintura se dibuja con
  su pictograma.
- **29 de los 30 logros nuevos**, solo en Wars of Liberty, que pasa a **97 logros / 101 medallas**. Los
  calcula el servidor (`wol-launcher-lobby-node`, `src/achievements/`).

Para verlo: `--demo-elo=profile:achievements-more`, `--preview-dialog=achievement:war`, `:card` y
`:platinum`. El orden y los ids de esa muestra son los del `catalog.ts` del servidor.

## Dónde no se siguió al pie de la letra, y por qué

- **Las medallas de ELO son las de los rangos** (decisión del mantenedor, 2026-12-22): Industrial
  (1400), Imperial (1600) y Soberano (1800), en 1v1 y en equipos, con el nombre, el color y el ELO de la
  insignia. El diseño las llamaba Aspirante, Élite, Leyenda, Vanguardia, Vieja guardia y Alto mando, a
  1600, 1700 y 1800. Los ids no cambian (`RankMedals`).
  La medalla es la propia insignia, sin moneda ni cinta (`Medal.BuildRank`); en equipos, con dos escudos. «Gran maestro» (1900) queda como hazaña.
- **«Maestro de mazos» no entra**: las grabaciones no dicen qué mazo se usó.
- **«Impecable» pide ganar jugando todas las rondas** (sin pase, incomparecencia ni descalificación). El
  diseño dice «sin perder ninguna partida», pero en una eliminatoria a una partida ningún campeón ha
  perdido: sería otra vez «Campeón».
- **«Comité de bienvenida» cuenta solo partidas competitivas**: el posicionamiento solo existe ahí.
- **«Leyenda viva» pide ahora 75 medallas**, tres de cada cuatro de las 100 restantes. Quien ya la
  tenía la conserva.
- **La Triple Alianza usa «Batalha do Avaí»**, la que eligen v2 y v3 (`war_triple_alliance_alt.jpg`).
- **Lo que no cambia es una imagen**, compartida por las medallas iguales: una página enseña cien. El
  pictograma, el avance y los años se dibujan aparte, para que el texto se lea nítido.
- **Las perlas y los rayos, desde 50 px**; más pequeñas serían ruido.

## De dónde sale cada pintura

Las dieciséis constan como **dominio público** en Wikimedia Commons, comprobado el 21 de diciembre de
2026. Los archivos de `Assets/Achievements/Art/` son recortes reducidos de estos:

| Archivo | Obra | Fuente |
| --- | --- | --- |
| `war_napoleonic.jpg` | «Scotland Forever!» · Elizabeth Thompson, 1881 | <https://commons.wikimedia.org/wiki/File:Scotland_Forever!.jpg> |
| `war_haitian_revolution.jpg` | «Battle for Palm Tree Hill» · January Suchodolski, 1845 | <https://commons.wikimedia.org/wiki/File:Battle_for_Palm_Tree_Hill.jpg> |
| `war_independence.jpg` | «Batalla de Carabobo» · Martín Tovar y Tovar, 1887 | <https://commons.wikimedia.org/wiki/File:BatallaCarabobo02.JPG> |
| `war_1812.jpg` | «The Battle of New Orleans» · Edward Percy Moran, 1910 | <https://commons.wikimedia.org/wiki/File:Battle_of_New_Orleans.jpg> |
| `war_cisplatine.jpg` | «Combate naval de Juncal» · José Murature, 1865 | <https://commons.wikimedia.org/wiki/File:Juncal_MuratureJose_1865.png> |
| `war_opium.jpg` | «Destroying Chinese War Junks» · Edward Duncan, 1843 | <https://commons.wikimedia.org/wiki/File:Destroying_Chinese_war_junks,_by_E._Duncan_(1843).jpg> |
| `war_mexican_american.jpg` | «Storming of Chapultepec» · Carl Nebel, 1851 | <https://commons.wikimedia.org/wiki/File:Nebel_Mexican_War_10_Chapultepec_Pillow_(cropped).jpg> |
| `war_crimean.jpg` | «The Thin Red Line» · Robert Gibb, 1881 | <https://commons.wikimedia.org/wiki/File:Robert_Gibb_-_The_Thin_Red_Line.jpg> |
| `war_french_intervention.jpg` | «Batalla de Puebla» · anónimo, 1870 | <https://commons.wikimedia.org/wiki/File:Batalla_de_Puebla,_5-5-1862_(1870).png> |
| `war_triple_alliance.jpg` | «Batalha do Avaí» · Pedro Américo, 1872–1877 | <https://commons.wikimedia.org/wiki/File:Pedro_Am%C3%A9rico_-_Batalha_do_Ava%C3%AD.jpg> |
| `war_franco_prussian.jpg` | «Les dernières cartouches» · Alphonse de Neuville, 1873 | <https://commons.wikimedia.org/wiki/File:Alphonse-Marie-Adolphe_de_Neuville_-_Les_derni%C3%A8res_cartouches_(1873).jpg> |
| `war_anglo_zulu.jpg` | «The Battle of Isandlwana» · Charles Edwin Fripp, 1885 | <https://commons.wikimedia.org/wiki/File:Charles_Edwin_Fripp_(1854-1906)_-_The_Battle_of_Isandlwana,_22_January_1879_-_NAM._1960-11-182_-_National_Army_Museum.jpg> |
| `war_pacific.jpg` | «Combate naval de Iquique» · Thomas Somerscales | <https://commons.wikimedia.org/wiki/File:Combate_Naval_Iquique-Thomas_Somerscales.jpg> |
| `war_sino_japanese.jpg` | «Batalla del río Yalu» · Kobayashi Kiyochika, 1894 | <https://commons.wikimedia.org/wiki/File:16126.d.1(48)-The_Battle_of_the_Yalu_River._4.jpg> |
| `war_spanish_american.jpg` | «Charge of the Rough Riders» · Frederic Remington, 1898 | <https://commons.wikimedia.org/wiki/File:Charge_of_the_Rough_Riders_at_San_Juan_Hill.JPG> |
| `war_russo_japanese.jpg` | «Batalla de Tsushima» · Tōjō Shōtarō, 1905 | <https://commons.wikimedia.org/wiki/File:Battle_of_Tsushima_by_T%C5%8Dj%C5%8D_Sh%C5%8Dtar%C5%8D.jpg> |
