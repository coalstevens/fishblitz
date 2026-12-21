# Character dialogue — system map

| Owner | Responsibility |
| --- | --- |
| `DialogueController` | Posts local character messages, captures the player's side for that message, holds for 5 seconds, then fades/clears text. Same-object `PixelTextRenderer` cached in Awake; posting during initialization is supported. |
| `DialogueBubble` | Fits permanent frame renderers to visible glyph bounds in LateUpdate; positions text/tail and updates its dedicated fade sensor to the frame rectangle. Composes overlap opacity with lifetime alpha. No dialogue or save ownership. |
| `UI/ChatBubbleGeometry` | Shared pixel sizing, third-positioned tail, pivot compensation and cutout frame geometry used by dialogue, box requests and tooltips. Dialogue retains its existing serialized renderer bindings. |
| `UI/PixelTextRenderer` | Glyph layout/wrapping, local visible bounds, layout offset and presentation-only opacity multiplier. Rebuild/cleanup owns only `Glyph` children, never authored bubble pieces. |
| `Player/Presentation/PlayerDialogue` | Player singleton wrapper; separate from global Narrator. |
| `Maron`, `ShedGerard`, `UnconsciousGerard` | NPC gameplay decides when to post through its child DialogueController. |
| `Editor/DialogueBubbleSetup` / `DialogueBubbleChecks` | Rebind authored player/NPC prefab art; disposable layout checks. |

```text
Gameplay → DialogueController.PostMessage → capture player side → PixelTextRenderer glyph rebuild
         → DialogueBubble fits frame + moves frame/text to keep tail tip above speaker
Player body overlaps frame sensor → ReduceOpacityWhenPlayerBehind → presentation opacity multiplier
Hold expires → lifetime alpha fades → displayed alpha = lifetime × overlap opacity
Empty/disabled dialogue → hide all pieces + disable sensor + restore multiplier
```

## Art and authoring

- `Art/UI/HUD/ChatBubble.aseprite`: bottom-left/left-middle/top-left = `_0/1/2`; bottom/centre/top fillers = `_3/4/5`; tail = `_6`. Right pieces mirror the left. Nine frame slots plus a second bottom-edge segment and one tail are authored children, reused rather than spawned per message. `_pieces[1]` is the bottom strip before the tail; `_bottomAfterTail` is the strip after it.
- Corners stay native-sized. Top/bottom stretch horizontally at their native strip heights, sides vertically, centre both ways. The top/bottom strips contain no infill colour: the centre extends vertically up to their inner edges, independently of the taller corner pieces. Dimensions and edges use **1/32-world-unit pixels**, not 32px tile multiples. Pivot compensation supports non-centred artist pivots, including mirrored sides. Keep dialogue ancestors unit-scaled and outside character-art mirroring.
- Managed player/NPC dialogue prefabs start with empty text, no serialized preview glyphs, hidden bubble art and a disabled fade sensor. Gameplay owns posting: Maron greets with `hey.` only within `_viewRange` (5 world units); interacting posts the sawmill offer. Rebind clears preview text/glyphs so editor content cannot bypass proximity checks.
- Frame fits actual visible glyph bounds, including multiline text; Maron uses `Art/Fonts/8pxFont.asset`; player/Gerard dialogue retains MediumFont. All use cream on the authored green background with a 160px wrap width. Player tutorial hints copy Maron's 8px font when rebound; box quantities stay MediumFont. Sawmill's Maron `_font` scene override also points to 8pxFont. Text sits 1px below geometric centre for optical alignment. Whitespace-only/empty text hides the frame. Text offset is reset before every fit to prevent cumulative drift.
- Tail placement uses the **infill between the caps**: player right → default sprite centred at the ⅓ marker, clamped so the whole tail stays inside; player left → horizontally flipped sprite and exactly mirrored placement at ⅔. Small infill aligns the tail with the corresponding infill edge. Round the default placement to whole pixels before mirroring. Minimum infill width is the native tail width.
- `DialogueController.PostMessage` samples `PlayerDialogue.Instance`'s player root and calls `DialogueBubble.BeginMessage` once, including when reposting identical text. Orientation stays fixed throughout the message, even if the player crosses the speaker. Authored initial messages capture in Start unless a message was already posted. Self-dialogue, no player, or equal X use the default orientation; no global searches or per-frame side checks.
- Frame and text shift together horizontally so the tail's **tip**, not its centre, remains above the speaker. Tune padding, bubble offset (horizontal tail-anchor offset/bottom edge), tail desired tip X, tail's internal tip offset (2px from left, mirrored automatically), and overlap (2px) on DialogueBubble. Tail and frame fade with the text. The bottom strip is split at the tail's exact left/right edges, leaving a real gap (including during alpha fades); zero-width segments hide. No bottom strip renders behind the tail.
- `Tools → Dialogue → Rebind Bubble Art` configures `Core/Player/Player.prefab`, `NPCs/Maron.prefab`, `NPCs/SittingGerard.prefab` and `NPCs/UnconsciousGerard.prefab`. Does not rewrite scenes. Re-run after changing sprite slicing; new bubbles are placed above their character sprite's top edge; rebinding preserves existing component placement/tail tuning but resets text/font/color/wrap and renderer bindings, and removes serialized preview glyphs.
- `Bubble Fade Sensor` is an identity child on **WorldSensors**, with a trigger BoxCollider2D and `ReduceOpacityWhenPlayerBehind` explicitly targeting the bubble through `IPlayerOcclusionVisual` (no new SortingGroup). Collider offset/size track `BubbleRect`, excluding the tail; changed bounds invalidate the cached overlap. Only valid solid player bodies count, not NPCs/hurtboxes. Defaults: **50% opacity over 0.5 seconds**, tunable on the child fade component.
- Occlusion never writes the message's lifetime `Color`/`Alpha`: `PixelTextRenderer.OpacityMultiplier` affects existing and newly rebuilt glyphs, while the bubble applies the same product to frame/tail. Sensor and bubble LateUpdate ordering cannot overwrite either fade. Empty/whitespace, expired text, or disabling the bubble disables its collider/fade component and restores the multiplier; reactivation reconciles overlaps again.
- `DialogueController`'s existing fade is per-frame, not per-second. This change does not alter message duration/fade timing or add persistence.

## Verification

`Tools → Dialogue → Run Bubble Checks`: disposable player/NPC-prefab fixtures check empty/hidden startup state with no preview glyphs, short/wrapped/explicit multiline text, native corners/edges, whole-pixel sizes/edges, glyph rebuild ownership, no layout drift, shared fade and empty/whitespace visibility; tail third placement/clamping, both orientations, exact tip anchoring, held orientation across player movement, next-message recapture and self/missing/equal-X fallback; extended infill against thin strips, both bottom-segment endpoints, zero-width hiding and no bottom-edge/tail overlap at partial alpha. Play Mode: post player and NPC dialogue; check tail joins, head alignment, both facings, long text, replacement during fade, and different camera zooms. Occlusion fixtures additionally check sensor ownership/layout, actual player overlap, compound/posture body changes, NPC/hurtbox exclusion, partial/lifetime alpha composition, replacement glyphs, bounds invalidation and disable/empty/re-enable cleanup. Play-test walking behind the bubble during expiry and replacing dialogue while still behind it. Tail aesthetics still require visual tuning in the actual scene.

Non-dialogue callers use `UI/ChatBubbleFrame` with their own content/lifetime: [box requests](../WorldObjects/README.md#box-request-bubbles), [player tooltips](../Player/Tooltips/README.md). They do not attach DialogueController.

Related: [player presentation](../Player/Presentation/README.md), [screen UI](../UI/README.md).
