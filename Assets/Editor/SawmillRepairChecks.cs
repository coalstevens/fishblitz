using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class SawmillRepairChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [MenuItem("Tools/Buildings/Run Sawmill Repair Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run outside Play Mode.");
        var data = AssetDatabase.LoadAssetAtPath<BoxData>("Assets/Resources/BoxPrizes/SawmillRepair.asset");
        var dry = AssetDatabase.LoadAssetAtPath<WeightyObjectType>("Assets/Resources/WeightyObjects/Dry Log.asset");
        Require(data != null && data.CompletesSawmillRepair && data.RequiredObjects.Count == 1
            && data.RequiredObjects[0].Type == dry && data.RequiredObjects[0].Quantity == 10,
            "Repair must require exactly 10 Dry Logs.");
        Require(data.PrizePrefab == null && data.PrizeItem == null && data.PrizePlaceholderPrefab == null,
            "Repair must not award a physical prize.");
        var binoculars = AssetDatabase.LoadAssetAtPath<BoxData>("Assets/Resources/BoxPrizes/BinosPrize.asset");
        Require(!binoculars.CompletesSawmillRepair, "Binocular box behavior must be unchanged.");
        var world = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Core/Persistent/WorldState.prefab");
        Require(world.GetComponent<SawmillRepairProgress>() != null, "Persistent WorldState needs repair progression.");

        InspectScene("Assets/Scenes/Sawmill.unity", scene =>
        {
            var roots = scene.GetRootGameObjects();
            var box = roots.SelectMany(r => r.GetComponentsInChildren<Box>(true))
                .SingleOrDefault(b => b.name == "Box (Sawmill Repair)");
            Require(box != null && box.transform.parent.CompareTag("Impermanent"), "Repair box must be under Impermanent.");
            Require(new SerializedObject(box).FindProperty("_boxData").objectReferenceValue == data,
                "Existing repair box must use repair data, not binocular data.");
            var wheel = roots.SelectMany(r => r.GetComponentsInChildren<SawmillWaterwheel>(true)).SingleOrDefault();
            Require(wheel != null, "Exterior waterwheel needs repair presentation.");
            var animator = wheel.GetComponent<Animator>();
            Require(animator != null && animator.runtimeAnimatorController != null, "Waterwheel root Animator must be restored.");
            var controller = animator.runtimeAnimatorController as AnimatorController;
            Require(controller != null, "Waterwheel needs its imported AnimatorController.");
            var names = controller.layers.SelectMany(l => l.stateMachine.states).Select(s => s.state.name).ToArray();
            Require(names.Contains("Stopped") && names.Contains("Spinning"), "Waterwheel requires Stopped and Spinning states.");
        });
        InspectScene("Assets/Scenes/SawmillInterior.unity", scene =>
        {
            var mill = scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<Mill>(true)).SingleOrDefault();
            Require(mill != null && new SerializedObject(mill).FindProperty("_requiresSawmillRepair").boolValue,
                "Interior mill must require repair.");
        });
        CheckProgress();
        Debug.Log("Sawmill repair checks passed: 10-Dry-Log cost, authored box/mill/wheel wiring, animation states, progression roundtrip/reset and duplicate completion. Play Mode still required for deposits/animation/save timing.");
    }

    private static void CheckProgress()
    {
        Require(SawmillRepairProgress.Instance == null, "Unexpected live repair manager in Edit Mode.");
        var go = new GameObject("Isolated sawmill repair checks");
        go.SetActive(false);
        var progress = go.AddComponent<SawmillRepairProgress>();
        var mill = go.AddComponent<Mill>();
        var millData = new SerializedObject(mill);
        millData.FindProperty("_requiresSawmillRepair").boolValue = true;
        millData.ApplyModifiedPropertiesWithoutUndo();
        try
        {
            typeof(SawmillRepairProgress).GetMethod("Awake", Private).Invoke(progress, null);
            Require(!progress.IsRepaired && !mill.IsOperational, "Fresh repair must lock the mill.");
            string fresh = progress.CaptureState();
            int changes = 0;
            progress.Changed += () => changes++;
            progress.RestoreState("{}");
            Require(!progress.IsRepaired, "Missing repair field must remain locked.");
            progress.CompleteRepair();
            string repaired = progress.CaptureState();
            Require(progress.IsRepaired && mill.IsOperational && changes == 2, "Completion must unlock the mill and notify once.");
            Require((bool)typeof(SawmillRepairProgress).GetField("_savePending", Private).GetValue(progress),
                "Completion must stage saving until after the caller pops the final log.");
            progress.CompleteRepair();
            progress.RestoreState(fresh);
            Require(progress.IsRepaired && changes == 2, "Duplicate completion/stale restoration must not roll back progress.");
            progress.ResetState();
            Require(!progress.IsRepaired && !mill.IsOperational, "Reset must lock the mill.");
            // Simulate a new owner lifetime without creating a second global singleton.
            typeof(SawmillRepairProgress).GetField("_hasRestored", Private).SetValue(progress, false);
            progress.RestoreState(repaired);
            Require(progress.IsRepaired && mill.IsOperational, "Repaired state must survive JSON restoration.");
            millData.Update();
            millData.FindProperty("_requiresSawmillRepair").boolValue = false;
            millData.ApplyModifiedPropertiesWithoutUndo();
            progress.ResetState();
            Require(mill.IsOperational, "Non-opted-in mills must remain operational.");
        }
        finally
        {
            // No LateUpdate invocation: this check must never write campaign saves.
            typeof(SawmillRepairProgress).GetMethod("OnDestroy", Private).Invoke(progress, null);
            Object.DestroyImmediate(go);
        }
    }

    private static void InspectScene(string path, Action<Scene> inspect)
    {
        Scene previous = SceneManager.GetActiveScene();
        Scene scene = SceneManager.GetSceneByPath(path);
        bool opened = !scene.IsValid() || !scene.isLoaded;
        try
        {
            if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            inspect(scene);
        }
        finally
        {
            if (opened && scene.IsValid()) EditorSceneManager.CloseScene(scene, true);
            if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Sawmill repair: " + message);
    }
}
