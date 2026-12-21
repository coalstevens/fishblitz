using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class DialogueBubbleSetup
{
    private static readonly string[] Prefabs = {
        "Assets/Core/Player/Player.prefab", "Assets/NPCs/Maron.prefab",
        "Assets/NPCs/SittingGerard.prefab", "Assets/NPCs/UnconsciousGerard.prefab"
    };

    [MenuItem("Tools/Dialogue/Rebind Bubble Art")]
    public static void Rebind()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Rebind outside Play Mode.");
        int sensorLayer = LayerMask.NameToLayer("WorldSensors");
        if (sensorLayer < 0) throw new InvalidOperationException("Dialogue fade requires the WorldSensors layer.");
        var sprites = AssetDatabase.LoadAllAssetsAtPath("Assets/Art/UI/HUD/ChatBubble.aseprite").OfType<Sprite>().ToArray();
        var art = Enumerable.Range(0, 7).Select(i => sprites.Single(s => s.name == $"ChatBubble_{i}")).ToArray();
        foreach (string path in Prefabs)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                foreach (var dialogue in root.GetComponentsInChildren<DialogueController>(true))
                {
                    if (!dialogue.TryGetComponent<PixelTextRenderer>(out var text))
                        text = dialogue.gameObject.AddComponent<PixelTextRenderer>();
                    var textSettings = new SerializedObject(text);
                    // These are gameplay-driven messages, not authored startup text.
                    textSettings.FindProperty("_text").stringValue = string.Empty;
                    string fontPath = path == "Assets/NPCs/Maron.prefab"
                        ? "Assets/Art/Fonts/8pxFont.asset" : "Assets/Art/Fonts/MediumFont.asset";
                    textSettings.FindProperty("_font").objectReferenceValue = AssetDatabase.LoadAssetAtPath<PixelFont>(fontPath);
                    textSettings.FindProperty("_color").colorValue = new Color(237f / 255f, 235f / 255f, 216f / 255f, 1f);
                    textSettings.FindProperty("_sortingLayerName").stringValue = "PopUps";
                    textSettings.FindProperty("_maxWrapWidth").intValue = 160;
                    textSettings.ApplyModifiedPropertiesWithoutUndo();
                    if (!dialogue.TryGetComponent<DialogueBubble>(out var bubble))
                    {
                        bubble = dialogue.gameObject.AddComponent<DialogueBubble>();
                        string bodyName = path.Contains("Player.prefab") ? "FlatSprite" : path.Contains("Maron.prefab") ? "Maron_Main" : root.name;
                        var body = root.GetComponentsInChildren<SpriteRenderer>(true).FirstOrDefault(r => r.name == bodyName && r.sprite != null);
                        if (body != null)
                        {
                            Vector3 top = body.transform.TransformPoint(new Vector3(body.sprite.bounds.center.x, body.sprite.bounds.max.y, 0f));
                            dialogue.transform.position = top + Vector3.up * (2f / 32f);
                            Vector3 local = dialogue.transform.localPosition;
                            dialogue.transform.localPosition = new Vector3(Mathf.Round(local.x * 32f) / 32f, Mathf.Round(local.y * 32f) / 32f, 0f);
                        }
                    }
                    var settings = new SerializedObject(bubble);
                    var pieces = settings.FindProperty("_pieces");
                    pieces.arraySize = 9;
                    int[] indices = { 0, 3, 0, 1, 4, 1, 2, 5, 2 };
                    string[] names = { "Bottom left", "Bottom middle", "Bottom right", "Middle left", "Centre", "Middle right", "Top left", "Top middle", "Top right" };
                    for (int i = 0; i < 9; i++)
                        pieces.GetArrayElementAtIndex(i).objectReferenceValue = Make("Bubble " + names[i], art[indices[i]], i % 3 == 2, 0);
                    settings.FindProperty("_tail").objectReferenceValue = Make("Bubble tail", art[6], false, 1);
                    settings.FindProperty("_bottomAfterTail").objectReferenceValue = Make("Bubble Bottom after tail", art[3], false, 0);
                    var sensor = dialogue.transform.Find("Bubble Fade Sensor");
                    if (sensor == null) sensor = new GameObject("Bubble Fade Sensor").transform;
                    sensor.SetParent(dialogue.transform, false);
                    sensor.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
                    sensor.localScale = Vector3.one;
                    sensor.gameObject.layer = sensorLayer;
                    if (!sensor.TryGetComponent<BoxCollider2D>(out var collider)) collider = sensor.gameObject.AddComponent<BoxCollider2D>();
                    collider.isTrigger = true;
                    collider.enabled = false;
                    if (!sensor.TryGetComponent<ReduceOpacityWhenPlayerBehind>(out var fade)) fade = sensor.gameObject.AddComponent<ReduceOpacityWhenPlayerBehind>();
                    fade.enabled = false;
                    var fadeSettings = new SerializedObject(fade);
                    fadeSettings.FindProperty("_visualTarget").objectReferenceValue = dialogue.transform;
                    fadeSettings.ApplyModifiedPropertiesWithoutUndo();
                    settings.FindProperty("_occlusionCollider").objectReferenceValue = collider;
                    settings.FindProperty("_occlusionFade").objectReferenceValue = fade;
                    settings.ApplyModifiedPropertiesWithoutUndo();
                    text.Rebuild();
                    bubble.Refresh();
                    // Empty text hides pooled glyphs, but old editor-preview children may be serialized.
                    for (int i = dialogue.transform.childCount - 1; i >= 0; i--)
                    {
                        var child = dialogue.transform.GetChild(i);
                        if (child.name == "Glyph") UnityEngine.Object.DestroyImmediate(child.gameObject);
                    }

                    SpriteRenderer Make(string name, Sprite sprite, bool flip, int order)
                    {
                        var child = dialogue.transform.Find(name);
                        var renderer = child != null ? child.GetComponent<SpriteRenderer>()
                            : new GameObject(name, typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                        renderer.transform.SetParent(dialogue.transform, false);
                        renderer.transform.localScale = Vector3.one;
                        renderer.sprite = sprite;
                        renderer.flipX = flip;
                        renderer.drawMode = SpriteDrawMode.Simple;
                        renderer.sharedMaterial = AssetDatabase.GetBuiltinExtraResource<Material>("Sprites-Default.mat");
                        renderer.sortingLayerName = "PopUps";
                        renderer.sortingOrder = textSettings.FindProperty("_sortingOrder").intValue - 3 + order;
                        renderer.enabled = false;
                        return renderer;
                    }
                }
                PrefabUtility.SaveAsPrefabAsset(root, path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        AssetDatabase.SaveAssets();
        Debug.Log("Dialogue bubble art bound on player and NPC prefabs.");
    }

    public static void RebindAndCheck()
    {
        Rebind();
        FishingTickerArtSetup.Rebind();
        DialogueBubbleChecks.Run();
        FishingViewChecks.Run();
    }
}
