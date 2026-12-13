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
            CheckGeometry(scene);
            CheckGeometry(scene, useCapsule: true);
            CheckPerceptionAndControl(scene, cleanups);
            CheckArchetypes(scene, cleanups);
            CheckBasicPursuit(scene, cleanups);
            CheckMulcher(scene, cleanups);
            Debug.Log("Wedge bow AI checks passed: obstacle geometry, body-clear routes, leash, perception/memory, release gate, recovery, coordination cleanup, Mulcher ammo/orbit/reload and projectile wiring.");
        }
        finally
        {
            for (int i = cleanups.Count - 1; i >= 0; i--)
                cleanups[i]();
            EditorSceneManager.CloseScene(scene, true);
            UnityEngine.Random.state = random;
        }
    }

    private static void CheckGeometry(Scene scene, bool useCapsule = false)
    {
        GameObject coverObject = Create(scene, "Cover", Vector2.zero);
        coverObject.layer = LayerMask.NameToLayer("LowObstacle");
        BoxCollider2D collider = coverObject.AddComponent<BoxCollider2D>();
        collider.size = new Vector2(1f, 2f);
        Physics2D.SyncTransforms();

        GameObject actor = Create(scene, "Navigation body", new Vector2(-4f, 0f));
        actor.AddComponent<Rigidbody2D>().gravityScale = 0f;
        Collider2D body;
        if (useCapsule)
        {
            var capsule = actor.AddComponent<CapsuleCollider2D>();
            capsule.size = new Vector2(0.75f, 1f);
            capsule.offset = new Vector2(0.1f, 0.2f);
            body = capsule;
        }
        else
        {
            var box = actor.AddComponent<BoxCollider2D>();
            box.size = Vector2.one;
            body = box;
        }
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
        actor.SetActive(false);
    }

    private static void CheckBasicPursuit(Scene scene, List<Action> cleanups)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Combat/Enemies/Archers/Mulcher.prefab");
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

    [MenuItem("Tools/Combat/Run Mulcher Checks")]
    public static void RunMulcherChecks()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run these checks outside Play Mode.");
        Scene scene = EditorSceneManager.NewPreviewScene();
        var cleanups = new List<Action>();
        UnityEngine.Random.State random = UnityEngine.Random.state;
        try
        {
            CheckMulcher(scene, cleanups);
            Debug.Log("Mulcher checks passed: weapon/projectile wiring, ammo consumption, orbit and reload synchronization.");
        }
        finally
        {
            for (int i = cleanups.Count - 1; i >= 0; i--) cleanups[i]();
            EditorSceneManager.ClosePreviewScene(scene);
            UnityEngine.Random.state = random;
        }
    }

    private static void CheckMulcher(Scene scene, List<Action> cleanups)
    {
        const string directory = "Assets/Combat/Enemies/Archers/";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(directory + "Mulcher.prefab");
        var actor = Object.Instantiate(prefab);
        SceneManager.MoveGameObjectToScene(actor, scene);
        var wielder = actor.GetComponent<WeaponWielder>();
        var orbit = actor.GetComponent<MulcherConeOrbit>();
        Require(orbit != null, "Mulcher needs its cone ammo display.");
        var view = actor.GetComponent<WedgeBowView>();
        Require(view != null && new SerializedObject(view).FindProperty("_gizmoOnly").boolValue,
            "Mulcher aim cone must be gizmo-only.");
        Invoke(view, "Awake");
        view.SetAim((Vector2)actor.transform.position + Vector2.right);
        view.ShowWedge();
        view.UpdateWedge(30f);
        Require(actor.transform.Find("WedgeUI") == null
            && actor.GetComponentsInChildren<LineRenderer>(true).Length == 0
            && actor.GetComponentsInChildren<MeshRenderer>(true).Length == 0,
            "Mulcher aim must not create in-game cone renderers.");
        view.HideWedge();
        Invoke(wielder, "Awake");
        Invoke(orbit, "Awake");
        Invoke(orbit, "OnEnable");
        cleanups.Add(() => Invoke(orbit, "OnDisable"));
        CheckMulcherVisualMotion(actor);
        var weapon = wielder.Weapon;
        var data = wielder.WeaponData;
        var flank = AssetDatabase.LoadAssetAtPath<WedgeBow>(directory + "EnemyWedgeBow.asset");
        Require(weapon != flank && weapon.ClipSize == 3 && flank.ClipSize == 1,
            "Only Mulcher gets a three-shot clip.");
        Require(weapon.Damage == flank.Damage && weapon.ReloadTime == flank.ReloadTime
            && weapon.ProjectileSpeedMultiplier == flank.ProjectileSpeedMultiplier
            && weapon.KnockbackMode == flank.KnockbackMode && weapon.KnockbackForce == flank.KnockbackForce,
            "Mulcher must retain enemy arrow damage, speed, knockback and reload time.");
        var arrow = flank.ProjectilePrefab;
        var cone = weapon.ProjectilePrefab;
        Require(cone != arrow && cone.GetComponent<Projectile>() != null
            && cone.GetComponentInChildren<ContactHitbox>() != null,
            "Mulcher must use a separate, fully wired cone projectile.");
        var arrowSettings = new SerializedObject(arrow.GetComponent<Projectile>());
        var coneSettings = new SerializedObject(cone.GetComponent<Projectile>());
        foreach (string field in new[] { "_speed", "_lifespan" })
            Require(arrowSettings.FindProperty(field).floatValue == coneSettings.FindProperty(field).floatValue,
                "Cone flight must match Arrow: " + field);
        Require(arrowSettings.FindProperty("_obstacleLayers").intValue
            == coneSettings.FindProperty("_obstacleLayers").intValue, "Cone obstacle behavior must match Arrow.");
        Require(cone.GetComponent<SpriteRenderer>().sprite != null
            && cone.GetComponent<SpriteRenderer>().sprite.name == "Projectiles_3", "Cone projectile needs the new cone art.");

        Transform center = actor.transform.Find("Cones");
        Require(center.childCount == 3 && center.GetComponentsInChildren<Collider2D>(true).Length == 0,
            "Orbiting cones must be three cosmetic children, not physical obstacles.");
        Require(center.GetComponentsInChildren<UnityEngine.Rendering.SortingGroup>(true).Length == 0,
            "Orbiting cones must sort their layers separately, without SortingGroups.");
        float orbitRadius = new SerializedObject(orbit).FindProperty("_radius").floatValue;
        var fullScales = new Vector3[3];
        for (int i = 0; i < 3; i++)
        {
            Transform child = center.GetChild(i);
            var shadowRenderer = child.Find("Shadow").GetComponent<SpriteRenderer>();
            var coneRenderer = child.Find("SpinPivot/Cone").GetComponent<SpriteRenderer>();
            var sorter = coneRenderer.GetComponent<MulcherConeSpriteSorter>();
            Require(shadowRenderer.sortingLayerName == "Background" && coneRenderer.sortingLayerName == "Main",
                "Cone shadows belong on Background; cone sprites belong on Main.");
            Require(child.GetComponentsInChildren<YDepthSorter>(true).Length == 0 && sorter != null,
                "Cosmetic cones must use body-relative orbit sorting, not Y-depth sorting.");
            CheckMulcherConeSorting(actor, child, center, coneRenderer, sorter);
            fullScales[i] = center.GetChild(i).localScale;
            Require(center.GetChild(i).gameObject.activeSelf, "A full clip displays all cones.");
            Require(Mathf.Abs(Vector3.Distance(center.position, center.GetChild(i).position) - orbitRadius) < 0.001f,
                "Each cone starts on the orbit.");
        }
        wielder.CancelCharge();
        Invoke(orbit, "LateUpdate");
        Require(data.CurrentClipCount == 3, "Canceled draws must not consume a cone.");
        for (int shot = 1; shot <= 3; shot++)
        {
            data.RecordShot();
            // Dispatch the same post-RecordShot notification as WeaponWielder.Fire, without spawning a projectile.
            var fired = (Action)typeof(WeaponWielder).GetField("ShotFired", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(wielder);
            fired?.Invoke();
            int active = 0;
            for (int i = 0; i < 3; i++)
                if (center.GetChild(i).gameObject.activeSelf) active++;
            Require(active == 3 - shot, "Each real shot must immediately consume one cone.");
        }
        Require(data.IsReloading.Value && !wielder.IsReadyForShot, "Empty clip must block a fourth shot.");
        data.ReloadElapsed = weapon.ReloadTime * 0.5f;
        Invoke(orbit, "LateUpdate");
        for (int i = 0; i < 3; i++)
        {
            Transform child = center.GetChild(i);
            Require(child.gameObject.activeSelf && Mathf.Abs(Vector3.Distance(center.position, child.position) - orbitRadius * 0.5f) < 0.001f
                && Vector3.Distance(child.localScale, fullScales[i] * 0.5f) < 0.001f,
                "Mid-reload cones must regrow halfway from the center to the orbit.");
        }
        Invoke(orbit, "OnDisable");
        Invoke(orbit, "OnEnable");
        Require(data.IsReloading.Value && data.CurrentClipCount == 0, "Re-enabling visuals must not refill ammo.");
        var reloader = actor.GetComponent<Reloader>();
        reloader.SetActiveWeapon(weapon, data);
        Invoke(reloader, "CompleteReload");
        Invoke(orbit, "LateUpdate");
        for (int i = 0; i < 3; i++)
            Require(center.GetChild(i).gameObject.activeSelf
                && Vector3.Distance(center.GetChild(i).localScale, fullScales[i]) < 0.001f,
                "Completed reload restores all full-size cones.");
        actor.SetActive(false);
    }

    private static void CheckMulcherConeSorting(GameObject actor, Transform root, Transform center,
        SpriteRenderer renderer, MulcherConeSpriteSorter sorter)
    {
        var body = actor.transform.Find("BodyVisual").GetComponent<SpriteRenderer>();
        Vector3 restPosition = root.position;
        Vector3 spritePosition = renderer.transform.localPosition;
        int bodyOrder = body.sortingOrder;
        Invoke(sorter, "Awake");
        foreach (int order in new[] { -200, 300 })
        {
            body.sortingOrder = order;
            foreach (float height in new[] { 0.5f, -0.5f, 0f })
            {
                root.position = center.position + Vector3.up * height;
                // Exaggerated visual bob must not affect which half of the orbit owns sorting.
                renderer.transform.localPosition = spritePosition + Vector3.up * (height > 0f ? -5f : 5f);
                Invoke(sorter, "LateUpdate");
                Require(renderer.sortingLayerID == body.sortingLayerID
                    && renderer.sortingOrder == order + (height > 0f ? -1 : 1),
                    "Cones must follow body order -1 above the orbit center, +1 below/on it, ignoring visual bob.");
            }
        }
        root.position = restPosition;
        renderer.transform.localPosition = spritePosition;
        body.sortingOrder = bodyOrder;
        Invoke(sorter, "OnEnable");
        Require(renderer.sortingOrder == bodyOrder + (root.position.y > center.position.y ? -1 : 1),
            "Re-enabled cones must immediately restore body-relative sorting.");
    }

    private static void CheckMulcherVisualMotion(GameObject actor)
    {
        Transform body = actor.transform.Find("BodyVisual");
        Transform center = actor.transform.Find("Cones");
        Require(body != null && body.GetComponent<SpriteRenderer>() != null
            && body.GetComponent<YDepthSorter>() != null && actor.GetComponent<SpriteRenderer>() == null,
            "Mulcher body renderer and sorter must live on the independent visual child.");
        Require(body.GetComponentsInChildren<Collider2D>(true).Length == 0
            && actor.GetComponent<Collider2D>() != null, "Visual bob must not move physical colliders.");
        Vector3 rootPosition = actor.transform.position;
        Vector3 centerPosition = center.position;
        Vector3 firePosition = actor.transform.Find("FirePoint").position;
        var visuals = new List<Transform> { body };
        for (int i = 0; i < center.childCount; i++)
        {
            Transform child = center.GetChild(i);
            Transform visual = child.Find("SpinPivot");
            Require(visual != null && visual.Find("Cone").GetComponent<VisualBobAndSpin>() == null,
                "Spin motion belongs on the centered pivot, not the sprite's bottom pivot.");
            var motion = visual.GetComponent<VisualBobAndSpin>();
            Require(motion != null && child.Find("Shadow").GetComponent<VisualBobAndSpin>() == null,
                "Animate cone sprites only, never their shadows or orbit roots.");
            Require(Mathf.Abs(new SerializedObject(motion).FindProperty("_phaseDegrees").floatValue - i * 120f) < 0.001f,
                "Cone visual phases must be evenly offset.");
            visuals.Add(visual);
        }
        foreach (Transform visual in visuals)
        {
            var motion = visual.GetComponent<VisualBobAndSpin>();
            Require(motion != null, "Every Mulcher visual needs bob motion.");
            Vector3 restPosition = visual.localPosition;
            Quaternion restRotation = visual.localRotation;
            Vector3 parentPosition = visual.parent.position;
            Invoke(motion, "Awake");
            Invoke(motion, "ApplyMotion", 0.25f);
            if (visual != body) CheckSpinCenter(visual);
            Vector3 first = visual.localPosition;
            Quaternion firstRotation = visual.localRotation;
            Invoke(motion, "ApplyMotion", 0.65f);
            Require(Vector3.Distance(first, visual.localPosition) > 0.001f, "Visuals must bob over time.");
            bool spins = visual != body;
            Require(spins ? Quaternion.Angle(firstRotation, visual.localRotation) > 1f
                : Quaternion.Angle(restRotation, visual.localRotation) < 0.001f,
                "Cones spin individually; the body stays upright.");
            if (spins)
            {
                CheckSpinCenter(visual);
                Quaternion before = visual.localRotation;
                Invoke(motion, "ApplyMotion", 1.65f);
                Require(Quaternion.Angle(before * Quaternion.Euler(0f, 0f, -90f), visual.localRotation) < 0.01f,
                    "Individual cone spin must advance exactly -90 degrees per scaled second.");
                CheckSpinCenter(visual);
                Invoke(motion, "ApplyMotion", 0.65f);
            }
            Vector3 sampledPosition = visual.localPosition;
            Quaternion sampledRotation = visual.localRotation;
            Invoke(motion, "OnDisable");
            Require(Vector3.Distance(restPosition, visual.localPosition) < 0.0001f
                && Quaternion.Angle(restRotation, visual.localRotation) < 0.001f,
                "Disable restores authored visual position and rotation.");
            Invoke(motion, "OnEnable");
            Invoke(motion, "ApplyMotion", 0.65f);
            Require(Vector3.Distance(sampledPosition, visual.localPosition) < 0.0001f
                && Quaternion.Angle(sampledRotation, visual.localRotation) < 0.01f,
                "Re-enable must retain shared-time phase, without pose drift.");
            Invoke(motion, "OnDisable");
            Require(visual.parent.position == parentPosition, "Visual animation must not move its parent.");
        }
        Require(actor.transform.position == rootPosition && center.position == centerPosition
            && actor.transform.Find("FirePoint").position == firePosition,
            "Body bob must leave actor, orbit center and fire point untouched.");
    }

    private static void CheckSpinCenter(Transform pivot)
    {
        var renderer = pivot.Find("Cone").GetComponent<SpriteRenderer>();
        Vector3 spriteCenter = renderer.transform.TransformPoint(renderer.sprite.bounds.center);
        Require(Vector3.Distance(spriteCenter, pivot.position) < 0.0001f,
            "Cone sprite center must stay on its spin pivot at every sampled rotation, not swing around its base.");
    }

    private static void CheckArchetypes(Scene scene, List<Action> cleanups)
    {
        // Same visible target and ready decision: only the flank archetype should move.
        foreach (string name in new[] { "Mulcher", "FlankBowEnemy" })
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Combat/Enemies/Archers/{name}.prefab");
            Require(prefab != null, $"{name} prefab must exist.");
            var actor = Object.Instantiate(prefab, new Vector3(48f, 0f, 0f), Quaternion.identity);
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
            Set(aim, "_hasLineOfSight", true);
            Set(aim, "_observedPosition", new Vector2(40.7f, 0f));
            Set(aim, "_lastSeenTime", Time.time);
            Set(controller, "_recoverUntil", Time.time - 1f);
            Set(controller, "_nextDecision", Time.time - 1f);
            Physics2D.SyncTransforms();
            Invoke(controller, "Update");
            bool flank = name == "FlankBowEnemy";
            Require(controller.CanFlank == flank && controller.IsFlanking == flank,
                $"{name} must {(flank ? "cross to the target's far side" : "hold firing pressure")} without cover protection.");
            actor.SetActive(false);
            Invoke(controller, "OnDisable");
            coverObject.SetActive(false);
        }
    }

    private static void CheckPerceptionAndControl(Scene scene, List<Action> cleanups)
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Combat/Enemies/Archers/FlankBowEnemy.prefab");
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
