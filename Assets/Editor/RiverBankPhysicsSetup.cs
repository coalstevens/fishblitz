using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.U2D.Aseprite;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>Persists native shoreline physics as Sprite Editor outlines; never replaces custom outlines.</summary>
public static class RiverBankPhysicsSetup
{
    [MenuItem("Tools/Tiles/Generate Missing RiverBank Physics Outlines")]
    public static void Generate()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || RiverBankSetup.IsRefreshingSourceSlices)
            throw new InvalidOperationException("Generate outside Play Mode and source refresh.");
        var importer = GetImporter();
        if (!importer.generatePhysicsShape)
            throw new InvalidOperationException("Enable native RiverBank physics generation before saving its outlines.");
        var provider = (ISpriteEditorDataProvider)importer;
        provider.InitSpriteEditorDataProvider();
        var physics = provider.GetDataProvider<ISpritePhysicsOutlineDataProvider>();
        var rects = provider.GetSpriteRects();
        var sprites = ShorelineSprites();
        var identities = sprites.ToDictionary(s => s.name, s => GlobalObjectId.GetGlobalObjectIdSlow(s));
        var original = sprites.ToDictionary(s => s.name, ReadNativeOutline);
        var previous = rects.ToDictionary(r => r.name, r => physics.GetOutlines(r.spriteID));
        var pending = new Dictionary<GUID, List<Vector2[]>>();
        foreach (var sprite in sprites)
        {
            var rect = rects.Single(r => r.name == sprite.name);
            var existing = previous[rect.name];
            if (existing != null && existing.Count > 0) continue;
            // Native reads are pivot-relative local units; provider outlines are centered pixels.
            var centered = original[sprite.name].Select(path =>
                path.Select(point => point * sprite.pixelsPerUnit + sprite.pivot - sprite.rect.size * .5f).ToArray()).ToList();
            if (centered.Count == 0 || centered.Any(path => path.Length < 3))
                throw new InvalidOperationException("Missing valid native shoreline physics: " + sprite.name);
            pending.Add(rect.spriteID, centered);
        }
        if (pending.Count > 0)
        {
            // Validate every candidate before changing the importer. No reslicing or rule asset writes.
            Undo.RecordObject(importer, "Generate missing RiverBank physics outlines");
            foreach (var pair in pending) physics.SetOutlines(pair.Key, pair.Value);
            EditorUtility.SetDirty(importer);
            AssetDatabase.WriteImportSettingsIfDirty(RiverBankSetup.Source);
            AssetDatabase.ImportAsset(RiverBankSetup.Source, ImportAssetOptions.ForceUpdate);
        }
        var updatedProvider = (ISpriteEditorDataProvider)GetImporter();
        updatedProvider.InitSpriteEditorDataProvider();
        var updatedRects = updatedProvider.GetSpriteRects();
        var updatedPhysics = updatedProvider.GetDataProvider<ISpritePhysicsOutlineDataProvider>();
        if (rects.Length != updatedRects.Length || rects.Any(before => !updatedRects.Any(after =>
                before.name == after.name && before.spriteID == after.spriteID && before.rect == after.rect
                && before.pivot == after.pivot && before.alignment == after.alignment)))
            throw new InvalidOperationException("Physics generation changed slice identity or geometry.");
        foreach (var rect in updatedRects)
        {
            if (!pending.ContainsKey(rect.spriteID) && !Same(previous[rect.name], updatedPhysics.GetOutlines(rect.spriteID)))
                throw new InvalidOperationException("Physics generation changed an existing outline: " + rect.name);
        }
        foreach (var sprite in ShorelineSprites())
        {
            if (!GlobalObjectId.GetGlobalObjectIdSlow(sprite).Equals(identities[sprite.name])
                || !Same(original[sprite.name], ReadNativeOutline(sprite)))
                throw new InvalidOperationException("Physics round trip changed a sprite's identity or collider: " + sprite.name);
        }
        Verify();
        RiverBankAuthoringRefresh.RefreshAll();
        Debug.Log($"RiverBank: saved {pending.Count} missing shoreline physics outlines; retained {sprites.Length - pending.Count} existing outlines. Sprite IDs, native collider geometry, rules and scene painting unchanged.");
    }

    [MenuItem("Tools/Tiles/Check RiverBank Saved Physics Outlines")]
    public static void Verify()
    {
        var provider = (ISpriteEditorDataProvider)GetImporter();
        provider.InitSpriteEditorDataProvider();
        var physics = provider.GetDataProvider<ISpritePhysicsOutlineDataProvider>();
        var rects = provider.GetSpriteRects().ToDictionary(r => r.name);
        var sprites = ShorelineSprites();
        foreach (var sprite in sprites)
        {
            var paths = physics.GetOutlines(rects[sprite.name].spriteID);
            if (paths == null || paths.Count == 0 || paths.Any(path => path.Length < 3
                || path.Any(point => float.IsNaN(point.x) || float.IsNaN(point.y)
                    || float.IsInfinity(point.x) || float.IsInfinity(point.y))))
                throw new InvalidOperationException("Missing/invalid saved physics outline: " + sprite.name);
            var native = paths.Select(path => path.Select(point =>
                (point + sprite.rect.size * .5f - sprite.pivot) / sprite.pixelsPerUnit).ToArray()).ToList();
            if (!Same(native, ReadNativeOutline(sprite)))
                throw new InvalidOperationException("Saved/native physics coordinate mismatch: " + sprite.name);
        }
        Debug.Log($"RiverBank saved physics checks passed for {sprites.Length} used shoreline sprites.");
    }

    internal static AsepriteImporter GetImporter()
    {
        var importer = AssetImporter.GetAtPath(RiverBankSetup.Source) as AsepriteImporter;
        if (importer == null || importer.importMode != FileImportModes.SpriteSheet)
            throw new InvalidOperationException("Expected RiverBank SpriteSheet importer; set up source slices first.");
        return importer;
    }

    internal static Sprite[] ShorelineSprites()
    {
        var rules = AssetDatabase.LoadAssetAtPath<RiverBankRuleTile>(RiverBankSetup.RulesPath);
        if (rules == null) throw new InvalidOperationException("Set up RiverBank rules first.");
        var sprites = rules.Variants.Where(v => v.Key != "Interior")
            .SelectMany(v => new[] {v.Grass, v.Dirt, v.Water}).Where(tile => tile != null)
            .Select(tile => tile as Tile).ToArray();
        if (sprites.Length == 0 || sprites.Any(tile => tile == null || tile.sprite == null
            || tile.colliderType != Tile.ColliderType.Sprite
            || AssetDatabase.GetAssetPath(tile.sprite) != RiverBankSetup.Source
            || !tile.sprite.name.StartsWith("RiverBank_", StringComparison.Ordinal)
            || tile.sprite.rect.size != new Vector2(32, 32) || tile.sprite.pixelsPerUnit != 32))
            throw new InvalidOperationException("Expected existing RiverBank-owned 32x32 shoreline sprite tiles.");
        return sprites.Select(tile => tile.sprite).Distinct().OrderBy(sprite => sprite.name).ToArray();
    }

    private static List<Vector2[]> ReadNativeOutline(Sprite sprite)
    {
        var result = new List<Vector2[]>();
        for (int i = 0; i < sprite.GetPhysicsOutlineCount(); i++)
        {
            var points = new List<Vector2>();
            sprite.GetPhysicsOutline(i, points);
            result.Add(points.ToArray());
        }
        return result;
    }

    internal static bool Same(List<Vector2[]> a, List<Vector2[]> b)
    {
        if (a == null || a.Count == 0) return b == null || b.Count == 0;
        if (b == null || a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i].Length != b[i].Length) return false;
            for (int j = 0; j < a[i].Length; j++)
                if ((a[i][j] - b[i][j]).sqrMagnitude > .000001f) return false;
        }
        return true;
    }
}
