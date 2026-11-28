# Contenido cultural, lentes y narración

Esta guía explica cómo se agrega y se revisa la información sobre constelaciones para niños.

## Qué hay en la app

- **Panel de constelación** (`ConstellationInfoPanel`, en la cámara). Aparece cuando miras una figura durante 0.6 s. Es un panel flotante en el espacio 3D, así que sirve igual en escritorio y en el visor. Tiene cuatro pestañas: *Qué es*, *Mexicas*, *Mayas* y *México hoy*. Las pestañas sin texto no se muestran.
- **Datos calculados**. La pestaña *Qué es* agrega datos que salen del catálogo HYG y de la ubicación del observador, sin escribirlos a mano: la estrella más brillante, cuántas estrellas se ven a simple vista, el mes en que se ve mejor, si desde ahí sale sobre el horizonte y si ahora mismo está arriba.
- **Lentes culturales** (`SkyCultureController`, en la bóveda). Dibujan sobre las mismas estrellas las figuras modernas, mexicas o mayas, con sus nombres escritos en el cielo. Las figuras son listas de estrellas HIP, igual que las modernas, así que nunca se mueven de su lugar real.
- **Narración** (`ConstellationNarrator`). Reproduce una voz por pestaña cuando existe el audio.

Controles de escritorio:

| Tecla | Acción |
|---|---|
| V | Cambiar el cielo: moderno, mexica o maya |
| T / Shift+T | Pestaña siguiente / anterior |
| G | Fijar o soltar el panel |
| N | Escuchar o callar la narración |

El HUD de prueba tiene los botones *Cielo* y *Aire* (atmósfera). Los métodos públicos `CycleCulture`, `NextTab`, `TogglePinned` y `PlayNarration` son los que tendrán que llamar los mandos de Meta Quest.

## Dónde está el contenido

| Archivo | Qué contiene |
|---|---|
| `Assets/Resources/Constellations/ConstellationInfo_es.json` | Nombres en español, significado de las 88 constelaciones y textos por pestaña. También incluye la Vía Láctea, el Sol y las 10 figuras mesoamericanas. |
| `Assets/Resources/Constellations/Cultures/MexicaConstellationLines.json` | Figuras mexicas: Tianquiztli, Mamalhuaztli, Citlaltlachtli, Colotl y Xonecuilli. |
| `Assets/Resources/Constellations/Cultures/MayaConstellationLines.json` | Figuras mayas: Áak, Oxib' Xk'ub', Tzab, Sinaan Ek' y Wuqub' Kaqix. |

Cada sección del JSON tiene estos campos:

- `tab`: `que-es`, `mexica`, `maya` o `mexico-hoy`.
- `hasData`: en `false` oculta la sección sin borrarla. Sirve para guardar borradores.
- `title` y `text`: el texto para niños de 10 a 12 años. Conviene no pasar de unas 80 palabras.
- `certainty`: solo para las pestañas culturales. Vale `establecida` (lo registran las fuentes históricas), `probable` (interpretación de especialistas) o `debatida` (todavía se discute). El panel lo muestra en cursiva.
- `sources`: las fuentes. Son obligatorias en las pestañas *Mexicas* y *Mayas*, y las pruebas fallan si faltan.

Una figura cultural se declara con `kind: "culturalFigure"` y un `hostCode`, la constelación de la UAI donde está. Al mirarla, el panel muestra el nombre de la figura y abre la pestaña de su cultura dentro de esa constelación. Las figuras de líneas usan `polylines`. Los cúmulos, como las Pléyades, usan `rings`: un círculo de `radiusDegrees` alrededor de sus estrellas.

**Estado del contenido:** es un borrador. Antes de presentarlo al público, una persona especialista en arqueoastronomía (INAH, UNAM o INAOE) debe revisar las pestañas *Mexicas* y *Mayas*. La ortografía de las palabras mayas también conviene revisarla con hablantes o con el INALI.

## Narración

El narrador busca primero `Assets/Resources/Narration/<id>_<pestaña>` (por ejemplo `Tau_mexica.wav`) y, si no existe, `Assets/Resources/Narration/Placeholder/<id>_<pestaña>`.

- **Para probar:** `python3 Tools/generate_placeholder_narration.py` crea voces sintéticas con la voz Paulina (es-MX) de macOS. Con `--all` también narra el significado de las 88 constelaciones. Esas voces de Apple no se pueden distribuir, por eso la carpeta `Placeholder/` está en `.gitignore`. **Bórrala antes de compilar un APK público.**
- **Para la versión final:** graba una voz humana con el mismo nombre de archivo (`.wav` u `.ogg`, mono, 22–44 kHz) y guárdala en `Assets/Resources/Narration/`. La grabación tiene prioridad sobre el placeholder.

## Pruebas

`Assets/Tests/Editor/SkyCultureContentTests.cs` comprueba lo siguiente:

- Las 88 constelaciones tienen nombre y significado.
- Las secciones culturales declaran su certeza y sus fuentes.
- Cada estrella de cada figura existe en HYG y pertenece a la constelación que abre el panel.
- La escena TEST tiene conectados los componentes.
