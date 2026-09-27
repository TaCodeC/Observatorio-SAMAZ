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
