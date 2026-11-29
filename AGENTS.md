# AGENTS.md

This file provides guidance to Codex (Codex.ai/code) when working with code in this repository.

## Project Overview

**Observatorio Estelar en Realidad Virtual** — a VR stellar observatory built for Meta Quest 3 by the Sociedad Astronómica Mazatleca (SAMAZ) and Universidad de Guanajuato. The app renders real stars from the HYG catalog on a 360° celestial vault, lets users select stars with Touch controllers, shows info panels, and includes constellation overlays with multicultural mythology content (Greek, Arab, Chinese, Mesoamerican).

## Engine & Platform

- **Unity 6000.3.10f1** (Unity 6) with **Universal Render Pipeline (URP)**
- Target: **Meta Quest 3 standalone** (Android build target, API Level 32+). Secondary: PC VR via Quest Link/AirLink
- XR stack: Meta XR SDK (primary) + OpenXR Plugin (portability layer)
- Input: Unity Input System package (`com.unity.inputsystem`)
- Performance target: **72 fps** on standalone Quest 3

## Build & Run

```bash
# CLI build (requires Unity installed and in PATH)
unity -batchmode -projectPath . -buildTarget Android -executeMethod BuildScript.Build -quit

# Run tests
unity -batchmode -projectPath . -runTests -testResults results.xml -quit

# Quest APK into Builds/Quest/ (add -development for a profiler-enabled build)
"/Applications/Unity/Hub/Editor/6000.6.3f1/Unity.app/Contents/MacOS/Unity" -batchmode -projectPath . -buildTarget Android -executeMethod BuildScript.Build -development -quit
adb install -r Builds/Quest/ObservatorioSAMAZ-dev.apk
```

`Assets/Editor/BuildScript.cs` (menu **SAMAZ ▸ Quest**) applies the whole Quest configuration on every build: Android/IL2CPP/ARM64/Vulkan, API 32–34, and OpenXR for Android (Meta Quest feature, Touch profiles, foveated rendering, single-pass stereo). The settings live in `Assets/XR/`. The XR stack is OpenXR (`com.unity.xr.openxr` + `com.unity.xr.management`) plus the **Meta XR Core SDK** (`com.meta.xr.sdk.core` 209.0.0 from the scoped registry `https://npm.developer.oculus.com`, Oculus SDK License). The build enables OpenXR's *Meta XR Feature* (needed by `OVRManager`/`OVRCameraRig`) and keeps fixed foveation on Unity's feature; Meta's foveation, eye-tracked foveation and SpaceWarp features stay off. `Assets/Oculus/OculusProjectConfig.asset` targets Quest 3/3S with controllers only.

The build opens on `Assets/Scenes/Menu.unity` (title screen, first in Build Settings; `BuildScript` keeps it first). It stands under a copy of the TEST scene's sky (only `LocalSkyController`, `StellarVaultRenderer`, `SkyBackgroundRenderer`) with a `VrFloatingMenu` panel; "Misiones" or "Explorar" (handed over through `ObservatorySession`) fades to black (`SceneFader` + `ScreenFadeURP`, a sphere around the eyes that also works in the headset), loads the TEST scene asynchronously and fades in once its catalogue is ready. Rebuild it with **SAMAZ ▸ Escenas ▸ Crear escena Menú**. It has no Meta rig on purpose: two OVRManagers/EventSystems/cameras overlap during an async scene swap, so `VrRigController` attaches to the camera and EventSystem of the scene just loaded.

The TEST scene carries Meta's rig: `OVRCameraRig` (+ `OVRManager`, floor-level origin) → `TrackingSpace` → `CenterEyeAnchor`, which **is** the observatory camera with all its components, plus `OVRControllerPrefab` under each controller anchor (Touch Plus models on Quest 3S). `Assets/Editor/MetaQuestSceneSetup.cs` builds it (menu **SAMAZ ▸ Quest ▸ Colocar rig de Meta en la escena abierta**; idempotent). OVRCameraRig resets its anchors when it wakes, so the rig root sits at the desktop eye position (y = 1.6); on desktop OVRManager never initialises and the fly camera works as before. Tests find the camera with `Camera.main` (the rig's per-eye cameras are disabled), not by name.

In the headset `Assets/Scripts/XR/VrRigController.cs` attaches to the main camera when an XR display is running: with the Meta rig it lowers the rig root to the floor and lets OVRCameraRig track the head (falling back to its own `TrackedPoseDriver` origin if the Meta runtime did not start), and adds the Touch controller map, beam pointer with a cursor dot on panels, snap turn and `VrHandStatusLabel` (a card above the right controller with tracing hints, mission progress and a confirmation after each button). `VrRigController.TryGetSkyPointer` exposes the beam when it points at the sky: the star card (`StarGazeInfoPanel`) shows the star under it and missions accept it as "pointing at" the target. The test HUD (`LocalSkyTestHud`) becomes one floating menu (`VrFloatingMenu`): it opens in front of the player, stays put while they look around, glides back only when the head turns more than 120° around the vertical, and has a close button (left menu button or M reopens it; set its `presentation` to `MenuFlotante` to check it on desktop). It shows one page at a time behind five tabs (Misión, Cielo, Lugar, Hora, Controles); the cards and the mission arrow hide while the head looks at it (`VrFloatingMenu.IsAnyLookedAt`). In the headset the star card is its own world-space card right of the view and the constellation panel left of it (`VrLazyFollow`/`VrPanelPose`: level with the horizon, never rolled, letters ≈1°); the zoomed star rests in the room (recentres past 55°) instead of being locked to the head. **Panels editable in the scene:** SAMAZ ▸ Escenas ▸ Generar paneles editables (Menú y TEST) builds the floating menu, the star and constellation cards, the mission success card and the title card into the scenes under "Paneles editables" (`Assets/Editor/SceneUiBaker.cs`), in their headset form, with each button's action as a persistent On Click entry (`UiBinding`, so actions must be public methods with no argument or one int). Every panel component keeps its references in serialized fields and, at runtime, adopts the panel it finds in the scene (re-wiring only what is not saved: the camera, `VrFloatingMenu`/`VrLazyFollow`, the clock dial's event, the 2D preview) and builds one only when there is none; panels already in a scene are never overwritten (delete one and run again for a fresh copy). The shapes, icons and starry material they use are saved assets in `Resources/UI/Generado` (`UiTheme` loads them before drawing in memory). A new panel should follow the same pattern: `BakeIntoScene(Transform)`, serialized references, `UiBinding.OnClick`. Headset panels can be moved: grip on a panel grabs it (`VrGrabbable`, driven by `VrRigController`; the right stick pushes it nearer/farther) and on release the floating menu stays there and the cards keep following from the new place; hand tracking is not enabled. Icons are drawn in code (`UiTheme.Icon`: star, sparkle, constellation, clock, pin, gamepad, sun, grip) on the tabs, titles, mission kinds and as the grab handle. All panels share `Assets/Scripts/UiTheme.cs`: cards are translucent purple with tiny twinkling star specks (`Resources/Shaders/UiGalaxyPanel.shader`, `UiTheme.GalaxyMaterial`; the user rejected coloured nebula clouds), buttons stay flat, round corners (runtime 9-sliced sprites, no image assets), large letters for children, one accent for the main action and whatever is on, and three palettes (`UiPaletteName`: Cempasúchil, Jade, Rosa mexicano) chosen on the Menu scene's `MainMenuController.palette`. Read colours from `UiTheme` when a panel is built (properties, not cached static fields), and keep the cards short: the star card says type, distance, brightness and constellation in words; the constellation card is title, tabs and text with two computed facts; the HYG/NASA attribution stays on the title screen (CC BY-SA). Missions show a `MissionGuide` (ring on the target and an arrow at the edge of the view); constellation illustrations stay off unless the "Dibujos" switch is on or a completed tracing reveals its figure, and the figure to trace is drawn first as faint gold guide lines. `VrRuntime.AdoptRemainingScreenCanvases` turns any root screen-space canvas left in a scene into a `VrHudCanvas` floating panel, and `VrPerformanceHud` (left thumbstick click) shows fps/GPU time and compares quality presets on the device. In the headset the near clip plane drops to 0.05 m, gaze-dwell zoom is off (the trigger selects), and the constellation card follows the beam like the star card and has a Listen button. Quest builds strip the location permission (`QuestManifestCleanup`): nothing calls `RequestDeviceLocation` yet. On desktop none of it runs, except in the Editor's **2D preview** (SAMAZ ▸ Vista VR en 2D, or F2 in Play Mode): `VrRuntime.UsesHeadsetUi` (= `IsActive || DesktopPreview`) makes every panel take its headset form, and `VrDesktopPreview` lays each registered panel (`VrDesktopPreview.Register`, slots in `VrPanelSlot`) flat in its own region of the Game view, where the mouse presses it. Layout and wording ask `UsesHeadsetUi`; anything that needs a real headset (tracked raycasters, the beam, head-locked zoom) keeps asking `IsActive`.

The **Hora** page (`LocalSkyTestHud.Clock.cs`, `SkyClockDial`) shows the place's wall clock (`Astronomy/LocalTime.cs`: built-in places carry their UTC offset and summer-time rule; Mexico has none since 2022) on a 24-hour dial painted with the sky colour for the Sun's altitude (`Astronomy/SolarDay.cs`, Astronomy Engine), with sunrise/sunset, day and month steps, Detener/Avanzar (600×)/Muy rápido (3600×), Ahora and Esta noche. Changing place keeps the clock's hour. Both scenes start at `2026-02-16T04:00:00Z` (21:00 in Mazatlán), the night of the first act. Each mission act carries its own night (`sky`: month, day, hour on the place's clock) and `CelestialMissionController` sets the sky's clock to it when the act is entered (once per entry; leaving mission mode or choosing the act again sets it again); on that night every target is up from Mazatlán, Guanajuato and CDMX, which `SkyClockTests.EveryMissionCanBeDoneOnItsActsNight` guards (guided drawings and traces need the whole figure up). A fast clock refreshes the sky up to 20 times a second (`LocalSkyController.CurrentRefreshInterval`); its cost on the Quest is unmeasured.

A final (non-development) APK leaves out `Resources/Narration/Placeholder` (parked in `Assets/NarrationFueraDelApk` during the build and restored afterwards, also on the next script load if a build was interrupted) and clears the LAN address and token that the Meta SDK's DevAgentBuildProcessor writes into `Resources/DevAgentSettings.asset` (`Assets/Editor/ReleaseBuildGuards.cs`). Every shader drawn in the headset needs the single-pass stereo macros (`UNITY_VERTEX_INPUT_INSTANCE_ID`, `UNITY_VERTEX_OUTPUT_STEREO`, `UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO`), or it reaches one eye only.

Most workflow happens inside the Unity Editor: open the project, switch platform to Android, and use **File > Build & Run** with a connected Quest 3.

## Architecture (from project documentation)

The project is organized into five functional modules:

1. **Bóveda Celeste (Celestial Vault)** — GPU Instanced billboard quads for ~9,096 stars (mag < 7.0 from HYG catalog). Milky Way as inverted-sphere SkyBox panoramic texture.
2. **Sistema de Estrellas (Star System)** — Ray-based star selection via Touch controller, zoom transition, detail view with plasma/convection HLSL shader, info panel (name, spectral type, magnitude, distance, radius, mass).
3. **Constelaciones** — Line renderers connecting constellation stars, mythological figure overlays (engraving style), tabbed info panel (astronomy, global mythology, Mexican context with `has_data` flag).
4. **Gamificación** — Observation challenges mode, geolocation-based sky simulation.
   The mission route is data: `Resources/Missions/MisionesObservatorio_es.json` (schema 2: 10 **acts**, 72 missions, kid-level es-MX; older files with `chapters` still load). Acts have `group` `general` (the sky of everyone with its Greek stories: Primeros pasos, El gran cazador, El toro y los gemelos, La familia de Andrómeda, Noches de verano, Osos, dragón y león) or `mexicano` (mexicas, mayas, the summer scorpion and the Milky Way road, México bajo las estrellas), a `summary` and a `sky` night. Any act can be opened (Misión page ▸ «Actos», `CelestialMissionController.SelectAct`, also from the completion card's «Siguiente acto»); inside an act missions unlock in order. The `time` kind asks to move the sky's clock two hours (`requiredClockHours`). Progress is per session: `rememberProgress` is off, so every Play/launch starts fresh. Learn missions on IAU codes switch the lens to the modern sky (under a cultural lens the card would focus the Milky Way instead). There are two modes (`CelestialMissionController.MissionModeActive`, chosen on the title screen and toggled on the Misión page): in mission mode the «Líneas» switch only alternates mission figure / none (`ConstellationOverlayRenderer.AllowsAllFigures`), the zoom is on only during `zoom` missions, and `constellation`/`figure` missions are a **guided drawing** (`GuidedTracePath` orders the figure's lines from its brightest end; `MissionGuide` draws finished lines, a pen running towards the next star and the ring on it; each star counts after 0.35 s within `starTargetDegrees` of the view or the beam; the figure's lines and illustration appear only when it is complete). A `star` mission accepts the star anywhere inside the guide ring (2.2°), with hysteresis, progress that fades instead of resetting, and also when the star is opened. A mission no longer moves on by itself: `MissionCompletionCard` shows "¡Misión lograda!" with the success line, what there is to know (the star's facts or the figure's card text, the culture's tab for Mexica/Maya figures), the figure in a framed box (`ConstellationThumbnail`, drawn as it looks on the sky now) and "Escuchar" / "Siguiente misión" (`advanceAutomatically` brings the old behaviour back). The guided path (`GuidedTracePath`) merges repeated segments, starts at the brightest line end, goes on as straight as it can, keeps bridges for last (Fleury) and lifts the pen to the nearest line end, so it needs the fewest strokes; the not-yet-drawn lines show as a faint ghost. In explore mode nothing is evaluated or guided. Star names are shown in Spanish (`SpanishStarNames`: Sirio, Aldebarán, Pólux…), as the mission texts write them. Kinds: `star`, `constellation`, `figure` (Mex-/Maya- figures too), `trace` (runs `ConstellationDrawingController` on that figure, cultural catalogs included), `zoom`, `learn` (a card tab read or listened to) and `culture`. `CelestialMissionController` unlocks them in order, keeps progress in PlayerPrefs (`SAMAZ.Misiones.*`), allows skipping only when the target is below the horizon (a trace needs the whole figure up), speaks `mision_<id>` / `mision_<id>_logro` on its own AudioSource, plays a synthesized chime and auto-advances. Each mission starts with the zoom closed and switches on what it needs (culture lens, zoom, tracing). Trap: `StellarVaultRenderer.TryGetStarByHipId` returns `WorldPosition` relative to the sky centre, the `TryFind…InView` queries return it absolute.
5. **UI VR** — Holographic floating panels operable with Touch controllers, legible at 60–80 cm, max 30% of visual field.

### Rendering Strategy

- Stars rendered as GPU Instanced billboard quads with a shared material
- Spectral color via ShaderGraph + per-instance HDR property
- Twinkle effect via ShaderGraph noise + time
- Detail star shader: custom HLSL (plasma + convection) — only runs for the selected star
- Star activity (loops, surges, hedgerows, ejections, spot regions) is evaluated once per frame on the CPU by `StarActivityState` and passed to `StarDetailURP`/`StarCoronaURP` as primitive lists with bounds; the shaders only trace them. Change activity formulas in `StarActivityState.cs`, not in `StarActivity.hlsl` (which keeps the tracing and rebuilds the fine-detail seeds on the GPU). This cut the zoomed Sun from ~11 to ~2.3 ms of GPU per eye
- Solar flares: Particle System + Additive shader (detail view only)
- Simplified shader variants for standalone; high-quality versions activate in PC VR mode

### Data Pipeline

- **HYG Catalog** (~119,000 stars, CC BY-SA): imported as CSV at edit-time, converted to `.bytes` binary (ScriptableObject or binary file) for efficient runtime loading — no CSV parsing on device
- Star detail data: JSON indexed by HIP ID, loaded on-demand when a star is selected
- Constellation data: ScriptableObjects per constellation
- Mythology text: localized JSON files (`es`/`en`)
- Content export: `Tools/export_content_excel.py . Docs/ContenidoEstrellasYConstelaciones.xlsx` (needs openpyxl) writes every star, constellation text, cultural figure, line, illustration and mission to one workbook for reviewers
- Narration: `Tools/generate_placeholder_narration.py --all` writes macOS TTS placeholders (cards and missions, gitignored, not distributable) to `Resources/Narration/Placeholder/`; real recordings with the same names go in `Resources/Narration/`
- Mesoamerican context: separate JSON with `has_data` flag to hide empty sections
- Mythological illustrations: PNGs loaded from `Resources/` on demand
- Children's constellation texts (88 IAU + Milky Way + Sun + Mesoamerican figures, tabs `que-es`/`griega`/`mexica`/`maya`/`mexico-hoy`, `hasData`, `certainty`, `sources`; «Griegos» for the 24 constellations of the acts, from Hyginus' *Poetic Astronomy* (theoi.com) and the English Wikipedia articles with the classical authors they cite; every `griega`, `mexica`, `maya` and `mexico-hoy` text must cite `sources`, as `SkyCultureContentTests` checks; Ian Ridpath's *Star Tales* refused automated fetches in Nov 2026): `Resources/Constellations/ConstellationInfo_es.json`; Mexica and Maya figures as HIP polylines/rings in `Resources/Constellations/Cultures/` (see `Docs/ContenidoCulturalYNarracion.md`)
- Milky Way background: NASA SVS Deep Star Maps 2020 (Gaia DR2), HYG stars removed, calibrated against HYG (`Tools/build_milky_way_background.py`, `Docs/CieloRealista.md`)
- External APIs (optional): NASA Exoplanet Archive (REST), Heavens-Above or Stellarium Web API for ephemerides

## Key Constraints

- All astronomical data must come from open sources (HYG, NASA Open Data)
- No commercial-license dependencies
- UI language: Spanish (Mexico); English localization deferred to v1.1
- Star positions must be astronomically precise (J2000 epoch)
- No user data collection in initial version

## Project Phases

The project follows a semester roadmap (18 weeks) with minimum viable scope per phase:

- **Fase 0** (weeks 1–2): Unity config for Quest 3, Git + LFS, HYG catalog import, base scene
- **Fase 1** (weeks 3–7): Functional celestial vault — GPU instancing, spectral shader, star selection, info panel, 72 fps optimization
- **Fase 2** (weeks 8–13): Constellations + cultural content — line groupings, mythology panels, Mesoamerican module, illustrations
- **Fase 3** (weeks 14–18): Gamification, QA on device, VR tutorial, demo video + APK
