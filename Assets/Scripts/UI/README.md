# Player screen UI — system map

| Owner | Responsibility |
| --- | --- |
| `Assets/Core/PlayerUI.prefab` / `PlayerUI` | Scene-local screen-space HUD, GameMenu and Narrator; explicit player binding and cleanup. Authored inactive so binding precedes activation. |
| `Bootstrapper` / `BootstrapperConfig.PlayerUIPrefab` | Instantiate UI once after the player; bind the actual spawned instance, then activate. UI and player are sibling scene roots, neither is persistent. |
| `Player/Presentation/ToggleMenuInput` | Player-owned menu input and PlayerInput action-map switching. Runtime menu reference only; no cross-prefab asset reference. |
| `DevMenu` | Bound health/menu controller for developer commands; shared Inventory asset for resets. |
| `Player/Presentation/EnergyBar` | Bound energy subscription while enabled; releases on disable/rebind and retains original full width. |
| `Journal` | Bound capture logs, refreshed when enabled or rebound; no global player search. |
| `ItemSlot` | Shared Inventory asset subscriptions, selection, icons and drag/drop; not actor-specific binding. |

```text
Bootstrapper → spawn player → instantiate inactive PlayerUI
            → PlayerUI.Bind(player.ToggleMenuInput) → activate UI
Player input → open/close GameMenu → existing Player/Menu action maps
Player energy / capture logs → bound HUD / journal
UI disable/unload → close menu + restore player input map + release references/subscriptions
```

## Invariants and gotchas

- Edit screen UI in `Assets/Core/PlayerUI.prefab`, not Player.prefab. Moving/selecting the player no longer includes these canvases. World-space PlayerDialogue, Tooltips and fishing/birding visuals remain attached to the character.
- Put PlayerUI only in `BootstrapperConfig.PlayerUIPrefab`, not in AllScenePrefabs as well. No UI scene, runtime unparenting or additional singleton is needed. Menu starts closed; existing menu pages, UnityEvent callbacks, screen scaling and Inventory asset references stay intact.
- `Bind` can reconnect an existing UI to a different player: close/disconnect the old menu and replace health, energy and capture-log dependencies. The composition owner must call it explicitly after replacing a player; there is no global lookup or polling. TargetRange currently resets the same player in place.
- Disabling PlayerUI unbinds it. Bind again before reactivation; do not disable the root merely to hide a menu. Menu visibility uses its child object.
- Player disable closes its menu. UI unbind/unload also closes it and releases references; energy enable/disable cycles cannot accumulate listeners or progressively shrink full bar width.
- Binding does not change Input Actions definitions, inventory persistence or gameplay state. Menu map switches preserve deactivated input (e.g. simulation announcement locks) rather than accidentally enabling actions. Input map switching does not itself pause GameClock or stop Rigidbody motion. Other menu UI components retain their existing clock behavior.
- `AdditiveUIScaler` still owns display-aware scaling; [camera/display map](../Base%20Systems/README.md#display-aware-game-camera). Narrator layout/lifetime also lives in that map. [Player presentation](../Player/Presentation/README.md), [inventory and capture persistence](../Player/Inventory/README.md).

## Shared world-space bubble primitives

`ChatBubbleGeometry` owns whole-pixel frame sizing, native corners/tail, mirrored third-position placement and the bottom-edge cutout. `ChatBubbleFrame` applies that geometry to authored renderers, sizes its dedicated fade sensor and composes lifetime/overlap alpha across frame and explicit icon/text bindings. Content owners supply dimensions; they never scale the whole frame. `IPlayerOcclusionVisual` is the shared fade-target contract. `DialogueBubble` uses the same geometry with its existing serialized bindings.

`TextBubbleView` fits persistent lesson text without a dialogue timer; `WorldObjects/BoxRequestView` owns request-grid layout and entry flourish/reflow. [Dialogue map](../Characters/README.md), [box map](../WorldObjects/README.md#box-request-bubbles), [tooltips](../Player/Tooltips/README.md). These stay character/world-attached, not under screen-space PlayerUI.

## Verification

**Tools → Player → Run Player UI Checks**: read-only prefab/config checks plus disposable preview fixtures for separation, menu binding, energy updates/re-enable, rebind and cleanup. No assets or campaign saves written.

Play Mode: move the player's Transform without UI selection bounds; toggle/close menu from both maps; switch pages, inspect journal, use developer commands; change energy, disable/rebind UI, travel between scenes, and retry TargetRange. Expect one UI root per bootstrap, no old subscriptions or stuck Menu action map, and unchanged HUD/menu/Narrator appearance.
