using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

public static class BorderForestSetup
{
    private const string Folder = "Assets/Shaders/BorderForest/";

    [MenuItem("Tools/Environment/Set Up Lobby Border Forest")]
    private static void SetupLobby()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Set up the forest outside Play Mode.");
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != "Assets/Scenes/Lobby.unity")
            throw new InvalidOperationException("Open Lobby first; this command only edits the active Lobby scene.");
        Transform world = scene.GetRootGameObjects().Select(g => g.transform).SingleOrDefault(t => t.name == "World");
        Transform target = world != null ? world.Find("Tilemaps/Border") : null;
        if (target == null || !target.TryGetComponent(out Tilemap map))
            throw new InvalidOperationException("Missing World/Tilemaps/Border tilemap.");
        BorderForestRenderer forest = target.GetComponent<BorderForestRenderer>();
        if (forest == null)
        {
            forest = Undo.AddComponent<BorderForestRenderer>(target.gameObject);
            Configure(forest);
        }
        else Undo.RecordObject(forest, "Rebuild border forest");
        bool ready = forest.TryRebuild();
        EditorSceneManager.MarkSceneDirty(scene);
        Selection.activeGameObject = target.gameObject;
        if (!ready) return;
        Debug.Log("Border forest configured. Scene is NOT saved. Tune the component and use Rebuild Border Forest after painting. Paint several rows deep (about 9 units for the full fade).", forest);
    }

    private static void Configure(BorderForestRenderer forest)
    {
        var data = new SerializedObject(forest);
        data.FindProperty("_bakeShader").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Shader>(Folder + "BorderForestBake.shader");
        data.FindProperty("_displayMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(Folder + "BorderForest.mat");
        data.FindProperty("_larch").objectReferenceValue = LoadSprite("Assets/Art/World/Vegetation/Trees/Larch.aseprite", "Larch_Frame_0");
        data.FindProperty("_spruce").objectReferenceValue = LoadSprite("Assets/Art/World/Vegetation/Trees/Spruce.aseprite", "Spruce");
        data.ApplyModifiedPropertiesWithoutUndo();
    }

    private static Sprite LoadSprite(string path, string name)
    {
        return AssetDatabase.LoadAllAssetsAtPath(path).OfType<Sprite>().Single(s => s.name == name);
    }

    [MenuItem("Tools/Environment/Run Border Forest Checks")]
    private static void Checks()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Run checks outside Play Mode.");
        Shader bake = AssetDatabase.LoadAssetAtPath<Shader>(Folder + "BorderForestBake.shader");
        Material display = AssetDatabase.LoadAssetAtPath<Material>(Folder + "BorderForest.mat");
        Assert.IsNotNull(bake); Assert.IsNotNull(display);
        Assert.IsFalse(ShaderUtil.ShaderHasError(bake), "Bake shader import errors.");
        Assert.IsFalse(ShaderUtil.ShaderHasError(display.shader), "Display graph import errors.");
        Scene preview = EditorSceneManager.NewPreviewScene();
        Tile tile = ScriptableObject.CreateInstance<Tile>();
        Texture2D readback = null;
        RenderTexture previous = RenderTexture.active;
        try
        {
            var root = new GameObject("Border forest test", typeof(Grid));
            SceneManager.MoveGameObjectToScene(root, preview);
            var child = new GameObject("Border", typeof(Tilemap), typeof(TilemapRenderer));
            child.transform.SetParent(root.transform, false);
            Tilemap map = child.GetComponent<Tilemap>();
            // Closed square ring, empty interior around the default seed (0,0).
            for (int y = -6; y <= 6; y++)
            for (int x = -6; x <= 6; x++)
                if (Mathf.Abs(x) >= 3 || Mathf.Abs(y) >= 3) map.SetTile(new Vector3Int(x, y, 0), tile);
            BorderForestRenderer forest = child.AddComponent<BorderForestRenderer>();
            Configure(forest);
            Assert.IsTrue(forest.TryRebuild(), "Closed-ring bake failed.");
            TilemapRenderer source = child.GetComponent<TilemapRenderer>();
            Assert.IsTrue(source.forceRenderingOff, "Successful bake must hide prototype tiles.");
            Assert.IsTrue(source.enabled, "Preview must not serialize a disabled source renderer.");
            SpriteRenderer[] chunks = child.GetComponentsInChildren<SpriteRenderer>();
            Assert.IsTrue(chunks.Length > 0, "No forest chunks.");
            Assert.IsTrue(chunks.All(c => c.sharedMaterial == display), "Display material must remain shared.");
            CheckRowSorting(chunks);
            readback = new Texture2D(512, 512, TextureFormat.RGBA32, false, true);
            Assert.IsTrue(HasVisiblePixels(chunks.Where(c => RowInfo(c).z > 0.5f).ToArray(), readback),
                "Tree-row bake produced no forest pixels.");
            Assert.IsTrue(forest.TryRebuild(), "Repeated bake failed.");
            Assert.AreEqual(chunks.Length, child.GetComponentsInChildren<SpriteRenderer>().Length, "Rebuild leaked chunks.");
            forest.enabled = false;
            Assert.IsFalse(source.forceRenderingOff, "Disable must restore source renderer.");
            Assert.AreEqual(0, child.transform.childCount, "Disable leaked chunks.");
            Assert.IsFalse(forest.TryRebuild(), "Disabled component must not report bake success.");
            forest.enabled = true;
            Assert.IsTrue(forest.TryRebuild(), "Re-enable/rebuild failed.");
            Assert.IsTrue(source.forceRenderingOff, "Re-enable must hide source tiles.");

            // Regression: a standalone strip entirely to the right of (0,0).
            // The playable-side point is outside even the padded occupied bounds.
            map.ClearAllTiles();
            for (int y = -4; y <= 4; y++)
            for (int x = 12; x <= 15; x++)
                map.SetTile(new Vector3Int(x, y, 0), tile);
            Assert.IsTrue(forest.TryRebuild(), "Outside-bounds interior point must support an open strip.");
            Assert.IsTrue(source.forceRenderingOff, "Open-strip bake must hide all source tiles.");
            Assert.IsTrue(HasVisiblePixels(child.GetComponentsInChildren<SpriteRenderer>(), readback),
                "Outside-point strip produced no forest pixels.");
            forest.enabled = false;
            Assert.IsFalse(source.forceRenderingOff, "Open-strip disable must restore source tiles.");
            Assert.AreEqual(0, child.transform.childCount, "Open-strip teardown leaked chunks.");
            Assert.IsFalse(ShaderUtil.ShaderHasError(bake), "Bake shader compilation errors.");
            Debug.Log("Border forest checks passed: closed ring, outside-point open strip, root-Y row orders, separate underfill, full-canopy cache bounds, visible tree pixels, rebuild and teardown. Still visually check player/prop interleaving on all four edges, seams and colour ramp.");
        }
        finally
        {
            RenderTexture.active = previous;
            if (readback != null) UnityEngine.Object.DestroyImmediate(readback);
            EditorSceneManager.ClosePreviewScene(preview);
            UnityEngine.Object.DestroyImmediate(tile);
        }
    }

    private static Vector4 RowInfo(SpriteRenderer renderer)
    {
        var block = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(block);
        return block.GetVector("_BorderForestRowInfo");
    }

    private static void CheckRowSorting(SpriteRenderer[] caches)
    {
        SpriteRenderer[] rows = caches.Where(c => RowInfo(c).z > 0.5f).ToArray();
        SpriteRenderer[] underfill = caches.Where(c => RowInfo(c).z < 0.5f).ToArray();
        Assert.IsTrue(rows.Length > 1, "Expected several tree-row renderers.");
        Assert.IsTrue(underfill.Length > 0, "Missing separate dark underfill.");
        Assert.IsTrue(rows.Select(r => r.sortingOrder).Distinct().Count() > 1, "Rows still share a flat order.");
        Assert.IsTrue(rows.Any(r => RowInfo(r).y > 0f) && rows.Any(r => RowInfo(r).y < 0f),
            "Closed ring must exercise northern and southern roots.");
        int main = SortingLayer.NameToID("Main");
        foreach (SpriteRenderer row in rows)
        {
            Vector4 info = RowInfo(row);
            Assert.AreEqual(main, row.sortingLayerID, "Rows must interleave on the gameplay sorting layer.");
            Assert.AreEqual(-Mathf.RoundToInt(info.y * 100f), row.sortingOrder, "Order must follow root Y, not canopy/chunk bottom.");
            var block = new MaterialPropertyBlock();
            row.GetPropertyBlock(block);
            Vector4 rect = block.GetVector("_BorderForestCacheRect");
            Assert.IsTrue(rect.y < info.y && rect.y + rect.w > info.y + 5f,
                "A row must contain the full tree below/above the root, not a clipped horizontal slice.");
            Assert.IsTrue(Mathf.Abs(rect.y * 32f - Mathf.Round(rect.y * 32f)) < 0.001f, "Strip must align to world pixels.");
            foreach (SpriteRenderer fill in underfill)
                Assert.IsTrue(SortingLayer.GetLayerValueFromID(fill.sortingLayerID) < SortingLayer.GetLayerValueFromID(row.sortingLayerID),
                    "Underfill must stay behind all sorted rows.");
        }
        foreach (var group in rows.GroupBy(r => RowInfo(r).x))
            Assert.AreEqual(1, group.Select(r => r.sortingOrder).Distinct().Count(), "X splits of one row must share an order.");
    }

    private static bool HasVisiblePixels(SpriteRenderer[] chunks, Texture2D readback)
    {
        bool visible = false;
        var block = new MaterialPropertyBlock();
        RenderTexture previous = RenderTexture.active;
        try
        {
            foreach (SpriteRenderer chunk in chunks)
            {
                chunk.GetPropertyBlock(block);
                var texture = block.GetTexture("_BorderForestCache") as RenderTexture;
                Assert.IsNotNull(texture);
                Assert.IsTrue(texture.IsCreated());
                readback.Reinitialize(texture.width, texture.height);
                RenderTexture.active = texture;
                readback.ReadPixels(new Rect(0, 0, texture.width, texture.height), 0, 0);
                readback.Apply();
                visible |= readback.GetPixels32().Any(p => p.a > 0);
            }
            return visible;
        }
        finally { RenderTexture.active = previous; }
    }
}
