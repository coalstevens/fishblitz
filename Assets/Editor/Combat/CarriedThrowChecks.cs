using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// <summary>Non-destructive wiring, focus, cancellation and landing checks; no test package required.</summary>
public static class CarriedThrowChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [MenuItem("Tools/Combat/Run Carried Throw Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run outside Play Mode.");
        Scene previous = SceneManager.GetActiveScene();
        Scene scene = SceneManager.CreateScene("Carried throw checks", new CreateSceneParameters(LocalPhysicsMode.Physics2D));
        try
        {
            SceneManager.SetActiveScene(scene);
            var root = new GameObject("Inactive test actors");
            root.SetActive(false);
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Core/Player/Player.prefab");
            var player = UnityEngine.Object.Instantiate(prefab, root.transform);
            var input = player.GetComponentInChildren<UseItemInput>(true);
            var carry = input.GetComponent<PlayerCarry>();
            var state = input.GetComponent<PlayerState>();
            var source = (WedgeBow)Get(input, "_throwWeapon");
            var projectilePrefab = (GameObject)Get(input, "_throwProjectile");
            Require(source == AssetDatabase.LoadAssetAtPath<WedgeBow>("Assets/Combat/Simulation/SimulationBow.asset"),
                "Throws must read medium-bow tuning live.");
            Require(projectilePrefab != null && projectilePrefab.GetComponent<ThrownObjectPayload>() != null
                && projectilePrefab.GetComponent<Projectile>() != null
                && projectilePrefab.GetComponent<SpriteRenderer>().sprite.name == "Projectiles_1",
                "Thrown projectile must have its payload and the Projectiles_1 sprite.");
            var obstacleLayers = (LayerMask)Get(projectilePrefab.GetComponent<Projectile>(), "_obstacleLayers");
            ObstacleQuery.FillDefaultIfEmpty(ref obstacleLayers);
            Require(obstacleLayers.value == LayerMask.GetMask("FlightAndShotBlocker"),
                "Thrown flight must use normal shot blockers, not ground/low obstacles; landing clearance is separate.");
            Require((float)Get(input, "_throwHoldThreshold") > 0f, "Hold threshold must be positive.");
            float angle60 = source.WideAngleDegrees, angle120 = angle60, elapsed60 = 0f, elapsed120 = 0f;
            for (int i = 0; i < 30; i++) angle60 = source.AdvanceFocus(angle60, true, ref elapsed60, 1f / 60f);
            for (int i = 0; i < 60; i++) angle120 = source.AdvanceFocus(angle120, true, ref elapsed120, 1f / 120f);
            Require(Mathf.Abs(angle60 - angle120) < 0.001f && angle60 < source.WideAngleDegrees,
                "Shared bow/throw focus must narrow independently of frame rate.");

            var logPrefab = Resources.Load<GameObject>("WorldObjects/Dry Log");
            var log = UnityEngine.Object.Instantiate(logPrefab, root.transform).GetComponent<IWeighty>();
            var item = new StoredWeightyObject(log);
            carry.CarriedStack.Push(item);
            Set(input, "_state", state);
            Set(input, "_pressItem", item);
            input.CancelCarryUse();
            Require(carry.Peek() == item, "Canceling a pending tap must retain the top object.");
            Set(input, "_pressItem", item);
            Set(input, "_throwCharging", true);
            Set(input, "_throwView", player.GetComponentInChildren<WedgeBowView>(true));
            state.TransitionTo(PlayerStates.ThrowCharging);
            Require(state.CanDive() && state.CanMove() && !state.CanUseItem() && !state.CanInteract(),
                "Throw charging must permit movement/dive but block other item use and interactions.");
            input.CancelCarryUse();
            Require(carry.Peek() == item && state.Current.Value == PlayerStates.Idle,
                "Canceling throw aim must retain its object and leave throw state.");

            Require(ReferenceEquals(carry.Pop(), item) && carry.CarriedCount == 0
                && carry.CarriedStack.CurrentWeight == 0 && !carry.IsCarrying.Value,
                "Successful launch must remove only the top item and update carried weight/state.");

            var gridRoot = new GameObject("Landing grid");
            var grid = gridRoot.AddComponent<Grid>();
            var ground = new GameObject("Landing occupancy");
            ground.transform.SetParent(gridRoot.transform);
            ground.AddComponent<Tilemap>();
            var occupancy = ground.AddComponent<OccupancyMap>();
            var world = new GameObject("Restored objects");
            world.SetActive(false);
            var projectile = UnityEngine.Object.Instantiate(projectilePrefab, root.transform);
            var payload = projectile.GetComponent<ThrownObjectPayload>();
            Set(payload, "_item", item);
            Set(payload, "_prefab", logPrefab);
            Set(payload, "_grid", grid);
            Set(payload, "_occupancy", occupancy);
            Set(payload, "_worldParent", world.transform);
            var active = (HashSet<ThrownObjectPayload>)typeof(ThrownObjectPayload).GetField("Active",
                BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
            active.Add(payload);
            var snapshots = new List<SceneObjectRecord>(ThrownObjectPayload.CaptureInFlight(scene));
            Require(snapshots.Count == 1 && snapshots[0].PersistentID == item.Record.PersistentID,
                "World saves must include the original in-flight identity once.");
            Require(payload.TryLand(new Vector2(5f, 5f)), "An unobstructed throw must land.");
            Require(world.transform.childCount == 1
                && world.transform.GetChild(0).GetComponent<IWeighty>().PersistentID == item.Record.PersistentID,
                "Landing must restore the original object identity.");
            Require(payload.TryLand(new Vector2(5f, 5f)) && world.transform.childCount == 1,
                "Duplicate landing callbacks must not spawn another object.");
            Require(new List<SceneObjectRecord>(ThrownObjectPayload.CaptureInFlight(scene)).Count == 0,
                "Landed payloads must leave the in-flight save registry.");

            Set(payload, "_item", item);
            Set(payload, "_prefab", logPrefab);
            Set(payload, "_grid", grid);
            Set(payload, "_occupancy", occupancy);
            Set(payload, "_worldParent", world.transform);
            Set(payload, "_landingSearchRadius", 1);
            var blocker = new GameObject("Blocked landing area");
            blocker.layer = LayerMask.NameToLayer("FlightAndShotBlocker");
            blocker.transform.position = new Vector3(5f, 5f);
            blocker.AddComponent<BoxCollider2D>().size = Vector2.one * 20f;
            Physics2D.SyncTransforms();
            scene.GetPhysicsScene2D().Simulate(0.02f);
            Require(!payload.TryLand(new Vector2(5f, 5f)) && ReferenceEquals(Get(payload, "_item"), item),
                "Blocked landing must retain the object for retry, not discard it.");
            payload.Discard();
            Require(payload.TryLand(new Vector2(5f, 5f)) && world.transform.childCount == 1,
                "Encounter cleanup must discard the payload without spawning an old wave object.");
            Debug.Log("Carried throw checks passed: tuning/sprite, normal shot obstacle mask, focus, cancel, state gates, landing identity/once-only, blocked retry and save/cleanup ownership. Play Mode still required for tap/hold and flight feel.");
        }
        finally
        {
            EditorSceneManager.CloseScene(scene, true);
            if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
        }
    }

    private static object Get(object target, string field) => target.GetType().GetField(field, Private).GetValue(target);
    private static void Set(object target, string field, object value) => target.GetType().GetField(field, Private).SetValue(target, value);
    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
