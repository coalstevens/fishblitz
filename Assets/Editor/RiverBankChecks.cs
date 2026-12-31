using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Aseprite;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

public static class RiverBankChecks
{
    [MenuItem("Tools/Tiles/Run Stateful RiverBank Checks")]
    public static void Verify()
    {
        var rules = AssetDatabase.LoadAssetAtPath<RiverBankRuleTile>(RiverBankSetup.RulesPath);
        Check(rules != null && rules.Variants.Count == 28, "Set up stateful RiverBank assets first.");
        Check(rules.m_DefaultColliderType == Tile.ColliderType.None, "Logical map must not own collision.");
        var importer = (AsepriteImporter)AssetImporter.GetAtPath(RiverBankSetup.Source);
        Check(importer != null && importer.includeHiddenLayers, "RiverBank must import hidden layers regardless of artwork visibility.");
        VerifyFailedVariantCache(rules);
        foreach (string dependency in AssetDatabase.GetDependencies(new[] {RiverBankSetup.RulesPath, RiverBankSetup.PrefabPath}, true))
            Check(dependency != "Assets/Art/World/Tilemaps/Water/FullWater.aseprite" &&
                !dependency.StartsWith("Assets/Art/World/Tilemaps/Transitions/GrassToWater/") &&
                dependency != "Assets/Art/World/Tilemaps/Water/Tiles/Authored Full Water.asset",
                "RiverBank retained a legacy water-art dependency: " + dependency);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(RiverBankSetup.PrefabPath);
        var prefabController = prefab != null ? prefab.GetComponentInChildren<RiverBankController>(true) : null;
        Check(prefabController != null && prefabController.IsConfigured && prefabController.Rules == rules, "Prefab bindings are missing or stale.");
        var names = new HashSet<Sprite>();
        foreach (var variant in rules.Variants)
        {
            Check(variant.Preview != null && names.Add(variant.Preview), "Variant previews must uniquely identify shared rule results.");
            if (variant.Key == "Interior")
            {
                var dirt = AssetDatabase.LoadAssetAtPath<RuleTile>(RiverBankSetup.DirtPath);
                Check(variant.Grass == dirt && variant.Dirt == dirt, "Every ground interior must reference the actual basic Dirt RuleTile.");
                var water = variant.Water;
                Check(water != null && water.sprite != null && AssetDatabase.GetAssetPath(water.sprite) == RiverBankSetup.BasicWaterPath,
                    "Water interior must use the authored BasicWater sprite, not legacy water artwork.");
                Check(water.sprite.rect.size == new Vector2(32,32) && water.sprite.pixelsPerUnit == 32, "BasicWater dimensions/PPU mismatch.");
                Check(water.colliderType == Tile.ColliderType.Sprite && water.sprite.GetPhysicsOutlineCount() > 0, "BasicWater must retain native sprite physics.");
                Check(water.transform.MultiplyPoint3x4(water.sprite.bounds.center).sqrMagnitude < .000001f,
                    "BasicWater pivot alignment shifted its art off the cell center.");
                continue;
            }
            foreach (var asset in new TileBase[] {variant.Grass, variant.Dirt, variant.Water})
            {
                if (asset == null) continue;
                var tile = asset as Tile;
                Check(tile != null, "Shoreline outputs must remain authored sprite tiles.");
                Check(tile.colliderType == Tile.ColliderType.Sprite, "Rendered layers must use sprite physics, not grid collision.");
                Check(tile.sprite.rect.size == new Vector2(32,32) && tile.sprite.pixelsPerUnit == 32, "Expected 32x32, 32-PPU source sprites.");
                if (variant.Key != "Interior")
                {
                    Check(AssetDatabase.GetAssetPath(tile.sprite) == RiverBankSetup.Source, "Shoreline art escaped RiverBank.aseprite.");
                    Check(tile.sprite.GetPhysicsOutlineCount() > 0, "Missing native sprite physics outline: " + tile.sprite.name);
                }
            }
        }
        var sceneA = EditorSceneManager.NewPreviewScene();
        var sceneB = EditorSceneManager.NewPreviewScene();
        var query = ScriptableObject.CreateInstance<TerrainOccupancyQuery>();
        var allowed = ScriptableObject.CreateInstance<TileSet>();
        var interior = rules.Variants.Single(v => v.Key == "Interior");
        allowed.Tiles.AddRange(new TileBase[] {interior.Grass, interior.Dirt});
        query.OccupiableTileSets.Add(allowed);
        try
        {
            VerifyTopology(rules, sceneA);
            var a = RiverBankSetup.CreateRoot(rules, sceneA).GetComponentInChildren<RiverBankController>();
            var a2 = RiverBankSetup.CreateRoot(rules, sceneA).GetComponentInChildren<RiverBankController>();
            var b = RiverBankSetup.CreateRoot(rules, sceneB).GetComponentInChildren<RiverBankController>();
            var cells = new List<Vector3Int>();
            for (int y = 0; y < 6; y++) for (int x = 0; x < 8; x++) cells.Add(new Vector3Int(x,y));
            Paint(a, cells);
            Paint(a2, cells);
            Paint(b, cells);
            a.Source.color = new Color(.9f,.95f,1,1);
            a.Source.SetColor(Vector3Int.zero, new Color(.7f,.8f,1,1));
            a.Rebuild();
            var originalVariants = cells.Select(a.Source.GetSprite).ToArray();
            var markerRoot = new GameObject("Occupancy fixture", typeof(Grid));
            SceneManager.MoveGameObjectToScene(markerRoot, sceneA);
            var markerMap = new GameObject("Markers", typeof(Tilemap)).GetComponent<Tilemap>();
            markerMap.transform.SetParent(markerRoot.transform, false);
            var interiorSprites = new Dictionary<Vector3Int, Sprite>();
            foreach (RiverBankState state in Enum.GetValues(typeof(RiverBankState)))
            {
                a.SetState(state);
                Check(a.State == state && a2.State == state, "Scene-wide state did not reach every map.");
                Check(b.State == RiverBankState.GrassWater, "State leaked into another scene.");
                Check(cells.Select(a.Source.GetSprite).SequenceEqual(originalVariants), "State transition rerolled a shoreline variant.");
                bool grass = state == RiverBankState.Grass || state == RiverBankState.GrassWater;
                bool wet = state == RiverBankState.GrassWater || state == RiverBankState.DirtWater;
                foreach (var cell in cells)
                {
                    var variant = rules.Resolve(a.Source.GetSprite(cell));
                    Check(a.Ground.GetTile(cell) == (grass ? variant.Grass : variant.Dirt), "Wrong ground variant.");
                    Check(a.Water.GetTile(cell) == (wet ? variant.Water : null), "Water occupancy/state diverged.");
                    if (variant.Key == "Interior")
                    {
                        Check(a.Ground.GetTile(cell) == AssetDatabase.LoadAssetAtPath<RuleTile>(RiverBankSetup.DirtPath), "Interior is a sprite copy rather than the Dirt RuleTile.");
                        if (interiorSprites.TryGetValue(cell, out var previous))
                            Check(a.Ground.GetSprite(cell) == previous, "Dirt interior variation changed with scene state.");
                        else interiorSprites.Add(cell, a.Ground.GetSprite(cell));
                    }
                    Check(a.Ground.GetColor(cell) == a.Source.GetColor(cell) && a.Ground.GetTransformMatrix(cell) == a.Source.GetTransformMatrix(cell), "Ground lost source cell presentation.");
                    if (wet && variant.Water != null)
                        Check(a.Water.GetColor(cell) == a.Source.GetColor(cell) && a.Water.GetTransformMatrix(cell) == a.Source.GetTransformMatrix(cell) * variant.Water.transform, "Water lost source cell presentation/pivot alignment.");
                }
                Check(a.Ground.color == a.Source.color && a.Water.color == a.Source.color, "Output tilemap tint diverged.");
                var blocked = new HashSet<Vector3Int>();
                query.CollectBlockedCells(markerMap, blocked);
                Check(query.IsOccupiable(a.Source.GetCellCenterWorld(new Vector3Int(3,3))) == !wet,
                    "Terrain query did not switch from wet blocking to allowed dry interior.");
                Check(a.Water.GetComponent<TilemapCollider2D>().enabled == wet, "Dry water collider remained enabled.");
                Check(a.Water.GetComponent<TilemapRenderer>().enabled == wet, "Dry water renderer remained enabled.");
                Check(a.Ground.GetComponent<TilemapCollider2D>().shapeCount > 0, "Ground sprite physics produced no collider geometry.");
                if (wet) Check(a.Water.GetComponent<TilemapCollider2D>().shapeCount > 0, "Wet state produced no water geometry.");
            }
            Check(interiorSprites.Values.Distinct().Count() > 1, "Basic Dirt RuleTile variations did not resolve on interiors.");
            Check(a.Ground.GetComponent<TilemapRenderer>().sortingLayerName == "Background", "Ground sorting layer mismatch.");
            Check(a.Water.GetComponent<TilemapRenderer>().sortingLayerName == "Forebackground", "Water sorting layer mismatch.");
            Check(a.Water.gameObject.layer == LayerMask.NameToLayer("Water"), "Water must participate in fishing queries.");
            Check(a.Water.GetComponent<TilemapRenderer>().sharedMaterial == AssetDatabase.LoadAssetAtPath<Material>("Assets/Shaders/WaterBodies/FullWater.mat"), "Water material mismatch.");
            a.SetCell(new Vector3Int(2,2), false);
            Check(!a.Source.HasTile(new Vector3Int(2,2)) && !a.Ground.HasTile(new Vector3Int(2,2)) && !a.Water.HasTile(new Vector3Int(2,2)), "Erasure left a stale output tile.");
            a.SetCell(new Vector3Int(2,2), true);
            Check(a.Source.GetTile(new Vector3Int(2,2)) == rules, "API painting failed.");
            Check(!a.ReplaceState(RiverBankState.Grass, RiverBankState.Dirt), "Conditional replacement ignored the old state.");
            Check(a.ReplaceState(RiverBankState.DirtWater, RiverBankState.Dirt), "Conditional replacement failed.");
            var saved = RiverBankController.CaptureSceneState(sceneA);
            Check(saved == RiverBankState.Dirt, "Scene capture returned the wrong state.");
            a.SetState(RiverBankState.GrassWater);
            RiverBankController.RestoreSceneState(sceneA, saved);
            Check(a.State == RiverBankState.Dirt && a2.State == RiverBankState.Dirt && b.State == RiverBankState.GrassWater, "Scene restoration leaked or failed.");
            RiverBankController.RestoreSceneState(sceneA, null);
            Check(a.State == RiverBankState.Dirt, "Missing state in a legacy save did not preserve authored state.");
            bool invalidRejected = false;
            try { a.SetState((RiverBankState)999); } catch (ArgumentOutOfRangeException) { invalidRejected = true; }
            Check(invalidRejected && a.State == RiverBankState.Dirt, "Invalid state partially changed terrain.");
            Check(RiverBankController.CaptureSceneState(sceneB) == RiverBankState.GrassWater, "Scene B was changed by scene A restore.");
            // Use the actual scene-save DTO and serializer in memory. Never read/write campaign save files.
            var dto = typeof(SceneInitializer).GetNestedType("SceneSaveData", BindingFlags.NonPublic);
            var field = dto.GetField("RiverBankState");
            var data = Activator.CreateInstance(dto, true);
            field.SetValue(data, saved);
            var restored = JsonConvert.DeserializeObject(JsonConvert.SerializeObject(data), dto);
            Check((RiverBankState?)field.GetValue(restored) == saved, "Scene-save DTO lost RiverBank state.");
            var legacy = JsonConvert.DeserializeObject("{\"Records\":[],\"SceneExitGameTime\":0}", dto);
            Check(field.GetValue(legacy) == null, "Legacy scene saves must have no state override.");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(sceneA);
            EditorSceneManager.ClosePreviewScene(sceneB);
            UnityEngine.Object.DestroyImmediate(query);
            UnityEngine.Object.DestroyImmediate(allowed);
        }
        Debug.Log("RiverBank checks passed: 256 neighborhoods and authored diamond, four states, shared variants, terrain occupancy, authored sprite collision, wet/dry physics, sorting/material, single-source painting/erasure, same-scene propagation, cross-scene isolation, legacy and current save DTO round trips. Preview scenes only; campaign saves untouched.");
    }

    [MenuItem("Tools/Tiles/Check RiverBank Slice Identity Stability")]
    public static void VerifyReimport()
    {
        var before = SliceSignatures();
        var tileIds = TileIdentities();
        var rules = AssetDatabase.LoadAssetAtPath<RiverBankRuleTile>(RiverBankSetup.RulesPath);
        string tuning = RuleTuning(rules);
        string interiors = InteriorBindings(rules);
        RiverBankSetup.Create();
        Check(RuleTuning(rules) == tuning, "Setup reset authored rule order, conditions, variation lists or noise settings.");
        Check(InteriorBindings(rules) == interiors, "Setup reset authored interior references.");
        var rebuiltTiles = TileIdentities();
        Check(tileIds.Count == rebuiltTiles.Count && tileIds.All(pair => rebuiltTiles.TryGetValue(pair.Key, out var id) && id == pair.Value),
            "Rebuilding changed a referenced output tile's persistent identity.");
        var after = SliceSignatures();
        Check(before.Count == after.Count && before.All(pair => after.TryGetValue(pair.Key, out var value) && value == pair.Value),
            "Rebuilding changed an existing slice ID or authored physics outline.");
        Debug.Log("RiverBank rebuild preserved all slice IDs and custom physics metadata.");
    }

    [MenuItem("Tools/Tiles/Check RiverBank Source Refresh")]
    public static void VerifySourceRefresh()
    {
        var before = SliceSignatures();
        var tiles = TileIdentities();
        var rulesJson = System.IO.File.ReadAllText(RiverBankSetup.RulesPath);
        RiverBankSetup.RefreshSourceSlices();
        var after = SliceSignatures();
        var refreshedTiles = TileIdentities();
        Check(before.Count == after.Count && before.All(pair => after.TryGetValue(pair.Key, out var value) && value == pair.Value),
            "Source refresh changed an existing slice ID or authored physics outline.");
        Check(tiles.Count == refreshedTiles.Count && tiles.All(pair => refreshedTiles.TryGetValue(pair.Key, out var value) && value == pair.Value),
            "Source refresh changed an existing output tile identity.");
        Check(rulesJson == System.IO.File.ReadAllText(RiverBankSetup.RulesPath),
            "Source refresh rewrote authored rules, variant bindings or interior defaults.");
        Debug.Log("RiverBank source refresh preserved sprite/tile IDs, custom physics, rule tuning and interior bindings.");
    }

    private static string RuleTuning(RiverBankRuleTile rules) => rules.Resolve(rules.m_DefaultSprite).Key + "|" +
        string.Join(";", RiverBankRuleDefinitions.Capture(rules).Select(d => JsonUtility.ToJson(d.Rule) + "|" + string.Join(",",d.VariantKeys)));

    private static string InteriorBindings(RiverBankRuleTile rules)
    {
        var interior = rules.Variants.Single(v => v.Key == "Interior");
        return string.Join("|", new UnityEngine.Object[] {interior.Preview, interior.Grass, interior.Dirt, interior.Water}
            .Select(o => GlobalObjectId.GetGlobalObjectIdSlow(o).ToString()));
    }

    private static Dictionary<string,string> TileIdentities() => AssetDatabase.LoadAllAssetsAtPath(RiverBankSetup.RulesPath)
        .OfType<Tile>().ToDictionary(t => t.name, t => GlobalObjectId.GetGlobalObjectIdSlow(t).ToString());

    private static Dictionary<string,string> SliceSignatures()
    {
        var importer = (AsepriteImporter)AssetImporter.GetAtPath(RiverBankSetup.Source);
        var provider = (ISpriteEditorDataProvider)importer;
        var physics = provider.GetDataProvider<ISpritePhysicsOutlineDataProvider>();
        return provider.GetSpriteRects().Where(r => r.name.StartsWith("RiverBank_")).ToDictionary(r => r.name, r => {
            var outlines = physics.GetOutlines(r.spriteID);
            return r.spriteID + "|" + (outlines == null ? "" : string.Join(";", outlines.Select(o => string.Join(",",o.Select(v => v.ToString("R"))))));
        });
    }

    private static void VerifyFailedVariantCache(RiverBankRuleTile rules)
    {
        var fixture = ScriptableObject.CreateInstance<RiverBankRuleTile>();
        try
        {
            var first = rules.Variants[0];
            var second = rules.Variants[1];
            foreach (bool duplicate in new[] {false, true})
            {
                fixture.Variants = new List<RiverBankRuleTile.Variant>
                {
                    new RiverBankRuleTile.Variant {Key = first.Key, Preview = first.Preview},
                    new RiverBankRuleTile.Variant {Key = second.Key, Preview = duplicate ? first.Preview : null}
                };
                fixture.InvalidateVariants();
                for (int attempt = 0; attempt < 2; attempt++)
                {
                    bool rejected = false;
                    try { fixture.Resolve(first.Preview); }
                    catch (InvalidOperationException) { rejected = true; }
                    Check(rejected, "Failed validation published a partial variant cache.");
                }
                fixture.Variants[1].Preview = second.Preview;
                Check(fixture.Resolve(second.Preview) == fixture.Variants[1], "Failed cache did not recover after repairing its binding.");
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(fixture); }
    }

    private static void VerifyTopology(RiverBankRuleTile rules, Scene scene)
    {
        // Test the frozen RiverBank-owned defaults, without loading any legacy water assets.
        var reference = ScriptableObject.CreateInstance<RiverBankRuleTile>();
        reference.Variants = rules.Variants;
        var variants = rules.Variants.ToDictionary(v => v.Key);
        reference.m_DefaultSprite = variants["Interior"].Preview;
        reference.m_TilingRules = RiverBankRuleDefinitions.Defaults().Select(d => d.Bind(variants)).ToList();
        reference.UpdateNeighborPositions();
        var root = new GameObject("Topology fixture", typeof(Grid));
        SceneManager.MoveGameObjectToScene(root, scene);
        Tilemap Map(string name) {
            var go = new GameObject(name,typeof(Tilemap));
            go.transform.SetParent(root.transform,false);
            return go.GetComponent<Tilemap>();
        }
        var oldMap = Map("RiverBank defaults");
        var newMap = Map("Stateful rules");
        void Compare(Vector3Int cell) {
            string expected = reference.Resolve(oldMap.GetSprite(cell)).Key;
            Check(rules.Resolve(newMap.GetSprite(cell)).Key == expected, "Topology or deterministic variant mismatch at " + cell);
            Check(oldMap.GetTransformMatrix(cell) == newMap.GetTransformMatrix(cell), "Rule transforms diverged.");
        }
        try
        {
            var offsets = new List<Vector3Int>();
            for (int y=-1;y<=1;y++) for (int x=-1;x<=1;x++) if(x!=0 || y!=0) offsets.Add(new Vector3Int(x,y));
            for (int mask=0;mask<256;mask++)
            {
                oldMap.ClearAllTiles(); newMap.ClearAllTiles();
                oldMap.SetTile(Vector3Int.zero,reference); newMap.SetTile(Vector3Int.zero,rules);
                for (int bit=0;bit<8;bit++) if((mask & (1<<bit)) != 0)
                {
                    oldMap.SetTile(offsets[bit],reference); newMap.SetTile(offsets[bit],rules);
                }
                oldMap.RefreshAllTiles(); newMap.RefreshAllTiles();
                Compare(Vector3Int.zero);
            }
            oldMap.ClearAllTiles(); newMap.ClearAllTiles();
            var diamond = new List<Vector3Int>();
            for (int y=0;y<4;y++) for(int x=0;x<4;x++)
                if ((y==1 || y==2) || (x==1 || x==2)) diamond.Add(new Vector3Int(x,y));
            foreach(var cell in diamond) { oldMap.SetTile(cell,reference); newMap.SetTile(cell,rules); }
            oldMap.RefreshAllTiles(); newMap.RefreshAllTiles();
            foreach(var cell in diamond) Compare(cell);
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(reference);
        }
    }

    private static void Paint(RiverBankController controller, List<Vector3Int> cells)
    {
        controller.Source.SetTiles(cells.ToArray(), cells.Select(_ => (TileBase)controller.Rules).ToArray());
        controller.Rebuild();
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
