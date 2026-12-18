using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

public static class SceneInitializationChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [MenuItem("Tools/World Objects/Run Scene Initialization Checks")]
    public static void Verify()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Run scene initialization checks outside Play Mode.");
        foreach (var type in new[] { typeof(WorldObjectSpawner), typeof(OccupancyMap), typeof(GroundCoverGenerator) })
            Check(type.GetMethod("Start", Private | BindingFlags.DeclaredOnly) == null, type.Name + " must be directed by SceneInitializer, not Start.");
        Scene scene = EditorSceneManager.NewPreviewScene();
        var grass = ScriptableObject.CreateInstance<Tile>();
        var blocked = ScriptableObject.CreateInstance<Tile>();
        var marker = ScriptableObject.CreateInstance<Tile>();
        var set = ScriptableObject.CreateInstance<TileSet>();
        var query = ScriptableObject.CreateInstance<TerrainOccupancyQuery>();
        try
        {
            var world = Root(scene, "Terrain", "Tilemaps");
            world.transform.position = new Vector3(10, -4);
            var terrain = Map(world, "Ground");
            terrain.SetTile(Vector3Int.zero, grass);
            terrain.SetTile(Vector3Int.right, blocked);
            set.Tiles.Add(grass);
            query.OccupiableTileSets.Add(set);
            var occupancyTiles = Map(Root(scene, "Occupancy grid", "Untagged"), "Objects");
            var owner = occupancyTiles.gameObject;
            owner.tag = "Impermanent";
            var occupancy = owner.AddComponent<OccupancyMap>();
            var settings = new SerializedObject(occupancy);
            settings.FindProperty("_marker").objectReferenceValue = marker;
            settings.FindProperty("_tilemapQuery").objectReferenceValue = query;
            settings.ApplyModifiedPropertiesWithoutUndo();
            var regions = Root(scene, "Spawner grid", "Untagged");
            regions.transform.position = world.transform.position;
            var markers = Map(regions, "Markers");
            markers.SetTile(Vector3Int.zero, marker);
            markers.SetTile(Vector3Int.right, marker);
            var spawner = markers.gameObject.AddComponent<WorldObjectSpawner>();
            var initializerObject = Root(scene, "Initializer", "Untagged");
            var initializer = initializerObject.AddComponent<SceneInitializer>();
            typeof(SceneInitializer).GetField("_impermanentContainer", Private).SetValue(initializer, owner.transform);
            var initializeObjects = typeof(SceneInitializer).GetMethod("InitializeWorldObjects", Private);
            Check(initializeObjects != null, "Missing scene-world orchestration method.");
            Check(!occupancy.IsTerrainInitialized, "Occupancy initialized itself before the manager.");
            // Empty spawner configs still execute the production ordering guard.
            initializeObjects.Invoke(initializer, new object[] { scene, null });
            Check(occupancy.IsTerrainInitialized && Generated(spawner), "Generation did not initialize terrain before invoking spawners.");
            Check(occupancyTiles.HasTile(new Vector3Int(11, -4)), "Blocked terrain marker missing.");
            Check(!occupancyTiles.HasTile(new Vector3Int(10, -4)), "Occupiable terrain incorrectly marked.");
            spawner.GenerateWorldObjects(); // Explicit duplicate invocation must not generate again.

            var candidates = new List<Vector3Int> { Vector3Int.zero, Vector3Int.right };
            var filter = typeof(WorldObjectSpawner).GetMethod("RemovePositionsThatAreOccupied", Private);
            var free = (List<Vector3Int>)filter.Invoke(spawner, new object[] { candidates });
            Check(free.Count == 1 && free[0] == Vector3Int.zero, "Spawner passed marker-grid cells directly to occupancy instead of world positions.");
            var prototype = new GameObject("Footprint");
            SceneManager.MoveGameObjectToScene(prototype, scene);
            var footprint = prototype.AddComponent<OccupyWorldObjectSpace>();
            footprint.extraTilesToRight = 1;
            var fit = typeof(WorldObjectSpawner).GetMethod("RemovePositionsThatAreTooSmall", Private);
            Check(((List<Vector3Int>)fit.Invoke(spawner, new object[] { candidates, footprint })).Count == 0,
                "Spawner allowed an object footprint to overlap blocked terrain.");

            var reloadSpawner = Map(regions, "Restore markers").gameObject.AddComponent<WorldObjectSpawner>();
            var authored = new GameObject("Authored object to replace");
            authored.transform.SetParent(owner.transform, false);
            var dataType = typeof(SceneInitializer).GetNestedType("SceneSaveData", BindingFlags.NonPublic);
            var emptySave = Activator.CreateInstance(dataType, true);
            // An empty saved world is authoritative: restore it, never regenerate it.
            terrain.SetTile(Vector3Int.right, grass);
            initializeObjects.Invoke(initializer, new[] { (object)scene, emptySave });
            Check(!Generated(reloadSpawner) && !reloadSpawner.gameObject.activeSelf, "Restore invoked procedural spawning.");
            Check(owner.transform.childCount == 0 && authored == null, "Restore retained authored world objects.");
            Check(!occupancyTiles.HasTile(new Vector3Int(11, -4)), "Restore branch did not rebuild derived terrain occupancy.");
            Debug.Log("Scene initialization checks passed: manager-directed ordering, generation vs empty-save restoration, spawner idempotence, world-space filtering and full footprints. No save files read or written.");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(scene);
            UnityEngine.Object.DestroyImmediate(query);
            UnityEngine.Object.DestroyImmediate(set);
            UnityEngine.Object.DestroyImmediate(grass);
            UnityEngine.Object.DestroyImmediate(blocked);
            UnityEngine.Object.DestroyImmediate(marker);
        }
    }

    private static bool Generated(WorldObjectSpawner spawner) => (bool)typeof(WorldObjectSpawner).GetField("_generated", Private).GetValue(spawner);
    private static GameObject Root(Scene scene, string name, string tag)
    {
        var root = new GameObject(name, typeof(Grid));
        SceneManager.MoveGameObjectToScene(root, scene);
        root.tag = tag;
        return root;
    }
    private static Tilemap Map(GameObject parent, string name)
    {
        var map = new GameObject(name, typeof(Tilemap), typeof(TilemapRenderer));
        map.transform.SetParent(parent.transform, false);
        return map.GetComponent<Tilemap>();
    }
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
