using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>Disposable previews only. Never saves scenes/assets or enters Play Mode.</summary>
public static class SceneBoundsChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string BoundsGuid = "979cb902b0e44c019382c537caf432b0";

    [MenuItem("Tools/World/Run Scene Bounds Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run outside Play Mode.");
        Scene scene = EditorSceneManager.NewPreviewScene();
        Scene other = EditorSceneManager.NewPreviewScene();
        Texture2D texture = null;
        Sprite sprite = null;
        try
        {
            var owner = Create(scene, "Extent").AddComponent<SceneBounds>();
            Set(owner, "_center", new Vector2(2f, -1f));
            Set(owner, "_size", new Vector2(12f, 8f));
            var reference = owner.gameObject.AddComponent<BoxCollider2D>();
            reference.offset = owner.Center;
            reference.size = owner.Size;
            foreach (float angle in new[] { 0f, 27f })
            foreach (float scale in new[] { 1f, -2f })
            {
                owner.transform.position = new Vector3(7f, -3f);
                owner.transform.rotation = Quaternion.Euler(0f, 0f, angle);
                owner.transform.localScale = new Vector3(scale, 0.5f, 1f);
                Physics2D.SyncTransforms();
                SameXY(owner.WorldBounds, reference.bounds, "Extent changed from the original box.");
                for (int x = -8; x <= 8; x++)
                for (int y = -6; y <= 6; y++)
                {
                    Vector2 point = owner.transform.TransformPoint(owner.Center + new Vector2(x + 0.25f, y + 0.25f));
                    Require(owner.Contains(point) == reference.OverlapPoint(point), "Containment differs from the original box.");
                }
            }
            Object.DestroyImmediate(reference);
            owner.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            owner.transform.localScale = Vector3.one;
            Require(owner.Contains(owner.Center + owner.Size * 0.5f), "Extent edges must be inclusive.");
            Require(owner.GetComponent<Collider2D>() == null, "Extent data must not require a collider.");

            var unrelated = Create(other, "Other extent").AddComponent<SceneBounds>();
            Require(SceneBounds.FindInScene(scene) == owner && SceneBounds.FindInScene(other) == unrelated,
                "Scene lookup borrowed another scene's extent.");
            unrelated.enabled = false;
            Require(SceneBounds.FindInScene(other) == null, "Disabled bounds owner was selected.");
            unrelated.enabled = true;
            var duplicate = Create(scene, "Duplicate extent").AddComponent<SceneBounds>();
            bool rejected = false;
            try { SceneBounds.FindInScene(scene); }
            catch (InvalidOperationException) { rejected = true; }
            Require(rejected, "Duplicate owners must fail visibly, not pick an arbitrary world.");
            Object.DestroyImmediate(duplicate.gameObject);

            CheckCamera(scene, owner);
            CheckBirdReset(scene, owner);
            texture = new Texture2D(16, 8);
            sprite = Sprite.Create(texture, new Rect(0, 0, 16, 8), new Vector2(0.25f, 0.75f), 32f);
            var cloud = Create(scene, "Cloud fit");
            cloud.transform.position = Vector3.forward * 3f;
            var renderer = cloud.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            var fit = cloud.AddComponent<FitSpriteToWorldBounds>();
            Set(fit, "_renderer", renderer);
            Invoke(fit, "Start");
            SameXY(renderer.bounds, owner.WorldBounds, "Cloud coverage or sprite pivot changed.");
            Require(Mathf.Approximately(cloud.transform.position.z, 3f), "Cloud fitting changed Z.");

            Require(LayerMask.NameToLayer("World") == -1 && LayerMask.NameToLayer("WorldBorder") == -1,
                "Scene extents need no layer; arena walls share the tall-blocker layer.");
            Require(LayerMask.NameToLayer("FlightAndShotBlocker") == 18, "Physical blocker slot moved.");
            CheckAuthoredScenes();
            Debug.Log("Scene bounds checks passed: collider-equivalent extents/containment, scene isolation/duplicates, camera clamps/oversized viewport, bird reset, cloud pivot/coverage, authored scene migration and nonphysical scene extents.");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(other);
            EditorSceneManager.ClosePreviewScene(scene);
            if (sprite != null) Object.DestroyImmediate(sprite);
            if (texture != null) Object.DestroyImmediate(texture);
        }
    }

    private static void CheckCamera(Scene scene, SceneBounds owner)
    {
        var cameraGo = Create(scene, "Camera");
        cameraGo.transform.position = Vector3.back * 10f;
        var camera = cameraGo.AddComponent<Camera>();
        camera.orthographic = true;
        camera.aspect = 2f;
        camera.orthographicSize = 1f;
        var follow = cameraGo.AddComponent<DynamicPixelPerfectCamera>();
        var target = Create(scene, "Tracked actor");
        target.transform.position = new Vector2(1000f, -1000f);
        Set(follow, "_camera", camera);
        Set(follow, "_sceneBounds", owner);
        Set(follow, "_tracked", target.transform);
        Invoke(follow, "LateUpdate");
        Bounds b = owner.WorldBounds;
        Near(cameraGo.transform.position.x, b.max.x - 2f, "Camera X clamp changed.");
        Near(cameraGo.transform.position.y, b.min.y + 1f, "Camera Y clamp changed.");
        camera.orthographicSize = 1000f;
        Invoke(follow, "LateUpdate");
        Near(cameraGo.transform.position.x, b.center.x, "Oversized viewport did not center X.");
        Near(cameraGo.transform.position.y, b.center.y, "Oversized viewport did not center Y.");
        Near(cameraGo.transform.position.z, -10f, "Camera Z changed.");
    }

    private static void CheckBirdReset(Scene scene, SceneBounds owner)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Birds/Songbird.prefab");
        var bird = ((GameObject)PrefabUtility.InstantiatePrefab(prefab, scene)).GetComponent<BirdBrain>();
        Set(bird, "_sceneBounds", owner);
        int resets = 0;
        bird.GetNewSpawnPoint = () => { resets++; return owner.Center; };
        bird.transform.position = owner.Center;
        Invoke(bird, "CheckWorldExit");
        Require(resets == 0, "An inside bird was reset.");
        bird.transform.position = new Vector2(1000f, 1000f);
        Invoke(bird, "CheckWorldExit");
        Require(resets == 1 && owner.Contains(bird.transform.position), "An escaped bird was not reset.");
    }

    private static void CheckAuthoredScenes()
    {
        int checkedScenes = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!File.ReadAllText(path).Contains(BoundsGuid)) continue;
            Scene preview = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                SceneBounds owner = SceneBounds.FindInScene(preview);
                Require(owner != null && owner.GetComponent<Collider2D>() == null, path + ": missing extent or old world collider.");
                Require(owner.Size.x > 0f && owner.Size.y > 0f, path + ": empty extent.");
                foreach (var root in preview.GetRootGameObjects())
                foreach (var transform in root.GetComponentsInChildren<Transform>(true))
                {
                    Require(!string.IsNullOrEmpty(LayerMask.LayerToName(transform.gameObject.layer)), path + ": unnamed layer still assigned.");
                    if (transform.CompareTag("World"))
                        Require(transform.GetComponent<SceneBounds>() == owner, path + ": ambiguous World tag.");
                }
                checkedScenes++;
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
        }
        Require(checkedScenes > 0, "No authored bounds scenes found.");
        Debug.Log($"Verified SceneBounds in {checkedScenes} authored scenes without saving them.");
    }

    private static GameObject Create(Scene scene, string name)
    {
        var go = new GameObject(name);
        SceneManager.MoveGameObjectToScene(go, scene);
        return go;
    }
    private static void SameXY(Bounds a, Bounds b, string message)
    {
        Require(Vector2.Distance(a.min, b.min) < 0.001f && Vector2.Distance(a.max, b.max) < 0.001f, message);
    }
    private static void Near(float a, float b, string message) => Require(Mathf.Abs(a - b) < 0.001f, message);
    private static void Set(object target, string field, object value) => target.GetType().GetField(field, Private).SetValue(target, value);
    private static void Invoke(object target, string method) => target.GetType().GetMethod(method, Private).Invoke(target, null);
    private static void Require(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
}
