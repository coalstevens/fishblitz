using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>Mulcher prefab, cosmetic motion, sorting and ammo checks; no source scenes are saved.</summary>
public static class MulcherChecks
{
    [MenuItem("Tools/Combat/Run Mulcher Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run these checks outside Play Mode.");
        Scene scene = EditorSceneManager.NewPreviewScene();
        var cleanups = new List<Action>();
        UnityEngine.Random.State random = UnityEngine.Random.state;
        try
        {
            Check(scene, cleanups);
            Debug.Log("Mulcher checks passed: weapon/projectile wiring, ammo consumption, orbit and reload synchronization.");
        }
        finally
        {
            for (int i = cleanups.Count - 1; i >= 0; i--) cleanups[i]();
            EditorSceneManager.ClosePreviewScene(scene);
            UnityEngine.Random.state = random;
        }
    }

    public static void Check(Scene scene, List<Action> cleanups)
    {
        const string directory = "Assets/Combat/Enemies/Archers/";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(directory + "Mulcher.prefab");
        var actor = Object.Instantiate(prefab);
        SceneManager.MoveGameObjectToScene(actor, scene);
        var colliders = actor.GetComponents<Collider2D>();
        Require(colliders.Length == 1 && colliders[0] is CapsuleCollider2D
            && colliders[0].enabled && !colliders[0].isTrigger
            && colliders[0].attachedRigidbody == actor.GetComponent<Rigidbody2D>(),
            "Mulcher needs exactly one enabled solid capsule on its root; no leftover box collider.");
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
            Transform hidden = center.GetChild(2);
            Vector3 hiddenPosition = hidden.position;
            Vector3 hiddenScale = hidden.localScale;
            Quaternion hiddenRotation = hidden.rotation;
            // A second refresh must neither reactivate nor animate consumed slots.
            Invoke(orbit, "LateUpdate");
            Require(!hidden.gameObject.activeSelf && hidden.position == hiddenPosition
                && hidden.localScale == hiddenScale && hidden.rotation == hiddenRotation,
                "Hidden cones must skip transform updates until reload makes them visible again.");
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

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }

    private static void Invoke(object owner, string method, params object[] arguments)
        => owner.GetType().GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(owner, arguments);
}
