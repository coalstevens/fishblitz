using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>Cliff ribbons, not whole opaque ground tiles. Coordinates follow the authored source grid.</summary>
public static class RiverBankCliffPhysicsSetup
{
    private const float HalfWidth = 2f; // Four pixels across; cosmetic rocks/ragged edges remain nonblocking.

    // Top-left pixel coordinates. Shared border crossings: left-grass x=12, right-grass x=20,
    // top-grass y=14, bottom-grass y=22. Extend and clip strokes for gap-free tile-edge crossings.
    private static Dictionary<string, Vector2[]> Centerlines()
    {
        var result = new Dictionary<string, Vector2[]>();
        void Add(string keys, params float[] xy)
        {
            var points = Enumerable.Range(0, xy.Length / 2).Select(i => new Vector2(xy[i * 2], xy[i * 2 + 1])).ToArray();
            foreach (string key in keys.Split(' ')) result.Add(key, points);
        }
        Add("1_1", 20,32, 20,26, 24,22, 32,22);
        Add("2_2", 12,0, 12,10, 8,14, 0,14);
        Add("4_3", 0,22, 8,22, 12,26, 12,32);
        Add("3_4", 20,0, 20,10, 24,14, 32,14);
        Add("3_1 4_1", 0,22, 32,22);
        Add("4_7", 0,14, 32,14);
        Add("1_6 5_3", 20,0, 20,32);
        Add("7_3 2_4", 12,0, 12,32);
        Add("5_2", 0,14, 14,14, 20,20, 20,32);
        Add("5_4", 20,0, 20,14, 12,22, 0,22);
        Add("6_4", 32,14, 20,14, 12,22, 12,32);
        Add("2_5", 12,0, 12,14, 20,22, 32,22);
        Add("9_0 8_1", 12,32, 32,14);
        Add("10_0 11_1", 0,14, 20,32);
        Add("9_1", 0,14, 12,0);
        Add("10_1", 20,0, 32,14);
        Add("8_2 9_3", 12,0, 32,22);
        Add("9_2", 0,22, 12,32);
        Add("10_2", 20,32, 32,22);
        Add("11_2 10_3", 0,22, 20,0);
        return result;
    }

    [MenuItem("Tools/Tiles/Set Up RiverBank Cliff Physics")]
    public static void Generate()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || RiverBankSetup.IsRefreshingSourceSlices)
            throw new InvalidOperationException("Set up cliff physics outside Play Mode and source refresh.");
        var importer = RiverBankPhysicsSetup.GetImporter();
        var provider = (ISpriteEditorDataProvider)importer;
        provider.InitSpriteEditorDataProvider();
        var physics = provider.GetDataProvider<ISpritePhysicsOutlineDataProvider>();
        var rects = provider.GetSpriteRects();
        var before = rects.ToDictionary(r => r.name, r => physics.GetOutlines(r.spriteID));
        var identities = RiverBankPhysicsSetup.ShorelineSprites().ToDictionary(s => s.name,
            s => GlobalObjectId.GetGlobalObjectIdSlow(s));
        var shapes = Centerlines().ToDictionary(pair => pair.Key, pair => Ribbon(pair.Value));
        var rules = AssetDatabase.LoadAssetAtPath<RiverBankRuleTile>(RiverBankSetup.RulesPath);
        var expected = GroundSprites(rules).ToDictionary(pair => pair.Sprite.name,
            pair => shapes.TryGetValue(pair.Key, out var shape) ? new List<Vector2[]> {shape}
                : throw new InvalidOperationException("No authored cliff shape for RiverBank key: " + pair.Key));
        var pending = rects.Where(r => expected.TryGetValue(r.name, out var outline)
            && !RiverBankPhysicsSetup.Same(before[r.name], outline)).ToArray();
        if (pending.Length > 0)
        {
            Undo.RecordObject(importer, "Set up RiverBank cliff-only physics");
            foreach (var rect in pending) physics.SetOutlines(rect.spriteID, expected[rect.name]);
            EditorUtility.SetDirty(importer);
            AssetDatabase.WriteImportSettingsIfDirty(RiverBankSetup.Source);
            AssetDatabase.ImportAsset(RiverBankSetup.Source, ImportAssetOptions.ForceUpdate);
        }
        provider = (ISpriteEditorDataProvider)RiverBankPhysicsSetup.GetImporter();
        provider.InitSpriteEditorDataProvider();
        physics = provider.GetDataProvider<ISpritePhysicsOutlineDataProvider>();
        var after = provider.GetSpriteRects();
        if (rects.Length != after.Length || rects.Any(a => !after.Any(b => a.name == b.name
            && a.spriteID == b.spriteID && a.rect == b.rect && a.pivot == b.pivot && a.alignment == b.alignment)))
            throw new InvalidOperationException("Cliff physics changed slice identity or geometry.");
        foreach (var rect in after.Where(r => !expected.ContainsKey(r.name)))
            if (!RiverBankPhysicsSetup.Same(before[rect.name], physics.GetOutlines(rect.spriteID)))
                throw new InvalidOperationException("Cliff physics changed non-ground physics: " + rect.name);
        foreach (var sprite in RiverBankPhysicsSetup.ShorelineSprites())
            if (!identities[sprite.name].Equals(GlobalObjectId.GetGlobalObjectIdSlow(sprite)))
                throw new InvalidOperationException("Cliff physics changed sprite identity: " + sprite.name);
        Verify();
        RiverBankAuthoringRefresh.RefreshAll();
        Debug.Log($"RiverBank: replaced {pending.Length} ground outlines with shared four-pixel cliff ribbons. Flat Grass/Dirt remains walkable; water, interiors, rules and painting unchanged.");
    }

    [MenuItem("Tools/Tiles/Check RiverBank Cliff Physics")]
    public static void Verify()
    {
        RiverBankPhysicsSetup.Verify();
        var rules = AssetDatabase.LoadAssetAtPath<RiverBankRuleTile>(RiverBankSetup.RulesPath);
        var centerlines = Centerlines();
        var expected = centerlines.ToDictionary(pair => pair.Key, pair => Ribbon(pair.Value));
        var provider = (ISpriteEditorDataProvider)RiverBankPhysicsSetup.GetImporter();
        provider.InitSpriteEditorDataProvider();
        var physics = provider.GetDataProvider<ISpritePhysicsOutlineDataProvider>();
        var rects = provider.GetSpriteRects().ToDictionary(r => r.name);
        foreach (var rule in rules.m_TilingRules)
        {
            var keys = rule.m_Sprites.Select(s => rules.Resolve(s).Key).Where(key => key != "Interior").ToArray();
            if (keys.Length > 1 && keys.Skip(1).Any(key => !expected[key].SequenceEqual(expected[keys[0]])))
                throw new InvalidOperationException("Cosmetic variations must share cliff physics.");
        }
        var preview = EditorSceneManager.NewPreviewScene();
        try
        {
            var root = new GameObject("Cliff physics checks", typeof(Grid));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, preview);
            var child = new GameObject("Ground", typeof(Tilemap), typeof(TilemapCollider2D));
            child.transform.SetParent(root.transform, false);
            var map = child.GetComponent<Tilemap>();
            var collider = child.GetComponent<TilemapCollider2D>();
            foreach (var pair in GroundSprites(rules))
            {
                var shape = expected[pair.Key];
                if (!RiverBankPhysicsSetup.Same(physics.GetOutlines(rects[pair.Sprite.name].spriteID), new List<Vector2[]> {shape}))
                    throw new InvalidOperationException("Ground physics does not match authored cliff ribbon: " + pair.Sprite.name);
                float area = Mathf.Abs(shape.Select((point, i) => Cross(point, shape[(i + 1) % shape.Length])).Sum()) * .5f;
                if (area <= 0 || area > 256 || shape.Length > 12)
                    throw new InvalidOperationException("Cliff must leave at least 75% of the tile free with a simple outline.");
                map.SetTile(Vector3Int.zero, pair.Tile);
                map.RefreshAllTiles();
                collider.ProcessTilemapChanges();
                if (collider.shapeCount == 0) throw new InvalidOperationException("Cliff collider has no geometry.");
                // Check imported TilemapCollider, not just saved polygons: grass/dirt probes outside the ribbon stay free.
                for (int y = 1; y < 32; y += 2)
                for (int x = 1; x < 32; x += 2)
                {
                    var point = new Vector2(x - 16, 16 - y);
                    if (NearEdge(point, shape)) continue;
                    if (collider.OverlapPoint((Vector2)map.GetCellCenterWorld(Vector3Int.zero) + point / 32) != Contains(shape, point))
                        throw new InvalidOperationException($"Walkable/cliff collider mismatch on {pair.Sprite.name} at {x},{y}.");
                }
                var line = centerlines[pair.Key];
                var middle = (line[0] + line[1]) * .5f;
                if (!collider.OverlapPoint((Vector2)map.GetCellCenterWorld(Vector3Int.zero)
                    + new Vector2(middle.x - 16, 16 - middle.y) / 32))
                    throw new InvalidOperationException("Cliff centerline must block movement: " + pair.Sprite.name);
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(preview); }
        CheckSeams(expected);
        Debug.Log("RiverBank cliff physics checks passed: 54 paired ground sprites, cosmetic variation equality, simple cliff-only polygons, free surface probes, real TilemapCollider blocking, rectangle/diamond seams and native saved-outline round trips.");
    }

    private static IEnumerable<(string Key, Tile Tile, Sprite Sprite)> GroundSprites(RiverBankRuleTile rules)
    {
        if (rules == null) throw new InvalidOperationException("Missing RiverBank rules.");
        foreach (var variant in rules.Variants.Where(v => v.Key != "Interior"))
        foreach (var asset in new[] {variant.Grass, variant.Dirt})
        {
            var tile = asset as Tile;
            if (tile == null || tile.sprite == null || tile.colliderType != Tile.ColliderType.Sprite
                || AssetDatabase.GetAssetPath(tile.sprite) != RiverBankSetup.Source
                || tile.sprite.rect.size != new Vector2(32,32) || tile.sprite.pixelsPerUnit != 32)
                throw new InvalidOperationException("Expected RiverBank-owned shoreline ground sprites.");
            yield return (variant.Key, tile, tile.sprite);
        }
    }

    private static Vector2[] Ribbon(Vector2[] line)
    {
        var extended = line.ToArray();
        extended[0] -= (line[1] - line[0]).normalized * 8;
        extended[extended.Length - 1] += (line[line.Length - 1] - line[line.Length - 2]).normalized * 8;
        var left = new List<Vector2>();
        var right = new List<Vector2>();
        for (int i = 0; i < extended.Length; i++)
        {
            var before = (extended[i] - extended[Math.Max(0, i - 1)]).normalized;
            var after = (extended[Math.Min(i + 1, extended.Length - 1)] - extended[i]).normalized;
            if (i == 0) before = after;
            if (i == extended.Length - 1) after = before;
            var a = new Vector2(-before.y, before.x);
            var b = new Vector2(-after.y, after.x);
            var normal = (a + b).normalized;
            var offset = normal * (HalfWidth / Vector2.Dot(normal, b));
            left.Add(extended[i] + offset);
            right.Add(extended[i] - offset);
        }
        right.Reverse();
        left.AddRange(right);
        var polygon = left;
        foreach (var boundary in new[] {new Vector2(1,0), new Vector2(-1,0), new Vector2(0,1), new Vector2(0,-1)})
        {
            float limit = boundary.x + boundary.y > 0 ? 32 : 0;
            var clipped = new List<Vector2>();
            for (int i = 0; i < polygon.Count; i++)
            {
                var a = polygon[i];
                var b = polygon[(i + 1) % polygon.Count];
                float da = Vector2.Dot(a, boundary) - limit;
                float db = Vector2.Dot(b, boundary) - limit;
                if (da <= 0) clipped.Add(a);
                if ((da < 0 && db > 0) || (da > 0 && db < 0)) clipped.Add(Vector2.Lerp(a,b,da / (da - db)));
            }
            polygon = clipped;
        }
        return polygon.Select(point => new Vector2(point.x - 16, 16 - point.y)).ToArray();
    }

    private static void CheckSeams(Dictionary<string, Vector2[]> shapes)
    {
        // Top-to-bottom authored rectangle and diamond. Adjacent cliff crossings must overlap at shared borders.
        foreach (var layout in new[] {
            new[] {"6_4 4_7 4_7 5_2", "7_3 - - 1_6", "7_3 - - 1_6", "2_5 3_1 4_1 5_4"},
            new[] {"- 9_0 10_0 -", "8_1 9_1 10_1 11_1", "8_2 9_2 10_2 11_2", "- 9_3 10_3 -"}
        })
        {
            var rows = layout.Select(row => row.Split(' ')).ToArray();
            for (int y = 0; y < rows.Length; y++)
            for (int x = 0; x < rows[y].Length; x++)
            {
                if (rows[y][x] == "-") continue;
                foreach (var step in new[] {new Vector2Int(1,0), new Vector2Int(0,1)})
                {
                    int nx = x + step.x, ny = y + step.y;
                    if (ny >= rows.Length || nx >= rows[ny].Length || rows[ny][nx] == "-") continue;
                    var a = shapes[rows[y][x]];
                    var b = shapes[rows[ny][nx]];
                    var edgeA = a.Where(p => Mathf.Abs((step.x == 1 ? p.x : -p.y) - 16) < .001f).ToArray();
                    var edgeB = b.Where(p => Mathf.Abs((step.x == 1 ? p.x : -p.y) + 16) < .001f).ToArray();
                    if (edgeA.Length == 0 && edgeB.Length == 0) continue;
                    float Along(Vector2 p) => step.x == 1 ? p.y : p.x;
                    if (edgeA.Length < 2 || edgeB.Length < 2 || Mathf.Min(edgeA.Max(Along),edgeB.Max(Along))
                        - Mathf.Max(edgeA.Min(Along),edgeB.Min(Along)) < 1)
                        throw new InvalidOperationException("Gap between cliff tiles: " + rows[y][x] + " / " + rows[ny][nx]);
                }
            }
        }
    }

    private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - b.x * a.y;
    private static bool NearEdge(Vector2 point, Vector2[] polygon)
    {
        for (int i = 0; i < polygon.Length; i++)
        {
            var a = polygon[i];
            var delta = polygon[(i + 1) % polygon.Length] - a;
            float t = Mathf.Clamp01(Vector2.Dot(point - a, delta) / delta.sqrMagnitude);
            if ((point - a - delta * t).sqrMagnitude < .25f) return true;
        }
        return false;
    }
    private static bool Contains(Vector2[] polygon, Vector2 point)
    {
        bool inside = false;
        for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
            if ((polygon[i].y > point.y) != (polygon[j].y > point.y)
                && point.x < (polygon[j].x - polygon[i].x) * (point.y - polygon[i].y)
                    / (polygon[j].y - polygon[i].y) + polygon[i].x) inside = !inside;
        return inside;
    }
}
