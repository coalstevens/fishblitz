# Cloud shadows

World-space XY shadows for the top-down game. `Clouds.shadergraph` and `Clouds.mat`
use the cached cloud-shadow system, replacing the former uncached Clouds graph.

| Owner | Responsibility |
| --- | --- |
| `Clouds.hlsl` | Bake-only procedural mass/warp/erosion/wisps; display-only custom function samples the cache or returns transparent. Preprocessor separation prevents any procedural work in the visible shader. Constants control size, density, pixel grid and animation. |
| `Clouds.shadergraph` / `Clouds.mat` | Sprite Lit overlay; world position → `CloudShadows` → Base Color / Alpha. |
| `CloudShadowBake.shader` | One low-resolution procedural draw into a linear alpha-mask texture (red channel). Explicit bake time; excludes the cache-reading wrapper to prevent feedback. |
| [`CloudShadowCache.cs`](../../Scripts/Weather/CloudShadowCache.cs) | Owns two runtime render textures and one material, validates/recreates resources before use, bakes at a capped rate, publishes global textures/bounds/blend, releases resources on disable. Failures log once and disable the component. |
| `Sawmill.unity` → `Clouds` | Stationary overlay sprite with the cache component and serialized bake-shader reference. |

```text
SpriteRenderer world XY bounds + Time.time
  → CloudShadowCache (256 longest edge, 8 updates/sec by default)
  → CloudShadowBake → CloudShadowsProcedural_float
  → current / previous linear R8 textures (ARGB32 fallback)
  → Clouds custom function: world-space UVs, crossfade, black + cached alpha
```

## Invariants / gotchas

- One enabled cache owns the global shader bindings. Additional instances disable
  themselves; this is not a multi-camera or multiple-independent-overlay cache.
- Covers the owning sprite's full XY bounds, not the camera. Keep the overlay
  stationary and large enough to cover the ground; no camera lookup is needed.
- Textures follow the overlay's aspect ratio. `Resolution` is the longest edge,
  independent of the display's 32-pixels/world-unit sampling grid. Low-resolution
  baking approximates fine detail; raise resolution if edges become too soft.
- Two world-space rectangles keep old/new samples aligned if bounds change, but
  moving/resizing the overlay can reveal uncached edges until the next bake.
- Crossfade is one bake interval behind simulation; animation uses scaled game
  time and freezes when paused. First bake initializes both buffers identically.
- Runtime textures/materials are transient; nothing is saved or read back to CPU.
- Disabled, missing or failed caches produce transparent shadows. There is **no
  procedural fallback** in the visible Shader Graph, including editor previews.
  Other scenes using Clouds need their own cache component to show shadows.
- Initialization is idempotent in LateUpdate, not dependent solely on OnEnable.
  Static ownership/global enable reset at subsystem registration for Enter Play
  Mode with domain reload disabled. Missing materials and lost/null textures are
  recreated before use; unexpected errors log once, disable, and release resources.
- CPU Profiler marker `CloudShadowCache.ProceduralBake` isolates bake submissions;
  use GPU profiling/Frame Debugger to measure the actual graphics cost. The bake
  still searches 49 candidates per texel; per-cloud quads remain a future option.
- Bake shader is referenced by the component in the scene so builds retain it.
  For another scene, add `CloudShadowCache` to its Clouds overlay and assign
  `CloudShadowBake.shader` (Reset also finds the shader in the editor).
