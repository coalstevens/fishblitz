using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>Extrudes the short-cliff topology down three cells, using existing artist-owned slices.</summary>
public static class CliffGrassRuleTileSetup
{
    private const string Source = "Assets/Art/World/Tilemaps/Cliffs/CliffGrassTop.aseprite";
    private const string Destination = "Assets/Art/World/Tilemaps/Cliffs/Tiles/CliffGrassTop.asset";
    private const string GrassSource = "Assets/Art/World/Tilemaps/Grass/Tiles/BasicGrass.asset";
    private static readonly Vector3Int[] Neighbors = {
        Vector3Int.up, Vector3Int.right, Vector3Int.down, Vector3Int.left,
        new Vector3Int(-1, 1), new Vector3Int(1, 1), new Vector3Int(1, -1), new Vector3Int(-1, -1)
    };
    // N E S W NW NE SE SW; same logical topology as ShortCliffRuleTileSetup.
    private static readonly int[][] Patterns = {
        new[] {2,1,1,2,0,2,0,0}, new[] {2,1,1,2,0,1,0,0},
        new[] {2,2,1,1,2,0,0,0}, new[] {2,2,1,1,1,0,0,0},
        new[] {1,1,2,2,2,0,0,0}, new[] {1,1,2,2,1,0,0,0},
        new[] {1,2,2,1,0,2,0,0}, new[] {1,2,2,1,0,1,0,0},
        new[] {1,1,1,1,2,0,0,0}, new[] {1,1,1,1,0,2,0,0},
        new[] {1,1,1,1,0,0,2,0}, new[] {1,1,1,1,0,0,0,2},
        new[] {2,1,1,1,0,0,0,0}, new[] {1,1,2,1,0,0,0,0},
        new[] {1,1,1,2,0,0,0,0}, new[] {1,2,1,1,0,0,0,0},
        new[] {1,1,1,1,1,1,1,1}
    };
    private static readonly int[] UpperSprites = {28,26,27,30,6,9,10,7,32,29,1,3,31,2,0,4,-1};
    private static readonly int[] BottomPatterns = {4,5,6,7,13};
    private static readonly int[][] FaceSprites = {
        new[] {22,16,11}, new[] {24,19,14}, new[] {25,20,15},
        new[] {23,17,12}, new[] {18,13,8}
    };

    [MenuItem("Tools/Tiles/Set Up Cliff Grass Top")]
    public static void Create()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Set up tiles outside Play Mode.");
        var sprites = AssetDatabase.LoadAllAssetsAtPath(Source).OfType<Sprite>().ToDictionary(s => s.name);
        foreach (int index in UpperSprites.Where(i => i >= 0).Concat(FaceSprites.SelectMany(row => row)).Distinct())
            if (!sprites.TryGetValue("CliffGrassTop_" + index, out var sprite)
                || sprite.rect.size != new Vector2(32, 32) || sprite.pixelsPerUnit != 32)
                throw new InvalidOperationException($"Expected existing 32x32, 32-PPU slice CliffGrassTop_{index}.");
        var grass = GetGrassRule();
        var tile = AssetDatabase.LoadAssetAtPath<RuleTile>(Destination);
        if (tile == null && AssetDatabase.LoadMainAssetAtPath(Destination) != null)
            throw new InvalidOperationException("Destination is not a RuleTile.");
        // Build in memory first: failed validation must not clear an existing tile.
        var generated = ScriptableObject.CreateInstance<RuleTile>();
        try
        {
            Sprite Sprite(int index) => sprites["CliffGrassTop_" + index];
            generated.m_DefaultSprite = Sprite(2); // Unsupported thin shapes: grass/cap, not a detached face.
            generated.m_DefaultColliderType = Tile.ColliderType.Grid;
            // Lower three rows: identify the column's first empty cell, then classify its bottom outline.
            for (int depth = 0; depth < 3; depth++)
            for (int shape = 0; shape < BottomPatterns.Length; shape++)
            {
                var conditions = new Dictionary<Vector3Int, int>();
                bool valid = true;
                for (int y = -depth; y <= 3 - depth; y++)
                    valid &= Require(conditions, new Vector3Int(0, y), 1);
                for (int n = 0; n < Neighbors.Length; n++)
                    if (Patterns[BottomPatterns[shape]][n] != 0)
                        valid &= Require(conditions, Neighbors[n] + Vector3Int.down * depth, Patterns[BottomPatterns[shape]][n]);
                if (valid) Add(generated, Sprite(FaceSprites[shape][depth]), conditions, null);
            }
            // A virtual grass cell exists only when all four painted cells beneath/including it exist.
            // Expanding NOT(AND) into disjoint native RuleTile rules avoids any custom runtime class.
            for (int pattern = 0; pattern < Patterns.Length; pattern++)
            {
                var conditions = new Dictionary<Vector3Int, int>();
                for (int y = 0; y < 4; y++) Require(conditions, Vector3Int.down * y, 1);
                Expand(generated, UpperSprites[pattern] < 0 ? null : Sprite(UpperSprites[pattern]),
                    grass, Patterns[pattern], 0, conditions);
            }
            generated.UpdateNeighborPositions();
            if (tile == null)
            {
                tile = ScriptableObject.CreateInstance<RuleTile>();
                AssetDatabase.CreateAsset(tile, Destination);
                Undo.RegisterCreatedObjectUndo(tile, "Create cliff grass rules");
            }
            else Undo.RecordObject(tile, "Set up cliff grass rules");
            EditorUtility.CopySerialized(generated, tile);
            tile.name = "CliffGrassTop";
            tile.UpdateNeighborPositions();
            EditorUtility.SetDirty(tile);
            AssetDatabase.SaveAssetIfDirty(tile);
        }
        finally { UnityEngine.Object.DestroyImmediate(generated); }
        Verify();
        Debug.Log("Created CliffGrassTop: one-row top, four-row face, extended corner tips, Basic Grass interior. Source and scenes unchanged.", tile);
    }

    private static RuleTile.TilingRule GetGrassRule()
    {
        var tile = AssetDatabase.LoadAssetAtPath<RuleTile>(GrassSource);
        if (tile == null || tile.m_TilingRules.Count != 1)
            throw new InvalidOperationException("Expected Basic Grass with one random rule.");
        var rule = tile.m_TilingRules[0];
        if (rule.m_Output != RuleTile.TilingRuleOutput.OutputSprite.Random || rule.m_Neighbors.Any(n => n != 0)
            || rule.m_Sprites.Length == 0 || rule.m_Sprites.Any(s => s == null))
            throw new InvalidOperationException("Expected an unconditional, nonempty Basic Grass random rule.");
        return rule;
    }

    private static bool Require(Dictionary<Vector3Int, int> conditions, Vector3Int position, int value)
    {
        if (conditions.TryGetValue(position, out int previous)) return previous == value;
        conditions.Add(position, value);
        return true;
    }

    private static void Expand(RuleTile tile, Sprite sprite, RuleTile.TilingRule grass, int[] pattern,
        int neighbor, Dictionary<Vector3Int, int> conditions)
    {
        if (neighbor == Neighbors.Length) { Add(tile, sprite, conditions, grass); return; }
        int value = pattern[neighbor];
        if (value == 0) { Expand(tile, sprite, grass, pattern, neighbor + 1, conditions); return; }
        if (value == 1)
        {
            var next = new Dictionary<Vector3Int, int>(conditions);
            for (int y = 0; y < 4; y++)
                if (!Require(next, Neighbors[neighbor] + Vector3Int.down * y, 1)) return;
            Expand(tile, sprite, grass, pattern, neighbor + 1, next);
            return;
        }
        // First absent cell in the four-cell column; preceding cells must be present.
        var prefix = new Dictionary<Vector3Int, int>(conditions);
        for (int y = 0; y < 4; y++)
        {
            var position = Neighbors[neighbor] + Vector3Int.down * y;
            var next = new Dictionary<Vector3Int, int>(prefix);
            if (Require(next, position, 2)) Expand(tile, sprite, grass, pattern, neighbor + 1, next);
            if (!Require(prefix, position, 1)) break;
        }
    }

    private static void Add(RuleTile tile, Sprite sprite, Dictionary<Vector3Int, int> conditions, RuleTile.TilingRule grass)
    {
        var rule = new RuleTile.TilingRule {
            m_Id = tile.m_TilingRules.Count, m_Sprites = sprite != null ? new[] {sprite} : grass.m_Sprites.ToArray(),
            m_Output = sprite != null ? RuleTile.TilingRuleOutput.OutputSprite.Single : grass.m_Output,
            m_PerlinScale = sprite != null ? 0.5f : grass.m_PerlinScale,
            m_RandomTransform = sprite != null ? RuleTile.TilingRuleOutput.Transform.Fixed : grass.m_RandomTransform,
            m_RuleTransform = RuleTile.TilingRuleOutput.Transform.Fixed, m_ColliderType = Tile.ColliderType.Grid
        };
        rule.m_NeighborPositions.Clear();
        foreach (var condition in conditions)
        {
            if (condition.Key == Vector3Int.zero) continue; // The queried cell is necessarily this tile.
            rule.m_NeighborPositions.Add(condition.Key);
            rule.m_Neighbors.Add(condition.Value);
        }
        tile.m_TilingRules.Add(rule);
    }

    [MenuItem("Tools/Tiles/Run Cliff Grass Top Checks")]
    public static void Verify()
    {
        var tile = AssetDatabase.LoadAssetAtPath<RuleTile>(Destination);
        if (tile == null || tile.m_TilingRules.Count == 0) throw new InvalidOperationException("Set up CliffGrassTop first.");
        foreach (var rule in tile.m_TilingRules)
            if (rule.m_RuleTransform != RuleTile.TilingRuleOutput.Transform.Fixed
                || rule.m_ColliderType != Tile.ColliderType.Grid || rule.m_Sprites.Any(s => s == null)
                || rule.m_Neighbors.Count != rule.m_NeighborPositions.Count)
                throw new InvalidOperationException("Invalid cliff rule.");
        var root = new GameObject("Cliff grass checks", typeof(Grid)) { hideFlags = HideFlags.HideAndDontSave };
        var child = new GameObject("Tilemap", typeof(Tilemap)) { hideFlags = HideFlags.HideAndDontSave };
        child.transform.SetParent(root.transform, false);
        var map = child.GetComponent<Tilemap>();
        try
        {
            // Bottom to top; -1 = copied Basic Grass. Extra corner row is intentional.
            CheckShape(map, tile, new[] {
                new[] {22,23,-2,24,25}, new[] {16,17,18,19,20},
                new[] {11,12,13,14,15}, new[] {6,7,8,9,10},
                new[] {0,1,2,3,4}, new[] {26,32,-1,29,30}, new[] {-2,28,31,27,-2}
            });
            for (int height = 5; height <= 10; height++)
            {
                var rows = new int[height][];
                rows[0] = new[] {22,18,18,18,25};
                rows[1] = new[] {16,13,13,13,20};
                rows[2] = new[] {11,8,8,8,15};
                rows[3] = new[] {6,2,2,2,10};
                for (int y = 4; y < height - 1; y++) rows[y] = new[] {0,-1,-1,-1,4};
                rows[height - 1] = new[] {28,31,31,31,27};
                CheckShape(map, tile, rows);
            }
            for (int height = 1; height <= 3; height++)
            {
                map.ClearAllTiles();
                for (int y = 0; y < height; y++) for (int x = 0; x < 5; x++) map.SetTile(new Vector3Int(x,y), tile);
                map.RefreshAllTiles();
                for (int y = 0; y < height; y++) for (int x = 0; x < 5; x++) CheckSprite(map, new Vector3Int(x,y), 2);
            }
            // Incremental repaint must refresh the remote face/cap, not just immediate neighbors.
            map.ClearAllTiles();
            for (int y = 0; y < 8; y++) for (int x = 0; x < 5; x++) map.SetTile(new Vector3Int(x,y), tile);
            map.RefreshAllTiles();
            map.SetTile(new Vector3Int(2,0), null);
            CheckSprite(map, new Vector3Int(2,4), 2);
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
        Debug.Log($"CliffGrassTop checks passed ({tile.m_TilingRules.Count} native rules): authored silhouette, six rectangles, thin fallback, copied grass, remote refresh.");
    }

    private static void CheckShape(Tilemap map, RuleTile tile, int[][] expected)
    {
        map.ClearAllTiles();
        for (int y = 0; y < expected.Length; y++) for (int x = 0; x < expected[y].Length; x++)
            if (expected[y][x] != -2) map.SetTile(new Vector3Int(x,y), tile);
        map.RefreshAllTiles();
        for (int y = 0; y < expected.Length; y++) for (int x = 0; x < expected[y].Length; x++)
        {
            var position = new Vector3Int(x,y);
            if (expected[y][x] == -2) continue;
            if (expected[y][x] >= 0) CheckSprite(map, position, expected[y][x]);
            else
            {
                var actual = map.GetSprite(position);
                map.SetTile(position, AssetDatabase.LoadAssetAtPath<RuleTile>(GrassSource));
                map.RefreshAllTiles();
                bool matches = actual == map.GetSprite(position);
                map.SetTile(position, tile);
                map.RefreshAllTiles();
                if (!matches) throw new InvalidOperationException($"Grass mismatch at {position}.");
            }
            if (map.GetTransformMatrix(position) != Matrix4x4.identity || map.GetColliderType(position) != Tile.ColliderType.Grid)
                throw new InvalidOperationException($"Invalid transform/collision at {position}.");
        }
    }

    private static void CheckSprite(Tilemap map, Vector3Int position, int index)
    {
        string actual = map.GetSprite(position)?.name;
        if (actual != "CliffGrassTop_" + index)
            throw new InvalidOperationException($"Cliff mismatch at {position}: expected _{index}, got {actual}.");
    }
}
