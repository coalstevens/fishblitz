using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.LowLevel;

public static class GrassWindChecks
{
    [MenuItem("Tools/Spawning/Run Grass Wind Checks")]
    public static void Run()
    {
        Check(EditorApplication.isPlaying, "Run Grass Wind Checks in Play Mode.");
        SetPlayerLoopCallback(true);
        Debug.Log("Grass wind checks scheduled for the next player update.");
    }

    // OverrideGeometry must run inside the player loop, not even a Play Mode menu callback.
    private static void SetPlayerLoopCallback(bool install)
    {
        var loop = PlayerLoop.GetCurrentPlayerLoop();
        for (int i = 0; i < loop.subSystemList.Length; i++)
        {
            if (loop.subSystemList[i].type != typeof(UnityEngine.PlayerLoop.Update)) continue;
            var callbacks = new System.Collections.Generic.List<PlayerLoopSystem>(loop.subSystemList[i].subSystemList);
            callbacks.RemoveAll(s => s.type == typeof(GrassWindChecks));
            if (install) callbacks.Add(new PlayerLoopSystem { type = typeof(GrassWindChecks), updateDelegate = RunChecks });
            loop.subSystemList[i].subSystemList = callbacks.ToArray();
        }
        PlayerLoop.SetPlayerLoop(loop);
    }

    private static void RunChecks()
    {
        SetPlayerLoopCallback(false);
        string[] prefabs = { "Cut", "Small", "Medium", "Tall" };
        string[] materials = { "ShortGrass", "ShortGrass", "MediumGrass", "TallGrass" };
        int[] vertices = { 10, 10, 10, 10 };
        var shader = AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/Wind/GrassFoliage.shadergraph");
        Check(shader != null && !ShaderUtil.ShaderHasError(shader), "Grass shader failed to import/compile.");
        var playerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Core/Player/Player.prefab");
        Check(playerPrefab != null && playerPrefab.GetComponent<PlayerGrassInteraction>() != null,
            "Player prefab needs the grass interaction broadcaster.");
        float previousBend = -1;
        for (int i = 0; i < prefabs.Length; i++)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"Assets/Art/World/Tilemaps/Grass/{prefabs[i]} Grass.prefab");
            var material = AssetDatabase.LoadAssetAtPath<Material>($"Assets/Shaders/Wind/{materials[i]}.mat");
            Check(prefab != null && material != null && material.shader == shader, "Grass asset/material wiring failed.");
            ShaderUtil.CompilePass(material, 0, true);
            Check(!ShaderUtil.ShaderHasError(shader), "Grass shader pass failed to compile.");
            Check(material.HasProperty("_GrassSpriteUVRect"), "Grass-local UV rectangle property missing.");
            Check(material.HasProperty("_GrassInteractionBase"), "Grass interaction base property missing.");
            float bend = material.GetFloat("_BendScaler");
            Check(bend >= previousBend, "Bend tuning should not decrease from cut to tall; shared amplitudes are allowed.");
            previousBend = bend;
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var renderer = instance.GetComponent<SpriteRenderer>();
                var subdivider = instance.GetComponent<SpriteSubdivider>();
                var selector = instance.GetComponent<SelectRandomSprite>();
                Check(renderer != null && subdivider != null && selector != null && renderer.sharedMaterial == material,
                    "Grass prefab needs renderer, selector and subdivider with the expected shared material.");
                var serialized = new SerializedObject(selector);
                var variants = serialized.FindProperty("sprites");
                var sources = new Sprite[variants.arraySize];
                var sourceCounts = new int[sources.Length];
                for (int v = 0; v < sources.Length; v++)
                {
                    sources[v] = (Sprite)variants.GetArrayElementAtIndex(v).FindPropertyRelative("sprite").objectReferenceValue;
                    sourceCounts[v] = sources[v] != null ? sources[v].vertices.Length : 0;
                }
                instance.transform.position = new Vector3(7f, -3f, 0f);
                instance.transform.localScale = new Vector3(1.5f, 0.75f, 1f);
                renderer.flipX = true;
                subdivider.Regenerate(); // Must select the variant before cloning, regardless of Start order.
                var clone = renderer.sprite;
                Check(clone != null && clone.vertices.Length == vertices[i], "Unexpected subdivision vertex count.");
                selector.EnsureSelected(); // Models selector Start occurring after subdivision.
                Check(renderer.sprite == clone, "Selector overwrote the subdivided clone.");
                subdivider.Regenerate();
                Check(renderer.sprite == clone, "Repeated regeneration leaked/replaced an unchanged clone.");
                var block = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(block);
                Vector4 uvRect = block.GetVector("_GrassSpriteUVRect");
                Check(uvRect.z > 0 && uvRect.w > 0, "Per-sprite UV rectangle missing; roots cannot be pinned reliably.");
                Vector4 bounds = block.GetVector("_GrassSpriteBounds");
                Check(bounds.z > 0 && bounds.w > 0, "Per-sprite grass bounds were not supplied.");
                Vector4 interactionBase = block.GetVector("_GrassInteractionBase");
                var expectedBase = instance.transform.TransformPoint(
                    new Vector3(-(bounds.x + bounds.z * 0.5f), bounds.y, 0f));
                Check(Vector3.Distance(new Vector3(interactionBase.x, interactionBase.y, interactionBase.z), expectedBase) < 0.0001f,
                    "Grass interaction base must respect world position, scale and sprite flips.");
                Check(Mathf.Abs(interactionBase.w - bounds.w * 0.75f) < 0.0001f,
                    "Grass interaction height must respect world scale.");
                float minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
                bool hasPinnedBoundaryRow = false;
                foreach (var vertex in clone.vertices)
                {
                    minY = Mathf.Min(minY, vertex.y);
                    maxY = Mathf.Max(maxY, vertex.y);
                    if (Mathf.Abs((vertex.y - bounds.y) / bounds.w - 0.25f) < 0.0001f)
                        hasPinnedBoundaryRow = true;
                }
                Check(hasPinnedBoundaryRow, "Grass needs a vertex row at the pinned lower-quarter boundary.");
                Check(Mathf.Abs(minY - bounds.y) < 0.0001f && Mathf.Abs(maxY - bounds.y - bounds.w) < 0.0001f,
                    "Subdivided geometry and grass-local height bounds disagree.");
                Sprite replacement = null;
                foreach (var source in sources)
                    if (source != null && source.rect != clone.rect) { replacement = source; break; }
                if (replacement == null && sources.Length > 0) replacement = sources[0];
                if (replacement != null)
                {
                    renderer.sprite = replacement;
                    subdivider.Regenerate();
                    Check(renderer.sprite != replacement && renderer.sprite.vertices.Length == vertices[i],
                        "Changing source did not produce a new subdivided clone.");
                    renderer.GetPropertyBlock(block);
                    bounds = block.GetVector("_GrassSpriteBounds");
                    Check(Mathf.Abs(bounds.w - replacement.rect.height / replacement.pixelsPerUnit) < 0.0001f,
                        "Changing source failed to refresh grass-local bounds.");
                }
                for (int v = 0; v < sources.Length; v++)
                    if (sources[v] != null) Check(sources[v].vertices.Length == sourceCounts[v], "Imported sprite geometry was modified.");
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(instance);
            }
        }
        Debug.Log("Grass wind checks passed: shader/material wiring, height tuning, variant ordering, subdivision, clone reuse, source replacement and local bounds.");
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
