using System;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

/// <summary>Rotorseed art bindings and charge/recovery animation, without modifying source scenes.</summary>
public static class RotorseedChecks
{
    private const string ArtPath = "Assets/Art/Characters/Enemies/Rotorseed.aseprite";
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [MenuItem("Tools/Combat/Run Rotorseed Checks")]
    public static void Run()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run these checks outside Play Mode.");
        Check(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Combat/Enemies/Chasers/Rotorseed.prefab"));
        Debug.Log("Rotorseed checks passed: imported art/controller, valid animation bindings, charge/recovery Spin, Idle otherwise, no per-frame clip restart and re-enable synchronization.");
    }

    public static void Check(GameObject prefab)
    {
        Require(prefab != null && prefab.name == "Rotorseed", "Simulation must reference the renamed Rotorseed prefab.");
        Require(prefab.GetComponent<RotorseedView>() != null, "Rotorseed needs its charge animation view.");
        var renderers = prefab.GetComponentsInChildren<SpriteRenderer>(true);
        Require(renderers.Length == 1 && AssetDatabase.GetAssetPath(renderers[0].sprite) == ArtPath
            && renderers[0].color == Color.white && renderers[0].GetComponent<YDepthSorter>() != null,
            "Rotorseed needs its own untinted art with visual Y-depth sorting.");
        Require(prefab.GetComponentsInChildren<SortingGroup>(true).Length == 0,
            "Imported SortingGroups must not override dynamic Y-depth sorting.");
        var animator = prefab.GetComponentInChildren<Animator>(true);
        Require(animator != null && !animator.applyRootMotion, "Rotorseed needs a visual-only Animator.");
        var controller = animator.runtimeAnimatorController as AnimatorController;
        Require(controller != null && AssetDatabase.GetAssetPath(controller) == ArtPath,
            "Use the imported Aseprite controller, not duplicated animation assets.");
        var states = controller.layers[0].stateMachine.states.Select(s => s.state).ToArray();
        Require(states.Length == 2 && states.Any(s => s.name == "Idle") && states.Any(s => s.name == "Spin")
            && controller.layers[0].stateMachine.defaultState.name == "Idle",
            "Rotorseed requires Idle as the default and a separate Spin state.");
        foreach (var state in states)
        {
            var clip = state.motion as AnimationClip;
            Require(clip != null && AssetDatabase.GetAssetPath(clip) == ArtPath && clip.isLooping,
                "Idle and Spin must use looping imported clips with authored timing.");
            var bindings = AnimationUtility.GetObjectReferenceCurveBindings(clip);
            Require(bindings.Length > 0, "Rotorseed clips need sprite bindings.");
            foreach (var binding in bindings)
            {
                Transform target = string.IsNullOrEmpty(binding.path) ? animator.transform : animator.transform.Find(binding.path);
                Require(target != null && target.GetComponent(binding.type) != null,
                    "Imported animation binding must resolve: " + binding.path);
            }
        }

        var scene = EditorSceneManager.NewPreviewScene();
        GameObject actor = null;
        try
        {
            actor = Object.Instantiate(prefab);
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(actor, scene);
            var view = actor.GetComponent<RotorseedView>();
            var brain = actor.GetComponent<FlyingChaser>();
            var instanceAnimator = actor.GetComponentInChildren<Animator>();
            instanceAnimator.Rebind();
            Invoke(view, "Awake");
            Invoke(view, "OnEnable");
            var stateField = typeof(FlyingChaser).GetField("_state", Private);
            float previousTime = 0f;
            string previousState = null;
            foreach (string state in new[] { "Wandering", "Chasing", "Charging", "Recovering", "Charging", "Wandering" })
            {
                stateField.SetValue(brain, Enum.Parse(stateField.FieldType, state));
                Invoke(view, "LateUpdate");
                instanceAnimator.Update(0f);
                string expected = state == "Charging" || state == "Recovering" ? "Spin" : "Idle";
                Require(instanceAnimator.GetCurrentAnimatorStateInfo(0).IsName(expected),
                    state + " must use " + expected + ".");
                if (previousState == "Spin" && expected == "Spin")
                    Require(Mathf.Abs(instanceAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime - previousTime) < 0.0001f,
                        "Charge/recovery transitions must keep Spin playing without restarting it.");
                instanceAnimator.Update(0.05f);
                float time = instanceAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime;
                previousTime = time;
                previousState = expected;
                Invoke(view, "LateUpdate");
                instanceAnimator.Update(0f);
                Require(Mathf.Abs(instanceAnimator.GetCurrentAnimatorStateInfo(0).normalizedTime - time) < 0.0001f,
                    "Unchanged AI state must not restart the clip.");
            }
            // OnEnable must resynchronize even if the last rendered state was Spin.
            stateField.SetValue(brain, Enum.Parse(stateField.FieldType, "Charging"));
            Invoke(view, "LateUpdate");
            stateField.SetValue(brain, Enum.Parse(stateField.FieldType, "Wandering"));
            Invoke(view, "OnEnable");
            instanceAnimator.Update(0f);
            Require(instanceAnimator.GetCurrentAnimatorStateInfo(0).IsName("Idle"), "Re-enable must restore Idle after AI reset.");
        }
        finally
        {
            if (actor != null) Object.DestroyImmediate(actor);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private static void Invoke(object owner, string method)
        => owner.GetType().GetMethod(method, Private).Invoke(owner, null);
}
