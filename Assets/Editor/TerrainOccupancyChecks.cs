using System;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

public static class TerrainOccupancyChecks
{
    [MenuItem("Tools/World Objects/Run Terrain Occupancy Checks")]
    public static void Verify()
    {
        Scene scene = EditorSceneManager.NewPreviewScene();
        var marker = ScriptableObject.CreateInstance<Tile>();
        var cliff = ScriptableObject.CreateInstance<Tile>();
        var grass = ScriptableObject.CreateInstance<Tile>();
        var water = ScriptableObject.CreateInstance<Tile>();
        var set = ScriptableObject.CreateInstance<TileSet>();
        var query = ScriptableObject.CreateInstance<TerrainOccupancyQuery>();
        try
        {
            var configuredQuery = AssetDatabase.LoadAssetAtPath<TerrainOccupancyQuery>("Assets/Core/TileQuery/TerrainOccupancyQuery.asset");
            var configuredCliff = AssetDatabase.LoadAssetAtPath<TileBase>(AssetDatabase.GUIDToAssetPath("002ff40f1e4ce4149b002decda313611"));
            Check(configuredQuery != null && configuredCliff != null && configuredQuery.InteriorOnlyOccupiableTiles.Contains(configuredCliff),
                "Shared query must configure the cliff as interior-only occupiable.");
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Unsorted/Impermanent.prefab");
            Check(prefab != null, "Shared occupancy prefab missing.");
            var prefabMap = prefab.GetComponent<OccupancyMap>();
            Check(prefabMap != null, "Shared occupancy component missing.");
            Check(new SerializedObject(prefabMap).FindProperty("_tilemapQuery").objectReferenceValue == configuredQuery,
                "Shared occupancy prefab must use the terrain query.");
            var world = new GameObject("Terrain occupancy fixture", typeof(Grid));
            SceneManager.MoveGameObjectToScene(world, scene);
            world.tag = "Tilemaps";
            var terrain = Map(world, "Ground", 0);
            var overlay = Map(world, "Overlay", 10);
            for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++) terrain.SetTile(new Vector3Int(x, y), cliff);
            overlay.SetTile(new Vector3Int(4, 0), water);
            set.Tiles.Add(grass);
            // Even an ordinary allow-list entry cannot override an interior-only tile's edge restriction.
            set.Tiles.Add(cliff);
            query.OccupiableTileSets.Add(set);
            query.InteriorOnlyOccupiableTiles.Add(cliff);
            var owner = new GameObject("Occupancy fixture", typeof(Grid));
            SceneManager.MoveGameObjectToScene(owner, scene);
            var map = Map(owner, "Occupancy", 0);
            map.SetTile(new Vector3Int(3, 0), marker); // Authored markers must survive refresh/release.
            var occupancy = map.gameObject.AddComponent<OccupancyMap>();
            var serialized = new SerializedObject(occupancy);
            serialized.FindProperty("_marker").objectReferenceValue = marker;
            serialized.FindProperty("_tilemapQuery").objectReferenceValue = query;
            serialized.ApplyModifiedPropertiesWithoutUndo();

            // Authored OnEnable reservations may precede the manager, but must never initialize terrain.
            Action release = occupancy.SetOccupied(new Vector2(1.5f, .5f), 0, 0, 0, 0);
            Check(!occupancy.IsTerrainInitialized && !map.HasTile(new Vector3Int(-1, -1)), "Object registration implicitly initialized terrain.");
            occupancy.RebuildTerrainOccupancy();
            Check(occupancy.IsTerrainInitialized, "Explicit terrain initialization did not complete.");
            release(); release();
            Check(map.HasTile(new Vector3Int(1, 0)), "Object release erased cliff edge terrain.");
            for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
                Check(map.HasTile(new Vector3Int(x, y)) == (x != 0 || y != 0), "Incorrect cliff marker footprint.");
            Check(map.HasTile(new Vector3Int(2, 0)), "Empty hole inside terrain bounds must have a marker.");
            Check(!map.HasTile(new Vector3Int(5, 0)), "Markers extended past finite terrain bounds.");
            Check(!occupancy.CheckOccupied(new Vector2(.5f, .5f)), "Cliff interior must allow objects.");
            Check(occupancy.CheckOccupied(new Vector2(100.5f, 100.5f)) && !map.HasTile(new Vector3Int(100, 100)),
                "Outside terrain must block on demand, without infinite markers.");

            Action first = occupancy.SetOccupied(new Vector2(.5f, .5f), 0, 0, 0, 0);
            Action second = occupancy.SetOccupied(new Vector2(.5f, .5f), 0, 0, 0, 0);
            occupancy.RebuildTerrainOccupancy();
            first(); first();
            Check(map.HasTile(Vector3Int.zero), "First release erased another object's reservation.");
            second();
            Check(!map.HasTile(Vector3Int.zero), "Final release left a stale interior reservation.");

            overlay.SetTile(Vector3Int.zero, water);
            occupancy.RebuildTerrainOccupancy();
            Check(map.HasTile(Vector3Int.zero), "Topmost unlisted overlay should block.");
            overlay.GetComponent<TilemapRenderer>().enabled = false;
            occupancy.RebuildTerrainOccupancy();
            Check(!map.HasTile(Vector3Int.zero), "Disabled overlay still blocks.");
            Check(map.HasTile(new Vector3Int(3, 0)), "Terrain refresh erased authored occupancy.");
            overlay.GetComponent<TilemapRenderer>().enabled = true;
            overlay.SetTile(Vector3Int.zero, null);

            release = occupancy.SetOccupied(new Vector2(1.5f, .5f), 0, 0, 0, 0);
            terrain.SetTile(new Vector3Int(1, 0), grass);
            occupancy.RebuildTerrainOccupancy();
            Check(map.HasTile(new Vector3Int(1, 0)), "Terrain refresh erased object reservation.");
            Check(map.HasTile(Vector3Int.zero), "Different neighboring tile should break fully surrounded status.");
            release();
            Check(!map.HasTile(new Vector3Int(1, 0)), "Object release failed after terrain became occupiable.");
            terrain.SetTile(new Vector3Int(1, 0), cliff);
            occupancy.RebuildTerrainOccupancy();
            Check(!map.HasTile(Vector3Int.zero), "Repainting neighbor did not restore interior.");

            for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
            {
                if (x == 0 && y == 0) continue;
                var neighbor = new Vector3Int(x, y);
                terrain.SetTile(neighbor, null);
                occupancy.RebuildTerrainOccupancy();
                Check(map.HasTile(Vector3Int.zero), "Any missing neighbor, including diagonals, must block the center.");
                terrain.SetTile(neighbor, cliff);
            }
            owner.transform.position = new Vector3(-1, -1);
            owner.transform.localScale = new Vector3(.5f, .5f, 1);
            occupancy.RebuildTerrainOccupancy();
            Check(!occupancy.CheckOccupied(new Vector2(.75f, .75f)), "Translated/scaled occupancy grid misclassified interior.");
            Check(occupancy.CheckOccupied(new Vector2(-.75f, -.75f)), "Translated/scaled occupancy grid missed cliff edge.");
            Check(map.HasTile(map.WorldToCell(new Vector3(-.75f, -.75f))), "Transformed terrain blocker is not marked.");
            Check(!occupancy.CheckOccupied(new Rect(.55f, .55f, .2f, .2f)), "Interior world footprint incorrectly blocked.");
            Debug.Log("Terrain occupancy checks passed: cliff edges/interiors, overlays, finite bounds, explicit startup, refresh, authored markers, overlapping reservations and transformed grids.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(query);
            UnityEngine.Object.DestroyImmediate(set);
            UnityEngine.Object.DestroyImmediate(marker);
            UnityEngine.Object.DestroyImmediate(cliff);
            UnityEngine.Object.DestroyImmediate(grass);
            UnityEngine.Object.DestroyImmediate(water);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static Tilemap Map(GameObject parent, string name, int order)
    {
        var go = new GameObject(name, typeof(Tilemap), typeof(TilemapRenderer));
        go.transform.SetParent(parent.transform, false);
        go.GetComponent<TilemapRenderer>().sortingOrder = order;
        return go.GetComponent<Tilemap>();
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
