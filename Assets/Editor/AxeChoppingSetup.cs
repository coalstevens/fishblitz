using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Assertions;

// Aseprite clips are imported sub-assets: resolve their actual local IDs rather
// than guessing YAML references. Keep the hand-authored controller linked on import.
[InitializeOnLoad]
public class AxeChoppingSetup : AssetPostprocessor
{
    private const string AxePath = "Assets/Art/Characters/Main Character/Axe_Main.aseprite";
    private const string ControllerPath = "Assets/Art/Characters/Main Character/Main_Flat.controller";

    static AxeChoppingSetup()
    {
        EditorApplication.delayCall += EnsureChopState;
    }

    private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets,
        string[] movedAssets, string[] movedFromAssetPaths)
    {
        if (importedAssets.Contains(AxePath) || importedAssets.Contains(ControllerPath))
            EditorApplication.delayCall += EnsureChopState;
    }

    private static void EnsureChopState()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        var clip = AssetDatabase.LoadAllAssetsAtPath(AxePath).OfType<AnimationClip>()
            .FirstOrDefault(candidate => candidate.name == "S_Chop");
        if (controller == null || clip == null) return;

        var machine = controller.layers[0].stateMachine;
        var state = machine.states.Select(child => child.state)
            .FirstOrDefault(candidate => candidate.name == "S_Chop");
        if (state != null && state.motion == clip) return;
        if (state == null) state = machine.AddState("S_Chop", new Vector3(760, 200));
        state.motion = clip;
        EditorUtility.SetDirty(state);
        EditorUtility.SetDirty(machine);
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssetIfDirty(controller);
    }

    [MenuItem("Tools/Player/Run Axe Chopping Checks")]
    private static void RunChecks()
    {
        EnsureChopState();
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        Assert.IsNotNull(controller);
        var state = controller.layers[0].stateMachine.states.Select(child => child.state)
            .FirstOrDefault(candidate => candidate.name == "S_Chop");
        Assert.IsNotNull(state, "S_Chop must exist in Main_Flat.");
        var clip = state.motion as AnimationClip;
        Assert.IsNotNull(clip, "S_Chop must reference the imported animation clip.");
        Assert.AreEqual(AxePath, AssetDatabase.GetAssetPath(clip));
        Assert.IsTrue(Mathf.Abs(clip.length - Axe.SwingDuration) < 0.002f,
            "S_Chop duration changed: update axe timing alongside the animation.");
        var spriteCurve = AnimationUtility.GetObjectReferenceCurveBindings(clip)
            .First(binding => binding.propertyName == "m_Sprite");
        var keys = AnimationUtility.GetObjectReferenceCurve(clip, spriteCurve);
        // Importers may append a duplicate closing key; find entry to the last sprite.
        var finalSprite = keys.Last().value;
        int previous = System.Array.FindLastIndex(keys, key => key.value != finalSprite);
        Assert.IsTrue(previous >= 0 && previous + 1 < keys.Length, "S_Chop requires distinct windup and impact sprites.");
        float finalFrameStart = keys[previous + 1].time;
        Assert.IsTrue(Mathf.Abs(finalFrameStart - Axe.ImpactTime) < 0.002f,
            "Axe impact must match entry to S_Chop's final frame.");
        var axe = AssetDatabase.LoadAssetAtPath<Axe>("Assets/Resources/Items/Axe.asset");
        Assert.IsNotNull(axe);
        var sound = new SerializedObject(axe).FindProperty("_chopSound").objectReferenceValue;
        Assert.IsNotNull(sound, "Axe requires a chop SoundData asset.");
        Debug.Log("Axe chopping checks passed: clip binding, 480 ms impact, 550 ms completion, sound.");
    }
}
