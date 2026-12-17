using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Assertions;

public static class LarchFallChecks
{
    // Retain the original entry point for existing editor workflows.
    [MenuItem("Tools/World Objects/Run Larch Fall Checks")]
    public static void Run() => RunAll();

    [MenuItem("Tools/World Objects/Run Tree Fall Checks")]
    public static void RunAll()
    {
        CheckSpecies("Larch");
        CheckSpecies("Spruce");
        Debug.Log("Larch and spruce fall asset checks passed. Play-test both directions, reveal timing, interruption, chopping and mid-fall save/reload.");
    }

    private static void CheckSpecies(string species)
    {
        var standing = Resources.Load<GameObject>("WorldObjects/" + species);
        Assert.IsNotNull(standing);
        var standingData = new SerializedObject(standing.GetComponent<TreePlant>());
        var effect = standingData.FindProperty("_fallingEffect").objectReferenceValue as FallingTreeEffect;
        Assert.IsNotNull(effect);
        Assert.AreEqual("Assets/Prefabs/Effects/Falling" + species + ".prefab", AssetDatabase.GetAssetPath(effect));
        Assert.IsNull(effect.GetComponentInChildren<Collider2D>(true));
        Assert.IsNull(effect.GetComponentInChildren<OccupyWorldObjectSpace>(true));
        Assert.IsNull(effect.GetComponentInChildren<YDepthSorter>(true));
        Assert.IsFalse(effect.GetComponentsInChildren<MonoBehaviour>(true).Any(component => component is ISceneSaveable));
        Assert.AreEqual(1, effect.GetComponentsInChildren<Animator>(true).Length);
        Assert.AreEqual(1, effect.GetComponentsInChildren<SpriteRenderer>(true).Length);

        var effectData = new SerializedObject(effect);
        var animator = (Animator)effectData.FindProperty("_animator").objectReferenceValue;
        var renderer = (SpriteRenderer)effectData.FindProperty("_renderer").objectReferenceValue;
        Assert.IsNotNull(animator);
        Assert.IsNotNull(renderer);
        Assert.IsNotNull(animator.runtimeAnimatorController);
        Assert.IsFalse(animator.enabled, "Effect Animator must wait for its explicit direction.");
        Assert.IsTrue(renderer.enabled);
        Assert.IsNotNull(renderer.sprite);
        Assert.AreEqual("Assets/Art/World/Vegetation/Trees/" + species + "Fallen.aseprite", AssetDatabase.GetAssetPath(renderer.sprite));
        foreach (string direction in new[] { "east", "west" })
        {
            var clip = (AnimationClip)effectData.FindProperty("_" + direction + "Clip").objectReferenceValue;
            Assert.IsNotNull(clip);
            Assert.IsTrue(clip.length > 0f);
            Assert.IsTrue(animator.runtimeAnimatorController.animationClips.Contains(clip));
            foreach (var binding in AnimationUtility.GetCurveBindings(clip))
                Assert.IsNotNull(animator.transform.Find(binding.path), "Missing effect animation path: " + binding.path);
        }

        var fixture = new GameObject(species + " fall checks (inactive)");
        fixture.SetActive(false);
        try
        {
            foreach (string direction in new[] { "E", "W" })
            {
                string legacyId = direction + "_Fallen" + species;
                var prefab = Resources.Load<GameObject>("WorldObjects/" + species + "Fallen_" + direction);
                Assert.IsNotNull(prefab);
                var tree = prefab.GetComponent<FallenTree>();
                var saveable = prefab.GetComponent<ISceneSaveable>();
                Assert.IsNotNull(tree);
                Assert.IsNotNull(saveable);
                Assert.AreEqual(legacyId, saveable.PrefabId);
                Assert.AreEqual(prefab, standingData.FindProperty("_" + direction + "_fallenTree").objectReferenceValue);
                var treeData = new SerializedObject(tree);
                Assert.IsTrue(treeData.FindProperty("_restingOnly").boolValue);
                Assert.IsNull(treeData.FindProperty("_falling").objectReferenceValue);
                Assert.IsNull(prefab.GetComponentInChildren<Animator>(true));
                var visual = prefab.GetComponent<WorldObjectVisual>();
                Assert.IsNotNull(visual);
                Assert.IsNull(visual.Animator);
                Assert.IsTrue(visual.Renderer.enabled);
                Assert.IsNotNull(visual.Renderer.sprite);
                Assert.AreEqual(visual.Renderer.sprite, treeData.FindProperty("_idle").objectReferenceValue);
                Assert.IsTrue(prefab.GetComponent<Collider2D>().enabled);

                // Legacy save keys must still resolve the renamed assets, at the original root coordinates.
                var record = new SceneObjectRecord { PrefabId = legacyId, Position = new Vector3(-3.5f, 7.5f, 0f) };
                var instance = record.Instantiate(fixture.transform);
                Assert.IsNotNull(instance);
                Assert.AreEqual(record.Position, instance.transform.position);
                var instanceSaveable = instance.GetComponent<ISceneSaveable>();
                Assert.AreEqual(legacyId, instanceSaveable.PrefabId);
                Assert.AreEqual((int)FallenTree.FallenTreeStates.Idle,
                    (int)Newtonsoft.Json.Linq.JObject.Parse(instanceSaveable.CaptureState())["State"]);
                var instanceVisual = instance.GetComponent<WorldObjectVisual>();
                Assert.AreEqual(visual.Anchor.localPosition, instanceVisual.Anchor.localPosition);
                Assert.AreEqual(visual.Renderer.transform.localPosition, instanceVisual.Renderer.transform.localPosition);
                Assert.AreEqual(visual.Renderer.transform.localRotation, instanceVisual.Renderer.transform.localRotation);
            }
        }
        finally
        {
            Object.DestroyImmediate(fixture);
        }
    }
}
