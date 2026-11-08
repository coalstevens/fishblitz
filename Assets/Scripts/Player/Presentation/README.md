# Player presentation — system map

[Player overview](../README.md). Player animation/audio and UI adapters. This folder is not yet a strict presentation-only boundary: action completion and menu input live here too.

## Ownership and flow

- `PlayerAnimatorController`: listens to action/running state, movement direction, carry stack/holding state, wheelbarrow holding, and inventory selection. Chooses mutually exclusive default/carry/barrow/crouch sprite roots and named animator states. Applies the current gameplay state immediately on enable. Converts facing into mirrored south-east/south-west presentation; `ActiveSprite` is consumed by health's red damage flashes/cyan post-hit invulnerability tint.
- **Gameplay coupling:** animation handling schedules `SetPlayerIdle` for celebration (1.5s), pickup (0.06s × 8), and chopping (0.610s). Pickup storage uses a separate delay in `PlayerCarry`. Do not remove/disable this controller assuming gameplay is unaffected; action completion ownership needs a separate behavioral refactor.
- `CarriedObjectsAnimatorController`: observes the parent's carried stack and assigns each stored object's carry sprite to authored child renderers, hiding unused children.
- `AsepriteEventListener`: named animation-event callbacks apply authored position/rotation/scale offsets to affected objects relative to captured local transforms. No gameplay targeting or stack ownership.
- `PlayerAudioManager`: general player sound playback service. Caches AudioSources under its assigned root, selects idle sources round-robin, adds a source if all are busy, and delegates playback to `AudioManager`. Loop playback returns a stop callback.
- `PlayerSoundManager`: gameplay-state adapter, not a competing audio service. Subscribes to action/running/wheelbarrow changes and starts/stops footstep and rolling loops through `PlayerAudioManager`. Running is input/state-based, not actual physical speed. Disable stops loops and unsubscribes.
- `PlayerDialogue`: wrapper around a same-object `DialogueController`; separate from the global Narrator used by many gameplay messages.
- `EnergyBar`: finds player energy, subscribes to its reactive value, and scales the Image width relative to maximum; initializes immediately and unsubscribes on disable.
- `ToggleMenuInput`: opens/closes the assigned menu and switches PlayerInput between named `Menu` and `Player` maps. Start closes an initially active menu. It does not itself pause the game clock or hard-stop physics.

## Wiring and invariants

- Main wiring: `Assets/Core/Player/Player.prefab` and its sprite/Tooltips/UI hierarchy. UI adapters can also live on scene UI; preserve their existing component locations when moving scripts.
- Player screen-space canvases use `AdditiveUIScaler` to follow the game camera's display-aware integer pixel scale. World-space canvases retain their authored world sizing; nested canvases inherit root scaling. See [display scaling](../../Base%20Systems/README.md#display-aware-game-camera).
- Animator controller needs all four sprite roots with Animators, a shared Inventory asset, and parent movement/carry/wheelbarrow components. Root/Animator references are asserted. Animator state strings and animation event method names are contracts with imported/authored clips.
- `CrouchSprite` uses the generated controller inside `Assets/Art/Main Character/Crouch_Main.aseprite`, playing its `Crouch` state on the root SpriteRenderer. It inherits left/right mirroring from the shared parent. The prefab starts with FlatSprite active and CrouchSprite inactive; current gameplay state overrides this on enable.
- Sprite roots also own authored body colliders and child hurtboxes. Selection disables other roots before enabling the chosen one; crouch retains its authored shorter hurtbox. `ActiveSprite` follows the selected root for health tinting. Health composes damage tint and cover opacity in one LateUpdate color pass, restores the old sprite on swaps, and clears colors when protection expires or health resets/disables. `PlayerCrouch.HasCoverProtection` cues cover only while crouched and protected from every visible archer currently targeting this player (at least one required). Health's `_coverOpacity` defaults to 0.75; original alpha is multiplied, not replaced. Flanking, standing, charging, or disabling cover removes the cue; melee and actual off-center arrow paths can still hit. [Cover protection](../../Combat/Cover/README.md) remains a separate gameplay query, not an animation event.
- Carried-object view requires **more child slots than stored objects**, per its current assertion. Children used for items need SpriteRenderers; keep visuals sufficient for maximum carry capacity.
- Aseprite effects require assigned affected transforms and authored offsets. Original transforms are currently appended on each enable; repeated-enable lifecycle cleanup is a separate concern, unchanged here.
- Audio playback needs an assigned source root; movement sounds need walking/rolling SoundData. Consumers must invoke returned loop-stop callbacks when finished.
- Energy UI requires an Image and an available player energy component. Dialogue requires DialogueController. Menu input requires PlayerInput, the assigned menu, and matching action-map names.
- None of these components owns an `ISaveable` payload. Visible/loop/menu state is transient and reacts to gameplay state; it is not a separate save authority.

## Verification

- Switch idle/run, facing, active item, hand-carry, wheelbarrow, crouch, bow charge, fishing, pickup, chopping, and celebration. Confirm exactly one sprite root is active and action completion remains correct. In TargetRange, hold/release Left Shift, charge the bow out of crouch, check both facing directions and feet alignment, and take an exposed hit while crouched to verify its renderers flash red then remain subtly cyan until post-hit protection expires. Change posture/equipment during protection: cyan must follow the selected sprite, preserving original color/alpha and leaving no tint on old roots. Verify absorbed hand/wheelbarrow load-drop hits do not turn cyan or grant invulnerability: a second immediate hit must drop another item or reduce health. Health-loss hits still flash red then cyan; arena announcements alone do not tint.
- Crouch behind cover facing incoming archers: player should be 75% opaque. Expose an angle, allow one of multiple archers to flank, stand, charge, or disable the cover/collider: full opacity returns. Check cover opacity together with cyan/red hit effects, posture changes, death/retry, and disable/re-enable; no stale alpha on old sprite roots. With no visible targeting archers, no cover cue is shown.
- Check carried sprite count and animation-event offsets; disable/re-enable sprite roots and inspect for offset drift.
- Walk/release, start/stop wheelbarrowing, disable player: loops start/stop without leaks. Overlap one-shots to exercise source reuse/growth.
- Change energy and re-enable its UI: correct width and no duplicate subscription. Exercise player dialogue separately from Narrator.
- Open/close menu from both action maps and start with menu authored active; input returns to Player. Verify movement behavior explicitly rather than assuming map switching freezes physics.
