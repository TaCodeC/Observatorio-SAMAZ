"""Exports everything the observatory knows about stars and constellations to one Excel workbook.

    python3 Tools/export_content_excel.py . Docs/ContenidoEstrellasYConstelaciones.xlsx

Needs openpyxl (pip install openpyxl). Reads the same files the app loads: the HYG binary,
star names, constellation texts, line figures, illustrations and missions.
"""
import json
import math
import os
import struct
import sys

from openpyxl import Workbook
from openpyxl.comments import Comment
from openpyxl.styles import Alignment, Font, PatternFill
from openpyxl.utils import get_column_letter

ROOT = sys.argv[1]
OUT = sys.argv[2]
RES = os.path.join(ROOT, "Assets/Resources")

FONT = "Arial"
HEADER_FILL = PatternFill("solid", fgColor="201A3D")
CALC_FILL = PatternFill("solid", fgColor="4A3F7A")
INPUT_FILL = PatternFill("solid", fgColor="FFFF00")
TAB_NAMES = {"que-es": "Qué es", "griega": "Griegos", "mexica": "Mexicas", "maya": "Mayas", "mexico-hoy": "México hoy"}
ROMAN = ["I", "II", "III", "IV", "V", "VI", "VII", "VIII", "IX", "X", "XI", "XII", "XIII", "XIV", "XV"]
MONTHS = ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"]
CULTURE_NAMES = {"mexica": "Mexica", "maya": "Maya", "": ""}
KIND_NAMES = {"constellation": "Constelación (UAI)", "culturalFigure": "Figura cultural", "milkyWay": "Vía Láctea", "sun": "Sol"}
MISSION_KINDS = {
    "star": "Encontrar una estrella",
    "constellation": "Encontrar una constelación",
    "figure": "Encontrar una figura de otra cultura",
    "trace": "Trazar una figura",
    "zoom": "Ver una estrella de cerca",
    "learn": "Leer o escuchar una tarjeta",
    "culture": "Mirar el cielo de otra cultura",
    "time": "Mover el reloj del cielo",
}


def load(path):
    with open(os.path.join(RES, path), encoding="utf-8") as handle:
        return json.load(handle)


# ───────────────────────────── Data ─────────────────────────────

info = load("Constellations/ConstellationInfo_es.json")
entries = info["entries"]
entry_by_id = {entry["id"]: entry for entry in entries}
modern = load("Constellations/ModernConstellationLines.json")
mexica = load("Constellations/Cultures/MexicaConstellationLines.json")
maya = load("Constellations/Cultures/MayaConstellationLines.json")
art = load("Constellations/ModernConstellationArt.json")
missions = load("Missions/MisionesObservatorio_es.json")
# The same Spanish names the app shows (Assets/Scripts/SpanishStarNames.cs).
SPANISH_STAR_NAMES = {
    "Sirius": "Sirio", "Canopus": "Canopo", "Arcturus": "Arturo", "Procyon": "Proción", "Aldebaran": "Aldebarán",
    "Pollux": "Pólux", "Castor": "Cástor", "Spica": "Espiga", "Regulus": "Régulo", "Alcyone": "Alcíone",
    "Taygeta": "Taígeta", "Merope": "Mérope", "Phecda": "Fecda", "Alphard": "Alfard",
}
with open(os.path.join(ROOT, "Assets/StreamingAssets/Data/star_names.json"), encoding="utf-8") as handle:
    star_names = {int(hip): SPANISH_STAR_NAMES.get(name, name) for hip, name in json.load(handle).items()}

with open(os.path.join(ROOT, "Assets/StreamingAssets/Data/hyg_stars.bytes"), "rb") as handle:
    raw = handle.read()
count = struct.unpack_from("<4sIII", raw, 0)[2]
stars = []
for index in range(count):
    hip, ra, dec, mag, ci, dist, lum, spect, con, _, flags = struct.unpack_from("<iffffff8s4s4sI", raw, 16 + 48 * index)
    if mag < -20:
        continue  # HYG's Sun record: the app draws the Sun on its own.
    stars.append({
        "hip": hip if hip > 0 else None,
        "name": star_names.get(hip, "") if hip > 0 else "",
        "con": con.rstrip(b"\0").decode(),
        "mag": round(mag, 2),
        "ci": None if ci != ci else round(ci, 3),
        "dist": None if not (0 < dist < 100000) else round(dist, 2),
        "lum": round(lum, 4) if lum > 0 else None,
        "spect": spect.rstrip(b"\0").decode().strip(),
        "ra": ra,
        "dec": dec,
    })
star_by_hip = {star["hip"]: star for star in stars if star["hip"]}

figure_names = {}
for figure in modern["figures"]:
    figure_names[figure["code"]] = entry_by_id.get(figure["code"], {}).get("name", figure["displayName"])
for document in (mexica, maya):
    for figure in document["figures"]:
        figure_names[figure["code"]] = entry_by_id.get(figure["code"], {}).get("name", figure["displayName"])


def constellation_name(code):
    entry = entry_by_id.get(code)
    return entry["name"] if entry else code


def star_label(hip):
    name = star_names.get(hip)
    return f"{name} (HIP {hip})" if name else f"HIP {hip}"


def figure_hips(figure):
    hips = []
    for path in figure.get("polylines", []) or []:
        hips.extend(path["hipIds"])
    for ring in figure.get("rings", []) or []:
        hips.extend(ring["hipIds"])
    return list(dict.fromkeys(hips))


def centre(hips):
    x = y = z = 0.0
    for hip in hips:
        star = star_by_hip.get(hip)
        if star is None:
            continue
        x += math.cos(star["dec"]) * math.cos(star["ra"])
        y += math.cos(star["dec"]) * math.sin(star["ra"])
        z += math.sin(star["dec"])
    norm = math.sqrt(x * x + y * y + z * z)
    if norm < 1e-9:
        return None
    ra_hours = (math.degrees(math.atan2(y, x)) % 360.0) / 15.0
    dec_degrees = math.degrees(math.asin(z / norm))
    return round(ra_hours, 3), round(dec_degrees, 2)


all_figures = {figure["code"]: figure for document in (modern, mexica, maya) for figure in document["figures"]}

# ── The star card's words (StarDetailAppearanceFactory, ported line by line) ──
SOLAR_K = 5772.0


def spectral_class(spect):
    for char in spect.upper():
        if char in "OBAFGKM":
            return char
    return ""


def temperature_kelvin(ci, spect):
    if ci is not None:
        bv = min(2.0, max(-0.4, ci))
        return min(40000.0, max(2300.0, 4600.0 * (1.0 / (0.92 * bv + 1.7) + 1.0 / (0.92 * bv + 0.62))))
    return {"O": 30000.0, "B": 15000.0, "A": 8500.0, "F": 6750.0, "G": 5750.0, "K": 4500.0, "M": 3200.0}.get(spectral_class(spect), SOLAR_K)


def radius_suns(lum, kelvin):
    if not lum or lum <= 0:
        return 1.0
    return min(1000.0, max(0.05, math.sqrt(lum) * (SOLAR_K / kelvin) ** 2))


def luminosity_class(spect, radius):
    index = 0
    while index < len(spect) and spectral_class(spect[index]) == "":
        index += 1
    index = min(index + 1, len(spect))
    while index < len(spect) and (spect[index].isdigit() or spect[index] == "."):
        index += 1
    start = index
    while index < len(spect) and spect[index] in "IV":
        index += 1
    numeral = spect[start:index]
    if numeral.startswith("IV"):
        return "subgiant"
    if numeral.startswith("V"):
        return "dwarf"
    if numeral.startswith("II"):
        return "giant"
    if numeral.startswith("I"):
        return "supergiant"
    if radius >= 100:
        return "supergiant"
    if radius >= 10:
        return "giant"
    return "subgiant" if radius >= 2.5 else "dwarf"


def star_type_words(star):
    kelvin = temperature_kelvin(star["ci"], star["spect"])
    cls = spectral_class(star["spect"])
    if not cls:
        cls = "B" if kelvin >= 10000 else "A" if kelvin >= 7500 else "F" if kelvin >= 6000 else "G" if kelvin >= 5200 else "K" if kelvin >= 3700 else "M"
    colour = {"O": "azul", "B": "azul", "A": "blanca", "F": "blanco-amarilla", "G": "amarilla", "K": "naranja"}.get(cls, "roja")
    kind = luminosity_class(star["spect"], radius_suns(star["lum"], kelvin))
    if kind == "supergiant":
        text = f"supergigante {colour}"
    elif kind == "giant":
        text = f"gigante {colour}"
    elif kind == "subgiant":
        text = f"subgigante {colour}"
    else:
        text = f"enana {colour}" if cls in "GKM" else f"estrella {colour} de secuencia principal"
    return text[0].upper() + text[1:]


# ── Narration files ──
NARRATION = os.path.join(RES, "Narration")
PLACEHOLDER = os.path.join(NARRATION, "Placeholder")
EXTENSIONS = (".wav", ".ogg", ".mp3", ".aif", ".aiff")


def voice_status(clip):
    if any(os.path.exists(os.path.join(NARRATION, clip + ext)) for ext in EXTENSIONS):
        return "Grabada"
    if any(os.path.exists(os.path.join(PLACEHOLDER, clip + ext)) for ext in EXTENSIONS):
        return "Sólo voz de prueba"
    return "Falta"


# ── Missions: which stars they mention ──
mission_rows = []
missions_by_hip = {}
acts = missions.get("acts") or missions.get("chapters", [])


def act_label(index, act):
    sky = act.get("sky") or {}
    night = f"{sky['day']} de {MONTHS[sky['month'] - 1]}, {sky['hour']}:{sky.get('minute', 0):02d}" if sky.get("month") else "hora libre"
    group = "México" if act.get("group") == "mexicano" else "General y griego"
    return f"Acto {ROMAN[index - 1] if index <= len(ROMAN) else index}. {act['title']} ({group}; noche: {night})"


for chapter_index, chapter in enumerate(acts, start=1):
    for mission in chapter["missions"]:
        kind = mission.get("kind", "")
        hip = mission.get("hip", 0) or 0
        code = mission.get("code", "") or ""
        if kind in ("star", "zoom"):
            target = star_label(hip) if hip else "Cualquier estrella"
            if hip:
                missions_by_hip.setdefault(hip, []).append(mission["title"])
        elif kind == "learn":
            tab = TAB_NAMES.get(mission.get("tab", ""), mission.get("tab", ""))
            target = f"Pestaña «{tab}» de " + ("cualquier constelación" if code == "*" else figure_names.get(code, code))
        elif kind == "culture":
            target = "Cielo " + CULTURE_NAMES.get(mission.get("culture", ""), mission.get("culture", "")).lower()
        elif kind == "time":
            target = "El reloj, dos horas"
        else:
            target = figure_names.get(code, code)
        mission_rows.append([
            len(mission_rows) + 1,
            act_label(chapter_index, chapter),
            mission["id"],
            MISSION_KINDS.get(kind, kind),
            target,
            mission.get("title", ""),
            mission.get("instruction", ""),
            mission.get("success", ""),
            f"mision_{mission['id']}",
            voice_status(f"mision_{mission['id']}"),
        ])

# ───────────────────────────── Workbook helpers ─────────────────────────────

wb = Workbook()
wb.remove(wb.active)


def sheet(title, headers, widths, calculated=(), notes=None):
    ws = wb.create_sheet(title)
    for column, header in enumerate(headers, start=1):
        cell = ws.cell(row=1, column=column, value=header)
        cell.font = Font(name=FONT, bold=True, color="FFFFFF", italic=column in calculated)
        cell.fill = CALC_FILL if column in calculated else HEADER_FILL
        cell.alignment = Alignment(wrap_text=True, vertical="center")
        if notes and header in notes:
            cell.comment = Comment(notes[header], "SAMAZ")
        elif column in calculated:
            cell.comment = Comment("Columna calculada con una fórmula a partir de otras columnas o de la hoja Catálogo HYG.", "SAMAZ")
    for column, width in enumerate(widths, start=1):
        ws.column_dimensions[get_column_letter(column)].width = width
    ws.row_dimensions[1].height = 34
    ws.freeze_panes = "B2"
    return ws


def write_rows(ws, rows, wrap_columns=(), formats=None):
    formats = formats or {}
    for row_index, row in enumerate(rows, start=2):
        for column, value in enumerate(row, start=1):
            cell = ws.cell(row=row_index, column=column, value=value)
            cell.font = Font(name=FONT, size=10)
            wrap = column in wrap_columns
            cell.alignment = Alignment(wrap_text=wrap, vertical="top")
            if column in formats:
                cell.number_format = formats[column]
    last = get_column_letter(ws.max_column)
    ws.auto_filter.ref = f"A1:{last}{max(2, len(rows) + 1)}"


# ───────────────────────────── Catálogo HYG ─────────────────────────────
# Written first so its size fixes the ranges the other sheets count over.
catalog_sorted = sorted(stars, key=lambda s: (s["con"], s["mag"]))
CAT_LAST = len(catalog_sorted) + 1
CAT = "'Catálogo HYG'!"
R_HIP = f"{CAT}$A$2:$A${CAT_LAST}"
R_NAME = f"{CAT}$B$2:$B${CAT_LAST}"
R_CON = f"{CAT}$C$2:$C${CAT_LAST}"
R_MAG = f"{CAT}$E$2:$E${CAT_LAST}"
R_KEY = f"{CAT}$N$2:$N${CAT_LAST}"

BRIGHTNESS = ('=IF({m}="","",IF({m}<0.5,"Es de las más brillantes del cielo.",IF({m}<2,"Brilla mucho.",'
              'IF({m}<3.5,"Se ve bien a simple vista.",IF({m}<5,"Se ve en un cielo sin luces de ciudad.",'
              '"Es muy tenue: busca un cielo muy oscuro.")))))')

# ───────────────────────────── Léeme ─────────────────────────────
readme = wb.create_sheet("Léeme")
readme.column_dimensions["A"].width = 30
readme.column_dimensions["B"].width = 95
readme.column_dimensions["C"].width = 14
readme["A1"] = "Observatorio Estelar SAMAZ · Estrellas y constelaciones"
readme["A1"].font = Font(name=FONT, size=16, bold=True)
readme["A2"] = ("Todo el contenido de la app sobre estrellas y constelaciones, exportado del proyecto el 28 de noviembre "
                "de 2026 (rama cierre/v1.0). Los textos son los mismos que leen y escuchan los niños en el visor.")
readme["A2"].alignment = Alignment(wrap_text=True, vertical="top")
readme.merge_cells("A2:C2")
readme.row_dimensions[2].height = 30
readme["A4"] = "Latitud del observador (°)"
readme["B4"] = 23.2
readme["B4"].fill = INPUT_FILL
readme["B4"].number_format = "0.0"
readme["C4"] = "← puedes cambiarla"
readme["A5"] = ("Mazatlán 23.2 · Guanajuato 21.0 · Ciudad de México 19.4 · Ushuaia −54.8. La hoja Constelaciones recalcula con "
                "ella qué tan alto llega cada figura y si se ve desde ese lugar.")
readme.merge_cells("A5:C5")
readme["A5"].alignment = Alignment(wrap_text=True)
readme.row_dimensions[5].height = 28

readme["A7"] = "Estado del contenido"
readme["A7"].font = Font(name=FONT, bold=True)
readme["A8"] = ("Los textos culturales y las misiones son un BORRADOR: antes de mostrarlos al público debe revisarlos una persona "
                "especialista en arqueoastronomía (INAH, UNAM o INAOE). " + info.get("reviewStatus", ""))
readme.merge_cells("A8:C8")
readme["A8"].alignment = Alignment(wrap_text=True, vertical="top")
readme.row_dimensions[8].height = 44

readme["A10"] = "Hoja"
readme["B10"] = "Qué contiene"
readme["C10"] = "Filas"
for cell in (readme["A10"], readme["B10"], readme["C10"]):
    cell.font = Font(name=FONT, bold=True, color="FFFFFF")
    cell.fill = HEADER_FILL
readme_rows_start = 11

readme["A30"] = "Cómo leer las hojas"
readme["A30"].font = Font(name=FONT, bold=True)
readme["A31"] = "Encabezado morado oscuro"
readme["B31"] = "Datos tal como están en la app."
readme["A31"].fill = HEADER_FILL
readme["A31"].font = Font(name=FONT, color="FFFFFF")
readme["A32"] = "Encabezado morado claro, en cursiva"
readme["B32"] = "Columna calculada con fórmula (se actualiza sola si cambian los datos o la latitud)."
readme["A32"].fill = CALC_FILL
readme["A32"].font = Font(name=FONT, color="FFFFFF", italic=True)
readme["A33"] = "Celda amarilla"
readme["B33"] = "Dato que puedes cambiar."
readme["A33"].fill = INPUT_FILL
for row in range(30, 34):
    for column in ("A", "B", "C"):
        cell = readme[f"{column}{row}"]
        if cell.font is None or cell.font.name != FONT:
            cell.font = Font(name=FONT, bold=cell.font.bold if cell.font else False, color=cell.font.color if cell.font else None,
                             italic=cell.font.italic if cell.font else False)
sheet_summary = []

# ───────────────────────────── Constelaciones ─────────────────────────────
headers = ["ID", "Tipo", "Código UAI", "Nombre", "Subtítulo", "Significado (lo que dice la tarjeta)", "Cultura",
           "Constelación donde está", "Pestañas con texto", "Ilustración", "Estrellas en el trazo",
           "AR del centro (h)", "Dec del centro (°)", "Mejor mes para verla", "Altura máxima desde tu latitud (°)",
           "¿Se ve desde tu latitud?", "Estrellas en el catálogo", "A simple vista (mag ≤ 6)",
           "Magnitud de la más brillante", "Su estrella más brillante", "Voz de «Qué es»"]
notes = {
    "AR del centro (h)": "Centro del trazo: promedio de las direcciones de sus estrellas (igual que la app).",
    "Mejor mes para verla": "Mes en que la figura cruza el meridiano hacia las 9 de la noche (misma fórmula que el panel de la app).",
    "Altura máxima desde tu latitud (°)": "90 − |latitud − declinación|. Usa la latitud de la hoja Léeme.",
    "¿Se ve desde tu latitud?": "«Nunca sale» si la altura máxima es 0° o menos; «Muy bajita» si es menor de 15° (como la app).",
    "Su estrella más brillante": "La de menor magnitud en el catálogo HYG con ese código de constelación.",
}
ws = sheet("Constelaciones", headers, [16, 18, 10, 22, 26, 50, 10, 20, 30, 14, 10, 10, 10, 14, 14, 16, 12, 12, 12, 24, 18],
           calculated=(14, 15, 16, 17, 18, 19, 20), notes=notes)
order = {"sun": 0, "milkyWay": 1, "constellation": 2, "culturalFigure": 3}
rows = []
for entry in sorted(entries, key=lambda e: (order.get(e["kind"], 9), e.get("culture", ""), e["name"])):
    code = entry.get("iauCode", "") or ""
    tabs = [TAB_NAMES.get(s["tab"], s["tab"]) for s in entry.get("sections", []) if s.get("hasData", True)]
    if entry.get("meaning") and "Qué es" not in tabs:
        tabs.insert(0, "Qué es")
    figure = all_figures.get(entry["id"]) or (all_figures.get(code) if code else None)
    hips = figure_hips(figure) if figure else []
    middle = centre(hips) if hips else None
    art_entry = next((a for a in art["figures"] if a["code"] == code), None) if code else None
    rows.append([
        entry["id"], KIND_NAMES.get(entry["kind"], entry["kind"]), code, entry["name"], entry.get("subtitle", ""),
        entry.get("meaning", ""), CULTURE_NAMES.get(entry.get("culture", ""), entry.get("culture", "")),
        constellation_name(entry["hostCode"]) if entry.get("hostCode") else "",
        " · ".join(tabs), f"Sí ({art_entry['texture']}.png)" if art_entry else "No", len(hips) or None,
        middle[0] if middle else None, middle[1] if middle else None,
        None, None, None, None, None, None, None,
        f"{entry['id']}_que-es",
    ])
write_rows(ws, rows, wrap_columns=(5, 6, 9), formats={12: "0.00", 13: "0.0", 15: "0", 19: "0.00"})
for r in range(2, len(rows) + 2):
    ws[f"N{r}"] = (f'=IF(L{r}="","",CHOOSE(MONTH(DATE(2025,1,1)+MOD(80+(L{r}-9)*365.2422/24,365.2422)),'
                   '"enero","febrero","marzo","abril","mayo","junio","julio","agosto","septiembre","octubre","noviembre","diciembre"))')
    ws[f"O{r}"] = f'=IF(M{r}="","",90-ABS(\'Léeme\'!$B$4-M{r}))'
    ws[f"P{r}"] = f'=IF(O{r}="","",IF(O{r}<=0,"Nunca sale",IF(O{r}<15,"Muy bajita","Sí")))'
    ws[f"Q{r}"] = f'=IF(C{r}="","",COUNTIFS({R_CON},C{r}))'
    ws[f"R{r}"] = f'=IF(C{r}="","",COUNTIFS({R_CON},C{r},{R_MAG},"<=6"))'
    ws[f"S{r}"] = f'=IF(C{r}="","",_xlfn.MINIFS({R_MAG},{R_CON},C{r}))'
    match = f'MATCH(C{r}&"|"&ROUND(S{r}*100,0),{R_KEY},0)'
    ws[f"T{r}"] = f'=IF(C{r}="","",IFERROR(IF(INDEX({R_NAME},{match})="","HIP "&INDEX({R_HIP},{match}),INDEX({R_NAME},{match})),""))'
    for column in "NOPQRST":
        ws[f"{column}{r}"].font = Font(name=FONT, size=10)
    ws[f"O{r}"].number_format = "0"
    ws[f"S{r}"].number_format = "0.00"
sheet_summary.append(("Constelaciones", "Las 88 constelaciones de la UAI, las 10 figuras mexicas y mayas, la Vía Láctea y el Sol: nombre, significado, pestañas, ilustración y datos calculados del catálogo.", len(rows)))

# ───────────────────────────── Textos para niños ─────────────────────────────
headers = ["ID", "Nombre", "Pestaña", "Título", "Texto", "Qué tan seguro es", "Fuentes", "Se muestra en la app", "Palabras", "Archivo de voz", "Voz"]
notes = {"Qué tan seguro es": "establecida: lo registran las fuentes históricas · probable: interpretación de especialistas · debatida: todavía se discute.",
         "Se muestra en la app": "«No» = borrador guardado con hasData = false; la app no lo enseña.",
         "Voz": "Grabada = voz humana definitiva · Sólo voz de prueba = voz sintética de macOS, no se puede publicar · Falta."}
ws = sheet("Textos para niños", headers, [16, 22, 12, 30, 90, 14, 50, 12, 9, 22, 18], calculated=(9,), notes=notes)
rows = []
for entry in sorted(entries, key=lambda e: (order.get(e["kind"], 9), e["name"])):
    sections = entry.get("sections", []) or []
    tabs_done = {s["tab"] for s in sections}
    if "que-es" not in tabs_done and entry.get("meaning"):
        rows.append([entry["id"], entry["name"], "Qué es", entry.get("subtitle", "") or entry["name"], entry["meaning"], "", "", "Sí", None,
                     f"{entry['id']}_que-es", voice_status(f"{entry['id']}_que-es")])
    for section in sorted(sections, key=lambda s: list(TAB_NAMES).index(s["tab"]) if s["tab"] in TAB_NAMES else 9):
        clip = f"{entry['id']}_{section['tab']}"
        rows.append([entry["id"], entry["name"], TAB_NAMES.get(section["tab"], section["tab"]), section.get("title", ""), section.get("text", ""),
                     section.get("certainty", ""), "\n".join(section.get("sources", []) or []), "Sí" if section.get("hasData", True) else "No", None,
                     clip, voice_status(clip)])
write_rows(ws, rows, wrap_columns=(4, 5, 7))
for r in range(2, len(rows) + 2):
    ws[f"I{r}"] = f'=IF(LEN(TRIM(E{r}))=0,0,LEN(TRIM(E{r}))-LEN(SUBSTITUTE(TRIM(E{r})," ",""))+1)'
    ws[f"I{r}"].font = Font(name=FONT, size=10)
sheet_summary.append(("Textos para niños", "Cada texto de las tarjetas (Qué es, Mexicas, Mayas, México hoy) con su certeza, sus fuentes y el estado de su voz.", len(rows)))

# ───────────────────────────── Figuras mexicas y mayas ─────────────────────────────
headers = ["Código", "Nombre", "Cultura", "Qué es", "Constelación donde está", "Forma del trazo", "Estrellas", "HIP", "De dónde sale el trazo", "Licencia del trazo"]
ws = sheet("Figuras mexicas y mayas", headers, [20, 18, 9, 30, 20, 16, 60, 30, 60, 30])
rows = []
for culture, document in (("Mexica", mexica), ("Maya", maya)):
    for figure in document["figures"]:
        entry = entry_by_id.get(figure["code"], {})
        hips = figure_hips(figure)
        shape = "Círculo" if figure.get("rings") and not figure.get("polylines") else "Líneas"
        rows.append([figure["code"], entry.get("name", figure["displayName"]), culture, entry.get("subtitle", ""),
                     constellation_name(entry.get("hostCode", "")) if entry.get("hostCode") else "", shape,
                     ", ".join(star_label(h) for h in hips), ", ".join(str(h) for h in hips),
                     document.get("sourceName", ""), document.get("sourceLicense", "")])
write_rows(ws, rows, wrap_columns=(4, 7, 8, 9, 10))
sheet_summary.append(("Figuras mexicas y mayas", "Las figuras de las lentes culturales: estrellas que las forman, constelación donde están y fuente del trazo.", len(rows)))

# ───────────────────────────── Estrellas con nombre ─────────────────────────────
headers = ["HIP", "Nombre", "Constelación", "Magnitud aparente", "Brillo en palabras", "Distancia (pársecs)", "Distancia (años luz)",
           "Tipo espectral", "Tipo en palabras (tarjeta)", "Índice de color B−V", "Temperatura (K)", "Temperatura (°C, como la tarjeta)",
           "Luminosidad (Soles)", "Tamaño (veces el Sol)", "AR (h)", "Dec (°)", "Aparece en misiones"]
notes = {"Tipo en palabras (tarjeta)": "La misma descripción que la tarjeta de la estrella en la app (StarDetailAppearance).",
         "Temperatura (K)": "Fórmula de Ballesteros a partir del índice B−V, como en la app.",
         "Tamaño (veces el Sol)": "√luminosidad × (5772 K / temperatura)², limitado entre 0.05 y 1000, como en la app."}
ws = sheet("Estrellas con nombre", headers, [9, 20, 18, 11, 34, 12, 12, 12, 30, 11, 12, 14, 14, 12, 9, 9, 34],
           calculated=(5, 7, 11, 12, 14), notes=notes)
named = sorted((s for s in stars if s["name"]), key=lambda s: s["mag"])
rows = []
for star in named:
    rows.append([star["hip"], star["name"], constellation_name(star["con"]), star["mag"], None, star["dist"], None, star["spect"],
                 star_type_words(star), star["ci"], None, None, star["lum"], None, round(math.degrees(star["ra"]) / 15, 4),
                 round(math.degrees(star["dec"]), 3), " · ".join(missions_by_hip.get(star["hip"], []))])
write_rows(ws, rows, wrap_columns=(17,), formats={4: "0.00", 6: "#,##0.0", 7: "#,##0.0", 10: "0.000", 11: "#,##0", 12: "#,##0",
                                                  13: "#,##0.00", 14: "#,##0.0", 15: "0.000", 16: "0.00"})
for r in range(2, len(rows) + 2):
    ws[f"E{r}"] = BRIGHTNESS.format(m=f"D{r}")
    ws[f"G{r}"] = f'=IF(F{r}="","",F{r}*3.26156)'
    bv = f"MIN(2,MAX(-0.4,J{r}))"
    ws[f"K{r}"] = f'=IF(J{r}="","",MIN(40000,MAX(2300,4600*(1/(0.92*{bv}+1.7)+1/(0.92*{bv}+0.62)))))'
    ws[f"L{r}"] = f'=IF(K{r}="","",ROUND((K{r}-273)/100,0)*100)'
    ws[f"N{r}"] = f'=IF(OR(M{r}="",K{r}=""),"",MIN(1000,MAX(0.05,SQRT(M{r})*(5772/K{r})^2)))'
    for column in "EGKLN":
        ws[f"{column}{r}"].font = Font(name=FONT, size=10)
    ws[f"G{r}"].number_format = "#,##0.0"
    ws[f"K{r}"].number_format = "#,##0"
    ws[f"L{r}"].number_format = "#,##0"
    ws[f"N{r}"].number_format = "#,##0.0"
sheet_summary.append(("Estrellas con nombre", "Las estrellas con nombre propio, de la más brillante a la más tenue, con los datos que muestra su tarjeta.", len(rows)))

# ───────────────────────────── Misiones ─────────────────────────────
headers = ["#", "Acto", "ID", "Qué hay que hacer", "Objetivo", "Título", "Instrucción", "Al lograrla", "Archivo de voz", "Voz"]
ws = sheet("Misiones", headers, [5, 40, 20, 26, 30, 26, 60, 50, 24, 18])
write_rows(ws, mission_rows, wrap_columns=(5, 7, 8))
ws.cell(row=len(mission_rows) + 3, column=2, value="Mensaje final").font = Font(name=FONT, bold=True)
ws.cell(row=len(mission_rows) + 3, column=7, value=missions.get("finalMessage", "")).font = Font(name=FONT, size=10)
ws.cell(row=len(mission_rows) + 4, column=2, value="Estado").font = Font(name=FONT, bold=True)
ws.cell(row=len(mission_rows) + 4, column=7, value=missions.get("reviewStatus", "")).font = Font(name=FONT, size=10)
sheet_summary.append(("Misiones", f"Las {len(mission_rows)} misiones en {len(acts)} actos (generales y griegos, mexicanos), cada acto en su noche del año: qué pide cada una, su texto y su voz.", len(mission_rows)))

# ───────────────────────────── Trazos modernos ─────────────────────────────
headers = ["Código", "Nombre", "Nombre en Stellarium", "Líneas", "Estrellas", "Estrellas con nombre", "Secuencias HIP (cada línea entre corchetes)"]
ws = sheet("Trazos modernos", headers, [9, 22, 22, 8, 9, 60, 80])
rows = []
for figure in sorted(modern["figures"], key=lambda f: figure_names.get(f["code"], f["code"])):
    hips = figure_hips(figure)
    rows.append([figure["code"], figure_names.get(figure["code"], figure["code"]), figure["displayName"], len(figure["polylines"]), len(hips),
                 ", ".join(star_names[h] for h in hips if h in star_names),
                 " ".join("[" + ", ".join(str(h) for h in path["hipIds"]) + "]" for path in figure["polylines"])])
write_rows(ws, rows, wrap_columns=(6, 7))
sheet_summary.append(("Trazos modernos", "Las líneas de las 88 constelaciones (Stellarium modern): qué estrellas une cada línea.", len(rows)))

# ───────────────────────────── Ilustraciones ─────────────────────────────
headers = ["Código", "Constelación", "Archivo", "Tamaño (px)", "Ancla 1", "Ancla 2", "Ancla 3", "Autor", "Licencia", "SHA-256 del archivo"]
ws = sheet("Ilustraciones", headers, [9, 22, 22, 11, 30, 30, 30, 14, 20, 70])
rows = []
for figure in sorted(art["figures"], key=lambda f: figure_names.get(f["code"], f["code"])):
    anchors = [f"{star_label(a['hip'])} en ({a['x']}, {a['y']})" for a in figure["anchors"]]
    rows.append([figure["code"], figure_names.get(figure["code"], figure["code"]), f"Art/{figure['texture']}.png",
                 f"{figure['width']} × {figure['height']}", *anchors[:3], art.get("artAuthor", ""), art.get("artLicense", ""), figure["fileSha256"]])
write_rows(ws, rows, wrap_columns=(5, 6, 7))
sheet_summary.append(("Ilustraciones", "Los 85 dibujos de constelaciones de Johan Meuris y las tres estrellas que fijan cada uno al cielo.", len(rows)))

# ───────────────────────────── Catálogo HYG ─────────────────────────────
headers = ["HIP", "Nombre propio", "Código de constelación", "Constelación", "Magnitud aparente", "Brillo en palabras", "Distancia (pársecs)",
           "Distancia (años luz)", "Tipo espectral", "Índice de color B−V", "Luminosidad (Soles)", "AR (h)", "Dec (°)", "Clave (auxiliar)"]
notes = {"Clave (auxiliar)": "Código de constelación | magnitud × 100. La usa la hoja Constelaciones para encontrar la estrella más brillante.",
         "Distancia (pársecs)": "Vacía cuando HYG no tiene una paralaje útil."}
ws = sheet("Catálogo HYG", headers, [9, 18, 10, 18, 11, 34, 12, 12, 12, 11, 14, 9, 9, 12], calculated=(6, 8, 14), notes=notes)
rows = [[s["hip"], s["name"], s["con"], constellation_name(s["con"]) if s["con"] else "", s["mag"], None, s["dist"], None, s["spect"], s["ci"],
         s["lum"], round(math.degrees(s["ra"]) / 15, 4), round(math.degrees(s["dec"]), 3), None] for s in catalog_sorted]
write_rows(ws, rows, formats={5: "0.00", 7: "#,##0.0", 8: "#,##0.0", 10: "0.000", 11: "#,##0.000", 12: "0.000", 13: "0.00"})
for r in range(2, len(rows) + 2):
    ws[f"F{r}"] = BRIGHTNESS.format(m=f"E{r}")
    ws[f"H{r}"] = f'=IF(G{r}="","",G{r}*3.26156)'
    ws[f"N{r}"] = f'=C{r}&"|"&ROUND(E{r}*100,0)'
    ws[f"H{r}"].number_format = "#,##0.0"
sheet_summary.append(("Catálogo HYG", f"Las {len(rows):,} estrellas que dibuja la app (magnitud hasta 7), ordenadas por constelación y brillo. Las que no tienen número HIP vienen de los catálogos Yale o Gliese.", len(rows)))

# ───────────────────────────── Fuentes y licencias ─────────────────────────────
headers = ["Qué", "Fuente", "Autor", "Licencia", "Enlace", "Notas"]
ws = sheet("Fuentes y licencias", headers, [28, 40, 30, 22, 50, 60])
rows = [
    ["Estrellas (posición, brillo, color, distancia)", "Catálogo HYG (Hipparcos, Yale Bright Star, Gliese)", "David Nash (astronexus)", "CC BY-SA",
     "https://github.com/astronexus/HYG-Database", "Filtrado a magnitud 7.0 y convertido a binario con Tools/hyg_to_bytes.py."],
    ["Nombres propios de estrellas", "Catálogo HYG", "David Nash (astronexus)", "CC BY-SA", "https://github.com/astronexus/HYG-Database", "star_names.json"],
    ["Líneas de las 88 constelaciones", "Stellarium, cultura celeste modern (commit daace2a)", "Stellarium's team", "CC BY-SA 4.0",
     "https://github.com/Stellarium/stellarium", "Sólo códigos, nombres y secuencias HIP."],
    ["Dibujos de las constelaciones", "Stellarium, skycultures/modern/illustrations", "Johan Meuris", "Free Art License 1.3",
     "https://artlibre.org/licence/lal/en/", "85 PNG sin modificar."],
    ["Fondo de la Vía Láctea", "Deep Star Maps 2020", "Ernie Wright, NASA/Goddard SVS; datos Gaia ESA/Gaia/DPAC", "Crédito requerido",
     "https://svs.gsfc.nasa.gov/4851", "Se borraron las estrellas que la app ya dibuja desde HYG."],
    ["Figuras y textos mexicas y mayas", "Escritos por SAMAZ a partir de las fuentes citadas en cada texto", "SAMAZ", "CC BY-SA 4.0",
     "", "Borrador pendiente de revisión especialista. Colotl y Sinaan Ek' reutilizan el trazo de Escorpio de Stellarium."],
    ["Historias griegas (pestaña «Griegos»)", "Higino, Astronomía poética, libro II (trad. Mary Grant); artículos de Wikipedia en inglés de cada constelación y estrella",
     "Theoi Project; colaboradores de Wikipedia", "Texto propio; Wikipedia es CC BY-SA 4.0",
     "https://www.theoi.com/Text/HyginusAstronomica.html", "Resumidos para niños por SAMAZ con las versiones que citan esas fuentes (Eratóstenes, Arato, Ovidio). Consultados el 28 de noviembre de 2026; pendiente de revisión especialista."],
    ["México hoy", "ESO eso2208 (Sagitario A*), INAOE «¿Quiénes somos?», INAH Boletín 312, UNAM vía Xataka, UAI NameExoWorlds, Wikipedia",
     "Varios (citados en cada texto)", "Texto propio",
     "https://www.eso.org/public/news/eso2208-eht-mw/", "Cada texto lista sus fuentes en la hoja «Textos para niños»."],
    ["Posición del Sol y del cielo", "Astronomy Engine 2.1.19", "Don Cross", "MIT", "https://github.com/cosinekitty/astronomy", ""],
    ["Estrella vista de cerca", "Referencia visual: «Sun»", "Johannes Jendersie", "CC BY 3.0", "https://www.shadertoy.com/view/4ldSWN",
     "Reescritura propia; no incluye código del original."],
]
write_rows(ws, rows, wrap_columns=(1, 2, 3, 6))
sheet_summary.append(("Fuentes y licencias", "De dónde sale cada dato y bajo qué licencia (para citar el contenido).", len(rows)))

# Back to the summary table on Léeme.
for index, (name, description, number) in enumerate(sheet_summary):
    row = readme_rows_start + index
    readme[f"A{row}"] = name
    readme[f"B{row}"] = description
    readme[f"C{row}"] = number
    readme[f"B{row}"].alignment = Alignment(wrap_text=True, vertical="top")
    readme[f"C{row}"].number_format = "#,##0"
for row in readme.iter_rows():
    for cell in row:
        if cell.value is not None and (cell.font is None or cell.font.name != FONT):
            cell.font = Font(name=FONT, size=cell.font.size if cell.font and cell.font.size else 10,
                             bold=cell.font.bold if cell.font else False,
                             italic=cell.font.italic if cell.font else False,
                             color=cell.font.color if cell.font else None)
readme["A1"].font = Font(name=FONT, size=16, bold=True)

wb.calculation.fullCalcOnLoad = True
wb.save(OUT)
print("guardado", OUT)
for name, _, number in sheet_summary:
    print(f"  {name}: {number}")
