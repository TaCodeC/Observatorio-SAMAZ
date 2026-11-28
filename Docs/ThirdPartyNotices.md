# Avisos de terceros

## Trazado de constelaciones moderno de Stellarium

La beta de constelaciones deriva sus polilíneas HIP de:

- Proyecto: Stellarium, cultura celeste `modern`.
- Archivo fuente: `skycultures/modern/index.json`.
- Repositorio: <https://github.com/Stellarium/stellarium>.
- Commit fijado: `daace2add6a1bf886e8ee1934f51e9c69f818d18`.
- SHA-256 del archivo importado: `1f2f5ffd6c9e25a7d0dcfdbf1f756e2db03dd3b8ed4ec016a2839b09f6b0fe1e`.
- Autores atribuidos por la fuente: Stellarium's team.
- Licencia declarada por la fuente para texto y datos: **CC BY-SA 4.0**.

La adaptación de SAMAZ conserva sólo los códigos de figura, nombres visibles y secuencias de identificadores HIP. Se genera de manera reproducible con `Tools/import_stellarium_modern_constellations.py` como `Assets/Resources/Constellations/ModernConstellationLines.json`.

Al redistribuir o modificar este asset derivado se debe mantener la atribución anterior y cumplir los términos de CC BY-SA 4.0. Consulte el texto de licencia y las notas de procedencia de Stellarium en:

- <https://github.com/Stellarium/stellarium/blob/daace2add6a1bf886e8ee1934f51e9c69f818d18/skycultures/modern/description.md>
- <https://creativecommons.org/licenses/by-sa/4.0/>

## Ilustraciones de constelaciones de Stellarium

Las ilustraciones de figuras que se muestran sobre la bóveda proceden de la misma cultura celeste:

- Autor: **Johan Meuris** (créditos de Stellarium, `CREDITS.md` §4.10: «Constellation art … created by Johan Meuris»).
- Proyecto: Stellarium, cultura celeste `modern`, carpeta `skycultures/modern/illustrations/`.
- Commit fijado: `daace2add6a1bf886e8ee1934f51e9c69f818d18` (el mismo que las líneas).
- Licencia declarada por la fuente para las ilustraciones: **Free Art License** (Licence Art Libre 1.3) — <https://artlibre.org/licence/lal/en/>.

SAMAZ incluye 85 archivos PNG **sin modificar** en `Assets/Resources/Constellations/Art/`; el SHA-256 de cada uno queda registrado en `Assets/Resources/Constellations/ModernConstellationArt.json`, junto con las tres anclas (píxel → estrella HIP) que Stellarium usa para colocarlos. Unity los comprime al importar (formato de un canal) sin alterar la obra. Se descargan de forma reproducible con el mismo `Tools/import_stellarium_modern_constellations.py`.

La Free Art License permite copiar, distribuir y transformar la obra, incluso con fines comerciales, siempre que se mantenga la atribución al autor, se indique la licencia y dónde obtener la obra original, y que las obras derivadas de las ilustraciones se distribuyan bajo la misma licencia.

## Fondo de la Vía Láctea (NASA SVS / Gaia)

`Assets/Resources/Sky/MilkyWayGaiaDR2.png` deriva de **«Deep Star Maps 2020»**, de Ernie Wright, NASA/Goddard Space Flight Center Scientific Visualization Studio (<https://svs.gsfc.nasa.gov/4851>), calculado con 1,700 millones de estrellas de Hipparcos-2, Tycho-2 y Gaia DR2.

- Crédito que pide la fuente: «NASA/Goddard Space Flight Center Scientific Visualization Studio». Datos Gaia: ESA/Gaia/DPAC.
- Archivos usados: `milkyway_2020_4k.exr` (fondo sin estrellas Hipparcos/Tycho) y `hiptyc_2020_4k.exr` (estrellas Hipparcos/Tycho).
- Transformación de SAMAZ: se borran del segundo mapa las 15,599 estrellas que la app ya dibuja desde HYG, el resto (Tycho-2, magnitudes 7 a 11.5) se suaviza como luz no resuelta y se suma al primero. Así ninguna estrella se cuenta dos veces. El resultado se guarda con codificación asinh en un PNG de 8 bits.
- Calibración: una estrella de V = 0 suma 106 × sec δ en `hiptyc_2020_4k` (mediana de 11,929 estrellas HYG de magnitud 5 a 7), lo que convierte el mapa en brillo superficial en mag/arcsec².
- Se regenera con `Tools/build_milky_way_background.py`, que también imprime la calibración.

## Figuras y textos mesoamericanos

Las figuras de `Assets/Resources/Constellations/Cultures/` y los textos de `Assets/Resources/Constellations/ConstellationInfo_es.json` los escribió SAMAZ a partir de las fuentes publicadas que cita cada sección (Sahagún, Tezozómoc, el Popol Vuh, los murales de Bonampak, el Códice de París y estudios modernos como los de Aveni, Schele, Tedlock y Milbrath). Las líneas son una ayuda visual: las fuentes identifican las estrellas, no el trazo exacto.

- Colotl y Sinaan Ek' reutilizan el trazo moderno de Escorpio de Stellarium (CC BY-SA 4.0, ver arriba).
- No se incluye nada de la cultura celeste `aztec` de Stellarium, que tiene licencia GPL 2.0.
- Estado: borrador pendiente de revisión por una persona especialista en arqueoastronomía (`reviewStatus` del JSON).

## Meta XR Core SDK

La versión para Quest usa el Meta XR Core SDK (`com.meta.xr.sdk.core` 209.0.0, del registro de paquetes de Meta `https://npm.developer.oculus.com`) para `OVRCameraRig`, `OVRManager` y los modelos de los mandos Touch.

- Licencia: Oculus SDK License Agreement (https://developers.meta.com/horizon/licenses/oculussdk/). Es gratuita pero propietaria, no de código abierto; © Meta Platforms, Inc. y afiliadas.
- El Package Manager de Unity lo descarga; no se copia en el repositorio.
- El SDK pide en el Editor consentimiento para enviar telemetría de uso del Editor a Meta; la respuesta se cambia después en *Unity ▸ Settings ▸ Meta XR*.
