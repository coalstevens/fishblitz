using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Aseprite;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Tilemaps;

public static class RiverBankSetup
{
    public const string Folder = "Assets/Art/World/Tilemaps/RiverBank";
    public const string Source = Folder + "/RiverBank.aseprite";
    public const string RulesPath = Folder + "/RiverBank Rules.asset";
    public const string PrefabPath = Folder + "/RiverBank.prefab";
    public const string GroundInteriorsPath = Folder + "/RiverBank Ground Interiors.asset";
    public const string BasicWaterPath = Folder + "/BasicWater.aseprite";
    public const string DirtPath = "Assets/Art/World/Tilemaps/Dirt/Tiles/Dirt.asset";
    private static readonly string[] Layers = {"Grass", "Dirt", "Water"};
    internal static bool IsRefreshingSourceSlices { get; private set; }

    [MenuItem("Tools/Tiles/Set Up Stateful RiverBank Assets")]
    public static void Create()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Set up outside Play Mode.");
        EnsureFolder(Folder);
        var rules = AssetDatabase.LoadAssetAtPath<RiverBankRuleTile>(RulesPath);
        // The existing RiverBank asset is authoritative. Defaults are local, sprite-free bootstrap data.
        var definitions = rules != null ? RiverBankRuleDefinitions.Capture(rules) : RiverBankRuleDefinitions.Defaults();
        var oldInterior = rules != null ? rules.Variants.SingleOrDefault(v => v.Key == "Interior") : null;
        string defaultKey = rules != null ? rules.Resolve(rules.m_DefaultSprite).Key : "Interior";
        var sourceKeys = (rules != null ? rules.Variants.Select(v => v.Key) : Enumerable.Empty<string>())
            .Concat(definitions.SelectMany(d => d.VariantKeys)).Where(key => key != "Interior").Distinct().ToArray();
        var coordinates = sourceKeys.Select(RiverBankRuleDefinitions.Cell).ToArray();
        Slice(coordinates);
        var sprites = AssetDatabase.LoadAllAssetsAtPath(Source).OfType<Sprite>().ToDictionary(s => s.name);
        if (rules == null)
        {
            rules = ScriptableObject.CreateInstance<RiverBankRuleTile>();
            AssetDatabase.CreateAsset(rules, RulesPath);
        }
        var oldTiles = AssetDatabase.LoadAllAssetsAtPath(RulesPath).OfType<Tile>().ToDictionary(t => t.name);
        var variants = new Dictionary<string, RiverBankRuleTile.Variant>();
        var readbacks = new Dictionary<Texture2D,Texture2D>();
        try
        {
            foreach (var item in coordinates)
            {
                string key = item.x + "_" + item.y;
                var variant = new RiverBankRuleTile.Variant {Key = key};
                var layerSprites = new List<Sprite>();
                foreach (string layer in Layers)
                {
                    var sprite = sprites[SliceName(layer, item)];
                    if (!HasPixels(sprite, readbacks)) sprite = null;
                    layerSprites.Add(sprite);
                    var tile = GetTile(rules, oldTiles, layer + "_" + key, sprite);
                    if (layer == "Grass") variant.Grass = tile;
                    else if (layer == "Dirt") variant.Dirt = tile;
                    else variant.Water = tile;
                }
                variant.Preview = layerSprites.FirstOrDefault(s => s != null);
                if (variant.Preview == null) throw new InvalidOperationException("Mapped shoreline cell is empty on every layer: " + key);
                variants.Add(key, variant);
            }
            // Keep authored interior references. Dirt/BasicWater are defaults for a new asset only.
            var interior = new RiverBankRuleTile.Variant {Key = "Interior"};
            var dirt = AssetDatabase.LoadAssetAtPath<RuleTile>(DirtPath);
            if (dirt == null) throw new InvalidOperationException("Missing basic Dirt RuleTile.");
            interior.Preview = oldInterior != null ? oldInterior.Preview : dirt.m_DefaultSprite;
            interior.Grass = oldInterior != null ? oldInterior.Grass : dirt;
            interior.Dirt = oldInterior != null ? oldInterior.Dirt : dirt;
            interior.Water = oldInterior != null ? oldInterior.Water : GetTile(rules, oldTiles, "Water_Interior", LoadBasicWaterSprite());
            variants.Add(interior.Key, interior);
            // Retain the obsolete prototype subtile's ID, but drop its unused legacy grass/water-sheet sprite.
            if (oldTiles.TryGetValue("Grass_Interior", out var retired) &&
                !variants.Values.Any(v => v.Grass == retired || v.Dirt == retired || v.Water == retired))
                GetTile(rules, oldTiles, retired.name, dirt.m_DefaultSprite);
            rules.Variants = variants.Values.ToList();
            rules.m_TilingRules = definitions.Select(definition => definition.Bind(variants)).ToList();
            rules.m_DefaultSprite = variants[defaultKey].Preview;
            rules.m_DefaultColliderType = Tile.ColliderType.None;
            rules.name = "RiverBank Rules";
            rules.InvalidateVariants();
            rules.UpdateNeighborPositions();
            EditorUtility.SetDirty(rules);
            AssetDatabase.SaveAssetIfDirty(rules);
        }
        finally { foreach (var read in readbacks.Values) UnityEngine.Object.DestroyImmediate(read); }
        var interiors = AssetDatabase.LoadAssetAtPath<TileSet>(GroundInteriorsPath);
        if (interiors == null)
        {
            interiors = ScriptableObject.CreateInstance<TileSet>();
            AssetDatabase.CreateAsset(interiors, GroundInteriorsPath);
        }
        var groundInterior = rules.Variants.Single(v => v.Key == "Interior");
        interiors.Tiles = new[] {groundInterior.Grass, groundInterior.Dirt}.Distinct().ToList();
        EditorUtility.SetDirty(interiors);
        AssetDatabase.SaveAssetIfDirty(interiors);
        if (AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath) == null)
        {
            var preview = EditorSceneManager.NewPreviewScene();
            try
            {
                var root = CreateRoot(rules, preview);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally { EditorSceneManager.ClosePreviewScene(preview); }
        }
        Debug.Log("RiverBank assets ready. Drag RiverBank/RiverBank.prefab into a scene; paint RiverBank Rules on Logical. Ground/water are derived. Original scene terrain is untouched. Interiors use the basic Dirt RuleTile and BasicWater artwork.", rules);
    }

    [MenuItem("Tools/Tiles/Fix RiverBank Ground Interiors")]
    public static void FixGroundInteriors()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Fix outside Play Mode.");
        var rules = AssetDatabase.LoadAssetAtPath<RiverBankRuleTile>(RulesPath);
        var dirt = AssetDatabase.LoadAssetAtPath<RuleTile>(DirtPath);
        if (rules == null || dirt == null) throw new InvalidOperationException("Missing RiverBank rules or basic Dirt RuleTile.");
        var interior = rules.Variants.Single(v => v.Key == "Interior");
        var oldPreview = interior.Preview;
        Undo.RecordObject(rules, "Fix RiverBank ground interiors");
        interior.Grass = dirt;
        interior.Dirt = dirt;
        interior.Preview = dirt.m_DefaultSprite;
        foreach (var rule in rules.m_TilingRules)
            for (int i = 0; i < rule.m_Sprites.Length; i++)
                if (rule.m_Sprites[i] == oldPreview) rule.m_Sprites[i] = interior.Preview;
        if (rules.m_DefaultSprite == oldPreview) rules.m_DefaultSprite = interior.Preview;
        rules.InvalidateVariants();
        rules.UpdateNeighborPositions();
        EditorUtility.SetDirty(rules);
        AssetDatabase.SaveAssetIfDirty(rules);
        var interiors = AssetDatabase.LoadAssetAtPath<TileSet>(GroundInteriorsPath);
        if (interiors != null)
        {
            Undo.RecordObject(interiors, "Fix RiverBank interior allow-list");
            interiors.Tiles = new List<TileBase> {dirt};
            EditorUtility.SetDirty(interiors);
            AssetDatabase.SaveAssetIfDirty(interiors);
        }
        RiverBankAuthoringRefresh.RefreshAll();
        Debug.Log("RiverBank ground interiors now reference the actual basic Dirt RuleTile in every state. Shoreline rules, water and source imports unchanged.", rules);
    }

    [MenuItem("Tools/Tiles/Use BasicWater For RiverBank Interiors")]
    public static void FixWaterInteriors()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Fix outside Play Mode.");
        var sprite = LoadBasicWaterSprite();
        var rules = AssetDatabase.LoadAssetAtPath<RiverBankRuleTile>(RulesPath);
        if (rules == null) throw new InvalidOperationException("Missing RiverBank rules.");
        var interior = rules.Variants.Single(v => v.Key == "Interior");
        var tiles = AssetDatabase.LoadAllAssetsAtPath(RulesPath).OfType<Tile>().ToDictionary(t => t.name);
        Undo.RecordObject(rules, "Use BasicWater for RiverBank interiors");
        if (tiles.TryGetValue("Water_Interior", out var existing)) Undo.RecordObject(existing, "Use BasicWater sprite");
        interior.Water = GetTile(rules, tiles, "Water_Interior", sprite);
        rules.InvalidateVariants();
        EditorUtility.SetDirty(rules);
        AssetDatabase.SaveAssetIfDirty(rules);
        RiverBankAuthoringRefresh.RefreshAll();
        Debug.Log("RiverBank water interiors now use BasicWater. Shoreline art, ground, source imports and scene painting unchanged.", rules);
    }

    private static Sprite LoadBasicWaterSprite()
    {
        var sprites = AssetDatabase.LoadAllAssetsAtPath(BasicWaterPath).OfType<Sprite>().ToArray();
        if (sprites.Length != 1 || sprites[0].rect.size != new Vector2(32,32) || sprites[0].pixelsPerUnit != 32)
            throw new InvalidOperationException("BasicWater must provide one 32x32, 32-PPU sprite.");
        return sprites[0];
    }

    public static GameObject CreateRoot(RiverBankRuleTile rules, UnityEngine.SceneManagement.Scene scene)
    {
        var root = new GameObject("RiverBank", typeof(Grid));
        root.tag = "Tilemaps";
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
        Tilemap Map(string name, string layer) {
            var go = new GameObject(name, typeof(Tilemap), typeof(TilemapRenderer));
            go.transform.SetParent(root.transform, false);
            go.layer = LayerMask.NameToLayer(layer);
            return go.GetComponent<Tilemap>();
        }
        var source = Map("Logical", "Default");
        var ground = Map("Ground", "Tilemap");
        var water = Map("Water", "Water");
        ground.gameObject.AddComponent<TilemapCollider2D>();
        water.gameObject.AddComponent<TilemapCollider2D>();
        var groundRenderer = ground.GetComponent<TilemapRenderer>();
        groundRenderer.sortingLayerName = "Background";
        groundRenderer.sortingOrder = -4; // Above the usual -5 base ground, below authored cliffs.
        groundRenderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(
            AssetDatabase.GUIDToAssetPath("a97c105638bdf8b4a8650670310a4cd3"));
        if (groundRenderer.sharedMaterial == null) throw new InvalidOperationException("Missing standard terrain material.");
        var waterRenderer = water.GetComponent<TilemapRenderer>();
        waterRenderer.sortingLayerName = "Forebackground";
        waterRenderer.sortingOrder = -5;
        waterRenderer.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Shaders/WaterBodies/FullWater.mat");
        var controller = source.gameObject.AddComponent<RiverBankController>();
        controller.Configure(rules, ground, water);
        return root;
    }

    private static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        string parent = Path.GetDirectoryName(path).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
    }

    private static Tile GetTile(RiverBankRuleTile owner, Dictionary<string,Tile> existing, string name, Sprite sprite)
    {
        if (sprite == null) return null; // Empty sprite cells must not acquire a full-rectangle fallback collider.
        if (!existing.TryGetValue(name, out var tile))
        {
            tile = ScriptableObject.CreateInstance<Tile>();
            tile.name = name;
            AssetDatabase.AddObjectToAsset(tile, owner);
            existing.Add(name, tile);
        }
        tile.sprite = sprite;
        // Align single-sprite art without changing its importer, authored pivot or physics outlines.
        Vector2 offset = (sprite.pivot - sprite.rect.size * .5f) / sprite.pixelsPerUnit;
        tile.transform = Matrix4x4.Translate(new Vector3(offset.x, offset.y, 0));
        tile.colliderType = Tile.ColliderType.Sprite;
        tile.flags = TileFlags.LockAll;
        EditorUtility.SetDirty(tile);
        return tile;
    }

    private static string SliceName(string layer, Vector2Int cell) => "RiverBank_" + layer + "_" + cell.x + "_" + cell.y;

    [MenuItem("Tools/Tiles/Refresh RiverBank Source Slices")]
    public static void RefreshSourceSlices()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Refresh outside Play Mode.");
        var rules = AssetDatabase.LoadAssetAtPath<RiverBankRuleTile>(RulesPath);
        if (rules == null) throw new InvalidOperationException("Missing RiverBank rules; set up the assets first.");
        var cells = rules.Variants.Where(v => v.Key != "Interior")
            .Select(v => RiverBankRuleDefinitions.Cell(v.Key)).Distinct().ToArray();
        Slice(cells);
        rules.InvalidateVariants();
        RiverBankAuthoringRefresh.RefreshAll();
    }

    private static void Slice(Vector2Int[] cells)
    {
        if (IsRefreshingSourceSlices) throw new InvalidOperationException("RiverBank slice refresh is already running.");
        var originalImporter = (AsepriteImporter)AssetImporter.GetAtPath(Source);
        if (originalImporter == null) throw new InvalidOperationException("Missing RiverBank Aseprite importer.");
        var originalMode = originalImporter.importMode;
        IsRefreshingSourceSlices = true;
        try { SliceCore(cells); }
        catch
        {
            // An invalid/in-progress art edit must not leave the source in the temporary animated mode.
            var importer = (AsepriteImporter)AssetImporter.GetAtPath(Source);
            if (importer != null && importer.importMode != originalMode)
            {
                importer.importMode = originalMode;
                EditorUtility.SetDirty(importer);
                AssetDatabase.WriteImportSettingsIfDirty(Source);
                AssetDatabase.ImportAsset(Source, ImportAssetOptions.ForceUpdate);
            }
            throw;
        }
        finally { IsRefreshingSourceSlices = false; }
    }

    private static void SliceCore(Vector2Int[] cells)
    {
        var importer = (AsepriteImporter)AssetImporter.GetAtPath(Source);
        if (importer == null || importer.spritePixelsPerUnit != 32) throw new InvalidOperationException("Expected 32-PPU RiverBank Aseprite importer.");
        // Refresh native per-layer packing first. SpriteSheet mode intentionally does not maintain whole-layer rects.
        // Each mode keeps its own metadata, so existing sliced sprite IDs/custom outlines survive this pass.
        importer.importMode = FileImportModes.AnimatedSprite;
        // Layer visibility is an artist's editing aid, not a terrain-state selection.
        importer.includeHiddenLayers = true;
        importer.layerImportMode = LayerImportModes.IndividualLayers;
        importer.mosaicPadding = Math.Max(32u, importer.mosaicPadding);
        importer.generatePhysicsShape = true;
        // Native animated metadata otherwise keeps stale manual whole-layer rects when packing changes.
        // Refresh only that temporary mode's layer rects; SpriteSheet IDs and custom tile outlines stay intact.
        var packing = new SerializedObject(importer);
        packing.FindProperty("m_AnimatedSpriteImportData").ClearArray();
        packing.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(importer);
        AssetDatabase.WriteImportSettingsIfDirty(Source);
        AssetDatabase.ImportAsset(Source, ImportAssetOptions.ForceUpdate);
        importer = (AsepriteImporter)AssetImporter.GetAtPath(Source);
        var roots = AssetDatabase.LoadAllAssetsAtPath(Source).OfType<Sprite>()
            .Where(s => Layers.Contains(s.name)).ToDictionary(s => s.name);
        if (roots.Count != 3) throw new InvalidOperationException("Expected separate Grass, Dirt, Water layer sprites.");
        importer.importMode = FileImportModes.SpriteSheet;
        var provider = (ISpriteEditorDataProvider)importer;
        provider.InitSpriteEditorDataProvider();
        var rects = provider.GetSpriteRects().ToList();
        foreach (var root in AssetDatabase.LoadAllAssetsAtPath(Source).OfType<Sprite>().Where(s => s.name == "Template" || Layers.Contains(s.name)))
        {
            var entry = rects.FirstOrDefault(r => r.name == root.name);
            if (entry == null)
            {
                entry = new SpriteRect {name = root.name, spriteID = RootSpriteId(importer, root.name)};
                rects.Add(entry);
            }
            entry.rect = root.rect;
            entry.alignment = SpriteAlignment.Custom;
            entry.pivot = root.pivot / root.rect.size;
        }
        var metadata = new SerializedObject(importer);
        int canvasHeight = metadata.FindProperty("m_CanvasSize").vector2IntValue.y;
        var layerData = metadata.FindProperty("m_AsepriteLayers");
        foreach (string layer in Layers)
        {
            RectInt cel = default;
            bool found = false;
            for (int i = 0; i < layerData.arraySize; i++)
            {
                var data = layerData.GetArrayElementAtIndex(i);
                if (data.FindPropertyRelative("m_Name").stringValue != layer) continue;
                var cels = data.FindPropertyRelative("m_Cells");
                if (cels.arraySize != 1) throw new InvalidOperationException("RiverBank requires one frame per layer.");
                cel = cels.GetArrayElementAtIndex(0).FindPropertyRelative("m_CellRect").rectIntValue;
                found = true;
            }
            if (!found) throw new InvalidOperationException("Missing original cel bounds for " + layer);
            foreach (var cell in cells)
            {
                string name = SliceName(layer, cell);
                var rect = new Rect(roots[layer].rect.x + cell.x * 32 - cel.x,
                    roots[layer].rect.y + canvasHeight - (cell.y + 1) * 32 - cel.y, 32, 32);
                var bounds = new Rect(0,0,roots[layer].texture.width,roots[layer].texture.height);
                if (!bounds.Contains(rect.min) || rect.xMax > bounds.xMax || rect.yMax > bounds.yMax)
                    throw new InvalidOperationException("Slice outside native atlas: " + name);
                var entry = rects.FirstOrDefault(r => r.name == name);
                if (entry == null)
                {
                    entry = new SpriteRect {name = name, spriteID = GUID.Generate()};
                    rects.Add(entry);
                }
                entry.rect = rect;
                entry.pivot = new Vector2(.5f,.5f);
                entry.alignment = SpriteAlignment.Center;
            }
        }
        provider.SetSpriteRects(rects.ToArray());
        EditorUtility.SetDirty(importer);
        AssetDatabase.WriteImportSettingsIfDirty(Source);
        AssetDatabase.ImportAsset(Source, ImportAssetOptions.ForceUpdate);
    }

    private static GUID RootSpriteId(AsepriteImporter importer, string name)
    {
        var metadata = new SerializedObject(importer);
        foreach (string list in new[] {"m_AnimatedSpriteImportData", "m_TileSetImportData", "m_SpriteSheetImportData"})
        {
            var entries = metadata.FindProperty(list);
            if (entries == null) continue;
            for (int i = 0; i < entries.arraySize; i++)
            {
                var entry = entries.GetArrayElementAtIndex(i);
                if (entry.FindPropertyRelative("m_Name").stringValue == name)
                    return new GUID(entry.FindPropertyRelative("m_SpriteID").stringValue);
            }
        }
        throw new InvalidOperationException("Missing stable root sprite ID for " + name);
    }

    private static bool HasPixels(Sprite sprite, Dictionary<Texture2D,Texture2D> cache)
    {
        if (!cache.TryGetValue(sprite.texture, out var read))
        {
            var texture = sprite.texture;
            var rt = RenderTexture.GetTemporary(texture.width,texture.height,0,RenderTextureFormat.ARGB32);
            var previous = RenderTexture.active;
            try
            {
                Graphics.Blit(texture,rt);
                RenderTexture.active = rt;
                read = new Texture2D(texture.width,texture.height,TextureFormat.RGBA32,false);
                read.ReadPixels(new Rect(0,0,texture.width,texture.height),0,0);
                read.Apply();
                cache.Add(texture,read);
            }
            finally { RenderTexture.active = previous; RenderTexture.ReleaseTemporary(rt); }
        }
        return read.GetPixels((int)sprite.rect.x,(int)sprite.rect.y,32,32).Any(c => c.a > .001f);
    }
}
