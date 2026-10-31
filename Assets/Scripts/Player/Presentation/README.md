# Player presentation — system map

[Player overview](../README.md). Player animation/audio and UI adapters. This folder is not yet a strict presentation-only boundary: action completion and menu input live here too.

## Ownership and flow

- `PlayerAnimatorController`: listens to action/running state, movement direction, carry stack/holding state, wheelbarrow holding, and inventory selection. Chooses default/carry/barrow sprite roots and named animator states. Converts facing into mirrored south-east/south-west presentation; `ActiveSprite` is consumed by health flashing.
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
- Animator controller needs all three sprite roots with Animators, a shared Inventory asset, and parent movement/carry/wheelbarrow components. Animator state strings and animation event method names are contracts with imported/authored clips.
- Carried-object view requires **more child slots than stored objects**, per its current assertion. Children used for items need SpriteRenderers; keep visuals sufficient for maximum carry capacity.
- Aseprite effects require assigned affected transforms and authored offsets. Original transforms are currently appended on each enable; repeated-enable lifecycle cleanup is a separate concern, unchanged here.
- Audio playback needs an assigned source root; movement sounds need walking/rolling SoundData. Consumers must invoke returned loop-stop callbacks when finished.
- Energy UI requires an Image and an available player energy component. Dialogue requires DialogueController. Menu input requires PlayerInput, the assigned menu, and matching action-map names.
- None of these components owns an `ISaveable` payload. Visible/loop/menu state is transient and reacts to gameplay state; it is not a separate save authority.

## Verification

- Switch idle/run, facing, active item, hand-carry, wheelbarrow, crouch, bow charge, fishing, pickup, chopping, and celebration. Confirm sprite roots and action completion remain correct.
- Check carried sprite count and animation-event offsets; disable/re-enable sprite roots and inspect for offset drift.
- Walk/release, start/stop wheelbarrowing, disable player: loops start/stop without leaks. Overlap one-shots to exercise source reuse/growth.
- Change energy and re-enable its UI: correct width and no duplicate subscription. Exercise player dialogue separately from Narrator.
- Open/close menu from both action maps and start with menu authored active; input returns to Player. Verify movement behavior explicitly rather than assuming map switching freezes physics.
