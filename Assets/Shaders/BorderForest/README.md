# Border forest

Static decorative trees grown from filled tilemap cells. No tree GameObjects,
colliders, harvesting, spawning records or save data. Independent of the existing
`WorldObjectSpawners/Border` system. The obsolete Larch/Spruce border-tree
prefabs and their Outside/palette instances are removed; this procedural renderer
and its imported sprite bindings are retained.

| Owner | Responsibility |
| --- | --- |
| [`BorderForestRenderer`](../../Scripts/Environment/BorderForestRenderer.cs) | Reads tile occupancy, builds depth mask, binds imported sprite geometry/UVs, owns transient materials/textures, root-Y-sorted row SpriteRenderers, separate underfill and source visibility. |
| `BorderForest.hlsl` | Bake-only single-row tree stamping or underfill, sprite sampling and root-depth colour ramp. Display-only function samples a per-renderer cache. |
| `BorderForestBake.shader` | One procedural GPU draw per full-canopy row segment or underfill chunk on rebuild. |
| `BorderForest.shadergraph` / `.mat` | Thin Sprite Unlit graph: world position → `BorderForest` custom function → Base Color / Alpha. No procedural fallback, no lighting or wind. |
| [`BorderForestSetup`](../../Editor/BorderForestSetup.cs) | Undoable active-Lobby setup; isolated preview-scene checks. Does not save scenes. |

```text
World/Tilemaps/Border filled cells + Interior Point
 → CPU occupancy + inward depth texture
Larch/Spruce imported sprites → affine UVs + root-relative bounds
 → CPU row anchors + HLSL bake → full-canopy tree rows, split every 16 world X units
 → Main: order = -Round(root world Y × 100) + Sorting Order offset
 → separate 16×16 underfill chunks on Forebackground (behind Main)
 → per-renderer cache/bounds property block → shared Sprite Unlit material
```

## Try it

1. Open Lobby. **Tools → Environment → Set Up Lobby Border Forest** attaches and
   configures the component on `World/Tilemaps/Border`, not the spawning tilemap.
2. Set **Interior Point** to an unpainted world-space cell on the playable side.
   Default is `(0,0)`; it may be outside the painted tilemap's bounds. Inspect the
   Console if no trees appear. Setup reports success only after a successful bake.
3. Tune spacing/species ratio, normal/blue/darkness depths and colours on the
   component. Inspector changes rebuild automatically; after painting tiles,
   use the component context menu **Rebuild Border Forest**.
4. Paint multiple cells deep. A one-cell strip has zero root depth everywhere:
   only normal-colour trees. Default colour transition spans about 9 world units.
5. Save the scene yourself when satisfied. Disable/remove the component to restore
   the source tilemap. Existing tilemap colliders remain active throughout.

## Depth and appearance

- For a closed ring, flood the empty region containing Interior Point. Only
  painted cells adjacent to that region seed depth; the outside edge does not.
  Depth propagates through occupied cells using four-neighbour cell distance.
- An open border cannot distinguish interior/exterior by flood fill. A reference
  point outside the occupied bounds skips flood fill and also uses this path;
  it neither expands the mask nor clamps the point into it. The component logs a
  warning and uses exposed edges facing Interior Point as seeds. This is an
  approximation for open/strongly concave layouts, not a general signed-distance
  solver. Closed layouts give the more accurate inward edge.
- Depth is sampled at each tree's root, never along the canopy. Front sprites use
  original colour, followed by dim/desaturated colour, blue, then Darkness Color.
  Dimming/desaturation finishes within the first 35% of the Normal–Blue depth
  interval, keeping the natural-colour fringe narrow without moving the far fade.
  Depth is cell-quantized: the frontmost painted cell row remains normal colour.
  Far-background gaps fill into the same darkness; front gaps stay transparent.
- Deterministic world-grid roots use modest scale variation and shared per-row Y
  jitter. CPU integer hashing defines the row anchor and sends that exact world Y
  to HLSL, so rendered roots and sorting anchors cannot drift apart. This changes
  row jitter from the original flattened-cache version, but species/X randomness
  remains the same. Trees remain upright on every border.
- Each row cache contains complete trees, including canopy above and pixels below
  the root, rather than a horizontal slice through a flattened image. Roots must
  be painted; canopies may extend outside the painted region. X splits on the same
  row share the same anchor/order; candidate sampling crosses split boundaries.
- Sprite UV reconstruction uses actual mesh vertices/UVs, pivot and PPU. No
  readable texture flag, source modification, full-sheet sampling or asset copy.
  Rotated atlas sprites are rejected. Keep tree textures point-filtered/no mips.

## Constraints / lifecycle

- Positive axis-aligned square XY grid, tiles on Z=0; trees at most about 9 world
  units wide/tall. Invalid setup reports once per rebuild and restores source art.
- Tree rows default to Main, the same layer as gameplay sprites. Their static
  sorting orders match [`YDepthSorter`](../../Scripts/Base%20Systems/YDepthSorter.cs):
  `-Round(rootWorldY * 100) + Sorting Order`. The existing Sorting Order field is
  now an **offset**, not one global order. Rows interleave with players/props on
  the same sorting layer; SortingGroups/other layers still obey Unity's normal
  rules. Equal orders have the same tie ambiguity as other gameplay sprites.
- Underfill is baked separately with no trees, defaulting to Forebackground above
  ground but behind Main. The configured underfill layer must be below the tree
  layer; it never covers sorted gameplay sprites. Unknown layer names fail clearly.
- Y roots must fit Unity's signed 16-bit order range at 100 orders/unit (including
  the offset). Out-of-range configurations fail rather than silently clamp.
- Caches use a fixed 32-PPU world-pixel grid and point filtering. Row textures are
  512 pixels wide with canopy-sized height; underfill chunks are 512×512. No mips.
  Rows/gaps without nearby occupied root cells are skipped conservatively.
- More renderers/overdraw than flattened chunks, but trees and underfill do not
  re-bake per frame. Hard limits: 1024 caches, 256 MiB RGBA cache pixels and 262144
  tile-bound cells. Partial allocations are released on failure. Bake cost is paid
  only at initialization/rebuild/resource loss; profile draws, memory and rebuild
  stalls before expanding coverage. Static row sorting does not run every frame.
- Still visual-only and unlit: no tree interaction/harvesting, wind or changing
  scene-light response. Front sprites retain source colour, not gameplay lighting.
- Preview runs in Edit Mode. Hidden DontSave children and transient resources are
  torn down on disable/destroy/rebuild. `forceRenderingOff` hides source art without
  serializing an enabled-state change. No shader globals: multiple forests can
  coexist. Source visibility is restored after errors and teardown.
- Painting, transform changes and runtime tile changes are not watched: rebuild
  explicitly. Inspector setting changes queue a rebuild outside OnValidate.
  RenderTexture loss also queues a complete rebuild.
- Serialized bake shader and display material references retain shaders in builds.
  Cached textures themselves are never saved or read back during normal use.

## Checks

**Tools → Environment → Run Border Forest Checks** validates shader import,
actual tree sprite binding, nonempty GPU cache pixels, shared display material,
repeated rebuild, source visibility restoration and enable cycles in an isolated
preview scene. Covers both a closed ring and an open strip whose Interior Point
lies outside its occupied bounds; disabled components cannot report bake success.
Checks distinct northern/southern root-Y orders on Main, full-canopy/pixel-aligned
strip bounds, equal order across X splits, underfill behind rows and visible tree
pixels independently of underfill.
GPU readback is test-only. Does not edit/save Lobby.

Still visually verify the colour ramp, all four edges, corners/entrances, open vs
closed depth, inter-chunk continuity, front-edge canopy overlap, sorting, editor
save/reload, Play Mode reentry and GPU/memory cost. Related cached-HLSL pattern:
[cloud shadows](../Clouds/README.md).
