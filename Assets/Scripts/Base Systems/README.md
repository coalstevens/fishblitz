# Bootstrap and scene persistence — system map

| Owner | Responsibility |
| --- | --- |
| `Bootstrapper` / `BootstrapperConfig` | Spawn shared and inside/outside prefabs; skip existing persistent prefabs; destroy the Bootstrapper after `Awake`. |
| `SceneSaveLoadManager` | Save/load direct children of the Impermanent container; separately persist global player components. |
| `JsonPersistence` in `Persistence.cs` | JSON file operations beneath `Application.persistentDataPath`. |
| `Editor/BootstrapperEditor.cs` | Edit Mode button to delete the selected Bootstrapper's scene save, with confirmation and optional suffix. |

## Flow

- Bootstrapper → configured prefabs → scene manager loads saved world-object records, if present.
- `SaveScene()` → Impermanent child records + in-flight thrown-object ground snapshots + exit game time → `<scene>[_<suffix>]_savedData.json`.
- Load → replace Impermanent children with saved objects → process elapsed game minutes.
- Player components → `PlayerComponents.json`; world objects implementing `ISceneSaveable` are excluded.
- Inspector deletion → Bootstrapper's **own scene**, not the active scene → shared filename builder → delete exactly one file. Missing files are harmless; player/global saves and other suffixes are untouched.

## Invariants and gotchas

- `UseItemInput` lives here but its hand-carry tap/hold/throw ownership is mapped in [player interaction](../Player/Interaction/README.md). Projectile payloads preserve in-flight records in the scene save, not player carry data; IDs/state survive as grounded objects on load. `ThrownObjectPayload.CaptureInFlight` adds these records without consuming the active flight.
- Runtime scene save/load uses the active scene and `SceneSaveSuffix`. Transient scenes skip scene and player persistence.
- **Standalone Scene** is a per-scene Bootstrapper override (enabled on `TargetRange`, not the shared prefab). Bootstrapper runs at order -2000, registers the scene as transient before spawning dependencies, and clears pending campaign spawns. Its static scene handle resets on subsystem registration and only applies while that scene is active, even after Bootstrapper destroys itself.
- Standalone mode blocks all `SmoothSceneManager` transitions; death restores health in place unless a scene-owned death override handles it, and sleep restores energy without the overnight routine. Prefab spawning/configuration is otherwise unchanged: this removes campaign scene requirements, not shared asset dependencies.
- Transient suppression covers `SceneSaveLoadManager` scene/player-component files, not independent inventory/tutorial/settings persistence. Do not treat standalone mode as a full save-data sandbox.
- Inspector deletion is editor-only and unavailable during Play Mode, on prefab assets/stages, or in unsaved scenes. Its optional suffix is editor state, not serialized Bootstrapper configuration; blank targets the normal save, a number targets that TWN variant.
- Deletion has no Undo and does not modify scene objects. The next scene entry without a save uses authored objects; saving loaded objects again would recreate the file.
- `ClearTWNSaves` separately clears numbered variants for a supplied set of scene names.

## Display-aware game camera

| Owner | Responsibility |
| --- | --- |
| `DynamicPixelPerfectCamera` on `Assets/Core/AllScenes/Main Camera.prefab` | Follow the player, constrain to world bounds, select display scale, and size the orthographic view. |
| `DisplayPixelScale` | Pure integer-scale policy: DPI first, full display resolution fallback. |
| `AdditiveUIScaler` / legacy `UIScalerSync` in `../UI` | Apply the camera's integer scale to root screen-space UI; standalone menus use the same display resolver/default calibration. |

- Startup and every 0.5 unscaled seconds → display metrics → integer scale. Editor/desktop standalone use `Screen.mainWindowDisplayInfo` (desktop-only API); other non-WebGL players use `Screen.dpi`/current resolution. Monitor moves and display mode changes are handled without persisting settings.
- WebGL uses the configured reference scale (default 2×), without desktop display APIs or unreliable browser DPI/resolution. Canvas resizing still updates orthographic size, not artwork/UI scale. The shared resolver also protects standalone menu/UI scaling from unsupported display calls.
- Camera initially finds the player in Start and retries in LateUpdate while its target is missing, including after player replacement. World bounds are found in Start. If the viewport is larger than the world on an axis, that axis centers on world bounds; otherwise it follows/clamps normally. A fully visible arena can therefore legitimately have a stationary camera.
- Defaults: 122 DPI → 2×; otherwise nearest integer physical-size match, clamped to 1–8×. Invalid DPI (non-finite or outside 50–1000) → full display height / 1440 × 2. Missing resolution → reference scale. Reference values and maximum are prefab settings, not monitor-specific branches.
- Per-display DPI is used on desktop; mobile uses `Screen.dpi`. Plausible but inaccurate OS reports cannot be detected. Retina support is enabled in Player Settings; validate native builds because Editor Game View pixels/display reporting may differ.
- Window height → orthographic size = height / (2 × PPU × scale). Resizing never selects scale: it reveals/hides world while retaining artwork pixel size. No minimum-height clamp. Aspect ratio stays dynamic.
- `ScaleFactor` is the resolved runtime value; `referenceScale` controls calibration. This policy preserves integer artwork scaling, not full pixel-perfect rendering (camera/transform snapping is separate).
- Root screen-space UI uses Constant Pixel Size, applying the resolved scale to both CanvasScaler and Canvas in LateUpdate. This prevents resolution-based CanvasScaler settings from overriding pixel scale. Overlay/camera render modes are preserved; nested canvases inherit root scale and world-space UI is untouched.
- Wiring: HUD and Narrator scenes, title/sleep menus, and the player prefab's screen-space HUD/menu/dialogue canvases. Standalone menus without a gameplay camera use `DisplayPixelScale.ResolveCurrentDisplay()` defaults; gameplay canvases prefer the camera's calibration and retry camera lookup after additive loads.
- Narrator messages: `Narrator` owns queue/lifetime/stacking; `PixelCanvasTextRenderer` renders the same pixel font as the HUD. `Assets/Scenes/Narrator.unity` uses reference PPU 32 and **unit-scale message container/prefab**, so the root canvas applies pixel scaling exactly once (no extra container magnification). Spawn/stack positions use RectTransform anchors in canvas-local pixels, not world/screen positions. Scene padding is 20 left / 75 bottom, with 20-pixel message spacing; these scale with the HUD.
- Verification: post two Narrator messages alongside player HUD text; compare glyph pixel size and stacking. Resize the Game View/window and change display scale: narrator text, margins and line spacing should follow the same root scale without a second multiplier or drifting existing messages. Queue/fade timing remains unscaled and unchanged.
- WebGL verification: fresh page load → player tracking; resize/fullscreen → correct viewport and bounded follow, no unsupported-display exceptions. Replace the player → tracking reacquires. Viewport larger than arena → centered axis without jitter. Desktop display-scale behavior should remain unchanged.
- Higher density displays can show less world/UI layout space at the same window resolution. No player override yet.

See also [scene references/build validation](../Scene/README.md) and [player systems](../Player/README.md).
