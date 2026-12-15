# Cielo realista: qué es dato y qué es decisión de pantalla

La bóveda debe verse como un cielo, no como puntos sobre negro, sin perder precisión. Esta tabla separa lo que viene de datos o de física publicada de lo que se ajusta para la pantalla.

| Elemento | Origen | Dónde |
|---|---|---|
| Posición de cada estrella | HYG J2000 + Astronomy Engine (precesión, nutación, observador). **Sin cambios.** | `StellarVaultRenderer` |
| Color de cada estrella | Índice B-V → temperatura → color de cuerpo negro. **Sin cambios.** Solo se normaliza a luminancia 1, porque la magnitud V mide luminancia. | `StarDetailAppearanceFactory.ColorFromColorIndex` |
| Brillo de cada estrella | Flujo real 10^(−0.4 m). Se comprime con una potencia (0.62) porque una pantalla no puede mostrar el rango 3,000:1 entre Sirio y una estrella de magnitud 7. El orden de brillos se conserva siempre. | `StellarVaultRenderer` (Fotometría), `StarBillboardURP.shader` |
| Tamaño aparente y halo | El exceso de brillo ensancha el núcleo: su luz integrada sigue creciendo con el flujo. Las estrellas de magnitud ≲ 1.7 tienen un halo de deslumbramiento ocular (Spencer et al. 1995). No hay picos de difracción, porque esos los produce un telescopio, no el ojo. | `StarBillboardURP.shader` |
| Vía Láctea | NASA SVS Deep Star Maps 2020 (Gaia DR2 + Tycho-2), sin las estrellas que ya dibuja HYG y calibrada contra HYG en mag/arcsec². Mapa de 8192×4096 (≈22.8 px por grado, la densidad del Quest 3S a escala 1.2), guardado en las unidades del mapa de 4k con que se calibró: promediado 2×2 es igual al anterior. La capa de estrellas tenues de Gaia (V > 11.5) se suaviza según el brillo local (0.8–4 píxeles del mapa de 8k): cada píxel trae unas pocas estrellas al azar y ese grano, ampliado en el visor, parecía artefactos de compresión. A simple vista, de noche, el ojo solo resuelve unos 10′ y ve un resplandor liso. Se conserva la luz y las franjas oscuras de las nubes brillantes. Se orienta con la misma matriz que las estrellas y se verificó a ≤ 1 píxel del mapa. Se desatura (`milkyWaySaturation`) porque la visión nocturna casi no distingue colores. | `SkyBackgroundRenderer`, `Tools/build_milky_way_background.py` |
| Extinción y enrojecimiento | Masa de aire de Kasten y Young (1989) y coeficientes de Schaefer (1993) según la altitud del sitio: 0.26 mag/masa de aire en Mazatlán y 0.15 en Guanajuato. El azul se apaga más que el rojo. Lo mismo se aplica a estrellas y fondo. | `AtmosphericOptics`, `SkyAtmosphere.hlsl` |
| Brillo natural del cielo | Resplandor atmosférico de 21.9 mag/arcsec² en el cenit (sitio oscuro sin Luna), con la ley de van Rhijn y la luz que la atmósfera dispersa hacia el horizonte. | `SkyBackgroundURP.shader` |
| Centelleo | Su amplitud crece como X^1.5 con la masa de aire (Young 1967). Cerca del horizonte se separa por colores, como pasa con Sirio al salir. | `StarBillboardURP.shader` |
| Suelo: tierra | Oscuro bajo el horizonte astronómico exacto. Sin montañas, para que «sobre el horizonte» signifique lo mismo para la vista y para las misiones. | `SkyBackgroundURP.shader` |
| Suelo: mar abierto (predeterminado) | Mar visto desde 3 m. La pendiente de las olas sale del viento (Cox y Munk 1954). Refleja el mismo cielo, Vía Láctea incluida, con la reflectancia del agua (Fresnel, n = 1.34: 2 % de frente y casi 100 % rasante). Las 8 estrellas más brillantes se reflejan con un modelo de microfacetas (Cook-Torrance con distribución de Beckmann) en las mismas unidades de brillo que el cielo, así que solo las muy brillantes se notan, como en la realidad. El aire entre la lancha y el agua lejana usa la extinción horizontal de Schaefer. El horizonte marino real queda 0.05° más abajo; se ignora para mantener la misma regla de horizonte. | `SkyBackgroundURP.shader` (variante `_SKY_GROUND_OCEAN`), `SeaSurfaceOptics` |

**Luz junto al jugador:** las luces de Unity no llegan al mar, porque es un cálculo del shader del cielo y no una malla. Por eso `SkyBackgroundRenderer` le pasa una sola luz a mano, en este orden:

1. La asignada en *Player Light*.
2. Si no hay, la luz puntual o de foco más cercana al jugador, a menos de 15 m.
3. Si tampoco hay, un farol integrado que viaja con el jugador, a 1.8 m del agua y con una pequeña llama visible.

Esa luz produce reflejos en las olas con el mismo modelo que las estrellas, y el agua devuelve un poco de luz azul verdosa (reflectancia del 1.5–5 %). La intensidad de las luces de la escena se convierte con `UnityLightIntensityToSkyUnits`: 2 equivale al farol integrado.

**Costo del mar en el Quest:** sin cámara de reflejos ni geometría extra. Se calcula en el mismo pase de esfera del cielo y solo existe en la variante con la palabra clave activa. Cada pixel de agua hace 3 lecturas de una textura de olas de 256² (128 KB, generada al arrancar), 1 lectura borrosa de la Vía Láctea y hasta 8 reflejos de estrella. Eso es del orden del costo de un pixel de cielo. Falta medirlo en el visor con OVR Metrics.

Los ajustes de pantalla son `perceptualExponent`, `faintStarIntensity`, `coreFwhmDegrees` y los parámetros del halo en `StellarVaultRenderer`, y `skyExposure`, `milkyWayStrength` y `milkyWaySaturation` en `SkyBackgroundRenderer`. Cambiarlos modifica cómo se ve el cielo, pero no los datos.

## Pendiente

- **Cielo de día y crepúsculo.** Hoy, si la hora es de día, el Sol aparece sobre un cielo negro. Falta el brillo del cielo según la altura del Sol y la magnitud límite que da (`AtmosphericOptics.NakedEyeLimitingMagnitude` ya existe).
- **Contaminación lumínica.** `zenithSkyBrightness` ya aclara el fondo. Falta que también esconda las estrellas que quedan bajo la magnitud límite. Serviría para enseñar por qué en la ciudad se ven menos estrellas.
- **Luna y planetas.** Venus es central en el contenido maya y mexica.
