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
            Require(background != null && enemy != null && flanker != null && chaser != null
                && cover != null && log != null && inventory != null && bow != null
                && data.FindProperty("_font").objectReferenceValue != null,
                "All scene references, including the HUD font, must be assigned.");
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
            Require(cover.GetComponent<CoverObject>() != null, "Cover prefab must protect crouched players.");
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
            restore = inventory.BeginTemporaryLoadout(bow);
            Require(inventory.GetActiveItem() == bow, "Temporary bow must be selected.");
            Require(inventory.GetActiveItemInstanceData() != null, "Practice ammo must have fresh instance data.");
            restore();
            restore = null;
            Require(ReferenceEquals(originalSlots, inventory.SlotAssignments)
                && inventory.ActiveItemSlot.Value == originalSelection, "Temporary loadout must restore original inventory.");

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
            CheckPlayerDamageTint(player, owner.transform);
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
            health.ResetForEncounter(invulnerable: true);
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
