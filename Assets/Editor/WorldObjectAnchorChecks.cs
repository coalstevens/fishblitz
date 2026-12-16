using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Tilemaps;

public static class WorldObjectAnchorChecks
{
    [MenuItem("Tools/World Objects/Run All Placement Anchor Checks")]
    public static void Run()
    {
        var guids = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Resources/WorldObjects" });
        var paths = Array.ConvertAll(guids, AssetDatabase.GUIDToAssetPath);
        RunPaths(paths);
    }

    public static void RunFor(params string[] names)
    {
        RunPaths(Array.ConvertAll(names, name => $"Assets/Resources/WorldObjects/{name}.prefab"));
    }

    private static void RunPaths(string[] paths)
    {
        var fixture = new GameObject("World-object anchor checks", typeof(Grid));
        fixture.hideFlags = HideFlags.HideAndDontSave;
        var inactive = new GameObject("Inactive prefabs");
        inactive.transform.SetParent(fixture.transform, false);
        inactive.SetActive(false); // Never invoke gameplay, clocks, input or occupancy registration.
        var marker = ScriptableObject.CreateInstance<Tile>();
        try
        {
            var mapObject = new GameObject("Occupancy", typeof(Tilemap), typeof(TilemapRenderer));
            mapObject.transform.SetParent(fixture.transform, false);
            var map = mapObject.GetComponent<Tilemap>();
            var occupancy = mapObject.AddComponent<WorldObjectOccupancyMap>();
            var serializedMap = new SerializedObject(occupancy);
            serializedMap.FindProperty("_marker").objectReferenceValue = marker;
            serializedMap.ApplyModifiedPropertiesWithoutUndo();
            CheckCentres(fixture.GetComponent<Grid>(), map);
            foreach (var path in paths) CheckPrefab(path, inactive.transform, map, occupancy);
            Debug.Log($"Placement anchor checks passed for {paths.Length} prefabs: explicit visuals, component ownership, animation paths, cell-centred Grid/Tilemap placement, occupancy release and independent visual movement. Play Mode still needs interactions, animations, sorting, carrying/throwing, tree replacement and save/reload. Existing scene/save coordinates are not migrated.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(fixture);
            UnityEngine.Object.DestroyImmediate(marker);
        }
    }

    private static void CheckCentres(Grid grid, Tilemap map)
    {
        foreach (bool transformed in new[] { false, true })
        {
            grid.cellSize = transformed ? new Vector3(2, 3, 1) : Vector3.one;
            grid.cellGap = transformed ? new Vector3(0.25f, 0.5f, 0) : Vector3.zero;
            grid.transform.position = transformed ? new Vector3(-4.25f, 7.5f, 0) : Vector3.zero;
            grid.transform.rotation = Quaternion.Euler(0, 0, transformed ? 23 : 0);
            grid.transform.localScale = transformed ? new Vector3(1.5f, 0.75f, 1) : Vector3.one;
            foreach (var cell in new[] { Vector3Int.zero, new Vector3Int(-3, 4, 0), new Vector3Int(7, -9, 0) })
            {
                Check(Near(SceneSpawner.CalculateWorldPosition(grid, cell), grid.GetCellCenterWorld(cell)),
                    "Grid placement must use its actual centre, not a hardcoded world offset.");
                Check(Near(SceneSpawner.CalculateWorldPosition(map, cell), map.GetCellCenterWorld(cell)),
                    "Tilemap placement must use its actual centre.");
            }
        }
        grid.cellSize = Vector3.one;
        grid.cellGap = Vector3.zero;
        grid.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        grid.transform.localScale = Vector3.one;
    }

    private static void CheckPrefab(string path, Transform inactive, Tilemap map, WorldObjectOccupancyMap occupancy)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        Check(prefab != null, path + ": missing prefab.");
        var binding = prefab.GetComponent<WorldObjectVisual>();
        Check(binding != null && binding.Anchor != null && binding.Anchor.parent == prefab.transform
            && binding.Anchor.name == "Visual", path + ": root needs an explicit direct Visual child.");
        Check(prefab.GetComponent<SpriteRenderer>() == null && prefab.GetComponent<Animator>() == null
            && prefab.GetComponent<YDepthSorter>() == null && prefab.GetComponent<SortingGroup>() == null,
            path + ": rendering/animation/sorting must not remain on the placement root.");
        foreach (var renderer in prefab.GetComponentsInChildren<SpriteRenderer>(true))
            Check(renderer.transform.IsChildOf(binding.Anchor), path + ": renderer outside Visual.");
        if (binding.Renderer != null)
            Check(binding.Renderer.transform.IsChildOf(binding.Anchor), path + ": primary renderer outside Visual.");
        if (binding.Animator != null)
        {
            Check(binding.Animator.transform.IsChildOf(binding.Anchor), path + ": Animator outside Visual.");
            var controller = binding.Animator.runtimeAnimatorController;
            Check(controller != null, path + ": Animator controller missing.");
            foreach (var clip in controller.animationClips)
            {
                foreach (var curve in AnimationUtility.GetCurveBindings(clip)) CheckCurve(binding.Animator, curve, path, clip);
                foreach (var curve in AnimationUtility.GetObjectReferenceCurveBindings(clip)) CheckCurve(binding.Animator, curve, path, clip);
            }
        }

        var instance = UnityEngine.Object.Instantiate(prefab, inactive);
        var visual = instance.GetComponent<WorldObjectVisual>();
        try
        {
            if (instance.GetComponent<StaticWheelBarrow>() != null)
            {
                var heldOrigin = new Vector3(-2.3f, 1.1f, 0);
                var offset = binding.Anchor.position - prefab.transform.position;
                instance.transform.position = heldOrigin - offset;
                foreach (float facing in new[] { -1f, 1f })
                {
                    instance.transform.localScale = new Vector3(facing, 1, 1);
                    Check(Near(visual.Anchor.position, heldOrigin), path + ": held-to-static putdown alignment changed.");
                }
                instance.transform.localScale = prefab.transform.localScale;
            }
            var cell = new Vector3Int(-3, 4, 0);
            instance.transform.position = SceneSpawner.CalculateWorldPosition(map, cell);
            Check(map.WorldToCell(instance.transform.position) == cell, path + ": placement is outside its cell.");
            var shapes = instance.GetComponents<Collider2D>();
            var centres = Array.ConvertAll(shapes, shape => shape.transform.TransformPoint(shape.offset));
            var rootPosition = instance.transform.position;
            var sortPosition = visual.SortAnchor.position;
            Action release = null;
            try
            {
                if (instance.TryGetComponent<OccupyWorldObjectSpace>(out var space))
                {
                    release = occupancy.SetOccupied(rootPosition, space.extraTilesToLeft, space.extraTilesToRight,
                        space.extraTilesAbove, space.extraTilesBelow);
                    Check(occupancy.CheckOccupied(cell), path + ": root cell not occupied.");
                }
                visual.Anchor.localPosition += new Vector3(0.125f, 0.25f, 0);
                Check(instance.transform.position == rootPosition && map.WorldToCell(rootPosition) == cell,
                    path + ": visual movement changed placement.");
                Check(!Near(visual.SortAnchor.position, sortPosition), path + ": sort anchor did not move.");
                for (int i = 0; i < shapes.Length; i++)
                    Check(Near(shapes[i].transform.TransformPoint(shapes[i].offset), centres[i]),
                        path + ": visual movement changed a root collider.");
                if (release != null) Check(occupancy.CheckOccupied(cell), path + ": visual movement changed occupancy.");
            }
            finally { release?.Invoke(); }
            Check(!occupancy.CheckOccupied(cell), path + ": reservation not released.");
        }
        finally { UnityEngine.Object.DestroyImmediate(instance); }
    }

    private static void CheckCurve(Animator animator, EditorCurveBinding curve, string path, AnimationClip clip)
    {
        Check(AnimationUtility.GetAnimatedObject(animator.gameObject, curve) != null,
            $"{path}: {clip.name} has a broken animation binding ({curve.path}, {curve.type}, {curve.propertyName}).");
    }

    private static bool Near(Vector3 a, Vector3 b) => Vector3.Distance(a, b) < 0.0001f;
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
