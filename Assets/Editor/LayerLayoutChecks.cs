using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

/// <summary>Read-only authored asset checks plus disposable, isolated arena-wall contacts.</summary>
public static class LayerLayoutChecks
{
    private static readonly string[] Names =
    {
        "Default", "TransparentFX", "Ignore Raycast", "", "Water", "UI", "", "",
        "WorldSensors", "GroundedBird", "Tilemap", "BirdObservation", "Hurtbox", "Hitbox",
        "LowFlyingBird", "SoaringBird", "GroundBlocker", "LowFlightBlocker",
        "FlightAndShotBlocker", "Characters", "FlyingEnemy", "GroundEnemy",
        "", "", "", "", "", "", "", "", "", ""
    };

    [MenuItem("Tools/World/Run Layer Layout Checks")]
    public static void Run()
    {
        Require(!EditorApplication.isPlayingOrWillChangePlaymode, "Run outside Play Mode.");
        CheckMatrix();
        foreach (string path in new[]
        {
            "Assets/Resources/WorldObjects/Larch_Border0.prefab",
            "Assets/Resources/WorldObjects/Larch_Border1.prefab",
            "Assets/Resources/WorldObjects/Spruce_Border0.prefab",
            "Assets/Resources/WorldObjects/Spruce_Border1.prefab",
            "Assets/Archive/Gate.prefab"
        })
            Require(!File.Exists(path) && !File.Exists(path + ".meta"), "Obsolete prefab returned: " + path);

        int objects = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            objects += CheckTree(AssetDatabase.LoadAssetAtPath<GameObject>(path), path);
        }
        foreach (string guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/Scenes" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Scene scene = EditorSceneManager.OpenPreviewScene(path);
            try
            {
                foreach (var root in scene.GetRootGameObjects()) objects += CheckTree(root, path);
            }
            finally { EditorSceneManager.ClosePreviewScene(scene); }
        }
        CheckArenaWalls();
        Debug.Log($"Layer layout checks passed: compact slots 8–21, both matrices/blank slots, UI/observation isolation, {objects} authored objects, obsolete prefab removal and actual arena-wall queries/actor contacts. No assets or saves changed.");
    }

    private static void CheckMatrix()
    {
        for (int i = 0; i < 32; i++)
        {
            Require(LayerMask.LayerToName(i) == Names[i], $"Unexpected layer {i}.");
            for (int j = 0; j < 32; j++)
            {
                Require(Physics2D.GetIgnoreLayerCollision(i, j) == Physics2D.GetIgnoreLayerCollision(j, i), "Asymmetric 2D matrix.");
                Require(Physics.GetIgnoreLayerCollision(i, j) == Physics.GetIgnoreLayerCollision(j, i), "Asymmetric 3D matrix.");
                if (Names[i].Length == 0)
                    Require(Physics2D.GetIgnoreLayerCollision(i, j) && Physics.GetIgnoreLayerCollision(i, j), "Unnamed slot has contacts.");
                if (i == 5 || i == 11)
                    Require(Physics2D.GetIgnoreLayerCollision(i, j), "UI/observation must be query-only.");
            }
        }
        Require(Rod.FishableWaterLayer == "Water", "Fishing must accept unified Water.");
        Require(ObstacleQuery.DefaultObstacleLayers.value == LayerMask.GetMask("FlightAndShotBlocker"), "Shots must use the unified tall-blocker category.");
    }

    private static int CheckTree(GameObject root, string path)
    {
        Require(root != null, "Missing prefab: " + path);
        int count = 0;
        foreach (Transform item in root.GetComponentsInChildren<Transform>(true))
        {
            var go = item.gameObject;
            Require(Names[go.layer].Length != 0, path + "/" + go.name + ": unnamed layer assigned.");
            Require((go.layer == 11) == go.TryGetComponent<BirdObservation>(out _),
                path + "/" + go.name + ": BirdObservation layer belongs only to observation targets.");
            count++;
        }
        return count;
    }

    private static void CheckArenaWalls()
    {
        Scene scene = EditorSceneManager.NewPreviewScene();
        try
        {
            Require(scene.GetPhysicsScene2D() != Physics2D.defaultPhysicsScene, "Checks need isolated physics.");
            var root = new GameObject("Arena wall fixture");
            SceneManager.MoveGameObjectToScene(root, scene);
            var simulation = root.AddComponent<TargetRangeSimulation>();
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(TargetRangeSimulation).GetField("_arena", flags).SetValue(simulation,
                new Bounds(Vector3.zero, new Vector3(10f, 8f, 1f)));
            typeof(TargetRangeSimulation).GetMethod("CreateWalls", flags).Invoke(simulation, null);
            var walls = root.GetComponentsInChildren<BoxCollider2D>();
            Require(walls.Length == 4, "Arena must have four walls.");
            foreach (var wall in walls)
                Require(wall.gameObject.layer == 18 && !wall.isTrigger, "Arena walls must be solid tall blockers.");

            var probe = new GameObject("Actor contact probe");
            SceneManager.MoveGameObjectToScene(probe, scene);
            var body = probe.AddComponent<Rigidbody2D>();
            body.gravityScale = 0f;
            var shape = probe.AddComponent<CircleCollider2D>();
            shape.radius = 0.25f;
            foreach (string actor in new[] { "Characters", "FlyingEnemy", "GroundEnemy" })
            {
                probe.layer = LayerMask.NameToLayer(actor);
                body.position = new Vector2(-4.9f, 0f);
                body.linearVelocity = Vector2.zero;
                Physics2D.SyncTransforms();
                Require(scene.GetPhysicsScene2D().Simulate(0.02f), "Local physics simulation failed.");
                Require(shape.IsTouching(walls[0]), actor + " no longer contacts the arena wall.");
            }
            var hit = scene.GetPhysicsScene2D().Raycast(Vector2.zero, Vector2.left, 10f,
                LayerMask.GetMask("FlightAndShotBlocker"));
            Require(hit.collider == walls[0], "Tall-blocker queries no longer find arena walls.");
            Object.DestroyImmediate(probe);
            Object.DestroyImmediate(root);
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
