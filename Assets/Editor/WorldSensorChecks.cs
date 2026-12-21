using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>Disposable physics/visual fixtures and read-only authored scene checks.</summary>
public static class WorldSensorChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [MenuItem("Tools/World/Run Character And Sensor Checks")]
    public static void Run()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Run outside Play Mode.");
        Scene scene = EditorSceneManager.NewPreviewScene();
        Inventory inventory = null;
        try
        {
            CheckMatrix();
            var actor = Create(scene, "Player body");
            actor.tag = "Player";
            actor.layer = 19;
            var body = actor.AddComponent<Rigidbody2D>();
            body.gravityScale = 0f;
            var first = Body(scene, actor.transform, "Standing");
            var second = Body(scene, actor.transform, "Carrying");
            var hurtbox = Body(scene, actor.transform, "Hurtbox");
            hurtbox.gameObject.layer = 12;
            hurtbox.isTrigger = true;
            Require(WorldSensorActors.IsPlayerBody(first) && !WorldSensorActors.IsPlayerBody(hurtbox), "Body/hurtbox identity mixed.");
            var npc = Create(scene, "NPC");
            npc.layer = 19;
            npc.AddComponent<Rigidbody2D>().gravityScale = 0f;
            var npcBody = npc.AddComponent<CircleCollider2D>();
            Require(!WorldSensorActors.IsPlayerBody(npcBody), "An NPC activated a player-only sensor.");
            CheckExplicitInteraction(scene, first);
            CheckFade(scene, first, second, npcBody);
            CheckVisualKinds(scene);
            inventory = ScriptableObject.CreateInstance<Inventory>();
            Set(inventory, "_temporaryLoadout", true); // All successful additions stay in memory.
            CheckMagnet(scene, body, first, second, inventory);
            CheckAuthoredAssets();
            Debug.Log("Character/sensor checks passed: fixed slots, sensor-only matrix/UI isolation, player-vs-NPC/hurtbox filtering, compound/posture fades and cleanup, query-only magnet attraction/dedup/full inventory/collection, authored trigger/visual ownership and nonphysical TWN gates.");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            if (inventory != null) Object.DestroyImmediate(inventory);
        }
    }

    private static void CheckMatrix()
    {
        Require(LayerMask.LayerToName(8) == "WorldSensors" && LayerMask.LayerToName(19) == "Characters", "Layer slots moved.");
        for (int i = 0; i < 32; i++)
        {
            Require(Physics2D.GetIgnoreLayerCollision(8, i) == (i != 19), "WorldSensors must contact only Characters.");
            Require(Physics2D.GetIgnoreLayerCollision(5, i), "Screen/world-space UI must not generate 2D contacts.");
            if (string.IsNullOrEmpty(LayerMask.LayerToName(i)))
                for (int j = 0; j < 32; j++) Require(Physics2D.GetIgnoreLayerCollision(i, j), "Unused slot still has contacts.");
        }
        Require(Physics2D.GetIgnoreLayerCollision(8, 0), "Pickup queries must not require sensor/Default contacts.");
    }

    private static void CheckExplicitInteraction(Scene scene, Collider2D player)
    {
        var door = Create(scene, "Manual door");
        door.layer = 8;
        var shape = door.AddComponent<BoxCollider2D>();
        shape.isTrigger = true;
        var transition = door.AddComponent<SceneTransition>();
        Set(transition, "_activation", SceneTransition.Activation.Interact);
        // No connection is assigned: entering must not attempt travel at all.
        Call(transition, "OnTriggerEnter2D", player);
        Physics2D.SyncTransforms();
        var hits = new List<Collider2D>();
        scene.GetPhysicsScene2D().OverlapCircle(Vector2.zero, 1f,
            new ContactFilter2D { useLayerMask = true, layerMask = 1 << 8, useTriggers = true }, hits);
        Require(hits.Any(c => c.GetComponent<InteractInput.IInteractable>() == transition),
            "Non-solid manual doorway is no longer query-selectable through IInteractable.");
        Object.DestroyImmediate(door);
    }

    private static void CheckFade(Scene scene, CircleCollider2D first, CircleCollider2D second, Collider2D npc)
    {
        var visual = Create(scene, "Visual").AddComponent<SpriteRenderer>();
        visual.color = new Color(0.2f, 0.4f, 0.7f, 0.8f);
        var sensorGo = Create(scene, "Player occlusion");
        sensorGo.layer = 8;
        var shape = sensorGo.AddComponent<BoxCollider2D>();
        shape.size = Vector2.one * 4f;
        shape.isTrigger = true;
        var fade = sensorGo.AddComponent<ReduceOpacityWhenPlayerBehind>();
        Set(fade, "_visualTarget", visual.transform);
        Set(fade, "_fadeDuration", 0f);
        Call(fade, "Start");
        Call(fade, "LateUpdate");
        Near(visual.color.a, 0.5f, "Player inside did not fade.");
        first.enabled = false;
        Call(fade, "OnTriggerExit2D", first);
        Call(fade, "LateUpdate");
        Near(visual.color.a, 0.5f, "One compound collider exiting restored opacity prematurely.");
        second.enabled = false;
        first.enabled = true;
        Call(fade, "LateUpdate");
        Near(visual.color.a, 0.5f, "Posture swap flickered opacity.");
        first.enabled = false;
        Call(fade, "LateUpdate");
        Near(visual.color.a, 0.8f, "NPC/hurtbox kept the visual faded after player body exited.");
        first.enabled = true;
        Call(fade, "OnTriggerEnter2D", first);
        Call(fade, "LateUpdate");
        Call(fade, "OnDisable");
        Near(visual.color.a, 0.8f, "Disable did not restore authored alpha.");
        Near(visual.color.r, 0.2f, "Fade overwrote RGB.");
        Call(fade, "OnEnable");
        Call(fade, "LateUpdate");
        Near(visual.color.a, 0.5f, "Re-enable inside did not restore detection.");
        Call(fade, "OnDisable");
        Object.DestroyImmediate(sensorGo);
        Object.DestroyImmediate(visual.gameObject);
        Object.DestroyImmediate(npc.gameObject);
        first.enabled = true;
        second.enabled = false;
    }

    private static void CheckVisualKinds(Scene scene)
    {
        var group = Create(scene, "Multipart visual");
        group.AddComponent<UnityEngine.Rendering.SortingGroup>();
        var spriteA = Create(scene, "Opaque part").AddComponent<SpriteRenderer>();
        spriteA.transform.SetParent(group.transform, false);
        spriteA.color = new Color(0.2f, 0.3f, 0.4f, 0.8f);
        var spriteB = Create(scene, "Translucent part").AddComponent<SpriteRenderer>();
        spriteB.transform.SetParent(group.transform, false);
        spriteB.color = new Color(0.7f, 0.6f, 0.5f, 0.3f);
        var imageGo = new GameObject("UI visual", typeof(RectTransform), typeof(UnityEngine.UI.Image));
        SceneManager.MoveGameObjectToScene(imageGo, scene);
        var image = imageGo.GetComponent<UnityEngine.UI.Image>();
        image.color = new Color(0.4f, 0.5f, 0.6f, 0.7f);
        var canvasGo = Create(scene, "Canvas visual");
        var canvas = canvasGo.AddComponent<CanvasGroup>();
        canvas.alpha = 0.9f;
        SpriteRenderer lateGlyph = null;
        foreach (var target in new[] { group, imageGo, canvasGo })
        {
            var sensor = Create(scene, "Visual kind sensor");
            sensor.layer = 8;
            var shape = sensor.AddComponent<BoxCollider2D>();
            shape.size = Vector2.one * 4f;
            shape.isTrigger = true;
            var fade = sensor.AddComponent<ReduceOpacityWhenPlayerBehind>();
            Set(fade, "_visualTarget", target.transform);
            Set(fade, "_fadeDuration", 0f);
            Call(fade, "Start");
            Call(fade, "LateUpdate");
            if (target == group)
            {
                Near(spriteA.color.a, 0.5f, "SortingGroup did not fade.");
                Near(spriteB.color.a, 0.3f, "Fade increased a translucent part's opacity.");
                lateGlyph = Create(scene, "Late pooled glyph").AddComponent<SpriteRenderer>();
                lateGlyph.transform.SetParent(group.transform, false);
                lateGlyph.color = new Color(1f, 1f, 1f, 0.9f);
                spriteA.color = new Color(0.2f, 0.3f, 0.4f, 0.8f); // Text renderer color rewrite.
                Call(fade, "LateUpdate");
                Near(lateGlyph.color.a, 0.5f, "New glyph escaped an already-active fade.");
                Near(spriteA.color.a, 0.5f, "A text color rewrite escaped fading.");
            }
            else if (target == imageGo) Near(image.color.a, 0.5f, "Image did not fade.");
            else Near(canvas.alpha, 0.5f, "CanvasGroup did not fade.");
            Call(fade, "OnDisable");
            Object.DestroyImmediate(sensor);
        }
        Near(spriteA.color.a, 0.8f, "SortingGroup alpha was not restored.");
        Near(spriteB.color.a, 0.3f, "Multipart alpha was not preserved.");
        Near(lateGlyph.color.a, 0.9f, "New glyph's original alpha was not restored.");
        Near(image.color.a, 0.7f, "Image alpha was not restored.");
        Near(canvas.alpha, 0.9f, "CanvasGroup alpha was not restored.");
        Object.DestroyImmediate(group);
        Object.DestroyImmediate(imageGo);
        Object.DestroyImmediate(canvasGo);
    }

    private static void CheckMagnet(Scene scene, Rigidbody2D owner, Collider2D first, Collider2D second, Inventory inventory)
    {
        var go = Create(scene, "Magnet");
        go.transform.SetParent(owner.transform, false);
        go.layer = 8;
        var range = go.AddComponent<CircleCollider2D>();
        range.radius = 5f;
        range.isTrigger = true;
        var magnet = go.AddComponent<Magnetosphere>();
        Set(magnet, "_collector", owner);
        Set(magnet, "_inventory", inventory);
        Call(magnet, "Start");
        var itemGo = Create(scene, "Loose item");
        itemGo.transform.position = Vector2.right * 2f;
        var itemBody = itemGo.AddComponent<Rigidbody2D>();
        itemBody.gravityScale = 0f;
        var itemShape = itemGo.AddComponent<CircleCollider2D>();
        itemShape.radius = 0.1f;
        itemShape.isTrigger = true;
        var extraShape = Body(scene, itemGo.transform, "Extra item shape");
        extraShape.gameObject.layer = 0;
        extraShape.radius = 0.1f;
        extraShape.isTrigger = true;
        var loose = itemGo.AddComponent<LooseItem>();
        var item = Resources.Load<Inventory.Item>("Items/LarchBolete");
        Require(item != null, "Pickup fixture item missing.");
        loose.Item = new Inventory.ItemStack(item, 1);
        loose.IsMagnetic = true;
        Physics2D.SyncTransforms();
        Call(magnet, "FixedUpdate");
        Near(itemBody.linearVelocity.x, -0.25f, "Attraction failed or compound shapes applied duplicate force.");
        itemBody.linearVelocity = Vector2.zero;
        loose.IsMagnetic = false;
        Call(magnet, "FixedUpdate");
        Near(itemBody.linearVelocity.x, 0f, "Nonmagnetic item was attracted.");
        loose.IsMagnetic = true;
        for (int i = 0; i < 10; i++) inventory.SlotAssignments[i] = new Inventory.ItemStack(item, item.StackCapacity);
        Call(magnet, "FixedUpdate");
        Near(itemBody.linearVelocity.x, 0f, "Full inventory still attracted an item.");
        inventory.SlotAssignments.Clear();
        itemBody.position = Vector2.zero;
        first.enabled = false;
        second.enabled = true;
        Physics2D.SyncTransforms();
        owner.GetAttachedColliders(Get<List<Collider2D>>(magnet, "_bodies"));
        Require((bool)Call(magnet, "TryCollect", loose), "Collection did not follow the new posture body.");
        Require(inventory.SlotAssignments.Values.Sum(s => s.Quantity) == 1, "Collection quantity changed.");
        Call(magnet, "OnDisable");
        Require(Get<List<Collider2D>>(magnet, "_nearby").Count == 0, "Disabled magnet retained query results.");
    }

    private static void CheckAuthoredAssets()
    {
        int sensors = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" }))
        {
            Scene scene = EditorSceneManager.OpenPreviewScene(AssetDatabase.GUIDToAssetPath(guid));
            try
            {
                foreach (var root in scene.GetRootGameObjects()) sensors += CheckTree(root);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
        foreach (string path in new[] { "Assets/Resources/WorldObjects/Box.prefab", "Assets/Resources/WorldObjects/Larch.prefab",
            "Assets/Resources/WorldObjects/Spruce.prefab", "Assets/Core/SceneConnection.prefab",
            "Assets/TheWayNorth/TwnTransition.prefab", "Assets/Archive/Level Change Trigger Zone.prefab" })
            sensors += CheckTree(AssetDatabase.LoadAssetAtPath<GameObject>(path));
        string player = File.ReadAllText("Assets/Core/Player/Player.prefab");
        Require(player.Contains("  _collector: {fileID:") && !player.Contains("  _collectCollider:"), "Magnet owner reference not migrated.");
        Require(sensors > 0, "No authored sensors checked.");
        Debug.Log($"Verified {sensors} authored world sensors, including instantiated prefab overrides, without saving scenes.");
    }

    private static int CheckTree(GameObject root)
    {
        int count = 0;
        foreach (var component in root.GetComponentsInChildren<MonoBehaviour>(true))
        {
            if (component is TwnBranchGate)
                Require(component.GetComponent<Collider2D>() == null, "TWN gate still owns a redundant blocking collider.");
            if (component is not SceneTransition && component is not TwnTransition && component is not TwnDetour
                && component is not ReduceOpacityWhenPlayerBehind && component is not Magnetosphere && component is not Mill) continue;
            var shape = component.GetComponent<Collider2D>();
            Require(shape != null && shape.isTrigger && component.gameObject.layer == 8,
                component.name + ": sensor must be a WorldSensors trigger.");
            if (component is ReduceOpacityWhenPlayerBehind)
            {
                var target = Get<Transform>(component, "_visualTarget");
                Require(target != null && target != component.transform, component.name + ": fade must explicitly reference a separate visual owner.");
                Require(component.GetComponent<SpriteRenderer>() == null && component.GetComponent<UnityEngine.Rendering.SortingGroup>() == null,
                    component.name + ": presentation still shares the sensor object.");
            }
            count++;
        }
        return count;
    }

    private static CircleCollider2D Body(Scene scene, Transform parent, string name)
    {
        var go = Create(scene, name);
        go.layer = 19;
        go.transform.SetParent(parent, false);
        return go.AddComponent<CircleCollider2D>();
    }
    private static GameObject Create(Scene scene, string name)
    {
        var go = new GameObject(name);
        SceneManager.MoveGameObjectToScene(go, scene);
        return go;
    }
    private static void Near(float a, float b, string message) => Require(Mathf.Abs(a - b) < 0.001f, message);
    private static T Get<T>(object target, string field) => (T)target.GetType().GetField(field, Private).GetValue(target);
    private static void Set(object target, string field, object value) => target.GetType().GetField(field, Private).SetValue(target, value);
    private static object Call(object target, string method, params object[] args) => target.GetType().GetMethod(method, Private).Invoke(target, args);
    private static void Require(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
