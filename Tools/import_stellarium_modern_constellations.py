#!/usr/bin/env python3
"""Build the compact constellation catalogues used by the Unity beta.

The app already owns the J2000 positions through HYG.  This importer intentionally
keeps only Stellarium's constellation topology (ordered HIP identifiers) and, for the
illustrations, the three anchor pixels pinned to HIP stars, so runtime never has a
second source of star coordinates to keep in sync.

Usage:
    python3 Tools/import_stellarium_modern_constellations.py
    python3 Tools/import_stellarium_modern_constellations.py --input modern-index.json
    python3 Tools/import_stellarium_modern_constellations.py --art-input-dir illustrations/
    python3 Tools/import_stellarium_modern_constellations.py --skip-art

The default source is pinned to one Stellarium commit and checked by SHA-256.  This
makes updates reviewable: use --allow-different-source only after updating attribution,
coverage validation, and the expected regression test values together.

The illustrations (Johan Meuris, Free Art License) are copied byte for byte: the importer
only validates them, it never re-encodes or edits the artwork.
"""

from __future__ import annotations

import argparse
import hashlib
import json
from pathlib import Path, PurePosixPath
import struct
import sys
from typing import Dict, List, Optional, Tuple
import urllib.request


SOURCE_COMMIT = "daace2add6a1bf886e8ee1934f51e9c69f818d18"
SOURCE_BASE_URL = (
    "https://raw.githubusercontent.com/Stellarium/stellarium/"
    f"{SOURCE_COMMIT}/skycultures/modern/"
)
SOURCE_URL = SOURCE_BASE_URL + "index.json"
SOURCE_SHA256 = "1f2f5ffd6c9e25a7d0dcfdbf1f756e2db03dd3b8ed4ec016a2839b09f6b0fe1e"
SOURCE_LICENSE = "CC BY-SA 4.0"
ART_AUTHOR = "Johan Meuris"
ART_LICENSE = "Free Art License 1.3"
ROOT = Path(__file__).resolve().parents[1]
DEFAULT_OUTPUT = ROOT / "Assets/Resources/Constellations/ModernConstellationLines.json"
DEFAULT_ART_OUTPUT = ROOT / "Assets/Resources/Constellations/ModernConstellationArt.json"
DEFAULT_ART_DIR = ROOT / "Assets/Resources/Constellations/Art"
PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"


def parse_arguments() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--input",
        type=Path,
        help="Ruta a index.json ya descargado. Si se omite se descarga el origen fijado.",
    )
    parser.add_argument(
        "--output",
        type=Path,
        default=DEFAULT_OUTPUT,
        help=f"Catálogo Unity de salida (por defecto: {DEFAULT_OUTPUT})",
    )
    parser.add_argument(
        "--allow-different-source",
        action="store_true",
        help="Permite una suma SHA-256 distinta; úsalo sólo al actualizar deliberadamente la fuente.",
    )
    parser.add_argument(
        "--skip-art",
        action="store_true",
        help="Genera sólo el catálogo de líneas, sin descargar ni escribir ilustraciones.",
    )
    parser.add_argument(
        "--art-input-dir",
        type=Path,
        help="Carpeta con las ilustraciones ya descargadas (skycultures/modern/illustrations).",
    )
    parser.add_argument(
        "--art-output",
        type=Path,
        default=DEFAULT_ART_OUTPUT,
        help=f"Catálogo de ilustraciones de salida (por defecto: {DEFAULT_ART_OUTPUT})",
    )
    parser.add_argument(
        "--art-dir",
        type=Path,
        default=DEFAULT_ART_DIR,
        help=f"Carpeta de destino de las ilustraciones (por defecto: {DEFAULT_ART_DIR})",
    )
    return parser.parse_args()


def read_source(input_path: Optional[Path]) -> bytes:
    if input_path is not None:
        return input_path.read_bytes()

    print(f"Descargando trazado moderno de Stellarium:\n  {SOURCE_URL}")
    return download(SOURCE_URL)


def download(url: str) -> bytes:
    with urllib.request.urlopen(url, timeout=30) as response:
        return response.read()


def constellation_code(source_id: str) -> str:
    parts = source_id.split()
    if len(parts) < 3 or parts[0] != "CON":
        raise ValueError(f"Identificador de constelación no reconocido: {source_id!r}")
    return parts[-1]


def display_name(source_figure: dict, fallback: str) -> str:
    common_name = source_figure.get("common_name") or {}
    return common_name.get("native") or common_name.get("english") or fallback


def convert(source: dict) -> List[dict]:
    figures: List[dict] = []
    for source_figure in source.get("constellations", []):
        code = constellation_code(source_figure["id"])
        polylines: List[dict] = []
        for source_line in source_figure.get("lines", []):
            hip_ids = [int(hip_id) for hip_id in source_line]
            if len(hip_ids) < 2 or any(hip_id <= 0 for hip_id in hip_ids):
                raise ValueError(f"Polilínea HIP inválida en {code}: {source_line!r}")
            polylines.append({"hipIds": hip_ids})

        if not polylines:
            raise ValueError(f"La constelación {code} no tiene polilíneas utilizables.")

        figures.append(
            {
                "code": code,
                "displayName": display_name(source_figure, code),
                "polylines": polylines,
            }
        )

    figures.sort(key=lambda figure: figure["code"])
    return figures


def read_png_header(data: bytes, name: str) -> Tuple[int, int]:
    """Validate the PNG signature and IHDR; return the pixel size."""
    if len(data) < 33 or not data.startswith(PNG_SIGNATURE) or data[12:16] != b"IHDR":
        raise ValueError(f"La ilustración {name} no es un PNG válido.")

    width, height, bit_depth, color_type = struct.unpack(">IIBB", data[16:26])
    # The runtime imports one channel (R) as additive intensity. At the pinned commit 63 files
    # are 8-bit grayscale and 22 are 8-bit RGB whose channels differ by at most 5/255, i.e.
    # grayscale stored as RGB. Palette or alpha images would need a deliberate review.
    if bit_depth != 8 or color_type not in (0, 2):
        raise ValueError(
            f"La ilustración {name} no es gris/RGB de 8 bits (profundidad {bit_depth}, tipo {color_type})."
        )

    return width, height


def read_art_file(source_file: str, art_input_dir: Optional[Path]) -> bytes:
    relative = PurePosixPath(source_file)
    if relative.is_absolute() or ".." in relative.parts:
        raise ValueError(f"Ruta de ilustración no permitida: {source_file!r}")

    if art_input_dir is not None:
        return (art_input_dir / relative.name).read_bytes()

    return download(SOURCE_BASE_URL + source_file)


def convert_art(source: dict, art_input_dir: Optional[Path], art_dir: Path) -> List[dict]:
    figures: List[dict] = []
    written_textures: Dict[str, str] = {}
    for source_figure in source.get("constellations", []):
        image = source_figure.get("image")
        if not image:
            continue

        code = constellation_code(source_figure["id"])
        source_file = image["file"]
        texture = PurePosixPath(source_file).stem
        size = image.get("size") or []
        anchors = image.get("anchors") or []
        if len(size) != 2 or int(size[0]) <= 0 or int(size[1]) <= 0:
            raise ValueError(f"Tamaño de ilustración inválido en {code}: {size!r}")
        if len(anchors) != 3:
            raise ValueError(f"La ilustración de {code} debe tener exactamente 3 anclas.")

        if texture in written_textures:
            file_sha256 = written_textures[texture]
        else:
            data = read_art_file(source_file, art_input_dir)
            read_png_header(data, source_file)
            file_sha256 = hashlib.sha256(data).hexdigest()
            (art_dir / f"{texture}.png").write_bytes(data)
            written_textures[texture] = file_sha256
            print(f"  {code}: {source_file}")

        converted_anchors = []
        for anchor in anchors:
            position = anchor.get("pos") or []
            hip_id = int(anchor.get("hip", 0))
            if len(position) != 2 or hip_id <= 0:
                raise ValueError(f"Ancla inválida en {code}: {anchor!r}")
            converted_anchors.append({"x": int(position[0]), "y": int(position[1]), "hip": hip_id})

        figures.append(
            {
                "code": code,
                "texture": texture,
                "fileSha256": file_sha256,
                # Anchor pixels are expressed in this declared size, which Stellarium also uses
                # for the placement even if the bitmap were resampled.
                "width": int(size[0]),
                "height": int(size[1]),
                "anchors": converted_anchors,
            }
        )

    figures.sort(key=lambda figure: figure["code"])
    return figures


def write_art(arguments: argparse.Namespace, source: dict, source_sha256: str) -> None:
    arguments.art_dir.mkdir(parents=True, exist_ok=True)
    print("Copiando ilustraciones de Stellarium (sin modificar):")
    figures = convert_art(source, arguments.art_input_dir, arguments.art_dir)
    unique_anchor_hips = {anchor["hip"] for figure in figures for anchor in figure["anchors"]}

    output = {
        "schemaVersion": 1,
        "skyCulture": "modern",
        "sourceName": "Stellarium modern sky culture",
        "sourceRepository": "https://github.com/Stellarium/stellarium",
        "sourceCommit": SOURCE_COMMIT,
        "sourceFileSha256": source_sha256,
        "artAuthor": ART_AUTHOR,
        "artLicense": ART_LICENSE,
        "figures": figures,
    }

    arguments.art_output.parent.mkdir(parents=True, exist_ok=True)
    arguments.art_output.write_text(
        json.dumps(output, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
    )
    print(
        f"Escrito {arguments.art_output}\n"
        f"  Figuras con ilustración: {len(figures)}\n"
        f"  HIP ancla únicos: {len(unique_anchor_hips)}"
    )


def main() -> int:
    arguments = parse_arguments()
    source_bytes = read_source(arguments.input)
    actual_sha256 = hashlib.sha256(source_bytes).hexdigest()
    if actual_sha256 != SOURCE_SHA256 and not arguments.allow_different_source:
        print(
            "ERROR: La suma SHA-256 no coincide con el origen fijado.\n"
            f"Esperada: {SOURCE_SHA256}\nRecibida: {actual_sha256}\n"
            "Revisa la actualización o usa --allow-different-source de forma explícita.",
            file=sys.stderr,
        )
        return 2

    source = json.loads(source_bytes.decode("utf-8"))
    figures = convert(source)
    polyline_count = sum(len(figure["polylines"]) for figure in figures)
    segment_count = sum(
        len(polyline["hipIds"]) - 1
        for figure in figures
        for polyline in figure["polylines"]
    )
    unique_hips = {
        hip_id
        for figure in figures
        for polyline in figure["polylines"]
        for hip_id in polyline["hipIds"]
    }

    output = {
        "schemaVersion": 1,
        "sourceName": "Stellarium modern sky culture",
        "sourceRepository": "https://github.com/Stellarium/stellarium",
        "sourceCommit": SOURCE_COMMIT,
        "sourceLicense": SOURCE_LICENSE,
        "sourceFileSha256": actual_sha256,
        "figures": figures,
    }

    arguments.output.parent.mkdir(parents=True, exist_ok=True)
    arguments.output.write_text(
        json.dumps(output, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
    )
    print(
        f"Escrito {arguments.output}\n"
        f"  Figuras: {len(figures)}\n"
        f"  Polilíneas: {polyline_count}\n"
        f"  Segmentos: {segment_count}\n"
        f"  HIP únicos: {len(unique_hips)}"
    )

    if not arguments.skip_art:
        write_art(arguments, source, actual_sha256)

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
