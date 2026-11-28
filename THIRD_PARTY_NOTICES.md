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

## Milky Way background

`Assets/Resources/Sky/MilkyWayGaiaDR2.png` is derived from **"Deep Star Maps 2020"**
by Ernie Wright, NASA/Goddard Space Flight Center Scientific Visualization Studio
(<https://svs.gsfc.nasa.gov/4851>), built from Hipparcos-2, Tycho-2 and Gaia DR2
(ESA/Gaia/DPAC). Credit: NASA/Goddard Space Flight Center Scientific Visualization
Studio; Gaia data ESA/Gaia/DPAC. SAMAZ combined `milkyway_2020_4k.exr` with
`hiptyc_2020_4k.exr` after removing every star the app draws from HYG, and re-encoded
the result; it is regenerated with `Tools/build_milky_way_background.py`.

## Mesoamerican sky figures and texts

`Assets/Resources/Constellations/Cultures/*.json` and the texts in
`Assets/Resources/Constellations/ConstellationInfo_es.json` were written by SAMAZ
from the published sources cited in each section (Sahagún, Tezozómoc, the Popol Vuh,
the Bonampak murals, the Paris Codex and modern studies). Colotl and Sinaan Ek' reuse
the Stellarium `modern` Scorpius stick figure (CC BY-SA 4.0, see above). No data or
artwork from Stellarium's `aztec` sky culture (GPL 2.0) is included.

## Meta XR Core SDK

The Quest build uses the Meta XR Core SDK (`com.meta.xr.sdk.core` 209.0.0, from Meta's
package registry `https://npm.developer.oculus.com`) for `OVRCameraRig`, `OVRManager` and the
Touch controller models. It is free to use but proprietary: Copyright (c) Meta Platforms, Inc.
and affiliates, licensed under the Oculus SDK License Agreement
(https://developers.meta.com/horizon/licenses/oculussdk/). The package is downloaded by Unity's
Package Manager and is not copied into this repository.
