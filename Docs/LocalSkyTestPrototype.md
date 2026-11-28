# Prototipo de ubicación y misiones — escena TEST

Esta iteración sólo se activa en `Assets/Scenes/test.unity`. Es una interfaz de prueba en pantalla para comprobar el cálculo de cielo local antes de diseñar la interfaz diegética de VR.

## Uso

1. Ejecutar la escena `test`.
2. Usar el panel izquierdo para elegir una ciudad. El cielo se recalcula con la coordenada, altitud y hora UTC actuales.
3. El cuadro superior derecho muestra el rumbo geográfico de la cámara, su altura de mirada y la ubicación activa. El norte virtual respeta la calibración `northYaw` de `LocalSkyController`.
4. La ficha de la estrella bajo la mirada aparece debajo de ese cuadro. Se movió allí para no invadir la referencia de orientación.
5. Un clic breve sobre una estrella intenta seleccionarla; mantener el clic izquierdo y arrastrar sobre el cielo rota la cámara. Los gestos que empiezan sobre un botón del HUD se reservan para la interfaz.
6. Mantener una estrella centrada durante `2.25 s` también abre su vista de detalle. La representación se aproxima desde la bóveda y se mantiene delante del observador; `Esc` la cierra.
7. En la parte inferior del panel izquierdo, elegir una misión. Para completarla hay que mantener una estrella objetivo dentro de `1.25°` del centro durante `1.25 s`.

La configuración de TEST usa arrastre con el botón izquierdo y deja el cursor libre, con una tolerancia de `6 px` para distinguir un clic de un arrastre.

## Ubicaciones curadas

Las coordenadas siguen el convenio interno: latitud norte positiva, longitud este positiva y elevación en metros sobre el nivel medio del mar. No se persiste ninguna de estas selecciones.

| Ubicación | Latitud | Longitud | Elevación | Propósito de prueba | Fuente |
| --- | ---: | ---: | ---: | --- | --- |
| Guanajuato, México | 21.0160975 | -101.2536214 | 2020 m | Altiplano mexicano | [INEGI: Guanajuato](https://www.inegi.org.mx/contenidos/productos/prod_serv/contenidos/espanol/bvinegi/productos/nueva_estruc/889463909286.pdf) |
| Mazatlán, México | 23.2003158 | -106.4222214 | 10 m | Costa del Pacífico y sede SAMAZ | [INEGI: Sinaloa](https://www.inegi.org.mx/contenidos/productos/prod_serv/contenidos/espanol/bvinegi/productos/nueva_estruc/889463911173.pdf) |
| Ciudad de México, México | 19.4333333 | -99.1333333 | 2240 m | Comparación local de altitud | [INEGI: Ciudad de México](https://www.inegi.org.mx/contenidos/productos/prod_serv/contenidos/espanol/bvinegi/productos/historicos/2104/702825200794/702825200794_1.pdf) |
| Greenwich, Reino Unido | 51.4772222 | 0.0000000 | 46 m | Meridiano cero | [Royal Geographical Society](https://www.rgs.org/media/5oilgjyd/backgroundinformationandcontext.pdf) |
| Quito, Ecuador | -0.2150000 | -78.5025000 | 2823 m | Cercanía al ecuador | [Observatorio Astronómico de Quito](https://oaq.epn.edu.ec/documentos/boletin2020.pdf) |
| Tromsø, Noruega | 69.6493000 | 18.9557100 | 5 m | Círculo polar ártico | [Kartverket](https://stadnamn.kartverket.no/fakta/86632) |
| Tokio, Japón | 35.6916667 | 139.7500000 | 6 m | Longitud oriental | [Japan Meteorological Agency](https://www.data.jma.go.jp/stats/etrn/view/monthly_s3_en.php?block_no=47662&view=2) |
| Sídney, Australia | -33.8607000 | 151.2050000 | 39 m | Hemisferio sur oriental | [Bureau of Meteorology](https://www.bom.gov.au/clim_data/cdio/metadata/pdf/siteinfo/IDCJMD0040.066062.SiteInfo.pdf) |
| Ushuaia, Argentina | -54.8108889 | -68.2956944 | 25 m | Latitud austral extrema | [Administración Portuaria de Ushuaia](https://www.argentina.gob.ar/economia/agencia-nacional-de-puertos-y-navegacion/puertos/ushuaia) |

Los puntos mundiales se escogieron para forzar diferencias visibles en el horizonte, el polo celeste y las estrellas accesibles; no representan la posición exacta de cada jugador.

## Misiones incluidas

- Localiza Polaris (`HIP 11767`).
- Localiza Orión (cualquier estrella HYG con código IAU `Ori`).
- Localiza Sirius (`HIP 32349`).
- Localiza la Osa Mayor (código IAU `UMa`).
- Localiza Vega (`HIP 91262`).

`CelestialMissionController` pregunta al `StellarVaultRenderer` tanto por visibilidad como por la estrella centrada. Así no hay una segunda matemática de misión que pueda separarse del renderizado, de la selección o del horizonte local.

## Selección y vista de detalle

`StellarFlyCameraController` sólo clasifica el gesto de ratón y emite una posición de pantalla para un clic breve. `StarDetailController` convierte esa posición en un rayo y pregunta al mismo `StellarVaultRenderer` que dibuja la bóveda; por ello el clic, la mirada, las misiones y el horizonte local comparten un único catálogo y marco de coordenadas.

La esfera de inspección es un único objeto procedural con `StarDetailURP.shader`. `StarDetailAppearanceFactory` deriva su color, intensidad, tamaño didáctico y patrón de granulación a partir de los campos ya conservados en el binario HYG: índice de color B-V, tipo espectral, luminosidad, magnitud y semilla visual. El efecto no desplaza ni modifica la estrella original de la bóveda.

## Beta de constelaciones

`ConstellationOverlayRenderer` añade a TEST un trazado de figuras occidentales modernas. El botón **Líneas** del panel izquierdo (`UbicacionesTest`) —o la tecla `C`— alterna entre:

1. `misión`: sólo la figura de la constelación vinculada a la misión actual; también funciona para una misión de estrella, resolviendo primero su código IAU en HYG.
2. `todas`: las 88 figuras para inspección visual.
3. `oculto`: sin trazado.

La fuente de topología es la cultura celeste `modern` de Stellarium, fijada al commit `daace2add6a1bf886e8ee1934f51e9c69f818d18` y convertida de forma reproducible con `Tools/import_stellarium_modern_constellations.py`. El asset resultante conserva sólo polilíneas de identificadores HIP: 88 figuras, 219 polilíneas, 695 segmentos y 710 HIP únicos. La validación de editor comprueba que los 710 HIP se resuelven en el HYG incluido antes de que el trazado llegue a ejecución.

```text
Stellarium Modern (HIP, offline) ──importador──> catálogo compacto
                                                  │
HYG + Astronomy Engine ──> StellarVaultRenderer ─┴──> una malla de arcos geodésicos
                                                        (mismo marco local y mismo horizonte)
```

No se usa Skyhook ni un segundo motor de posiciones para esta beta: HYG ya contiene los extremos HIP y `StellarVaultRenderer` ya realiza el marco local de la ubicación/hora. Cada arco consulta la dirección que la propia bóveda está renderizando, por lo que se actualiza junto con ella al cambiar de ciudad, tiempo u horizonte. Las líneas se agrupan en una sola malla con un solo material, en vez de crear cientos de `LineRenderer`, para preservar el presupuesto de Quest.

### Estilo de las líneas

Cada segmento es una cinta tangente a la bóveda (no un tubo), de ancho angular constante, dibujada con `ConstellationFigureLineURP.shader`:

- **Núcleo antialiasado** en el propio shader (`fwidth`). Si el núcleo mide menos de un píxel se mantiene a un píxel y se atenúa según su cobertura real, de modo que las líneas lejanas se desvanecen en vez de parpadear en el visor.
- **Halo suave** alrededor del núcleo, que llega a cero en el borde de la geometría.
- **Huecos junto a las estrellas**: la línea se detiene antes de cada estrella, con un hueco mayor cuanto más brillante es (`starGapMinDegrees`–`starGapMaxDegrees`), y se desvanece en los extremos.
- **Realce en `todas`**: la figura de la misión conserva la intensidad completa y las demás bajan a `backgroundFigureOpacity`.
- **Fundido** al mostrar u ocultar el trazado.

`ConstellationLineURP.shader` sigue existiendo porque lo usan los `LineRenderer` del trazo del jugador en la actividad de dibujo.

### Ilustraciones

`ConstellationArtRenderer` dibuja las ilustraciones de figuras de la cultura `modern` de Stellarium (arte de Johan Meuris, Free Art License) sobre las mismas figuras que muestra el trazado: la de la misión en `misión`, todas en `todas` y ninguna en `oculto`. El botón **Dibujos** —o la tecla `B`— las activa o desactiva. En la actividad **Dibujar** la ilustración permanece oculta mientras se traza y aparece con un fundido al completar la figura.

Stellarium trae ilustración propia para 85 de las 88 figuras: Puppis y Vela están dibujadas dentro de Argo Navis (Carina) y Serpens dentro de Ophiuchus. Cada ilustración fija tres píxeles de su imagen a tres estrellas HIP (255 HIP ancla distintos, todos presentes en el HYG incluido). La colocación replica la de Stellarium (`ConstellationMgr.cpp`): una transformación afín lleva el plano de la imagen al plano que pasa por las tres estrellas, se tesela en una rejilla y cada vértice se proyecta de nuevo sobre la esfera. Las direcciones de las anclas salen de `StellarVaultRenderer`, así que el dibujo sigue a las estrellas al cambiar de ciudad u hora y se recorta en el mismo horizonte.

Los PNG se copian sin modificar a `Assets/Resources/Constellations/Art/`; `ConstellationArtTexturePostprocessor` los importa con un solo canal (EAC_R en Android, BC4 en PC), mipmaps y filtro trilineal para que los trazos finos no parpadeen en VR. Se mezclan de forma aditiva: el negro de la imagen deja el cielo intacto.

`ConstellationArtURP.shader` les da un aspecto estelar sin tocar la obra:

- **Halo nebular**: un mipmap grueso de la misma textura (`glowMipLevel`) sirve de desenfoque gratuito; su color deriva lentamente entre `glowTint` y `nebulaTint`.
- **Polvo estelar**: chispas procedurales que titilan sólo junto a los trazos; las que medirían menos de dos píxeles se apagan para no generar ruido en el visor.
- **Encendido**: al aparecer, el dibujo se enciende desde sus tres estrellas ancla hacia fuera, con un frente brillante (`revealSeconds`, `revealEdgeStrength`); al ocultarse se disuelve al doble de velocidad.
- El trabajo procedural se salta en los píxeles negros, que son la mayor parte de cada imagen, para cuidar el presupuesto de Quest en el modo `todas`.

Las ilustraciones son el arte de Stellarium, no material de la IAU.

```text
Stellarium Modern index.json ──importador──> ModernConstellationLines.json (topología HIP)
        │                                └──> ModernConstellationArt.json + Art/*.png (anclas HIP)
        │
HYG + Astronomy Engine ──> StellarVaultRenderer ──┬──> ConstellationOverlayRenderer (una malla de cintas)
                                                  └──> ConstellationArtRenderer (una malla curva por ilustración)
```

Las líneas de figuras **no** son una geometría oficial de la IAU; la IAU estandariza las 88 constelaciones y sus fronteras. Por ello la interfaz y el código las describen como el *trazado occidental moderno de Stellarium*, no como líneas IAU oficiales. La procedencia y condiciones de redistribución están documentadas en `Docs/ThirdPartyNotices.md`.

## Límite científico y siguiente iteración

Esta primera vista no afirma composición química ni una superficie observada de la estrella. El HYG binario local no conserva abundancias, temperatura efectiva medida, radio/masa medidos, gravedad superficial, edad, rotación, campos magnéticos ni parámetros de variabilidad. Por eso el panel llama explícitamente a temperatura y radio **estimados** y etiqueta la esfera como modelo visual didáctico.

Para la siguiente iteración, la ruta propuesta es una importación offline opcional de Gaia DR3 enlazada por HIP/Gaia, con un `StarDetailCatalog` compacto indexado por HIP y con procedencia/indicadores de calidad. Debe conservar los valores y sus incertidumbres cuando estén disponibles: temperatura efectiva, `log g`, metalicidad, radio, luminosidad, masa y edad. Gaia DR3 publica estos productos astrofísicos y evolutivos; se deberán filtrar por las banderas de calidad del propio catálogo antes de alimentar el shader. No se harán consultas de red durante la experiencia VR.

## Límite deliberado

En el escritorio el HUD es `ScreenSpaceOverlay`, adecuado para depurar TEST con teclado, ratón o pantalla táctil. El botón `×` lo cierra y la tecla `M` lo vuelve a abrir.

En el visor las mismas acciones forman un solo **menú flotante** (`VrFloatingMenu`) de 0.62 m a 0.8 m de los ojos, 12° por debajo de la mirada (unos 42° × 27° de la vista). Tiene tres columnas: Lugar, Cielo y Misión. Se maneja con el rayo del mando derecho: el gatillo pulsa y el rayo termina en el panel con un punto de cursor. Al abrirse aparece delante del jugador y luego se queda quieto en la sala: se puede mirar el cielo, girar o hacer giros rápidos sin arrastrarlo. Sólo cuando la cabeza se aleja más de 120° alrededor de la vertical vuelve a deslizarse al frente. Mirar al cenit no lo mueve, porque el rumbo se toma del vector derecho de la cabeza. `× Cerrar` lo oculta y el botón de menú del mando izquierdo lo muestra otra vez. Para revisarlo sin visor, poner `presentation = MenuFlotante` en `LocalSkyTestHud`.

Sigue siendo una superficie de depuración, no la interfaz final de Quest.
