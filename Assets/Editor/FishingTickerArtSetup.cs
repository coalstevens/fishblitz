using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Rebuilds the ticker prefab's authored art bindings after layout changes.</summary>
public static class FishingTickerArtSetup
{
    private const string Art = "Assets/Art/UI/Fishing/TickerHUD.aseprite";
    private const string HookArt = "Assets/Art/UI/Fishing/HOOK!.aseprite";
    private const string Prefab = "Assets/Core/Player/Fishing/TickerView.prefab";

    [MenuItem("Tools/Fishing/Rebind Ticker Art")]
    public static void Rebind()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Rebind outside Play Mode.");
        var sprites = AssetDatabase.LoadAllAssetsAtPath(Art).OfType<Sprite>().ToArray();
        var hookAssets = AssetDatabase.LoadAllAssetsAtPath(HookArt);
        var clip = hookAssets.OfType<AnimationClip>().Single();
        var controller = hookAssets.OfType<RuntimeAnimatorController>().Single();
        var binding = AnimationUtility.GetObjectReferenceCurveBindings(clip)
            .Single(b => b.type == typeof(SpriteRenderer) && b.propertyName == "m_Sprite" && b.path == "");
        var keys = AnimationUtility.GetObjectReferenceCurve(clip, binding);

        var root = PrefabUtility.LoadPrefabContents(Prefab);
        try
        {
            var view = root.GetComponent<FishingTickerView>();
            var so = new SerializedObject(view);
            var frame = (SpriteRenderer)so.FindProperty("_frame").objectReferenceValue;
            frame.name = "Frame left";
            frame.sprite = sprites.Single(s => s.name == "TickerHUD_5");
            frame.flipX = false;
            frame.transform.localScale = Vector3.one;
            var frameRight = Renderer("Frame right", frame, frame.sprite, frame.sortingOrder);
            frameRight.flipX = true;
            var middle = Renderer("Frame filler", frame, sprites.Single(s => s.name == "TickerHUD_6"), frame.sortingOrder);
            var timer = Renderer("Timer", frame, AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Art/UI/Fishing/FishingPixel.png"), frame.sortingOrder + 1);
            var hook = Renderer("HOOK!", frame, (Sprite)keys[0].value, frame.sortingOrder + 10);
            hook.enabled = false;
            if (!hook.TryGetComponent<Animator>(out var animator)) animator = hook.gameObject.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            Bind("_hookAnimator", animator);
            Bind("_frameRight", frameRight);
            Bind("_frameFill", middle);
            Bind("_timer", timer);
            Bind("_hook", hook);
            Bind("_hookClip", clip);
            so.ApplyModifiedPropertiesWithoutUndo();
            view.Render(new TickerPhase(5f, 2f, new[] { 0.9f, 0.6f, 0.3f }), 5f);
            view.SetVisible(false);
            PrefabUtility.SaveAsPrefabAsset(root, Prefab);

            void Bind(string field, UnityEngine.Object value) => so.FindProperty(field).objectReferenceValue = value;
            SpriteRenderer Renderer(string name, SpriteRenderer template, Sprite sprite, int order)
            {
                var child = root.transform.Find(name);
                var renderer = child != null ? child.GetComponent<SpriteRenderer>()
                    : new GameObject(name, typeof(SpriteRenderer)).GetComponent<SpriteRenderer>();
                renderer.transform.SetParent(root.transform, false);
                renderer.transform.localPosition = Vector3.zero;
                renderer.transform.localScale = Vector3.one;
                renderer.sharedMaterial = template.sharedMaterial;
                renderer.sortingLayerID = template.sortingLayerID;
                renderer.sortingOrder = order;
                renderer.sprite = sprite;
                renderer.color = Color.white;
                return renderer;
            }
        }
        finally { PrefabUtility.UnloadPrefabContents(root); }
        AssetDatabase.SaveAssets();
        Debug.Log($"Ticker art rebound; HOOK! duration {clip.length:0.###}s, ticker handoff {clip.length * 0.75f:0.###}s.");
    }
}
