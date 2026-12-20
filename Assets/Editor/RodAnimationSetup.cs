using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Assertions;

// Imported clips are sub-assets; resolve their actual local IDs on editor load/import.
[InitializeOnLoad]
public class RodAnimationSetup : AssetPostprocessor
{
    private const string RodPath = "Assets/Art/Characters/Main Character/Rod_Main.aseprite";
    private const string ControllerPath = "Assets/Art/Characters/Main Character/Main_Flat.controller";
    private static readonly string[] StateNames = { "S_Idle_Rod", "S_Running_Rod" };

    static RodAnimationSetup()
    {
        EditorApplication.delayCall += EnsureRodStates;
    }

    private static void OnPostprocessAllAssets(string[] importedAssets, string[] deletedAssets,
        string[] movedAssets, string[] movedFromAssetPaths)
    {
        if (importedAssets.Contains(RodPath) || importedAssets.Contains(ControllerPath))
            EditorApplication.delayCall += EnsureRodStates;
    }

    private static void EnsureRodStates()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        if (controller == null) return;

        var clips = AssetDatabase.LoadAllAssetsAtPath(RodPath).OfType<AnimationClip>().ToArray();
        var machine = controller.layers[0].stateMachine;
        bool changed = false;
        for (int i = 0; i < StateNames.Length; i++)
        {
            string stateName = StateNames[i];
            var clip = clips.FirstOrDefault(candidate => candidate.name == stateName);
            if (clip == null) continue;
            var state = machine.states.Select(child => child.state)
                .FirstOrDefault(candidate => candidate.name == stateName);
            if (state != null && state.motion == clip) continue;
            if (state == null) state = machine.AddState(stateName, new Vector3(980, 60 + i * 80));
            state.motion = clip;
            EditorUtility.SetDirty(state);
            changed = true;
        }

        if (!changed) return;
        EditorUtility.SetDirty(machine);
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssetIfDirty(controller);
    }

    [MenuItem("Tools/Player/Run Rod Animation Checks")]
    private static void RunChecks()
    {
        EnsureRodStates();
        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
        Assert.IsNotNull(controller);
        foreach (string stateName in StateNames)
        {
            var state = controller.layers[0].stateMachine.states.Select(child => child.state)
                .FirstOrDefault(candidate => candidate.name == stateName);
            Assert.IsNotNull(state, $"{stateName} must exist in Main_Flat.");
            var clip = state.motion as AnimationClip;
            Assert.IsNotNull(clip, $"{stateName} must reference the imported rod clip.");
            Assert.AreEqual(RodPath, AssetDatabase.GetAssetPath(clip));
            Assert.AreEqual(stateName, clip.name);
            Assert.IsTrue(clip.isLooping, $"{stateName} must loop.");
        }
        var rod = AssetDatabase.LoadAssetAtPath<Rod>("Assets/Resources/Items/Rod.asset");
        Assert.IsNotNull(rod);
        Assert.AreEqual("Fishing Rod", rod.ItemLabel, "Rod animation selection uses the item's label.");
        Debug.Log("Rod animation checks passed: idle/run clip bindings, looping, item label.");
    }
}
