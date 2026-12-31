using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>Bakes the four authored Aseprite frames, not a time-driven animation.</summary>
public static class TargetSetup
{
    public const string ArtPath = "Assets/Art/World/Props/Target.aseprite";
    public const string PrefabPath = "Assets/Resources/WorldObjects/Target.prefab";

    [MenuItem("Tools/World Objects/Rebuild Target")]
    public static void Rebuild()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Rebuild outside Play Mode.");
        var assets = AssetDatabase.LoadAllAssetsAtPath(ArtPath);
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(ArtPath);
        var clips = assets.OfType<AnimationClip>().ToArray();
        var intact = clips.Single(c => c.name == "Intact");
        var cracked = clips.Single(c => c.name == "Cracked_1");
        var broken = clips.Single(c => c.name == "Broken");
        // Cracked_1 currently spans both cracked frames in the source artwork.
        float secondCrackTime = AnimationUtility.GetObjectReferenceCurveBindings(cracked)
            .SelectMany(b => AnimationUtility.GetObjectReferenceCurve(cracked, b))
            .Where(k => k.time > 0f && k.time < cracked.length - 0.0001f)
            .Min(k => k.time);

        var root = new GameObject("Target");
        root.SetActive(false);
        root.layer = LayerMask.NameToLayer("GroundBlocker");
        try
        {
            var visual = Object.Instantiate(model, root.transform);
            if (PrefabUtility.IsPartOfPrefabInstance(visual))
                PrefabUtility.UnpackPrefabInstance(visual, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            visual.name = "Visual";
            visual.transform.localPosition = new Vector3(0f, -0.5f, 0f);
            visual.transform.localRotation = Quaternion.identity;
            visual.transform.localScale = Vector3.one;
            var renderers = visual.GetComponentsInChildren<SpriteRenderer>(true);
            var snapshots = renderers.Select(_ => new Sprite[4]).ToArray();
            var stages = new[] { intact, cracked, cracked, broken };
            var times = new[] { 0f, 0f, secondCrackTime, 0f };
            for (int stage = 0; stage < 4; stage++)
            {
                foreach (var renderer in renderers) renderer.sprite = null;
                stages[stage].SampleAnimation(visual, times[stage]);
                for (int layer = 0; layer < renderers.Length; layer++)
                    snapshots[layer][stage] = renderers[layer].enabled ? renderers[layer].sprite : null;
            }
            foreach (var animator in visual.GetComponentsInChildren<Animator>(true)) Object.DestroyImmediate(animator);
            foreach (var group in visual.GetComponentsInChildren<SortingGroup>(true)) Object.DestroyImmediate(group);
            var sorting = visual.AddComponent<SortingGroup>();
            sorting.sortingLayerName = "Main";
            visual.AddComponent<YDepthSorter>();
            for (int layer = 0; layer < renderers.Length; layer++)
            {
                renderers[layer].sortingLayerName = "Main";
                renderers[layer].sprite = snapshots[layer][0];
                renderers[layer].enabled = snapshots[layer][0] != null;
            }

            var stand = root.AddComponent<BoxCollider2D>();
            stand.size = new Vector2(0.5f, 0.25f);
            stand.offset = new Vector2(0f, -0.25f);
            var face = new GameObject("Hurtbox");
            face.transform.SetParent(root.transform, false);
            face.layer = LayerMask.NameToLayer("Hurtbox");
            var faceCollider = face.AddComponent<CapsuleCollider2D>();
            faceCollider.isTrigger = true;
            faceCollider.size = new Vector2(1.0625f, 1.1875f);
            faceCollider.offset = new Vector2(0f, 0.875f);
            var hurtbox = face.AddComponent<Hurtbox>();
            var target = root.AddComponent<BreakableTarget>();
            var settings = new SerializedObject(target);
            settings.FindProperty("_faceCollider").objectReferenceValue = faceCollider;
            settings.FindProperty("_hurtbox").objectReferenceValue = hurtbox;
            var layers = settings.FindProperty("_layers");
            layers.arraySize = renderers.Length;
            for (int layer = 0; layer < renderers.Length; layer++)
            {
                var entry = layers.GetArrayElementAtIndex(layer);
                entry.FindPropertyRelative("Renderer").objectReferenceValue = renderers[layer];
                var frames = entry.FindPropertyRelative("Frames");
                frames.arraySize = 4;
                for (int stage = 0; stage < 4; stage++)
                    frames.GetArrayElementAtIndex(stage).objectReferenceValue = snapshots[layer][stage];
            }
            settings.ApplyModifiedPropertiesWithoutUndo();
            var binding = root.AddComponent<WorldObjectVisual>();
            var bindingSettings = new SerializedObject(binding);
            bindingSettings.FindProperty("_anchor").objectReferenceValue = visual.transform;
            // Multipart art sorts as one group at Visual, not at an individual layer.
            bindingSettings.ApplyModifiedPropertiesWithoutUndo();

            var fadeSensor = new GameObject("FadeSensor");
            fadeSensor.transform.SetParent(root.transform, false);
            fadeSensor.layer = LayerMask.NameToLayer("WorldSensors");
            var fadeCollider = fadeSensor.AddComponent<CapsuleCollider2D>();
            fadeCollider.isTrigger = true;
            fadeCollider.size = faceCollider.size;
            fadeCollider.offset = faceCollider.offset;
            var fade = fadeSensor.AddComponent<ReduceOpacityWhenPlayerBehind>();
            var fadeSettings = new SerializedObject(fade);
            fadeSettings.FindProperty("_visualTarget").objectReferenceValue = visual.transform;
            fadeSettings.ApplyModifiedPropertiesWithoutUndo();
            settings.Update();
            settings.FindProperty("_fadeSensor").objectReferenceValue = fade;
            settings.ApplyModifiedPropertiesWithoutUndo();

            root.SetActive(true);
            PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            Debug.Log("Target prefab rebuilt: solid stand, face hurtbox and four hit-driven art stages.");
        }
        finally { Object.DestroyImmediate(root); }
    }
}
