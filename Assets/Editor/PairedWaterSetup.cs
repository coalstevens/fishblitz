using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

/// <summary>Recovery only. The generated-atlas experiment and its automatic synchronizer are retired.</summary>
public static class PairedWaterSetup
{
    private const string ScenePath = "Assets/Scenes/LoggersRest.unity";
    private const string BackupName = "Full (Before Paired Water)";
    private const string CompanionName = "Banks (Paired)";
    private const string GeneratedWaterPath = "Assets/Art/World/Tilemaps/Water/Tiles/Paired Full Water.asset";

    [MenuItem("Tools/Tiles/Restore Original Water In LoggersRest")]
    public static void RestoreOriginalWater()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Restore outside Play Mode.");
        var scene = SceneManager.GetSceneByPath(ScenePath);
        if (!scene.IsValid() || !scene.isLoaded)
            throw new InvalidOperationException("Open LoggersRest first. No scene was changed.");
        var target = FindWater(scene);
        var backupTransform = target.transform.parent.Find(BackupName);
        var backup = backupTransform != null ? backupTransform.GetComponent<Tilemap>() : null;
        var companion = target.transform.parent.Find(CompanionName);
        if (backupTransform != null && backup == null)
            throw new InvalidOperationException("The original-water backup has no Tilemap; refusing to guess.");

        if (backup != null)
        {
            if (UsesGeneratedWater(backup))
                throw new InvalidOperationException("Backup also contains generated water. No changes made.");
            if (!EditorUtility.DisplayDialog("Restore original water?",
                    "Restore River/Full from the pre-experiment backup and remove only Banks (Paired). " +
                    "Water painting done after setup will be replaced. Other layers, scene objects and palettes stay untouched. " +
                    "The backup stays inactive; restoration supports Undo and does not save the scene.", "Restore", "Cancel")) return;
            Restore(target, backup, companion);
            return;
        }

        // The experiment may never have been saved. Do not reopen/revert the active scene:
        // doing so would discard unrelated unsaved work.
        if (!UsesGeneratedWater(target))
        {
            if (companion != null)
                throw new InvalidOperationException("Full has no generated water, but a companion exists without a backup. No changes made.");
            Debug.Log("River/Full contains no experimental water and no experimental companion is present. Nothing to restore.", target);
            return;
        }
        if (!EditorUtility.DisplayDialog("Restore saved water only?",
                "No pre-experiment backup exists. Restore ONLY River/Full from the saved LoggersRest scene? " +
                "Unsaved changes to that tilemap will be replaced; other scene objects/layers are preserved. " +
                "Restoration supports Undo and will not save the scene.", "Restore Saved Water", "Cancel")) return;

        var saved = EditorSceneManager.OpenPreviewScene(ScenePath);
        try
        {
            var original = FindWater(saved);
            if (UsesGeneratedWater(original))
                throw new InvalidOperationException("Saved Full also contains generated water. Refusing to overwrite anything.");
            Restore(target, original, companion);
        }
        finally { EditorSceneManager.ClosePreviewScene(saved); }
    }

    private static Tilemap FindWater(Scene scene)
    {
        var candidates = scene.GetRootGameObjects()
            .SelectMany(g => g.GetComponentsInChildren<Tilemap>(true))
            .Where(m => m.name == "Full" && m.transform.parent != null && m.transform.parent.name == "River")
            .ToArray();
        if (candidates.Length != 1)
            throw new InvalidOperationException("Expected exactly one River/Full Tilemap. No changes made.");
        return candidates[0];
    }

    private static bool UsesGeneratedWater(Tilemap map)
    {
        var tiles = new TileBase[map.GetUsedTilesCount()];
        map.GetUsedTilesNonAlloc(tiles);
        return tiles.Any(tile => tile != null && AssetDatabase.GetAssetPath(tile) == GeneratedWaterPath);
    }

    private static void Restore(Tilemap target, Tilemap original, Transform companion)
    {
        // Snapshot before touching the live map. Preserve actual authored tiles, per-cell transforms,
        // colors, flags and collider overrides rather than recreating a shoreline from occupancy.
        var changes = new List<TileChangeData>();
        var flags = new List<TileFlags>();
        var colliders = new List<Tile.ColliderType>();
        foreach (var position in original.cellBounds.allPositionsWithin)
        {
            var tile = original.GetTile(position);
            if (tile == null) continue;
            changes.Add(new TileChangeData(position, tile, original.GetColor(position), original.GetTransformMatrix(position)));
            flags.Add(original.GetTileFlags(position));
            colliders.Add(original.GetColliderType(position));
        }
        if (changes.Count == 0)
            throw new InvalidOperationException("Original water is empty. Refusing to replace the live painting.");

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Restore original LoggersRest water");
        Undo.RegisterCompleteObjectUndo(target, "Restore original water painting");
        target.ClearAllTiles();
        target.color = original.color;
        target.tileAnchor = original.tileAnchor;
        target.orientation = original.orientation;
        target.orientationMatrix = original.orientationMatrix;
        target.animationFrameRate = original.animationFrameRate;
        target.SetTiles(changes.ToArray(), true);
        for (int i = 0; i < changes.Count; i++)
        {
            target.SetTileFlags(changes[i].position, TileFlags.None);
            target.SetColliderType(changes[i].position, colliders[i]);
            target.SetTileFlags(changes[i].position, flags[i]);
        }
        target.origin = original.origin;
        target.size = original.size;
        target.RefreshAllTiles();

        // Keep the companion until restoration has been checked. Failures leave the backup intact,
        // and the live map's restoration remains undoable as one operation.
        for (int i = 0; i < changes.Count; i++)
        {
            var cell = changes[i];
            if (target.GetTile(cell.position) != cell.tile
                || target.GetColor(cell.position) != cell.color
                || target.GetTransformMatrix(cell.position) != cell.transform
                || target.GetTileFlags(cell.position) != flags[i]
                || target.GetColliderType(cell.position) != colliders[i])
                throw new InvalidOperationException("Water restore verification failed at " + cell.position + ". Undo restoration; backup was preserved.");
        }
        if (companion != null) Undo.DestroyObjectImmediate(companion.gameObject);
        Undo.CollapseUndoOperations(group);
        EditorSceneManager.MarkSceneDirty(target.gameObject.scene);
        Selection.activeObject = target.gameObject;
        Debug.Log($"Restored {changes.Count} authored water cells and removed the generated companion. " +
                  "Original Full object/references, material and collider component retained; other scene objects and palettes unchanged. " +
                  "Inspect before saving. No generated assets or source sprites were modified.", target);
    }
}
