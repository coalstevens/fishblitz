using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class SceneConnectionChecks
{
    [MenuItem("Tools/Scene Connections/Run Connection And Region Reset Checks")]
    public static void Run()
    {
        Require(!Application.isPlaying, "Run outside Play Mode.");
        var opened = new List<Scene>();
        Scene active = SceneManager.GetActiveScene();
        try
        {
            Scene sawmill = Open("Sawmill", opened);
            Scene lobby = Open("Lobby", opened);
            CheckConnection(sawmill, lobby, "from-sawmill", "from-lobby", true);
            CheckConnection(lobby, sawmill, "from-lobby", "from-sawmill", false);
            Scene shed = Open("AbandonedShed", opened);
            CheckConnection(lobby, shed, "from-lobby", "from-abandoned-shed", false);
            CheckConnection(shed, lobby, "from-abandoned-shed", "from-lobby", false);
            Scene outside = Open("Outside", opened);
            Scene cave = Open("WaterfallCave", opened);
            CheckConnection(outside, cave, "from-outside", "from-waterfall-cave", false);
            CheckConnection(cave, outside, "from-waterfall-cave", "from-outside", false);
            foreach (Scene scene in new[] { sawmill, lobby, shed, outside, cave })
                CheckActivationOwners(scene);
            var outsideShed = outside.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<LevelChanger>(true))
                .Single(c => c.DestinationScene == "AbandonedShed");
            Require(outsideShed.DestinationSpawnId == "from-lobby", "Outside shed entrance must use the shared interior doorway arrival.");
            SceneManager.SetActiveScene(sawmill);
            CheckResetScope();
        }
        finally
        {
            foreach (var scene in opened) EditorSceneManager.CloseScene(scene, true);
            if (active.IsValid() && active.isLoaded) SceneManager.SetActiveScene(active);
        }
        Debug.Log("Scene connections: reciprocal destinations, unique spawns, triggers, spawn separation, build inclusion, wilderness-only reset scope, isolated run reset and Maron relocation passed. No campaign saves changed.");
    }

    private static Scene Open(string name, List<Scene> opened)
    {
        string path = $"Assets/Scenes/{name}.unity";
        Scene scene = SceneManager.GetSceneByPath(path);
        if (!scene.IsValid() || !scene.isLoaded)
        {
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
            opened.Add(scene);
        }
        return scene;
    }

    private static void CheckConnection(Scene source, Scene destination, string targetId, string localId, bool endsRun)
    {
        var connections = source.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<LevelChanger>())
            .Where(c => c.DestinationScene == destination.name).ToArray();
        Require(connections.Length == 1, $"{source.name}: expected one connection to {destination.name}.");
        var connection = connections[0];
        Require(connection.DestinationSpawnId == targetId, $"{source.name}: incorrect destination spawn.");
        Require(connection.EndsTwnRun == endsRun, $"{source.name}: incorrect region-boundary effect.");
        Require(SceneSpawn.Find(destination, targetId).Length == 1, $"{destination.name}: missing/duplicate spawn '{targetId}'.");
        var local = SceneSpawn.Find(source, localId);
        Require(local.Length == 1, $"{source.name}: missing/duplicate local spawn '{localId}'.");
        var transitions = connection.GetComponentsInChildren<SceneTransition>();
        Require(transitions.Length > 0, $"{source.name}: no transition children.");
        foreach (var transition in transitions)
        {
            var collider = transition.GetComponent<Collider2D>();
            Require(collider != null && collider.enabled, $"{source.name}: transition needs an enabled collider.");
            Require(collider.isTrigger && transition.gameObject.layer == LayerMask.NameToLayer("WorldSensors"),
                $"{source.name}: every transition needs a non-blocking WorldSensors trigger.");
            // Manual interaction regions may contain an arrival: they neither block
            // the body nor auto-travel. Only walk-through regions risk immediate re-entry.
            if (transition.ActivationMode == SceneTransition.Activation.WalkThrough)
            {
                var bounds = collider.bounds;
                bounds.Expand(new Vector3(1f, 1f, 1f));
                Require(!bounds.Contains(local[0].transform.position),
                    $"{source.name} → {destination.name}: spawn overlaps walkthrough {transition.name} (including player clearance).");
            }
        }
        var enabled = SceneReferenceEditorUtility.GetEnabledScenePaths();
        Require(enabled.Contains(source.path) && enabled.Contains(destination.path), "Both scenes must be enabled in the active build profile.");
    }

    private static void CheckActivationOwners(Scene scene)
    {
        foreach (var connection in scene.GetRootGameObjects().SelectMany(r => r.GetComponentsInChildren<LevelChanger>(true)))
        {
            Require(connection.GetComponent<Collider2D>() == null, $"{scene.name}: collider belongs on Transition, not LevelChanger.");
            Require(!string.IsNullOrWhiteSpace(connection.DestinationSpawnId), $"{scene.name}: connection needs a named destination spawn.");
            var transitions = connection.GetComponentsInChildren<SceneTransition>(true);
            Require(transitions.Length > 0, $"{scene.name}: missing SceneTransition activation owner.");
            foreach (var transition in transitions)
                Require(transition.GetComponentInParent<LevelChanger>() == connection,
                    $"{scene.name}: nested connection has an ambiguous activation owner.");
        }
    }

    private static void CheckResetScope()
    {
        var config = AssetDatabase.LoadAssetAtPath<TwnConfig>("Assets/TheWayNorth/TwnConfig.asset");
        Require(config != null, "Missing TWN config.");
        var expected = new HashSet<string>(config.Opening.Scenes.Select(s => s.SceneName)
            .Concat(config.Branches.SelectMany(b => b.Path.Scenes).Select(s => s.SceneName))) { config.ForkScene.SceneName };
        expected.ExceptWith(config.ExcludedFromTwnClear.Select(s => s.SceneName));
        var actual = config.GetTwnSceneNamesToClear();
        Require(actual.SetEquals(expected), "Reset scope must be exactly the configured wilderness minus explicit exclusions.");
        foreach (string scene in new[] { "Sawmill", "SawmillInterior", "LoggersRest", "Lobby" })
            Require(!actual.Contains(scene), $"Special scene '{scene}' must retain its state.");

        string suffix = SceneInitializer.SceneSaveSuffix;
        var preview = EditorSceneManager.NewPreviewScene();
        var holder = new GameObject("Isolated TWN reset check");
        SceneManager.MoveGameObjectToScene(holder, preview);
        holder.SetActive(false);
        try
        {
            var manager = holder.AddComponent<TheWayNorth>();
            var serialized = new SerializedObject(manager);
            serialized.FindProperty("_config").objectReferenceValue = config;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            var plan = TwnRoutePlan.Resolve(config, new System.Random(123));
            manager.RestoreState(JsonConvert.SerializeObject(new
            {
                Version = 3, Plan = plan, CurrentId = "sawmill",
                UnlockedBranches = config.Branches.Select(b => b.Id).ToArray()
            }));
            Require(manager.IsActive && manager.CaptureState() != null, "Fixture must restore an active route.");
            manager.ResetState();
            Require(!manager.IsActive && !manager.IsInDetour && manager.CurrentLocationId == null
                && manager.CaptureState() == null, "Run reset must remove saved route state.");
            foreach (var branch in config.Branches)
                Require(!manager.IsBranchUnlocked(branch.Id), "Run reset must remove gate unlocks.");
            Require(manager.GetSceneSaveSuffix("Sawmill") == "twn-sawmill", "Inactive Sawmill arrivals must retain their world key.");
            Require(manager.GetSceneSaveSuffix("LoggersRest") == "twn-loggers-rest", "Persistent endpoint world key changed.");
            CheckMaron(preview);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(preview);
            SceneInitializer.SceneSaveSuffix = suffix;
        }
    }

    private static void CheckMaron(Scene preview)
    {
        var holder = new GameObject("Isolated Maron presence check");
        SceneManager.MoveGameObjectToScene(holder, preview);
        holder.SetActive(false);
        holder.AddComponent<BoxCollider2D>();
        var maron = holder.AddComponent<Maron>();
        var serialized = new SerializedObject(maron);
        serialized.FindProperty("_isSawmillMaron").boolValue = true;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        maron.RestoreState("{\"Current\":4}"); // Warped -> Sawmill; persisted enum values stay unchanged.
        Require(holder.activeSelf && maron.CaptureState() == "{\"Current\":3}", "Warped Maron must settle at Sawmill.");
        maron.RestoreState(maron.CaptureState());
        Require(holder.activeSelf, "Sawmill Maron must remain present on reload.");
        serialized.Update();
        serialized.FindProperty("_isSawmillMaron").boolValue = false;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        maron.RestoreState("{\"Current\":3}");
        Require(!holder.activeSelf && maron.CaptureState() == "{\"Current\":3}", "Route copy must not erase campaign relocation.");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
