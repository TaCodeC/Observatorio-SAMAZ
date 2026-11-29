#!/usr/bin/env python3
"""Genera narraciones de prueba para el panel de constelaciones y las misiones con la voz es-MX de macOS.

Cada sección con texto de Assets/Resources/Constellations/ConstellationInfo_es.json produce
Assets/Resources/Narration/Placeholder/<id>_<pestaña>.wav, que ConstellationNarrator reproduce
mientras no exista una grabación real en Assets/Resources/Narration/<id>_<pestaña>.

Cada misión de Assets/Resources/Missions/MisionesObservatorio_es.json produce mision_<id>.wav
(título e instrucción, al empezar) y mision_<id>_logro.wav (al lograrla), más
misiones_completas.wav al terminar la ruta.

Las voces del sistema de Apple solo pueden usarse para pruebas personales, así que la carpeta
Placeholder está en .gitignore y no debe entrar a un APK que se distribuya. Las grabaciones
definitivas (voz humana, mismo nombre de archivo, .wav u .ogg) van directo en Narration/.

Uso:
    python3 Tools/generate_placeholder_narration.py            # solo secciones escritas
    python3 Tools/generate_placeholder_narration.py --all      # también el significado de las 88
    python3 Tools/generate_placeholder_narration.py --voice Flo --force
"""
import argparse
import json
import pathlib
import subprocess
import sys
import tempfile

ROOT = pathlib.Path(__file__).resolve().parents[1]
INFO_PATH = ROOT / "Assets/Resources/Constellations/ConstellationInfo_es.json"
MISSIONS_PATH = ROOT / "Assets/Resources/Missions/MisionesObservatorio_es.json"
OUTPUT_DIR = ROOT / "Assets/Resources/Narration/Placeholder"


def narration_items(document, include_meanings):
    """Yields (clip id, text). Must match ConstellationInfoCatalogLoader.NarrationId."""
    for entry in document["entries"]:
        sections = {
            section["tab"]: section
            for section in entry.get("sections", [])
            if section.get("hasData") and section.get("text", "").strip()
        }
        for tab, section in sections.items():
            title = section.get("title", "").strip()
            spoken_title = f"{title}. " if title else ""
            yield f"{entry['id']}_{tab}", f"{entry['name']}. {spoken_title}{section['text']}"

        if include_meanings and "que-es" not in sections and entry.get("meaning", "").strip():
            yield f"{entry['id']}_que-es", f"{entry['name']}. {entry['meaning']}"


# Lines that belong to no card or mission. Must match the clip ids used in code.
EXTRA_ITEMS = {
    # MainMenuController.WelcomeClipId
    "menu_bienvenida": "¡Bienvenida y bienvenido al Observatorio Estelar! Estás bajo el cielo de México. "
                       "Aprieta Misiones para seguir la ruta de misiones, o Explorar para mirar el cielo a tu gusto.",
}


def mission_items(document):
    """Yields (clip id, text). Must match MissionCatalogLoader.StartClipId / SuccessClipId / FinalClipId."""
    for chapter in document.get("acts") or document.get("chapters", []):
        for mission in chapter.get("missions", []):
            yield f"mision_{mission['id']}", f"{mission['title']}. {mission['instruction']}"
            if mission.get("success", "").strip():
                yield f"mision_{mission['id']}_logro", f"¡Muy bien! {mission['success']}"
    if document.get("finalMessage", "").strip():
        yield "misiones_completas", document["finalMessage"]


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--voice", default="Paulina", help="voz de macOS (es_MX: Paulina, Flo, Eddy)")
    parser.add_argument("--rate", type=int, default=165, help="palabras por minuto")
    parser.add_argument("--all", action="store_true", help="incluye el significado de cada constelación")
    parser.add_argument("--force", action="store_true", help="vuelve a generar los archivos existentes")
    args = parser.parse_args()

    if sys.platform != "darwin":
        sys.exit("Este generador usa el comando 'say' de macOS.")

    document = json.loads(INFO_PATH.read_text(encoding="utf-8"))
    OUTPUT_DIR.mkdir(parents=True, exist_ok=True)
    written = skipped = 0
    items = list(narration_items(document, args.all)) + list(EXTRA_ITEMS.items())
    if MISSIONS_PATH.exists():
        items += list(mission_items(json.loads(MISSIONS_PATH.read_text(encoding="utf-8"))))
    for clip_id, text in items:
        output = OUTPUT_DIR / f"{clip_id}.wav"
        if output.exists() and not args.force:
            skipped += 1
            continue

        with tempfile.NamedTemporaryFile("w", suffix=".txt", encoding="utf-8", delete=False) as handle:
            handle.write(text)
            text_path = handle.name
        try:
            subprocess.run(
                ["say", "-v", args.voice, "-r", str(args.rate),
                 "--file-format=WAVE", "--data-format=LEI16@22050",
                 "-o", str(output), "-f", text_path],
                check=True,
            )
        finally:
            pathlib.Path(text_path).unlink(missing_ok=True)
        written += 1

    print(f"{written} narraciones generadas, {skipped} ya existían, en {OUTPUT_DIR.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
