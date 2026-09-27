# Third-Party Notices

## Stellarium constellation data and illustrations

Constellation stick figures and illustrations come from the Stellarium `modern`
sky culture, pinned to commit `daace2add6a1bf886e8ee1934f51e9c69f818d18`
(<https://github.com/Stellarium/stellarium>):

- Stick-figure topology (`Assets/Resources/Constellations/ModernConstellationLines.json`):
  Stellarium's team, [CC BY-SA 4.0](https://creativecommons.org/licenses/by-sa/4.0/).
- Illustrations (`Assets/Resources/Constellations/Art/*.png`, unmodified): Johan Meuris,
  [Free Art License 1.3](https://artlibre.org/licence/lal/en/). Per-file SHA-256 and
  anchor placement are recorded in `Assets/Resources/Constellations/ModernConstellationArt.json`.

Both are regenerated with `Tools/import_stellarium_modern_constellations.py`.
See `Docs/ThirdPartyNotices.md` for the full attribution notes.

## Solar detail visual reference

The visual direction of `Assets/Resources/Shaders/StarDetailURP.shader` was
informed by **"Sun" by Johannes Jendersie**:

- Source: https://www.shadertoy.com/view/4ldSWN
- License: [CC BY 3.0](https://creativecommons.org/licenses/by/3.0/)

The Unity URP implementation is a separate rewrite for mobile VR. It replaces
the source's screen-space camera setup, texture noise dependency, and
ray-marched solar-storm pass with bounded-cost 3D value noise, analytic active
regions, a sphere renderer, and a separate corona shell. No code from its
referenced `4sfGzS` noise source is included.
