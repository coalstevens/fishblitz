using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>Builds fixed-orientation rules from the artist's existing 32x32 slices. Never reslices the source.</summary>
public static class ShortCliffRuleTileSetup
{
    private const string Source = "Assets/Art/World/Tilemaps/Cliffs/ShortCliffGrassTop.aseprite";
    private const string DefaultDestination = "Assets/Art/World/Tilemaps/Cliffs/Tiles/ShortCliffGrassTop.asset";
    private static string Destination
    {
        get
        {
            string existing = AssetDatabase.GUIDToAssetPath("002ff40f1e4ce4149b002decda313611");
            return string.IsNullOrEmpty(existing) ? DefaultDestination : existing;
        }
    }
    private const string GrassSource = "Assets/Art/World/Tilemaps/Grass/Tiles/BasicGrass.asset";
    // N, E, S, W, NW, NE, SE, SW. 0 = don't care; 1 = this; 2 = not this.
    private static readonly Vector3Int[] Neighbors = {
        Vector3Int.up, Vector3Int.right, Vector3Int.down, Vector3Int.left,
        new Vector3Int(-1, 1), new Vector3Int(1, 1), new Vector3Int(1, -1), new Vector3Int(-1, -1)
    };

    [MenuItem("Tools/Tiles/Set Up Short Cliff Grass Top")]
    public static void Create()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Set up tiles outside Play Mode.");
        var sprites = AssetDatabase.LoadAllAssetsAtPath(Source).OfType<Sprite>().ToDictionary(sprite => sprite.name);
        // Validate everything before touching the tile. Source import settings and slices belong to the artist.
        for (int i = 2; i <= 18; i++)
            if (!sprites.TryGetValue("ShortCliffGrassTop_" + i, out var sprite)
                || sprite.rect.size != new Vector2(32, 32) || sprite.pixelsPerUnit != 32)
                throw new InvalidOperationException($"Expected existing 32x32, 32-PPU slice ShortCliffGrassTop_{i}.");
        var grassRule = GetGrassRule();
        Sprite Sprite(int index) => sprites["ShortCliffGrassTop_" + index];
        var tile = AssetDatabase.LoadAssetAtPath<RuleTile>(Destination);
        if (tile == null)
        {
            if (AssetDatabase.LoadMainAssetAtPath(Destination) != null) throw new InvalidOperationException("Destination is not a RuleTile.");
            tile = ScriptableObject.CreateInstance<RuleTile>();
            AssetDatabase.CreateAsset(tile, Destination);
        }
        Undo.RecordObject(tile, "Set up short cliff rules");
        tile.m_DefaultSprite = Sprite(7);
        tile.m_DefaultColliderType = Tile.ColliderType.Grid;
        tile.m_TilingRules.Clear();
        // Convex corners: adjacent diagonal distinguishes the two steps of each sloping corner.
        Add(tile, Sprite(2),  2, 1, 1, 2, 0, 2, 0, 0);
        Add(tile, Sprite(5),  2, 1, 1, 2, 0, 1, 0, 0);
        Add(tile, Sprite(4),  2, 2, 1, 1, 2, 0, 0, 0);
        Add(tile, Sprite(9),  2, 2, 1, 1, 1, 0, 0, 0);
        Add(tile, Sprite(15), 1, 1, 2, 2, 2, 0, 0, 0);
        Add(tile, Sprite(17), 1, 1, 2, 2, 1, 0, 0, 0);
        Add(tile, Sprite(18), 1, 2, 2, 1, 0, 2, 0, 0);
        Add(tile, Sprite(16), 1, 2, 2, 1, 0, 1, 0, 0);
        // Interior corner pieces precede fill. These were missing from the old cardinal-only rules.
        Add(tile, Sprite(6),  1, 1, 1, 1, 2, 0, 0, 0);
        Add(tile, Sprite(8),  1, 1, 1, 1, 0, 2, 0, 0);
        Add(tile, Sprite(11), 1, 1, 1, 1, 0, 0, 2, 0);
        Add(tile, Sprite(13), 1, 1, 1, 1, 0, 0, 0, 2);
        Add(tile, Sprite(3),  2, 1, 1, 1, 0, 0, 0, 0);
        Add(tile, Sprite(12), 1, 1, 2, 1, 0, 0, 0, 0);
        Add(tile, Sprite(10), 1, 1, 1, 2, 0, 0, 0, 0);
        Add(tile, Sprite(14), 1, 2, 1, 1, 0, 0, 0, 0);
        Add(tile, Sprite(7),  1, 1, 1, 1, 1, 1, 1, 1);
        var interior = tile.m_TilingRules.Last();
        // Copy the weighted sprite list verbatim, including duplicates. Keep cliff connectivity/collision.
        interior.m_Sprites = grassRule.m_Sprites.ToArray();
        interior.m_Output = grassRule.m_Output;
        interior.m_PerlinScale = grassRule.m_PerlinScale;
        interior.m_RandomTransform = grassRule.m_RandomTransform;
        tile.UpdateNeighborPositions();
        EditorUtility.SetDirty(tile);
        AssetDatabase.SaveAssetIfDirty(tile);
        Verify();
        Debug.Log("Updated ShortCliffGrassTop: cliff edges/corners with copied Basic Grass interior. Source slicing unchanged.", tile);
    }

    private static RuleTile.TilingRule GetGrassRule()
    {
        var grass = AssetDatabase.LoadAssetAtPath<RuleTile>(GrassSource);
        if (grass == null || grass.m_TilingRules.Count != 1)
            throw new InvalidOperationException("Expected Basic Grass to have one random sprite rule.");
        var rule = grass.m_TilingRules[0];
        if (rule.m_Output != RuleTile.TilingRuleOutput.OutputSprite.Random || rule.m_Neighbors.Any(value => value != 0)
            || rule.m_Sprites.Length == 0 || rule.m_Sprites.Any(sprite => sprite == null))
            throw new InvalidOperationException("Expected Basic Grass's unconditional random sprite rule.");
        return rule;
    }

    private static void Add(RuleTile tile, Sprite sprite, params int[] neighbors)
    {
        var rule = new RuleTile.TilingRule {
            m_Id = tile.m_TilingRules.Count, m_Sprites = new[] { sprite },
            m_RuleTransform = RuleTile.TilingRuleOutput.Transform.Fixed,
            m_ColliderType = Tile.ColliderType.Grid
        };
        rule.m_NeighborPositions.Clear(); // RuleTile initializes this list with eight legacy positions.
        for (int i = 0; i < neighbors.Length; i++)
        {
            if (neighbors[i] == 0) continue;
            rule.m_Neighbors.Add(neighbors[i]);
            rule.m_NeighborPositions.Add(Neighbors[i]);
        }
        tile.m_TilingRules.Add(rule);
    }

    [MenuItem("Tools/Tiles/Run Short Cliff Grass Top Checks")]
    public static void Verify()
    {
        var tile = AssetDatabase.LoadAssetAtPath<RuleTile>(Destination);
        if (tile == null || tile.m_TilingRules.Count != 17) throw new InvalidOperationException("Expected seventeen cliff rules.");
        foreach (var rule in tile.m_TilingRules.Take(16))
            if (rule.m_Sprites.Length != 1 || rule.m_Sprites[0] == null
                || rule.m_Sprites[0].pixelsPerUnit != 32 || rule.m_Sprites[0].rect.size != new Vector2(32, 32)
                || AssetDatabase.GetAssetPath(rule.m_Sprites[0]) != Source
                || rule.m_RuleTransform != RuleTile.TilingRuleOutput.Transform.Fixed)
                throw new InvalidOperationException("Invalid cliff sprite, size, PPU, source or orientation.");
        if (tile.m_TilingRules.Take(16).Select(rule => rule.m_Sprites[0].name).Distinct().Count() != 16)
            throw new InvalidOperationException("Each authored edge/corner slice must have its own rule.");
        var grassRule = GetGrassRule();
        var interior = tile.m_TilingRules.Last();
        if (!interior.m_Sprites.SequenceEqual(grassRule.m_Sprites) || interior.m_Output != grassRule.m_Output
            || interior.m_PerlinScale != grassRule.m_PerlinScale || interior.m_RandomTransform != grassRule.m_RandomTransform
            || interior.m_RuleTransform != RuleTile.TilingRuleOutput.Transform.Fixed
            || interior.m_ColliderType != Tile.ColliderType.Grid
            || !interior.m_NeighborPositions.SequenceEqual(Neighbors) || interior.m_Neighbors.Count != 8
            || interior.m_Neighbors.Any(value => value != 1))
            throw new InvalidOperationException("Interior must copy Basic Grass visuals while preserving cliff neighbors/collision.");
        var root = new GameObject("Short cliff rule checks") { hideFlags = HideFlags.HideAndDontSave };
        root.AddComponent<Grid>();
        var mapObject = new GameObject("Tilemap") { hideFlags = HideFlags.HideAndDontSave };
        mapObject.transform.SetParent(root.transform, false);
        var map = mapObject.AddComponent<Tilemap>();
        try
        {
            // Bottom to top: the authored silhouette exercises all edges/corners; 7 now means Basic Grass interior.
            CheckShape(map, tile, new[] {
                new[] { 15, 16, 0, 17, 18 }, new[] { 10, 11, 12, 13, 14 },
                new[] { 5, 6, 7, 8, 9 }, new[] { 0, 2, 3, 4, 0 }
            });
            CheckShape(map, tile, new[] { new[] { 15, 12, 18 }, new[] { 10, 7, 14 }, new[] { 2, 3, 4 } });
            // Exercise every 8-neighbor configuration; unsupported thin shapes must retain the fill fallback.
            for (int mask = 0; mask < 256; mask++)
            {
                map.ClearAllTiles();
                map.SetTile(Vector3Int.zero, tile);
                for (int i = 0; i < Neighbors.Length; i++)
                    if ((mask & (1 << i)) != 0) map.SetTile(Neighbors[i], tile);
                map.RefreshAllTiles();
                if (map.GetSprite(Vector3Int.zero) == null || map.GetTransformMatrix(Vector3Int.zero) != Matrix4x4.identity
                    || map.GetColliderType(Vector3Int.zero) != Tile.ColliderType.Grid)
                    throw new InvalidOperationException($"Invalid cliff output for neighbor mask {mask}.");
                int cardinals = mask & 15;
                bool unsupported = cardinals == 0 || cardinals == 1 || cardinals == 2 || cardinals == 4
                    || cardinals == 8 || cardinals == 5 || cardinals == 10;
                if (unsupported && map.GetSprite(Vector3Int.zero).name != "ShortCliffGrassTop_7")
                    throw new InvalidOperationException($"Missing fill fallback for neighbor mask {mask}.");
                if (mask == 255) CheckGrassOutput(map, Vector3Int.zero);
            }
            map.ClearAllTiles();
            for (int y = -5; y <= 5; y++) for (int x = -5; x <= 5; x++) map.SetTile(new Vector3Int(x, y), tile);
            map.RefreshAllTiles();
            for (int y = -4; y <= 4; y++) for (int x = -4; x <= 4; x++) CheckGrassOutput(map, new Vector3Int(x, y));
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
        Debug.Log("Short cliff checks passed: 16 cliff pieces, Basic Grass interior, authored silhouette, rectangle, 256 neighbor configurations, and 81 grass samples.");
    }

    private static void CheckShape(Tilemap map, RuleTile tile, int[][] expected)
    {
        map.ClearAllTiles();
        for (int y = 0; y < expected.Length; y++) for (int x = 0; x < expected[y].Length; x++)
            if (expected[y][x] != 0) map.SetTile(new Vector3Int(x, y), tile);
        map.RefreshAllTiles();
        for (int y = 0; y < expected.Length; y++) for (int x = 0; x < expected[y].Length; x++)
        {
            if (expected[y][x] == 7) CheckGrassOutput(map, new Vector3Int(x, y));
            else if (expected[y][x] != 0 && map.GetSprite(new Vector3Int(x, y))?.name != "ShortCliffGrassTop_" + expected[y][x])
                throw new InvalidOperationException($"Cliff rule mismatch at {x},{y}; expected slice {expected[y][x]}.");
        }
    }

    private static void CheckGrassOutput(Tilemap map, Vector3Int position)
    {
        var cliff = map.GetTile(position);
        var actual = map.GetSprite(position);
        try
        {
            map.SetTile(position, AssetDatabase.LoadAssetAtPath<RuleTile>(GrassSource));
            map.RefreshAllTiles();
            if (actual != map.GetSprite(position))
                throw new InvalidOperationException($"Cliff interior differs from Basic Grass at {position}.");
        }
        finally
        {
            map.SetTile(position, cliff);
            map.RefreshAllTiles();
        }
    }
}
