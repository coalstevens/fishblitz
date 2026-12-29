using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>Asset-only rules referencing existing imported art. Never paints or opens a production scene.</summary>
public static class AuthoredWaterRuleTileSetup
{
    private const string WaterSource = "Assets/Art/World/Tilemaps/Water/FullWater.aseprite";
    private const string BankSource = "Assets/Art/World/Tilemaps/Transitions/GrassToWater/Banks.aseprite";
    private const string Template = "Assets/Art/World/Tilemaps/Water/Tiles/Water.asset";
    private const string WaterPath = "Assets/Art/World/Tilemaps/Water/Tiles/Authored Full Water.asset";
    private const string GrassPath = "Assets/Art/World/Tilemaps/Transitions/GrassToWater/Tiles/Authored Grass Banks.asset";
    private const string DirtPath = "Assets/Art/World/Tilemaps/Transitions/GrassToWater/Tiles/Authored Dirt Banks.asset";
    private const int IsolatedRuleId = 200;
    // N E S W NW NE SE SW. Sprite numbers describe existing importer names, not generated slices.
    private static readonly Vector3Int[] Neighbors = {
        Vector3Int.up, Vector3Int.right, Vector3Int.down, Vector3Int.left,
        new Vector3Int(-1,1), new Vector3Int(1,1), new Vector3Int(1,-1), new Vector3Int(-1,-1)
    };
    private static readonly int[] WaterIndices = {1,2,3,4,5,6,7,8,9,10,11,12,13,14,15,16,17,18,19,20,21,22,23,24,25,27,28};
    private static readonly int[] GrassIndices = {7,8,9,11,12,16,17,18,19,21,24,27,28,29,30,34,35,37,38,39,41,42,44,45,48,54,64};
    private static readonly int[] DirtIndices = {68,69,70,71,72,74,75,76,77,78,79,80,81,82,83,85,86,87,88,89,90,91,92,93,94,95,96};
    // Actual authored diamond: the 12 occupied cells and the matching existing source sprites.
    private static readonly Vector3Int[] Diamond = {
        new Vector3Int(1,3), new Vector3Int(2,3),
        new Vector3Int(0,2), new Vector3Int(1,2), new Vector3Int(2,2), new Vector3Int(3,2),
        new Vector3Int(0,1), new Vector3Int(1,1), new Vector3Int(2,1), new Vector3Int(3,1),
        new Vector3Int(1,0), new Vector3Int(2,0)
    };
    private static readonly int[] DiamondSprites = {1,2,6,7,8,9,12,13,14,15,19,20};
    // For near-full diagonal pieces, also require both distant outside cardinal cells empty.
    // This distinguishes a broad sloping boundary from an isolated missing diagonal in a solid area.
    private static readonly Dictionary<int, Vector3Int[]> Remote = new Dictionary<int, Vector3Int[]> {
        {7, new[] {Vector3Int.up * 2, Vector3Int.left * 2}},
        {8, new[] {Vector3Int.up * 2, Vector3Int.right * 2}},
        {13, new[] {Vector3Int.down * 2, Vector3Int.left * 2}},
        {14, new[] {Vector3Int.down * 2, Vector3Int.right * 2}}
    };

    [MenuItem("Tools/Tiles/Create Authored Water Rule Assets Only")]
    public static void Create()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Create outside Play Mode.");
        var waterSprites = Sprites(WaterSource);
        var bankSprites = Sprites(BankSource);
        var template = AssetDatabase.LoadAssetAtPath<RuleTile>(Template);
        if (template == null) throw new InvalidOperationException("Missing existing Water RuleTile.");
        foreach (int index in WaterIndices) Require(waterSprites, "FullWater_" + index);
        foreach (int index in GrassIndices.Concat(DirtIndices).Distinct()) Require(bankSprites, "GrassToDryStone_" + index);
        // Existing flat-water artwork used by the original Water tile's interior; not a synthesized texture.
        var interior = template.m_TilingRules.SelectMany(r => r.m_Sprites)
            .FirstOrDefault(s => s != null && s.name == "water");
        if (interior == null || interior.rect.size != new Vector2(32,32))
            throw new InvalidOperationException("Expected the original authored flat-water interior sprite.");
        var empty = Require(waterSprites, "FullWater_0");
        var generated = ScriptableObject.CreateInstance<RuleTile>();
        try
        {
            generated.m_DefaultSprite = interior;
            generated.m_DefaultColliderType = Tile.ColliderType.Sprite;
            SetIsolatedRule(generated, Require(waterSprites, "FullWater_3"));
            // Learn exact eight-neighbor predicates from the artist's 12-cell diamond, not random shape substitution.
            var footprint = new HashSet<Vector3Int>(Diamond);
            for (int i = 0; i < Diamond.Length; i++)
            {
                int spriteIndex = DiamondSprites[i];
                var rule = NewRule(100 + spriteIndex, Require(waterSprites, "FullWater_" + spriteIndex));
                foreach (var offset in Neighbors)
                {
                    rule.m_NeighborPositions.Add(offset);
                    rule.m_Neighbors.Add(footprint.Contains(Diamond[i] + offset) ? 1 : 2);
                }
                if (Remote.TryGetValue(spriteIndex, out var remote))
                    foreach (var offset in remote)
                    {
                        rule.m_NeighborPositions.Add(offset);
                        rule.m_Neighbors.Add(2);
                    }
                generated.m_TilingRules.Add(rule);
            }
            // Keep the established Water tile's edge/corner predicates, replacing sprite references only.
            var replacements = new Dictionary<string, int[]> {
                {"Water_0",new[] {3}}, {"Water_1",new[] {4}}, {"Water_2",new[] {5}},
                {"Water_7",new[] {10}}, {"Water_13",new[] {16}}, {"Water_19",new[] {22}},
                {"Water_24",new[] {28}}, {"Water_8",new[] {11}}, {"Water_23",new[] {27}},
                {"Water_14",new[] {17}}, {"Water_20",new[] {23}}, {"Water_21",new[] {24}},
                {"Water_22",new[] {25}}, {"Water_18",new[] {18,21}}
            };
            foreach (var original in template.m_TilingRules)
            {
                var rule = original.Clone();
                if (original.m_Id == 5) rule.m_Sprites = new[] {interior};
                else
                {
                    var mapped = new List<Sprite>();
                    foreach (var sprite in original.m_Sprites)
                    {
                        if (sprite == null || !replacements.TryGetValue(sprite.name, out var indices))
                            throw new InvalidOperationException("Unrecognized template sprite; no assets changed: " + sprite);
                        mapped.AddRange(indices.Select(index => Require(waterSprites, "FullWater_" + index)));
                    }
                    rule.m_Sprites = mapped.Distinct().ToArray();
                }
                rule.m_GameObject = null;
                rule.m_Output = rule.m_Sprites.Length > 1 ? RuleTile.TilingRuleOutput.OutputSprite.Random : RuleTile.TilingRuleOutput.OutputSprite.Single;
                rule.m_PerlinScale = .5f;
                rule.m_RuleTransform = RuleTile.TilingRuleOutput.Transform.Fixed;
                rule.m_RandomTransform = RuleTile.TilingRuleOutput.Transform.Fixed;
                rule.m_ColliderType = Tile.ColliderType.Sprite;
                generated.m_TilingRules.Add(rule);
            }
            generated.UpdateNeighborPositions();
            var water = GetOrCreate<RuleTile>(WaterPath);
            EditorUtility.CopySerialized(generated, water);
            water.name = "Authored Full Water";
            water.UpdateNeighborPositions();
            var grass = GetOrCreate<RuleOverrideTile>(GrassPath);
            var dirt = GetOrCreate<RuleOverrideTile>(DirtPath);
            ConfigureBanks(grass, water, waterSprites, bankSprites, GrassIndices, interior, empty);
            ConfigureBanks(dirt, water, waterSprites, bankSprites, DirtIndices, interior, empty);
            foreach (var asset in new ScriptableObject[] {water, grass, dirt})
            {
                EditorUtility.SetDirty(asset);
                AssetDatabase.SaveAssetIfDirty(asset);
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(generated); }
        Verify();
        Debug.Log("Created authored water + grass/dirt bank rule assets. Existing sprites/importers, palettes and scene painting unchanged.");
    }

    [MenuItem("Tools/Tiles/Fix Authored Bank Palette Visibility")]
    public static void FixPaletteVisibility()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Fix outside Play Mode.");
        var water = AssetDatabase.LoadAssetAtPath<RuleTile>(WaterPath);
        var grass = AssetDatabase.LoadAssetAtPath<RuleOverrideTile>(GrassPath);
        var dirt = AssetDatabase.LoadAssetAtPath<RuleOverrideTile>(DirtPath);
        if (water == null || grass == null || dirt == null || grass.m_Tile != water || dirt.m_Tile != water)
            throw new InvalidOperationException("Expected existing authored water and bank assets. No changes made.");
        var sprite = Require(Sprites(WaterSource), "FullWater_3");
        if (grass[sprite] == null || dirt[sprite] == null)
            throw new InvalidOperationException("Missing authored corner pairing. No changes made.");
        // Patch only the isolated-cell rule. Never reset other rules, manual tuning or bank mappings.
        Undo.RecordObjects(new UnityEngine.Object[] {water, grass, dirt}, "Fix bank palette visibility");
        SetIsolatedRule(water, sprite);
        water.UpdateNeighborPositions();
        grass.Override();
        dirt.Override();
        Verify();
        foreach (var asset in new ScriptableObject[] {water, grass, dirt})
        {
            EditorUtility.SetDirty(asset);
            AssetDatabase.SaveAssetIfDirty(asset);
        }
        // Tilemaps cache resolved sprites. Refresh existing palette/scene representations, without repainting or saving them.
        foreach (var map in Resources.FindObjectsOfTypeAll<Tilemap>())
        {
            var used = new TileBase[map.GetUsedTilesCount()];
            map.GetUsedTilesNonAlloc(used);
            if (used.Any(tile => tile == water || tile == grass || tile == dirt)) map.RefreshAllTiles();
        }
        UnityEditorInternal.InternalEditorUtility.RepaintAllViews();
        Debug.Log("Fixed authored bank palette visibility. Isolated cells show authored corner art; filled interiors remain transparent. No scene/palette cells repainted or saved.");
    }

    private static void SetIsolatedRule(RuleTile tile, Sprite sprite)
    {
        tile.m_TilingRules.RemoveAll(rule => rule.m_Id == IsolatedRuleId);
        var rule = NewRule(IsolatedRuleId, sprite);
        foreach (var offset in Neighbors)
        {
            rule.m_NeighborPositions.Add(offset);
            rule.m_Neighbors.Add(RuleTile.TilingRuleOutput.Neighbor.NotThis);
        }
        // Source and both bank overrides resolve this same rule, keeping isolated stamps paired.
        tile.m_TilingRules.Insert(0, rule);
    }

    private static RuleTile.TilingRule NewRule(int id, Sprite sprite) => new RuleTile.TilingRule {
        m_Id = id, m_Sprites = new[] {sprite}, m_NeighborPositions = new List<Vector3Int>(),
        m_ColliderType = Tile.ColliderType.Sprite, m_RuleTransform = RuleTile.TilingRuleOutput.Transform.Fixed
    };

    private static Dictionary<string, Sprite> Sprites(string path) => AssetDatabase.LoadAllAssetsAtPath(path)
        .OfType<Sprite>().Where(s => s.rect.size == new Vector2(32,32)).ToDictionary(s => s.name);

    private static Sprite Require(Dictionary<string, Sprite> sprites, string name)
    {
        if (!sprites.TryGetValue(name, out var sprite) || sprite.pixelsPerUnit != 32)
            throw new InvalidOperationException("Missing existing 32-PPU authored sprite: " + name);
        return sprite;
    }

    private static T GetOrCreate<T>(string path) where T : ScriptableObject
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset != null) return asset;
        if (AssetDatabase.LoadMainAssetAtPath(path) != null) throw new InvalidOperationException("Unexpected asset at " + path);
        asset = ScriptableObject.CreateInstance<T>();
        asset.name = Path.GetFileNameWithoutExtension(path);
        AssetDatabase.CreateAsset(asset, path);
        return asset;
    }

    private static void ConfigureBanks(RuleOverrideTile banks, RuleTile water, Dictionary<string,Sprite> waterSprites,
        Dictionary<string,Sprite> bankSprites, int[] indices, Sprite interior, Sprite empty)
    {
        banks.m_Tile = water;
        banks.m_Sprites.Clear();
        banks.m_GameObjects.Clear();
        for (int i = 0; i < WaterIndices.Length; i++)
            banks[waterSprites["FullWater_" + WaterIndices[i]]] = bankSprites["GrassToDryStone_" + indices[i]];
        banks[interior] = empty; // Interior bank is hidden/empty, never a guide or re-colored sprite.
        banks.Override();
    }

    [MenuItem("Tools/Tiles/Run Authored Water Checks")]
    public static void Verify()
    {
        var water = AssetDatabase.LoadAssetAtPath<RuleTile>(WaterPath);
        var grass = AssetDatabase.LoadAssetAtPath<RuleOverrideTile>(GrassPath);
        var dirt = AssetDatabase.LoadAssetAtPath<RuleOverrideTile>(DirtPath);
        if (water == null || grass == null || dirt == null) throw new InvalidOperationException("Create authored assets first.");
        foreach (var sprite in water.m_TilingRules.SelectMany(r => r.m_Sprites).Append(water.m_DefaultSprite))
        {
            string path = AssetDatabase.GetAssetPath(sprite);
            if (path != WaterSource && path != "Assets/Art/World/Tilemaps/Transitions/GrassToWater/GrassToWater.png")
                throw new InvalidOperationException("Water rules must reference existing source sprites, not synthesized assets.");
            if (grass[sprite] == null || dirt[sprite] == null) throw new InvalidOperationException("Unpaired sprite: " + sprite.name);
        }
        var waterSprites = Sprites(WaterSource);
        var bankSprites = Sprites(BankSource);
        for (int i = 0; i < WaterIndices.Length; i++)
        {
            var sprite = waterSprites["FullWater_" + WaterIndices[i]];
            var grassSprite = bankSprites["GrassToDryStone_" + GrassIndices[i]];
            var dirtSprite = bankSprites["GrassToDryStone_" + DirtIndices[i]];
            if (grass[sprite] != grassSprite || dirt[sprite] != dirtSprite
                || grassSprite.rect.position != sprite.rect.position + new Vector2(-8,256)
                || dirtSprite.rect.position != sprite.rect.position + new Vector2(-8,0)
                || sprite.pivot != grassSprite.pivot || sprite.pivot != dirtSprite.pivot)
                throw new InvalidOperationException("Authored slice alignment changed for " + sprite.name + "; recheck mappings before use.");
        }
        foreach (var bank in new[] {grass, dirt})
        {
            if (bank.m_Tile != water || bank.m_InstanceTile == null) throw new InvalidOperationException("Missing override rules.");
            for (int i = 0; i < water.m_TilingRules.Count; i++)
            {
                var source = water.m_TilingRules[i];
                var paired = bank.m_InstanceTile.m_TilingRules[i];
                if (source.m_Output != paired.m_Output || source.m_PerlinScale != paired.m_PerlinScale
                    || !paired.m_Sprites.SequenceEqual(source.m_Sprites.Select(s => bank[s])))
                    throw new InvalidOperationException("Random variant order/settings diverged.");
            }
        }
        var preview = EditorSceneManager.NewPreviewScene();
        try
        {
            var grid = new GameObject("Authored water checks", typeof(Grid));
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(grid, preview);
            Tilemap MakeMap(string name) {
                var go = new GameObject(name, typeof(Tilemap));
                go.transform.SetParent(grid.transform, false);
                return go.GetComponent<Tilemap>();
            }
            var source = MakeMap("Water");
            var banks = MakeMap("Banks");
            foreach (var bank in new[] {grass, dirt})
            {
                Paint(source, water, new[] {Vector3Int.zero});
                Paint(banks, bank, new[] {Vector3Int.zero});
                if (source.GetSprite(Vector3Int.zero) != waterSprites["FullWater_3"]
                    || banks.GetSprite(Vector3Int.zero) != bank[waterSprites["FullWater_3"]])
                    throw new InvalidOperationException("Isolated palette stamp must show the authored corner pair.");
                var filled = new List<Vector3Int>();
                for (int y = -1; y <= 1; y++)
                for (int x = -1; x <= 1; x++) filled.Add(new Vector3Int(x,y));
                Paint(source, water, filled);
                Paint(banks, bank, filled);
                if (banks.GetSprite(Vector3Int.zero) != waterSprites["FullWater_0"])
                    throw new InvalidOperationException("Filled bank interior must stay transparent.");
                for (int mask = 0; mask < 256; mask++)
                {
                    var cells = new List<Vector3Int> {Vector3Int.zero};
                    for (int n = 0; n < 8; n++) if ((mask & (1 << n)) != 0) cells.Add(Neighbors[n]);
                    Paint(source, water, cells);
                    Paint(banks, bank, cells);
                    if (banks.GetSprite(Vector3Int.zero) != bank[source.GetSprite(Vector3Int.zero)])
                        throw new InvalidOperationException("Water/bank mismatch at neighbor mask " + mask);
                }
                Paint(source, water, Diamond);
                Paint(banks, bank, Diamond);
                for (int i = 0; i < Diamond.Length; i++)
                    if (source.GetSprite(Diamond[i]).name != "FullWater_" + DiamondSprites[i]
                        || banks.GetSprite(Diamond[i]) != bank[source.GetSprite(Diamond[i])])
                        throw new InvalidOperationException("Authored diamond mismatch at " + Diamond[i]);
            }
        }
        finally { EditorSceneManager.ClosePreviewScene(preview); }
        Debug.Log("Authored water: isolated palette stamps visible, filled bank interiors transparent, all 256 neighborhoods paired for grass/dirt, and all 12 diamond cells correct. Checks used an isolated preview scene.");
    }

    private static void Paint(Tilemap map, TileBase tile, IEnumerable<Vector3Int> cells)
    {
        map.ClearAllTiles();
        var positions = cells.ToArray();
        map.SetTiles(positions, positions.Select(_ => tile).ToArray());
        map.RefreshAllTiles();
    }
}
