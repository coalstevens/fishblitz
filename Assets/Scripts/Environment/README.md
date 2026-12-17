# Environment visuals

| Owner | Responsibility |
| --- | --- |
| `BorderForestRenderer.cs` | Visual-only tilemap forest: inward depth mask, imported tree sprite bindings, transient full-canopy row caches sorted like YDepthSorter, separate background underfill and nonserialized source-renderer visibility override. Runs in Edit and Play Mode. |

```text
Painted border → mask/depth + CPU row roots → HLSL bake
 → root-Y-sorted row SpriteRenderers on Main + underfill on Forebackground
```

Configuration, limits, shader ownership, preview lifecycle and checks:
[Border forest map](../../Shaders/BorderForest/README.md).

No gameplay tree spawning, occupancy reservations, collision generation or
persistence. The original tilemap's existing colliders are left untouched.
