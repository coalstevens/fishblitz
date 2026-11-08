using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>No test-package dependency. Uses a disposable, isolated physics scene; never edits TargetRange.</summary>
public static class WedgeBowEnemyChecks
{
    [MenuItem("Tools/Combat/Run Wedge Bow AI Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run these checks outside Play Mode.");
        Scene scene = SceneManager.CreateScene("WedgeBowChecks", new CreateSceneParameters(LocalPhysicsMode.Physics2D));
        var cleanups = new List<Action>();
        UnityEngine.Random.State random = UnityEngine.Random.state;
        try
        {
            CheckGeometry(scene, cleanups);
            CheckPerceptionAndControl(scene, cleanups);
            CheckArchetypes(scene, cleanups);
            CheckBasicPursuit(scene, cleanups);
            Debug.Log("Wedge bow AI checks passed: cover geometry, body-clear routes, leash, perception/memory, release gate, recovery, coordination cleanup.");
        }
        finally
        {
            for (int i = cleanups.Count - 1; i >= 0; i--)
                cleanups[i]();
            EditorSceneManager.CloseScene(scene, true);
            UnityEngine.Random.state = random;
        }
    }

    private static void CheckGeometry(Scene scene, List<Action> cleanups)
    {
        GameObject coverObject = Create(scene, "Cover", Vector2.zero);
        coverObject.layer = LayerMask.NameToLayer("LowObstacle");
        BoxCollider2D collider = coverObject.AddComponent<BoxCollider2D>();
        collider.size = new Vector2(1f, 2f);
        CoverObject cover = coverObject.AddComponent<CoverObject>();
        Invoke(cover, "Awake");
        Invoke(cover, "OnEnable");
        cleanups.Add(() => Invoke(cover, "OnDisable"));
        Physics2D.SyncTransforms();
        PhysicsScene2D physics = scene.GetPhysicsScene2D();
        Vector2 target = new Vector2(0.7f, 0f);
        Require(CoverObject.IsProtected(physics, new Vector2(-4f, 0f), target, target), "Cover must protect the crossed angle.");
        Require(!CoverObject.IsProtected(physics, new Vector2(0.7f, 4f), target, target), "Flanked cover must not protect.");

        GameObject actor = Create(scene, "Navigation body", new Vector2(-4f, 0f));
        actor.AddComponent<Rigidbody2D>().gravityScale = 0f;
        BoxCollider2D body = actor.AddComponent<BoxCollider2D>();
        body.size = Vector2.one;
        Physics2D.SyncTransforms();
        var navigation = new EnemyTacticalNavigation(body, LayerMask.GetMask("LowObstacle"));
        Vector2 goal = new Vector2(2f, 0f);
        Require(!navigation.CanTravel(actor.transform.position, goal), "Movement must not cross low cover.");
        var route = new List<Vector2>();
        Vector2 home = actor.transform.position;
        Require(navigation.TryPlan(home, home, 10f, (point, cost) => -Vector2.Distance(point, goal) * 3f - cost * 0.1f, route),
            "Local navigation must find a route around a small obstacle.");
        Vector2 previous = home;
        foreach (Vector2 point in route)
        {
            Require(navigation.CanTravel(previous, point), "Every route segment must clear the body footprint.");
            Require(Vector2.Distance(point, home) <= 10f, "Route must stay inside leash.");
            previous = point;
        }
        Require(Vector2.Distance(previous, goal) < Vector2.Distance(home, goal), "Route must make progress.");
        // A real flank must cross from the right to the left, not merely find a nearby clear shot.
        actor.transform.position = new Vector2(8f, 0f);
        actor.GetComponent<Rigidbody2D>().position = actor.transform.position;
        Physics2D.SyncTransforms();
        Vector2 flankTarget = new Vector2(-4f, 0f);
        Vector2 flankGoal = new Vector2(-10f, 0f);
        Require(navigation.TryPlanFlank(actor.transform.position, actor.transform.position, 40f,
            flankTarget, flankGoal, 5f, 12f, route), "Flanker must find a far-side route around cover and target.");
        previous = actor.transform.position;
        foreach (Vector2 point in route)
        {
            Require(navigation.CanTravel(previous, point), "Far-side routes must clear the body footprint.");
            Vector2 delta = point - previous;
            float t = delta.sqrMagnitude > 0f
                ? Mathf.Clamp01(Vector2.Dot(flankTarget - previous, delta) / delta.sqrMagnitude) : 0f;
            Require(Vector2.Distance(previous + delta * t, flankTarget) >= 4.99f,
                "Flanker must bypass the player, not walk straight through them.");
            previous = point;
        }
        Require(previous.x <= flankTarget.x - 4.8f, "Flank destination must be behind the player on the left.");
        coverObject.SetActive(false);
        Invoke(cover, "OnDisable");
        Require(!CoverObject.IsProtected(physics, new Vector2(-4f, 0f), target, target), "Disabled cover must stop protecting.");
        actor.SetActive(false);
    }

    private static void CheckBasicPursuit(Scene scene, List<Action> cleanups)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Combat/BasicBowEnemy.prefab");
        var actor = Object.Instantiate(prefab, new Vector3(100f, 0f, 0f), Quaternion.identity);
        SceneManager.MoveGameObjectToScene(actor, scene);
        var aim = actor.GetComponent<EnemyAimProvider>();
        var brain = actor.GetComponent<WedgeBowEnemyController>();
        var body = actor.GetComponent<Rigidbody2D>();
        Physics2D.SyncTransforms();
        Invoke(actor.GetComponent<PhysicsMovementMotor2D>(), "Awake");
        Invoke(aim, "Awake");
        Invoke(brain, "Awake");
        Invoke(actor.GetComponent<WeaponWielder>(), "Awake");
        Invoke(brain, "OnEnable");
        cleanups.Add(() => Invoke(brain, "OnDisable"));
        var targetObject = Create(scene, "Pursuit target", new Vector2(60f, 0f));
        var target = targetObject.AddComponent<FactionMember>();
        target.Faction = Faction.Friendly;
        Invoke(target, "OnEnable");
        cleanups.Add(() => Invoke(target, "OnDisable"));
        Observe(aim);
        Require(!aim.HasVisualContact, "Unknown targets outside acquisition range must not alert the basic archer.");
        targetObject.transform.position = new Vector2(110f, 0f);
        Observe(aim);
        Require(aim.HasVisualContact && aim.Target == target, "Basic archer must acquire a nearby visible player.");
        targetObject.transform.position = new Vector2(60f, 0f);
        Observe(aim);
        Require(aim.HasVisualContact && aim.LastSeenPosition == new Vector2(60f, 0f),
            "Once acquired, a visible player must remain tracked beyond the initial detection radius.");
        body.position = new Vector2(84f, 0f);
        actor.transform.position = body.position;
        Physics2D.SyncTransforms();
        Set(brain, "_recoverUntil", Time.time - 1f);
        Set(brain, "_nextDecision", Time.time - 1f);
        Invoke(brain, "Update");
        Require(brain.State == WedgeBowEnemyController.CombatState.Reposition && !brain.IsFlanking
            && brain.ReservedPosition.x < 86f,
            "Basic pursuit must advance left beyond the former 14-unit spawn leash without becoming a flanker.");
        var wall = Create(scene, "Pursuit sight blocker", new Vector2(72f, 0f));
        wall.layer = LayerMask.NameToLayer("HighObstacle");
        wall.AddComponent<BoxCollider2D>().size = new Vector2(1f, 8f);
        targetObject.transform.position = new Vector2(58f, 1f);
        Physics2D.SyncTransforms();
        Observe(aim);
        Require(!aim.HasVisualContact && aim.LastSeenPosition == new Vector2(60f, 0f),
            "Pursuit must not reveal hidden player movement.");
        wall.SetActive(false);
        Physics2D.SyncTransforms();
        Observe(aim);
        Require(aim.HasVisualContact && aim.Target == target && aim.LastSeenPosition == new Vector2(58f, 1f),
            "A known target must be reacquired after occlusion outside initial detection range.");
        Invoke(aim, "OnDisable");
        Observe(aim);
        Require(!aim.HasVisualContact, "Disable must forget the known target and restore normal acquisition range.");
    }

    private static void CheckArchetypes(Scene scene, List<Action> cleanups)
    {
        // Same protected target and ready decision: only the flank archetype should move.
        foreach (string name in new[] { "BasicBowEnemy", "FlankBowEnemy" })
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Combat/{name}.prefab");
            Require(prefab != null, $"{name} prefab must exist.");
            var actor = Object.Instantiate(prefab, new Vector3(36f, 0f, 0f), Quaternion.identity);
            SceneManager.MoveGameObjectToScene(actor, scene);
            var aim = actor.GetComponent<EnemyAimProvider>();
            var controller = actor.GetComponent<WedgeBowEnemyController>();
            var weapon = actor.GetComponent<WeaponWielder>();
            Physics2D.SyncTransforms();
            Invoke(actor.GetComponent<PhysicsMovementMotor2D>(), "Awake");
            Invoke(aim, "Awake");
            Invoke(controller, "Awake");
            Invoke(weapon, "Awake");
            Invoke(controller, "OnEnable");
            cleanups.Add(() => Invoke(controller, "OnDisable"));
            GameObject coverObject = Create(scene, "Archetype cover", new Vector2(40f, 0f));
            coverObject.layer = LayerMask.NameToLayer("LowObstacle");
            coverObject.AddComponent<BoxCollider2D>().size = new Vector2(1f, 2f);
            var cover = coverObject.AddComponent<CoverObject>();
            Invoke(cover, "Awake");
            Invoke(cover, "OnEnable");
            cleanups.Add(() => Invoke(cover, "OnDisable"));
            Set(aim, "_hasLineOfSight", true);
            Set(aim, "_observedPosition", new Vector2(40.7f, 0f));
            Set(aim, "_lastSeenTime", Time.time);
            Set(controller, "_coverSince", Time.time - 10f);
            Set(controller, "_recoverUntil", Time.time - 1f);
            Set(controller, "_nextDecision", Time.time - 1f);
            Physics2D.SyncTransforms();
            Invoke(controller, "Update");
            bool flank = name == "FlankBowEnemy";
            Require(controller.CanFlank == flank && controller.IsFlanking == flank,
                $"{name} must {(flank ? "reposition around" : "hold pressure against")} cover.");
            actor.SetActive(false);
            Invoke(controller, "OnDisable");
            coverObject.SetActive(false);
            Invoke(cover, "OnDisable");
        }
    }

    private static void CheckPerceptionAndControl(Scene scene, List<Action> cleanups)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Combat/FlankBowEnemy.prefab");
        Require(prefab != null, "Enemy prefab must exist.");
        GameObject actor = Object.Instantiate(prefab, new Vector3(-4f, 0f, 0f), Quaternion.identity);
        SceneManager.MoveGameObjectToScene(actor, scene);
        EnemyAimProvider aim = actor.GetComponent<EnemyAimProvider>();
        WedgeBowEnemyController controller = actor.GetComponent<WedgeBowEnemyController>();
        WeaponWielder weapon = actor.GetComponent<WeaponWielder>();
        FactionMember faction = actor.GetComponent<FactionMember>();
        Require(actor.GetComponent<PhysicsMovementSetup>() == null, "Controller must be the only motor configuration owner.");
        // MonoBehaviour runtime lifecycle doesn't run automatically in Edit Mode.
        Physics2D.SyncTransforms();
        Invoke(actor.GetComponent<PhysicsMovementMotor2D>(), "Awake");
        Invoke(aim, "Awake");
        Invoke(controller, "Awake");
        Invoke(weapon, "Awake");
        Invoke(faction, "OnEnable");
        Invoke(controller, "OnEnable");
        cleanups.Add(() => Invoke(faction, "OnDisable"));
        cleanups.Add(() => Invoke(controller, "OnDisable"));
        Require(!controller.CanReleaseShot, "Acquiring must never release a shot.");
        Require(weapon.Weapon != AssetDatabase.LoadAssetAtPath<WedgeBow>("Assets/Resources/Items/Wedgebow.asset"),
            "Enemy cadence must not reuse the player's bow asset.");

        GameObject targetObject = Create(scene, "Visible hostile", new Vector2(3f, 0f));
        FactionMember target = targetObject.AddComponent<FactionMember>();
        target.Faction = Faction.Friendly;
        Invoke(target, "OnEnable");
        cleanups.Add(() => Invoke(target, "OnDisable"));
        Physics2D.SyncTransforms();
        Observe(aim);
        Require(aim.HasVisualContact && aim.Target == target, "Enemy must acquire a visible hostile.");
        Vector2 remembered = aim.LastSeenPosition;
        float seenAt = aim.LastSeenTime;

        GameObject wall = Create(scene, "Tall wall", Vector2.zero);
        wall.layer = LayerMask.NameToLayer("HighObstacle");
        wall.AddComponent<BoxCollider2D>().size = new Vector2(1f, 8f);
        targetObject.transform.position = new Vector2(4f, 1f);
        Physics2D.SyncTransforms();
        Observe(aim);
        Require(!aim.HasVisualContact, "Tall geometry must break sight.");
        Require(aim.LastSeenPosition == remembered && aim.LastSeenTime == seenAt, "Hidden target motion must not update memory.");
        wall.SetActive(false);
        Physics2D.SyncTransforms();
        Observe(aim);
        Require(aim.HasVisualContact && aim.LastSeenPosition == (Vector2)targetObject.transform.position, "Visible target must be reacquired.");

        Invoke(controller, "Enter", WedgeBowEnemyController.CombatState.Draw);
        Require(!controller.CanReleaseShot, "Draw cannot fire before commitment.");
        Set(controller, "_aimLocked", true);
        Set(controller, "_lockedSince", Time.time);
        Require(!controller.CanReleaseShot, "Commitment must provide a dodge window.");
        Set(controller, "_lockedSince", Time.time - 10f);
        Require(controller.CanReleaseShot, "Committed draw must eventually release.");
        Invoke(controller, "OnShotFired");
        Require(controller.State == WedgeBowEnemyController.CombatState.Recover && !controller.CanReleaseShot && !aim.WantsToAttack,
            "A shot must enter recovery and clear attack intent.");
        Set(aim, "_lastSeenTime", Time.time - 100f);
        Set(controller, "_recoverUntil", Time.time - 1f);
        Set(controller, "_nextDecision", Time.time - 1f);
        Set(aim, "_hasLineOfSight", false);
        Invoke(controller, "Update");
        Require(controller.State == WedgeBowEnemyController.CombatState.Acquire, "Expired memory at home must return to acquisition.");
        GameObject allyObject = Object.Instantiate(prefab, new Vector3(-4f, 2f, 0f), Quaternion.identity);
        SceneManager.MoveGameObjectToScene(allyObject, scene);
        WedgeBowEnemyController ally = allyObject.GetComponent<WedgeBowEnemyController>();
        EnemyAimProvider allyAim = allyObject.GetComponent<EnemyAimProvider>();
        Physics2D.SyncTransforms();
        Invoke(allyObject.GetComponent<PhysicsMovementMotor2D>(), "Awake");
        Invoke(allyAim, "Awake");
        Invoke(ally, "Awake");
        Invoke(allyObject.GetComponent<WeaponWielder>(), "Awake");
        Invoke(ally, "OnEnable");
        cleanups.Add(() => Invoke(ally, "OnDisable"));
        Set(aim, "_target", target);
        Set(allyAim, "_target", target);
        Invoke(ally, "Enter", WedgeBowEnemyController.CombatState.Reposition);
        Require(!EnemyPositionCoordinator.CanFlank(controller, 1), "A moving ally must occupy the single flank slot.");
        float crowded = EnemyPositionCoordinator.PositionPenalty(controller, ally.ReservedPosition, target.transform.position, 1.5f, 55f);
        float separated = EnemyPositionCoordinator.PositionPenalty(controller, new Vector2(8f, -4f), target.transform.position, 1.5f, 55f);
        Require(crowded > separated, "Position scoring must prefer separation and a distinct firing angle.");
        Invoke(ally, "OnDisable");
        Require(EnemyPositionCoordinator.CanFlank(controller, 1), "Disabling the flanker must free its slot.");
        Invoke(controller, "OnDisable");
        Require(!aim.WantsToAttack, "Disabled controller must not fall back to turret fire.");
        Require(EnemyPositionCoordinator.CanFlank(controller, 1), "Unregistered enemy must not hold a flank slot.");
    }

    private static GameObject Create(Scene scene, string name, Vector2 position)
    {
        var result = new GameObject(name);
        SceneManager.MoveGameObjectToScene(result, scene);
        result.transform.position = position;
        return result;
    }

    private static void Observe(EnemyAimProvider aim)
    {
        Set(aim, "_nextObservation", float.NegativeInfinity);
        Invoke(aim, "Update");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private static void Set(object owner, string field, object value)
        => owner.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(owner, value);

    private static void Invoke(object owner, string method, params object[] arguments)
        => owner.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(owner, arguments);
}
