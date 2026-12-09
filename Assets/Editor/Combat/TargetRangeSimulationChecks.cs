using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// <summary>Non-destructive configuration/layout checks; no test package required.</summary>
public static class TargetRangeSimulationChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [MenuItem("Tools/Combat/Run Target Range Simulation Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run these checks outside Play Mode.");
        const string path = "Assets/Scenes/TargetRange.unity";
        Scene previous = SceneManager.GetActiveScene();
        Scene source = SceneManager.GetSceneByPath(path);
        bool opened = !source.isLoaded;
        Scene test = default;
        Action restore = null;
        try
        {
            if (opened) source = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            TargetRangeSimulation simulation = null;
            foreach (GameObject root in source.GetRootGameObjects())
                if (root.GetComponentInChildren<TargetRangeSimulation>(true) is { } found)
                    simulation = found;
            Require(simulation != null, "Scene is missing its simulation controller.");
            var data = new SerializedObject(simulation);
            var background = (Tilemap)data.FindProperty("_background").objectReferenceValue;
            var enemy = (GameObject)data.FindProperty("_enemyPrefab").objectReferenceValue;
            var flanker = (GameObject)data.FindProperty("_flankEnemyPrefab").objectReferenceValue;
            var chaser = (GameObject)data.FindProperty("_chaserEnemyPrefab").objectReferenceValue;
            var cover = (GameObject)data.FindProperty("_coverPrefab").objectReferenceValue;
            var log = (GameObject)data.FindProperty("_dryLogPrefab").objectReferenceValue;
            int logCount = data.FindProperty("_logsPerWave").intValue;
            var inventory = (Inventory)data.FindProperty("_inventory").objectReferenceValue;
            var bow = (WedgeBow)data.FindProperty("_playerBow").objectReferenceValue;
            var fastBow = (WedgeBow)data.FindProperty("_fastPlayerBow").objectReferenceValue;
            var heavyBow = (WedgeBow)data.FindProperty("_heavyPlayerBow").objectReferenceValue;
            var linearBow = (WedgeBow)data.FindProperty("_linearPlayerBow").objectReferenceValue;
            var linearFastBow = (WedgeBow)data.FindProperty("_linearFastPlayerBow").objectReferenceValue;
            var linearHeavyBow = (WedgeBow)data.FindProperty("_linearHeavyPlayerBow").objectReferenceValue;
            Require(bow != null && fastBow != null && heavyBow != null
                && linearBow != null && linearFastBow != null && linearHeavyBow != null,
                "All six practice bows must be assigned.");
            CheckLinearVariant(bow, linearBow);
            CheckLinearVariant(fastBow, linearFastBow);
            CheckLinearVariant(heavyBow, linearHeavyBow);
            Require(bow.Damage == 5f && bow.ReloadTime == 3f && bow.ClipSize == 1
                && fastBow.Damage == 2f && fastBow.ClipSize == 3 && fastBow.ReloadTime == 3f
                && heavyBow.Damage == 9f && heavyBow.ClipSize == 1 && heavyBow.ReloadTime == 6f,
                "Practice bow damage, clips and reload balance must match the prototype.");
            Require(fastBow.FocusTimeSecs < bow.FocusTimeSecs && bow.FocusTimeSecs < heavyBow.FocusTimeSecs
                && fastBow.FocusExponent == 2f && bow.FocusExponent == 2f && heavyBow.FocusExponent == 2f,
                "Practice bows must use accelerating focus, ordered fast / medium / heavy.");
            Require(data.FindProperty("_playerHealth").floatValue == 10f
                && new SerializedObject(enemy.GetComponent<EnemyHealth>()).FindProperty("_maxHealth").floatValue == 9f
                && new SerializedObject(flanker.GetComponent<EnemyHealth>()).FindProperty("_maxHealth").floatValue == 9f
                && new SerializedObject(chaser.GetComponent<EnemyHealth>()).FindProperty("_maxHealth").floatValue == 2f,
                "Prototype health must be player 10, archers 9, flying chaser 2.");
            Require(background != null && enemy != null && flanker != null && chaser != null
                && cover != null && log != null && inventory != null && bow != null
                && data.FindProperty("_font").objectReferenceValue != null,
                "All scene references, including the HUD font, must be assigned.");
            var enemyBow = AssetDatabase.LoadAssetAtPath<WedgeBow>("Assets/Combat/EnemyWedgeBow.asset");
            Require(enemyBow != null && enemyBow.Damage == 3f, "Enemy bow arrows must deal 3 damage.");
            var player = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Core/Player/Player.prefab");
            Require(player != null, "Player prefab must exist.");
            var movement = player.GetComponentInChildren<PlayerMovement>(true);
            Require(movement != null, "Player prefab must contain movement.");
            Require(movement.GetComponent<PlayerHealth>() != null
                && movement.GetComponent<UnityEngine.InputSystem.PlayerInput>() != null
                && movement.GetComponent<Rigidbody2D>() != null
                && movement.GetComponent<PhysicsMovementMotor2D>() != null
                && movement.GetComponent<PlayerState>() != null,
                "Simulation player dependencies must exist on the movement object.");
            Require(movement.GetComponentInChildren<WeaponWielder>(true) != null,
                "Simulation must resolve the weapon from the player hierarchy, not only its root.");
            Require(enemy.GetComponent<EnemyHealth>() != null && enemy.GetComponent<WedgeBowEnemyController>() != null,
                "Enemy prefab must be a tactical archer with health.");
            Require(flanker.GetComponent<EnemyHealth>() != null && flanker.GetComponent<WedgeBowEnemyController>() != null,
                "Flank prefab must be a tactical archer with health.");
            Require(!enemy.GetComponent<WedgeBowEnemyController>().CanFlank
                && flanker.GetComponent<WedgeBowEnemyController>().CanFlank,
                "Basic archers must hold pressure; flank archers must seek exposed angles.");
            Require(chaser.GetComponent<FlyingChaser>() != null && chaser.GetComponent<EnemyHealth>() != null
                && chaser.GetComponent<EnemyAimProvider>() != null && chaser.GetComponent<FactionMember>() != null,
                "Chaser prefab must have contact-chase behavior, shared perception, health and faction.");
            Require(chaser.GetComponent<SpriteRenderer>().sprite == enemy.GetComponent<SpriteRenderer>().sprite
                && (Vector2)chaser.transform.localScale == (Vector2)enemy.transform.localScale * 0.5f,
                "Chaser must use the simple enemy sprite at half the archer's dimensions.");
            var chaserBody = chaser.GetComponent<BoxCollider2D>();
            Require(chaserBody != null && !chaserBody.isTrigger
                && Vector2.Scale(chaserBody.size, chaser.transform.localScale)
                    == Vector2.Scale(enemy.GetComponent<BoxCollider2D>().size, enemy.transform.localScale) * 0.5f,
                "Chaser solid box must be half the archer body size.");
            Require((chaserBody.includeLayers.value & LayerMask.GetMask("WorldBorder")) != 0,
                "Chaser body must include arena-border collisions while retaining its flying layer.");
            var chaserHurtbox = chaser.GetComponentInChildren<Hurtbox>().GetComponent<BoxCollider2D>();
            var chaserHitbox = chaser.GetComponentInChildren<ContactHitbox>().GetComponent<BoxCollider2D>();
            Require(chaserHurtbox.isTrigger && chaserHurtbox.size == chaserBody.size
                && chaserHitbox.isTrigger && chaserHitbox.size.x > chaserBody.size.x,
                "Half-size chaser must retain a matching hurtbox and slightly wider contact attack trigger.");
            Require(cover.GetComponent<Collider2D>() != null && !cover.GetComponent<Collider2D>().isTrigger,
                "Arena obstacles must retain their solid movement-blocking footprint.");
            Require(logCount > 0 && log.GetComponent<GenericWeightyObject>() != null
                && log.GetComponent<GenericWeightyObject>().PrefabId == "Dry Log"
                && log.GetComponent<CircleCollider2D>() != null
                && log.GetComponent<OccupyWorldObjectSpace>() != null,
                "Simulation must scatter real, pickup-able Dry Logs with their authored footprint/occupancy.");
            Require(movement.GetComponent<PlayerCarry>() != null, "Player must support carrying logs.");
            foreach (GameObject root in source.GetRootGameObjects())
                foreach (SceneSpawner spawner in root.GetComponentsInChildren<SceneSpawner>(true))
                    Require(!spawner.enabled, "Normal world spawners must be disabled in TargetRange.");
            var levels = (TargetRangeSimulation.Level[])Get(simulation, "_levels");
            Require(levels.Length == 5, "Expected five levels.");
            int[] totals = { 1, 2, 1, 2, 1 };
            int[] flanks = { 0, 0, 1, 1, 0 };
            int[] chasers = { 0, 0, 0, 0, 1 };
            for (int i = 0; i < levels.Length; i++)
                Require(levels[i].Enemies == totals[i] && levels[i].FlankEnemies == flanks[i]
                    && levels[i].ChaserEnemies == chasers[i],
                    $"Unexpected basic/flank/chaser composition for level {i + 1}.");

            // Exact occupied tile extents, without modifying the source tilemap or saving its scene.
            Bounds arena = default;
            bool first = true;
            foreach (Vector3Int cell in background.cellBounds.allPositionsWithin)
            {
                if (!background.HasTile(cell)) continue;
                Vector3 min = background.CellToWorld(cell);
                Vector3 max = background.CellToWorld(cell + Vector3Int.one);
                if (first) { arena = new Bounds(min, Vector3.zero); first = false; }
                arena.Encapsulate(min);
                arena.Encapsulate(max);
            }
            Vector2 spawn = data.FindProperty("_playerSpawn").vector2Value;
            Require(arena.Contains(spawn) && spawn.x < arena.center.x, "Player must spawn on the left of the background.");
            var originalSlots = inventory.SlotAssignments;
            int originalSelection = inventory.ActiveItemSlot.Value;
            restore = inventory.BeginTemporaryLoadout(bow, fastBow, heavyBow, linearBow, linearFastBow, linearHeavyBow);
            Require(inventory.GetActiveItem() == bow, "Temporary bow must be selected.");
            Require(inventory.GetActiveItemInstanceData() != null, "Practice ammo must have fresh instance data.");
            Require(inventory.SlotAssignments.Count == 6 && inventory.SlotAssignments[1].Item == fastBow
                && inventory.SlotAssignments[2].Item == heavyBow && inventory.SlotAssignments[3].Item == linearBow
                && inventory.SlotAssignments[4].Item == linearFastBow && inventory.SlotAssignments[5].Item == linearHeavyBow,
                "Original bows must occupy slots 1–3 and linear twins slots 4–6.");
            var fastAmmo = (RangedWeaponItem.InstanceData)inventory.SlotAssignments[1].ItemInstanceData;
            fastAmmo.RecordShot();
            fastAmmo.RecordShot();
            Require(!fastAmmo.IsReloading.Value && fastAmmo.CurrentClipCount == 1,
                "Fast bow must not reload before its third shot.");
            fastAmmo.RecordShot();
            Require(fastAmmo.IsReloading.Value && fastAmmo.CurrentClipCount == 0,
                "Fast bow must reload after its third shot.");
            restore();
            restore = null;
            Require(ReferenceEquals(originalSlots, inventory.SlotAssignments)
                && inventory.ActiveItemSlot.Value == originalSelection, "Temporary loadout must restore original inventory.");

            restore = inventory.BeginTemporaryLoadout();
            Require(inventory.SlotAssignments.Count == 0 && inventory.GetActiveItem() == null
                && inventory.GetActiveItemInstanceData() == null,
                "Throwing practice must support an empty temporary inventory with no equipped bow.");
            restore();
            restore = null;
            Require(ReferenceEquals(originalSlots, inventory.SlotAssignments)
                && inventory.ActiveItemSlot.Value == originalSelection,
                "Empty temporary loadout must restore original inventory and selection.");

            test = SceneManager.CreateScene("TargetRange checks", new CreateSceneParameters(LocalPhysicsMode.Physics2D));
            SceneManager.SetActiveScene(test);
            var owner = new GameObject("Isolated placement checks");
            owner.SetActive(false);
            var brain = owner.AddComponent<TargetRangeSimulation>();
            Set(brain, "_background", background);
            Set(brain, "_arena", arena);
            Set(brain, "_wave", owner.transform);
            Set(brain, "_font", data.FindProperty("_font").objectReferenceValue);
            // Exercise the actual TMP construction path, including activation-before-outline styling.
            owner.SetActive(true);
            typeof(TargetRangeSimulation).GetMethod("CreateUI", Private).Invoke(brain, null);
            foreach (string field in new[] { "_hud", "_banner" })
            {
                var text = (TMPro.TextMeshProUGUI)Get(brain, field);
                Require(text != null && text.font != null && text.fontSharedMaterial != null
                    && text.canvasRenderer != null, "HUD text must initialize font/material/renderer before styling.");
            }
            owner.SetActive(false);
            CheckCombatBars(player, bow, fastBow, owner.transform);
            CheckPlayerDamageTint(player, owner.transform);
            CheckCrouchDamageEligibility(player);
            CheckPlayerDive(player, owner.transform);
            CheckTrainingCarryOverride(player, owner.transform,
                data.FindProperty("_playerCarryCapacity").intValue,
                data.FindProperty("_playerCarryingPenaltyScale").floatValue);
            CheckFlyingChaser(chaser, owner.transform);
            Set(brain, "_enemyPrefab", enemy);
            Set(brain, "_flankEnemyPrefab", flanker);
            Set(brain, "_chaserEnemyPrefab", chaser);
            MethodInfo selectEnemy = typeof(TargetRangeSimulation).GetMethod("GetEnemyPrefab", Private);
            var occupied = (List<Bounds>)Get(brain, "_occupied");
            MethodInfo place = typeof(TargetRangeSimulation).GetMethod("TryPlace", Private);
            int layouts = 0;
            foreach (var level in levels)
            {
                for (int seed = 0; seed < 20; seed++)
                {
                    occupied.Clear();
                    occupied.Add(new Bounds(spawn, new Vector3(5f, 5f, 1f)));
                    var random = new System.Random(seed);
                    for (int i = 0; i < level.Enemies + level.Cover + logCount; i++)
                    {
                        bool isEnemy = i < level.Enemies;
                        bool isLog = i >= level.Enemies + level.Cover;
                        var enemyType = (GameObject)selectEnemy.Invoke(brain, new object[] { level, i });
                        object[] args = { isEnemy ? enemyType : isLog ? log : cover, random, isEnemy, null };
                        Require((bool)place.Invoke(brain, args), $"Layout failed: {level.Enemies} enemies, seed {seed}.");
                        var instance = (GameObject)args[3];
                        if (isEnemy) Require(instance.transform.position.x > arena.center.x, "Enemy must spawn on right.");
                        if (isLog)
                        {
                            Vector3 expected = SceneSpawner.CalculateWorldPosition(background,
                                background.WorldToCell(instance.transform.position), log);
                            Require(Vector3.Distance(instance.transform.position, expected) < 0.001f,
                                "Logs must use the same grid alignment/spawn offset as putdown.");
                        }
                        UnityEngine.Object.DestroyImmediate(instance);
                    }
                    layouts++;
                }
            }
            Debug.Log($"TargetRange checks passed: scene wiring, inventory restoration, {layouts} seeded layouts. Play Mode still required for combat/death/win flow.");
        }
        finally
        {
            restore?.Invoke();
            if (test.IsValid()) EditorSceneManager.CloseScene(test, true);
            if (opened && source.IsValid()) EditorSceneManager.CloseScene(source, true);
            if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
        }
    }

    private static void CheckCombatBars(GameObject prefab, WedgeBow bow, WedgeBow fastBow, Transform parent)
    {
        var player = UnityEngine.Object.Instantiate(prefab, parent);
        try
        {
            var reload = player.GetComponentInChildren<ReloadBar>(true);
            Require(reload != null, "Player must have a reload/ammo strip.");
            Invoke(reload, "Awake");
            var reloader = (Reloader)Get(reload, "_reloader");
            var ammo = fastBow.CreateInstanceData();
            reloader.SetActiveWeapon(fastBow, ammo);
            Invoke(reload, "LateUpdate");
            var ticks = (List<SpriteRenderer>)Get(reload, "_ammoTicks");
            Require(EnabledTicks(ticks) == 3 && !reload.ProgressSprite.enabled,
                "Loaded fast bow must display three white ticks instead of reload progress.");
            foreach (var tick in ticks) Require(tick.color == Color.white, "Ammo ticks must be white.");
            ammo.RecordShot();
            Invoke(reload, "LateUpdate");
            Require(EnabledTicks(ticks) == 2, "Firing must remove one ammo tick.");
            ammo.RecordShot();
            ammo.RecordShot();
            ammo.ReloadElapsed = fastBow.ReloadTime * 0.5f;
            Invoke(reload, "LateUpdate");
            Require(EnabledTicks(ticks) == 0 && reload.ProgressSprite.enabled
                && Mathf.Approximately(reload.ProgressSprite.transform.localScale.x, 0.5f),
                "Reloading must replace all ticks with a proportional progress strip.");
            reloader.SetActiveWeapon(bow, bow.CreateInstanceData());
            Invoke(reload, "LateUpdate");
            Require(EnabledTicks(ticks) == 1 && !reload.ProgressSprite.enabled,
                "Switching to a loaded single-shot bow must show exactly one tick.");
            reloader.SetActiveWeapon(null, null);
            Invoke(reload, "LateUpdate");
            Require(EnabledTicks(ticks) == 0 && !reload.ProgressSprite.enabled,
                "Unequipping must hide ammo and reload progress.");

            CheckActiveReload(reload, bow, fastBow);

            var health = new ReactiveUnity.Reactive<float>(10f);
            var bar = CombatHealthBar.Create(player.transform, health, 10f, reload.ProgressSprite, 2.4f);
            var fill = (SpriteRenderer)Get(bar, "_fill");
            var damage = (SpriteRenderer)Get(bar, "_damage");
            Require(damage.color.g > 0.5f && damage.sortingOrder < fill.sortingOrder,
                "Yellow damage trail must render behind red health.");
            Require(fill.enabled && fill.color.r > fill.color.g && Mathf.Approximately(fill.transform.localScale.x, 1f),
                "Full health must show a full-width red strip.");
            health.Value = 4f;
            Invoke(bar, "LateUpdate");
            Require(Mathf.Approximately(fill.transform.localScale.x, 0.4f), "Health strip must track damage proportionally.");
            Require(Mathf.Approximately(damage.transform.localScale.x, 1f),
                "Lost health must initially remain visible as yellow.");
            Invoke(bar, "UpdateDamageTrail", 0.4f, 0.1f);
            Require(Mathf.Approximately((float)Get(bar, "_damageFraction"), 1f),
                "Damage trail must pause before draining.");
            Invoke(bar, "UpdateDamageTrail", 0.4f, 0.3f);
            float trailing = (float)Get(bar, "_damageFraction");
            Require(trailing > 0.4f && trailing < 1f, "Yellow damage must drain gradually toward red.");
            health.Value = 2f;
            Invoke(bar, "UpdateDamageTrail", 0.2f, 0f);
            Invoke(bar, "UpdateDamageTrail", 0.2f, 0.1f);
            Require(Mathf.Approximately((float)Get(bar, "_damageFraction"), trailing),
                "Repeated hits must retain the trail and restart its delay.");
            Invoke(bar, "UpdateDamageTrail", 0.2f, 2f);
            Require(Mathf.Approximately((float)Get(bar, "_damageFraction"), 0.2f),
                "Damage trail must stop at current health, not zero.");
            health.Value = 6f;
            Invoke(bar, "LateUpdate");
            Require(Mathf.Approximately(damage.transform.localScale.x, 0.6f),
                "Healing must immediately clear stale yellow damage.");
            player.transform.localScale = Vector3.one * 0.5f;
            Invoke(bar, "LateUpdate");
            Require(Mathf.Approximately(bar.transform.lossyScale.x, 1f), "Half-scale actors must retain readable world-size health strips.");
            health.Value = 0f;
            Invoke(bar, "LateUpdate");
            Require(!fill.enabled && !damage.enabled, "Dead actors must hide health and damage strips.");
            health.Value = 10f;
            Invoke(bar, "LateUpdate");
            Require(fill.enabled && damage.enabled && Mathf.Approximately(fill.transform.localScale.x, 1f)
                && Mathf.Approximately(damage.transform.localScale.x, 1f), "Encounter reset must restore health-strip width.");
            Invoke(bar, "OnDisable");
            Require(!fill.enabled && !damage.enabled, "Disable must hide both health layers.");
            Invoke(reload, "OnDisable");
            Require(EnabledTicks(ticks) == 0 && !reload.ProgressSprite.enabled, "Disable must hide the weapon strip.");
        }
        finally { UnityEngine.Object.DestroyImmediate(player); }
    }

    private static void CheckActiveReload(ReloadBar bar, WedgeBow bow, WedgeBow fastBow)
    {
        var reloader = (Reloader)Get(bar, "_reloader");
        var data = fastBow.CreateInstanceData();
        reloader.SetActiveWeapon(fastBow, data);
        Require(!reloader.TryActiveReload() && !data.ActiveReloadAttempted,
            "An active-reload request outside a reload must not consume an attempt.");
        while (data.CurrentClipCount > 0) data.RecordShot();
        data.ReloadElapsed = fastBow.ReloadTime * fastBow.ActiveReloadTarget;
        Invoke(bar, "LateUpdate");
        var zone = (SpriteRenderer)Get(bar, "_activeReloadZone");
        var marker = (SpriteRenderer)Get(bar, "_activeReloadMarker");
        Require(zone != null && marker != null && zone.enabled && marker.enabled && marker.color.g > 0.5f,
            "Player reloads must show a yellow target zone and center marker.");
        Bounds bounds = bar.ProgressSprite.sprite.bounds;
        Vector3 fullScale = (Vector3)Get(bar, "_fullScale");
        Vector3 fullPosition = (Vector3)Get(bar, "_fullPosition");
        float markerCenter = marker.transform.localPosition.x + bounds.center.x * marker.transform.localScale.x;
        Require(Mathf.Approximately(markerCenter,
            fullPosition.x + (bounds.min.x + bounds.size.x * fastBow.ActiveReloadTarget) * fullScale.x),
            "Marker must sit at the weapon's configured progress, independent of sprite pivot.");
        Require(reloader.TryActiveReload() && !data.IsReloading.Value && data.CurrentClipCount == fastBow.ClipSize
            && data.ReloadElapsed == 0f && data.IsCoolingDown.Value,
            "Successful active reload must refill the clip without changing shot cooldown.");
        Invoke(bar, "LateUpdate");
        Require(!zone.enabled && !marker.enabled, "Reload completion must hide the target.");

        foreach (float progress in new[] { 0f, 0.99f })
        {
            data = fastBow.CreateInstanceData();
            while (data.CurrentClipCount > 0) data.RecordShot();
            reloader.SetActiveWeapon(fastBow, data);
            data.ReloadElapsed = fastBow.ReloadTime * progress;
            Require(!reloader.TryActiveReload() && data.ActiveReloadAttempted && data.IsReloading.Value
                && Mathf.Approximately(data.ReloadElapsed, fastBow.ReloadTime * progress),
                "Early/late attempts must leave the ordinary reload unchanged.");
            Invoke(bar, "LateUpdate");
            Require(marker.color.g < 0.5f, "A spent attempt must dim the target.");
            reloader.SetActiveWeapon(bow, bow.CreateInstanceData());
            reloader.SetActiveWeapon(fastBow, data);
            data.ReloadElapsed = fastBow.ReloadTime * fastBow.ActiveReloadTarget;
            Require(!reloader.TryActiveReload(), "Spamming or swapping weapons must not grant another attempt.");
            data.ReloadElapsed = fastBow.ReloadTime;
            Invoke(reloader, "UpdateReloading");
            Require(!data.IsReloading.Value && data.CurrentClipCount == fastBow.ClipSize,
                "A missed attempt must still complete normally.");
            while (data.CurrentClipCount > 0) data.RecordShot();
            Require(!data.ActiveReloadAttempted, "A new reload must grant a new attempt.");
        }
        reloader.SetActiveWeapon(null, null);
        Invoke(bar, "LateUpdate");
        Require(!zone.enabled && !marker.enabled, "Unequip must hide active-reload targets.");
    }

    private static int EnabledTicks(List<SpriteRenderer> ticks)
    {
        int count = 0;
        foreach (var tick in ticks) if (tick.enabled) count++;
        return count;
    }

    private static void CheckLinearVariant(WedgeBow original, WedgeBow variant)
    {
        Require(variant.LinearVariantOf == original && variant.FocusExponent == 1f
            && variant.FlipInventorySprite && !original.FlipInventorySprite
            && variant.ItemSprite == original.ItemSprite, "Linear twin must link its original, inherit its icon, and flip only its inventory presentation.");
        foreach (string property in new[] { "Damage", "ClipSize", "ReloadTime", "FireRateShotsPerSec",
            "ProjectilePrefab", "ProjectileSpeedMultiplier", "KnockbackMode", "KnockbackForce", "EnergyCost",
            "AllowMovementWhileCharging", "WideAngleDegrees", "FocusedAngleDegrees", "MovementAngleDegrees",
            "FocusTimeSecs", "UnfocusTimeSecs", "StationaryVelocityThreshold" })
        {
            PropertyInfo info = typeof(WedgeBow).GetProperty(property);
            Require(Equals(info.GetValue(original), info.GetValue(variant)), $"Linear twin differs in {property}.");
        }
        Require(!ReferenceEquals(original.CreateInstanceData(), variant.CreateInstanceData()),
            "Linked tuning must not share ammo state.");

        // Mutate disposable clones only: verify linkage is live, not a one-time balance copy.
        var sourceClone = UnityEngine.Object.Instantiate(original);
        var variantClone = UnityEngine.Object.Instantiate(variant);
        try
        {
            var link = new SerializedObject(variantClone);
            link.FindProperty("_linearVariantOf").objectReferenceValue = sourceClone;
            link.ApplyModifiedPropertiesWithoutUndo();
            var tuning = new SerializedObject(sourceClone);
            tuning.FindProperty("_damage").floatValue = 17f;
            tuning.FindProperty("_reloadTime").floatValue = 4.25f;
            tuning.FindProperty("_focusTimeSecs").floatValue = 3.5f;
            tuning.FindProperty("_activeReloadTarget").floatValue = 0.6f;
            tuning.FindProperty("_activeReloadWindow").floatValue = 0.2f;
            tuning.ApplyModifiedPropertiesWithoutUndo();
            Require(variantClone.Damage == 17f && variantClone.ReloadTime == 4.25f
                && variantClone.FocusTimeSecs == 3.5f && variantClone.FocusExponent == 1f
                && variantClone.ActiveReloadTarget == 0.6f && variantClone.ActiveReloadWindow == 0.2f,
                "Editing original balance must update the linear twin without changing its linear aim.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(variantClone);
            UnityEngine.Object.DestroyImmediate(sourceClone);
        }
    }

    private static void CheckFlyingChaser(GameObject prefab, Transform parent)
    {
        var actor = UnityEngine.Object.Instantiate(prefab, parent);
        var targetObject = new GameObject("Chaser perception target");
        var targetBody = targetObject.AddComponent<Rigidbody2D>();
        targetBody.bodyType = RigidbodyType2D.Kinematic;
        var wall = new GameObject("Chaser sight blocker");
        var chaser = actor.GetComponent<FlyingChaser>();
        var aim = actor.GetComponent<EnemyAimProvider>();
        var target = targetObject.AddComponent<FactionMember>();
        target.Faction = Faction.Friendly;
        try
        {
            Invoke(target, "OnEnable");
            Invoke(actor.GetComponent<PhysicsMovementMotor2D>(), "Awake");
            Invoke(aim, "Awake");
            Invoke(chaser, "Awake");
            Invoke(actor.GetComponent<EnemyHealth>(), "OnEnable");
            Invoke(chaser, "OnEnable");
            targetObject.transform.position = new Vector2(40f, 0f);
            Set(aim, "_nextObservation", 0f);
            Invoke(aim, "Update");
            Invoke(chaser, "Update");
            Require(!chaser.IsChasing, "Chaser must wander before sighting or damage alert, not detect across the arena.");
            // Preserve damage aggression, but require an actual visible hostile before pursuit.
            actor.GetComponent<EnemyHealth>().CurrentHealth.Value = 1f;
            Invoke(aim, "Update");
            Invoke(chaser, "Update");
            Require(chaser.IsChasing && aim.Target == target,
                "Damage must alert the chaser to a visible hostile at pursuit range.");
            targetObject.transform.position = new Vector2(60f, 0f);
            Set(aim, "_nextObservation", 0f);
            Invoke(aim, "Update");
            Require(aim.HasVisualContact && aim.LastSeenPosition == new Vector2(60f, 0f),
                "An alerted chaser must retain a visible target beyond initial detection range.");
            targetBody.linearVelocity = new Vector2(0f, 5f);
            Set(aim, "_nextObservation", 0f);
            Invoke(aim, "Update");
            Require(aim.LastSeenVelocity == new Vector2(0f, 5f), "Visible observations must sample target velocity for lunge leading.");
            var body = actor.GetComponent<Rigidbody2D>();
            body.linearVelocity = new Vector2(3f, 2f);
            Invoke(chaser, "FixedUpdate");
            Require(body.linearVelocity == new Vector2(3f, 2f), "Chase intent must not overwrite impact velocity.");
            wall.layer = LayerMask.NameToLayer("HighObstacle");
            wall.transform.position = new Vector2(30f, 0f);
            wall.AddComponent<BoxCollider2D>().size = new Vector2(1f, 20f);
            targetObject.transform.position = new Vector2(62f, 3f);
            targetBody.linearVelocity = new Vector2(-5f, 0f);
            Physics2D.SyncTransforms();
            Set(aim, "_nextObservation", 0f);
            Invoke(aim, "Update");
            Invoke(chaser, "Update");
            Require(!aim.HasVisualContact && chaser.IsChasing && aim.LastSeenPosition == new Vector2(60f, 0f),
                "Chaser must pursue last-seen memory without tracking through tall geometry.");
            Require(aim.LastSeenVelocity == new Vector2(0f, 5f), "Occlusion must not update remembered target velocity.");
            Vector2 hiddenPrediction = (Vector2)typeof(FlyingChaser).GetMethod("PredictChargePoint", Private).Invoke(chaser, null);
            Require(hiddenPrediction == aim.LastSeenPosition, "Lunge prediction must not extrapolate hidden target motion.");
            Set(aim, "_lastSeenTime", Time.time - 100f);
            Invoke(chaser, "Update");
            Require(!chaser.IsChasing, "Expired sight memory must return the chaser to wandering.");
            wall.SetActive(false);
            targetBody.linearVelocity = new Vector2(0f, 5f);
            targetObject.transform.position = new Vector2(4f, 0f);
            Set(aim, "_nextObservation", 0f);
            Invoke(aim, "Update");
            Invoke(chaser, "Update");
            Invoke(chaser, "FixedUpdate");
            Require(chaser.IsCharging, "A close visible target must trigger a committed fly-by.");
            var tuning = (FlyingChaserMovementData)Get(chaser, "_movementData");
            var hitbox = (ContactHitbox)Get(chaser, "_contactHitbox");
            Vector2 lockedPoint = (Vector2)Get(chaser, "_chargePoint");
            Vector2 lockedDirection = (Vector2)Get(chaser, "_chargeDirection");
            Vector2 lead = lockedPoint - aim.LastSeenPosition;
            Require(lead.y > 0.5f && lead.magnitude <= tuning.MaximumChargeLeadDistance + 0.001f,
                "Lunge must lead lateral movement modestly, within its authored prediction cap.");
            MethodInfo predict = typeof(FlyingChaser).GetMethod("PredictChargePoint", Private);
            Set(aim, "_observedVelocity", Vector2.zero);
            Require((Vector2)predict.Invoke(chaser, null) == aim.LastSeenPosition,
                "Stationary targets must not receive a sideways prediction offset.");
            Set(aim, "_observedVelocity", Vector2.up * 10000f);
            Require(Vector2.Distance((Vector2)predict.Invoke(chaser, null), aim.LastSeenPosition)
                <= tuning.MaximumChargeLeadDistance + 0.001f, "Knockback-speed prediction must remain bounded.");
            Set(aim, "_observedVelocity", targetBody.linearVelocity);
            targetObject.transform.position = new Vector2(-4f, 4f);
            Set(aim, "_nextObservation", 0f);
            Invoke(aim, "Update");
            Invoke(chaser, "Update");
            Require(chaser.IsCharging && (Vector2)Get(chaser, "_chargePoint") == lockedPoint
                && (Vector2)Get(chaser, "_chargeDirection") == lockedDirection,
                "Dodging behind the chaser must not redirect its committed attack.");
            body.position = lockedPoint + lockedDirection;
            Invoke(chaser, "FixedUpdate");
            Require(chaser.IsCharging, "A miss must keep flying beyond the locked strike point.");
            body.position = lockedPoint + lockedDirection * (tuning.OvershootDistance + 0.1f);
            Vector2 momentum = body.linearVelocity;
            Invoke(chaser, "FixedUpdate");
            Require(chaser.IsRecovering && !hitbox.enabled && body.linearVelocity == momentum,
                "Completed overshoot must disable damage and recover without snapping body velocity.");
            float missUntil = (float)Get(chaser, "_recoverUntil");
            Require(missUntil >= Time.time + tuning.MissRecoveryTime - 0.01f,
                "Miss recovery must use the longer authored delay.");
            Invoke(chaser, "Update");
            Invoke(chaser, "FixedUpdate");
            Require(chaser.IsRecovering && !hitbox.enabled,
                "A nearby visible target must not cancel recovery or restore contact damage early.");
            Require((Vector2)Get(chaser, "_recoveryCenter") == lockedPoint,
                "Recovery must orbit the locked observation, not the dodging player's new position.");
            float orbitDirection = (float)Get(chaser, "_orbitDirection");
            Set(chaser, "_recoveryStartedAt", Time.time - tuning.RecoveryCoastTime - 0.1f);
            Vector2 orbitVelocity = (Vector2)typeof(FlyingChaser).GetMethod("RecoveryOrbitVelocity", Private).Invoke(chaser, null);
            Vector2 inward = (lockedPoint - body.position).normalized;
            Vector2 tangent = new Vector2(-inward.y, inward.x) * orbitDirection;
            Require(Vector2.Dot(orbitVelocity, tangent) > tuning.OrbitSpeed * 0.5f,
                "Recovery must have a strong sideways arc rather than reverse straight at the player.");
            Invoke(chaser, "FixedUpdate");
            Require(chaser.IsRecovering && !hitbox.enabled && body.linearVelocity == momentum
                && (float)Get(chaser, "_orbitDirection") == orbitDirection,
                "Recovery orbit must preserve damage gating, external momentum and circling direction.");
            body.position = lockedPoint + Vector2.right;
            orbitVelocity = (Vector2)typeof(FlyingChaser).GetMethod("RecoveryOrbitVelocity", Private).Invoke(chaser, null);
            Require(Vector2.Dot(orbitVelocity, (body.position - lockedPoint).normalized) > 0f,
                "Inside orbit radius, recovery should curve outward instead of dive through the center.");
            Invoke(chaser, "BeginRecovery", true);
            Require((float)Get(chaser, "_recoverUntil") < missUntil,
                "A confirmed hit must recover sooner than a missed fly-by.");
            Set(chaser, "_recoverUntil", Time.time - 1f);
            Invoke(chaser, "Update");
            Require(chaser.IsChasing && hitbox.enabled, "Pursuit and contact damage resume only after recovery.");
            body.position = Vector2.zero;
            targetObject.transform.position = new Vector2(4f, 0f);
            Set(aim, "_nextObservation", 0f);
            Invoke(aim, "Update");
            Invoke(chaser, "FixedUpdate");
            Set(chaser, "_chargeStartedAt", Time.time - tuning.ChargeTimeout - 1f);
            Invoke(chaser, "FixedUpdate");
            Require(chaser.IsRecovering && !hitbox.enabled, "A wall-blocked charge must time out into miss recovery.");
            Invoke(chaser, "OnDisable");
            Invoke(aim, "OnDisable");
            actor.GetComponent<EnemyHealth>().CurrentHealth.Value = 0.5f;
            Require(!(bool)Get(aim, "_alerted") && aim.Target == null && aim.LastSeenVelocity == Vector2.zero,
                "Disable must clear alert/target and unsubscribe the damage listener.");
        }
        finally
        {
            Invoke(chaser, "OnDisable");
            Invoke(target, "OnDisable");
            UnityEngine.Object.DestroyImmediate(actor);
            UnityEngine.Object.DestroyImmediate(targetObject);
            UnityEngine.Object.DestroyImmediate(wall);
        }
    }

    private static void Invoke(object target, string name, params object[] arguments)
        => target.GetType().GetMethod(name, Private).Invoke(target, arguments);

    private static void CheckTrainingCarryOverride(GameObject prefab, Transform parent, int capacity, float penaltyScale)
    {
        Require(capacity == 3 && Mathf.Approximately(penaltyScale, 1f / 3f),
            "Training must permit three weight-one items with one-third carrying penalties.");
        var player = UnityEngine.Object.Instantiate(prefab, parent);
        Action restore = null;
        try
        {
            var strength = player.GetComponentInChildren<PlayerStrength>(true);
            var carry = strength.GetComponent<PlayerCarry>();
            Invoke(strength, "Awake");
            Invoke(strength, "Start");
            int originalCapacity = carry.CarriedStack.Capacity;
            float originalPenalty = strength.CarryingPenaltyScale;
            string originalSave = strength.CaptureState();
            int originalPickups = strength.TotalPickupCount;
            restore = strength.BeginTemporaryCarryOverride(capacity, penaltyScale);
            Require(carry.CarriedStack.Capacity == 3 && Mathf.Approximately(strength.CarryingPenaltyScale, penaltyScale),
                "Temporary carry override must immediately update capacity and reactive penalty scale.");
            strength.RegisterPickup("training-only-pickup");
            Require(strength.TotalPickupCount == originalPickups && strength.CaptureState() == originalSave,
                "Training pickups and override settings must not enter strength progression/save data.");
            var log = Resources.Load<GameObject>("WorldObjects/Dry Log").GetComponent<IWeighty>();
            for (int i = 0; i < 3; i++)
            {
                Require(carry.HasEnoughSpace(log.WeightyObject.Weight), "Training must allow each of three logs.");
                carry.CarriedStack.Push(new StoredWeightyObject(log.WeightyObject, new SceneObjectRecord
                    { PrefabId = log.PrefabId, PersistentID = $"training-carry-check-{i}" }));
            }
            Require(!carry.HasEnoughSpace(log.WeightyObject.Weight), "A fourth training log must exceed capacity.");
            var movement = (PlayerMovementData)Get(strength.GetComponent<PlayerMovement>(), "_movementData");
            Require(Mathf.Approximately(PlayerMovementData.GetLoadMultiplier(1f, movement.FullLoadSpeedMultiplier,
                    strength.CarryingPenaltyScale), 0.9f)
                && Mathf.Approximately(PlayerMovementData.GetLoadMultiplier(1f, movement.FullLoadForceMultiplier,
                    strength.CarryingPenaltyScale), 1f - 0.4f / 3f),
                "Full training load must reduce speed by 10% and driving force by roughly 13.3%.");
            carry.ResetState();
            Invoke(strength, "RefreshLevel");
            Require(carry.CarriedStack.Capacity == capacity && Mathf.Approximately(strength.CarryingPenaltyScale, penaltyScale),
                "Wave cleanup and level refresh must retain training carry settings.");
            restore();
            restore();
            Require(carry.CarriedStack.Capacity == originalCapacity
                && Mathf.Approximately(strength.CarryingPenaltyScale, originalPenalty) && strength.CaptureState() == originalSave,
                "Override cleanup must be idempotent and restore normal strength without changing progress.");
            strength.RegisterPickup("training-only-pickup");
            Require(strength.TotalPickupCount == originalPickups + 1,
                "Ignored training pickups must not pollute normal pickup deduplication.");
        }
        finally
        {
            player.GetComponentInChildren<PlayerCarry>(true).ResetState();
            restore?.Invoke();
            UnityEngine.Object.DestroyImmediate(player);
        }
    }

    private static void CheckPlayerDive(GameObject prefab, Transform parent)
    {
        var player = UnityEngine.Object.Instantiate(prefab, parent);
        try
        {
            var movement = player.GetComponentInChildren<PlayerMovement>(true);
            var state = movement.GetComponent<PlayerState>();
            var health = movement.GetComponent<PlayerHealth>();
            var input = movement.GetComponent<UnityEngine.InputSystem.PlayerInput>();
            var dive = input.actions.FindAction("Player/Dive");
            Require(dive != null && dive.type == UnityEngine.InputSystem.InputActionType.Button,
                "Player needs a Dive button action.");
            bool spaceBound = false;
            foreach (var binding in dive.bindings)
                spaceBound |= binding.path == "<Keyboard>/space";
            Require(spaceBound, "Dive must be bound to Space.");
            var tuning = (PlayerMovementData)Get(movement, "_movementData");
            tuning.ValidateConfiguration();
            Require((int)PlayerStates.Barrowing == 9 && (int)PlayerStates.Diving == 10,
                "Dive must append to existing state values, not renumber them.");
            foreach (PlayerStates start in Enum.GetValues(typeof(PlayerStates)))
            {
                state.TransitionTo(start);
                Require(state.CanDive() == (start is PlayerStates.Idle or PlayerStates.Crouched or PlayerStates.BowCharging or PlayerStates.ThrowCharging),
                    "Dive eligibility must be limited to idle, crouched, bow charging and throw charging.");
            }
            state.TransitionTo(PlayerStates.Diving);
            Require(!state.CanMove() && !state.CanInteract() && !state.CanCrouch() && !state.CanUseItem(),
                "Diving must block normal movement, interaction, crouching and weapon use.");
            Set(movement, "_stateController", state);
            Set(movement, "_diveRemaining", tuning.DiveDuration);
            Set(movement, "_nextDiveTime", 999f);
            Set(health, "_movement", movement);
            health.ResetForEncounter(invulnerable: true, health: 10f);
            Require(state.Current.Value == PlayerStates.Idle && (float)Get(movement, "_diveRemaining") == 0f
                && (float)Get(movement, "_nextDiveTime") == 0f && health.IsInvulnerable.Value,
                "Encounter reset must clear dive and cooldown without clearing scene-granted protection.");
        }
        finally { UnityEngine.Object.DestroyImmediate(player); }
    }

    private static void CheckCrouchDamageEligibility(GameObject prefab)
    {
        var player = UnityEngine.Object.Instantiate(prefab);
        try
        {
            var health = player.GetComponentInChildren<PlayerHealth>(true);
            var movement = health.GetComponent<PlayerMovement>();
            var state = health.GetComponent<PlayerState>();
            Set(health, "_movement", movement);
            Set(movement, "_stateController", state);
            health.CurrentHealth.Value = 10f;
            health.IsInvulnerable.Value = false;
            state.TransitionTo(PlayerStates.Crouched);
            Require(health.IsVulnerable, "Crouching must not grant damage or projectile protection.");
            state.TransitionTo(PlayerStates.Diving);
            Require(!health.IsVulnerable, "Removing cover must preserve dive invulnerability.");
            state.TransitionTo(PlayerStates.Idle);
            Require(health.IsVulnerable, "Finishing a dive must restore ordinary damage eligibility.");
            health.IsInvulnerable.Value = true;
            state.TransitionTo(PlayerStates.Crouched);
            Require(!health.IsVulnerable, "Post-hit/scene invulnerability must remain independent of posture.");
        }
        finally { UnityEngine.Object.DestroyImmediate(player); }
    }

    private static void CheckPlayerDamageTint(GameObject prefab, Transform parent)
    {
        // Inactive prefab clone: no input, gameplay subscriptions, or health coroutines run.
        var player = UnityEngine.Object.Instantiate(prefab, parent);
        try
        {
            var health = player.GetComponentInChildren<PlayerHealth>(true);
            var animator = player.GetComponentInChildren<PlayerAnimatorController>(true);
            Set(health, "_animatorController", animator);
            foreach (string field in new[] { "_BarrowingSprite", "_CarryingSprite", "_CrouchSprite" })
                ((GameObject)Get(animator, field)).SetActive(false);
            var normal = (GameObject)Get(animator, "_DefaultSprite");
            var crouch = (GameObject)Get(animator, "_CrouchSprite");
            normal.SetActive(true);
            var normalRenderer = normal.GetComponentInChildren<SpriteRenderer>(true);
            var crouchRenderer = crouch.GetComponentInChildren<SpriteRenderer>(true);
            Color original = new(0.9f, 0.8f, 0.7f, 0.6f);
            normalRenderer.color = original;
            Color crouchOriginal = crouchRenderer.color;
            Color tint = (Color)Get(health, "_invulnerabilityTint");
            MethodInfo update = typeof(PlayerHealth).GetMethod("LateUpdate", Private);
            health.IsInvulnerable.Value = true;
            update.Invoke(health, null);
            Require(normalRenderer.color == original, "Non-hit invulnerability must not tint the player.");
            Set(health, "_hitInvulnerability", true);
            update.Invoke(health, null);
            Require(normalRenderer.color == original * tint, "Hit protection must apply cyan and preserve base color/alpha.");
            Set(health, "_damageFlashRed", true);
            update.Invoke(health, null);
            Require(normalRenderer.color == original * Color.red, "Damage flash must take precedence over cyan.");
            Set(health, "_damageFlashRed", false);
            normal.SetActive(false);
            crouch.SetActive(true);
            update.Invoke(health, null);
            Require(normalRenderer.color == original && crouchRenderer.color == crouchOriginal * tint,
                "Tint must follow sprite swaps and restore the previous sprite.");
            health.IsInvulnerable.Value = false;
            update.Invoke(health, null);
            Require(crouchRenderer.color == crouchOriginal, "Expired invulnerability must restore original colors.");
            health.IsInvulnerable.Value = true;
            update.Invoke(health, null);
            health.ResetForEncounter(invulnerable: true, health: 10f);
            Require(health.CurrentHealth.Value == 10f, "Encounter reset must apply prototype health without changing campaign tuning.");
            update.Invoke(health, null);
            Require(crouchRenderer.color == crouchOriginal, "Encounter reset must clear hit tint even while protected.");
        }
        finally { UnityEngine.Object.DestroyImmediate(player); }
    }

    private static object Get(object target, string name) => target.GetType().GetField(name, Private).GetValue(target);
    private static void Set(object target, string name, object value) => target.GetType().GetField(name, Private).SetValue(target, value);
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
