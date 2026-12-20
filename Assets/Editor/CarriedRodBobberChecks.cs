using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class CarriedRodBobberChecks
{
    [MenuItem("Tools/Player/Run Carried Rod Bobber Checks")]
    public static void Run()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Run outside Play Mode.");
        VerifyRope();
        var root = PrefabUtility.LoadPrefabContents("Assets/Core/Player/Player.prefab");
        try { VerifyWiring(root); }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/WheelBarrow_Test.unity");
        try
        {
            var players = scene.GetRootGameObjects().Where(r => r.GetComponentInChildren<PlayerAnimatorController>(true) != null).ToArray();
            Check(players.Length == 1, "Expected one standalone player.");
            VerifyWiring(players[0]);
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
        var clips = AssetDatabase.LoadAllAssetsAtPath("Assets/Art/Characters/Main Character/Rod_Main.aseprite")
            .OfType<AnimationClip>().ToArray();
        foreach (string name in new[] { "S_Idle_Rod", "S_Running_Rod" })
        {
            var clip = clips.FirstOrDefault(c => c.name == name);
            Check(clip != null, "Missing " + name);
            var events = AnimationUtility.GetAnimationEvents(clip).Select(e => e.functionName).ToArray();
            Check(events.Contains("OnGrounded"), name + " requires grounded reset.");
            if (name == "S_Running_Rod")
                Check(events.Contains("OnAirborne1px") && events.Contains("OnAirborne2px"), "Run requires both airborne offsets.");
        }
        Debug.Log("Carried rod bobber checks passed: flexible constant-length rope, slack, settling, reset, pixel polyline, rotating top-pixel attachment, low motion influence, impulse-free turns, live tuning, animation events and both player bindings.");
    }

    public static void VerifyRope()
    {
        const float length = 0.75f;
        var rope = new CarriedRodRope(10, length, 12f, 1.5f, 64);
        rope.Reset(Vector2.zero);
        for (int i = 0; i < 600; i++) rope.Step(Vector2.zero, 1f / 120f);
        Near(rope.Points[^1].x, 0f, 0.001f, "Resting rope drifts sideways.");
        Near(rope.Points[^1].y, -length, 0.025f, "Resting rope stretches.");
        Vector2 anchor = new(0f, -0.4f);
        rope.Step(anchor, 1f / 120f);
        Check(Vector2.Distance(anchor, rope.Points[^1]) < length - 0.1f, "Slack incorrectly forces endpoint distance to full length.");
        for (int frame = 0; frame < 1200; frame++)
        {
            float dt = frame % 2 == 0 ? 1f / 120f : 1f / 144f;
            anchor = new Vector2(Mathf.Sin(frame * 0.035f) * 0.5f, Mathf.Sin(frame * 0.07f) * 0.06f);
            rope.Step(anchor, dt);
            Check(rope.Points[0] == anchor, "First particle detached from anchor.");
            float arcLength = 0f;
            foreach (var point in rope.Points)
                Check(!float.IsNaN(point.x) && !float.IsInfinity(point.y), "Simulation became non-finite.");
            for (int i = 1; i < rope.Points.Length; i++)
                arcLength += Vector2.Distance(rope.Points[i - 1], rope.Points[i]);
            Near(arcLength, length, 0.025f, "String length changed excessively.");
        }
        anchor = new Vector2(20f, -10f);
        rope.Reset(anchor);
        for (int i = 0; i < rope.Points.Length; i++)
            Check(rope.Points[i] == anchor + Vector2.down * (length / 10f * i), "Teleport reset retained motion/old position.");
        var pixels = new List<Vector2Int>();
        var visited = new HashSet<Vector2Int>();
        var points = new[] { Vector3.zero, new Vector3(0.3f, -0.1f), new Vector3(-0.1f, -0.4f), Vector3.zero };
        FishingLineView.Rasterize(points, pixels, visited);
        Check(pixels.Count > 5 && pixels.Count == visited.Count, "Polyline must contain unique connected pixels.");
        foreach (Vector3 point in points)
            Check(visited.Contains(new Vector2Int(Mathf.FloorToInt(point.x * 32), Mathf.FloorToInt(point.y * 32))), "Polyline misses a rope particle.");
    }

    private static void VerifyWiring(GameObject player)
    {
        var views = player.GetComponentsInChildren<CarriedRodBobber>(true);
        Check(views.Length == 1, "Player needs one carried bobber.");
        var view = views[0];
        var settings = new SerializedObject(view);
        var presentation = Ref<PlayerAnimatorController>(settings, "_presentation");
        var sprite = Ref<SpriteRenderer>(settings, "_rodSprite");
        var events = Ref<RodTipAnimationEvents>(settings, "_animationEvents");
        var bobber = Ref<SpriteRenderer>(settings, "_bobber");
        var line = Ref<FishingLineView>(settings, "_line");
        Check(!view.transform.IsChildOf(presentation.transform), "Rope inherits art mirroring.");
        Check(view.transform.localScale == Vector3.one, "Rope root must have unit scale.");
        Check(events.gameObject == sprite.gameObject && events.GetComponent<Animator>() != null, "Events must be on the rod Animator.");
        var roots = new SerializedObject(presentation);
        Check(roots.FindProperty("_DefaultSprite").objectReferenceValue == sprite.gameObject, "Wrong rod sprite root.");
        Check(bobber.sprite != null && line.Renderer.sharedMaterial != null, "Missing art/material.");
        Check(bobber.sprite.name == "Bobber" && view.GetComponentsInChildren<SpriteRenderer>(true).Length == 1,
            "Carried bobber must use body-only art, without water layer.");
        Near(settings.FindProperty("_bobberMass").floatValue, 15f, 0.001f, "Expected heavier 15x particle mass.");
        Check(!bobber.enabled && !line.Renderer.enabled, "Cosmetic renderers should start hidden.");
        VerifyRotation(view, bobber);
        VerifyMotionAndLiveSettings(view);
        Check(view.GetComponentInChildren<Collider2D>(true) == null && view.GetComponentInChildren<Rigidbody2D>(true) == null,
            "Cosmetic string must not participate in world physics.");
    }

    private static void VerifyMotionAndLiveSettings(CarriedRodBobber view)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var type = typeof(CarriedRodBobber);
        void Set(string name, object value) => type.GetField(name, flags).SetValue(view, value);
        T Get<T>(string name) => (T)type.GetField(name, flags).GetValue(view);
        void Refresh() => type.GetMethod("RefreshSimulationSettings", flags).Invoke(view, null);
        void Follow(Vector3 travel, Vector3 grounded, Vector3 animation) =>
            type.GetMethod("TransportMotion", flags).Invoke(view, new object[] { travel, grounded, animation });
        Refresh();
        var rope = Get<CarriedRodRope>("_rope");
        var reference = new CarriedRodRope(Get<int>("_segments"), Get<float>("_length"),
            Get<float>("_gravity"), Get<float>("_damping"), Get<int>("_constraintIterations"), Get<float>("_bobberMass"));
        rope.Reset(Vector2.zero);
        reference.Reset(Vector2.zero);
        // Seed an existing swing: following must preserve velocity, not simply reset to hanging.
        Vector2 anchor = new(0.03f, 0f);
        rope.Step(anchor, 1f / 120f);
        reference.Step(anchor, 1f / 120f);
        Set("_lastAnchor", (Vector3)anchor);
        Set("_lastPlayerPosition", Vector3.zero);
        Set("_lastGroundedOffset", Vector3.zero);
        Set("_lastAnimationOffset", Vector3.zero);
        Set("_horizontalMovementInfluence", 0.1f);
        Set("_verticalMovementInfluence", 0.1f);
        Set("_animationInfluence", 0.1f);
        Vector3 travel = new(0.1f, 0.2f);
        Vector3 flip = new(-0.8f, 0f);
        Vector3 bob = new(0f, 2f / 32f);
        Follow(travel, flip, bob);
        Vector2 expected = travel * 0.9f + flip + bob * 0.9f;
        Check(Vector2.Distance(Get<Vector3>("_lastAnchor"), anchor + expected) < 0.00001f,
            "Travel/bobbing influence or full facing compensation is wrong.");
        rope.Step(anchor + expected, 1f / 120f);
        reference.Step(anchor, 1f / 120f);
        for (int i = 0; i < rope.Points.Length; i++)
            Check(Vector2.Distance(rope.Points[i] - expected, reference.Points[i]) < 0.0001f,
                "Following/turning injected velocity or discarded the existing swing.");

        // Axis sliders must operate independently, including when changed live.
        Set("_animationInfluence", 0f);
        foreach (bool horizontalOnly in new[] { true, false })
        {
            Set("_horizontalMovementInfluence", horizontalOnly ? 1f : 0f);
            Set("_verticalMovementInfluence", horizontalOnly ? 0f : 1f);
            Vector2 previous = rope.Points[^1];
            Follow(new Vector3(0.2f, 0.3f), Vector3.zero, Vector3.zero);
            Vector2 expectedTransport = horizontalOnly ? new Vector2(0f, 0.3f) : new Vector2(0.2f, 0f);
            Check(Vector2.Distance(rope.Points[^1] - previous, expectedTransport) < 0.0001f,
                "Horizontal/vertical movement influence must be independent.");
        }

        // All excitation can be switched off live while the string still follows its visible anchor.
        Set("_horizontalMovementInfluence", 0f);
        Set("_verticalMovementInfluence", 0f);
        Set("_animationInfluence", 0f);
        var before = rope.Points[^1];
        Follow(travel, flip, bob);
        Vector2 fullFollow = travel + flip + bob;
        Check(Vector2.Distance(rope.Points[^1], before + fullFollow) < 0.0001f, "Zero influence must transport all anchor movement.");
        Set("_gravity", 0f);
        Set("_damping", 3f);
        Set("_bobberMass", 30f);
        Set("_constraintIterations", 32);
        Refresh();
        Check(ReferenceEquals(rope, Get<CarriedRodRope>("_rope")), "Live dynamics should preserve the solver and motion.");
        float Dynamic(string name) => (float)typeof(CarriedRodRope).GetField(name, flags).GetValue(rope);
        Near(Dynamic("_gravity"), 0f, 0.0001f, "Gravity did not update live.");
        Near(Dynamic("_damping"), 3f, 0.0001f, "Damping did not update live.");
        Near(Dynamic("_bobberInverseMass"), 1f / 30f, 0.0001f, "Mass did not update live.");
        Check((int)typeof(CarriedRodRope).GetField("_iterations", flags).GetValue(rope) == 32, "Iterations did not update live.");
        Set("_visible", true);
        Set("_length", 1f);
        Set("_segments", 12);
        Refresh();
        Check(!ReferenceEquals(rope, Get<CarriedRodRope>("_rope")) && Get<CarriedRodRope>("_rope").Points.Length == 13,
            "Length/topology changes must rebuild the rope.");
        Check(!Get<bool>("_visible"), "Topology changes must request a clean hanging reset.");
    }

    private static void VerifyRotation(CarriedRodBobber view, SpriteRenderer bobber)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var pointsField = typeof(CarriedRodBobber).GetField("_linePoints", flags);
        var render = typeof(CarriedRodBobber).GetMethod("RenderBobber", flags);
        Vector3 end = new(3f, 4f, 0f);
        var sprite = bobber.sprite;
        Vector3 attachment = new(sprite.bounds.center.x,
            sprite.bounds.max.y - sprite.bounds.size.y / sprite.rect.height * 0.5f, 0f);
        foreach (Vector3 towardString in new[] { Vector3.up, new Vector3(-1f, 1f), new Vector3(1f, 1f), Vector3.down })
        {
            pointsField.SetValue(view, new[] { end + towardString, end });
            render.Invoke(view, null);
            Check(Vector3.Dot(bobber.transform.up, towardString.normalized) > 0.9999f,
                "Bobber must rotate with the final string segment.");
            Check(Vector3.Distance(bobber.transform.TransformPoint(attachment), end) < 0.0001f,
                "Rotation detached the top-pixel string attachment.");
        }
        pointsField.SetValue(view, null);
        bobber.enabled = false;
    }

    private static T Ref<T>(SerializedObject owner, string name) where T : UnityEngine.Object
    {
        var value = owner.FindProperty(name).objectReferenceValue as T;
        Check(value != null, "Missing " + name);
        return value;
    }

    private static void Near(float actual, float expected, float tolerance, string message) =>
        Check(Mathf.Abs(actual - expected) <= tolerance, message + $" ({actual} vs {expected})");
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
