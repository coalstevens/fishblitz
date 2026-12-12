using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class TwnRouteTools
{
    internal const string ConfigPath = "Assets/TheWayNorth/TwnConfig.asset";

    [MenuItem("Tools/The Way North/Unlock All Branches (Play Mode)")]
    private static void UnlockBranches()
    {
        var config = AssetDatabase.LoadAssetAtPath<TwnConfig>(ConfigPath);
        foreach (var branch in config.Branches) TheWayNorth.Instance.UnlockBranch(branch.Id);
    }

    [MenuItem("Tools/The Way North/Unlock All Branches (Play Mode)", true)]
    private static bool CanUnlockBranches() => Application.isPlaying && TheWayNorth.Instance != null && TheWayNorth.Instance.IsActive;

    [MenuItem("Tools/The Way North/Validate Authored Route")]
    public static void Validate()
    {
        if (Application.isPlaying) throw new InvalidOperationException("Validate outside Play Mode.");
        var config = AssetDatabase.LoadAssetAtPath<TwnConfig>(ConfigPath);
        Require(config != null, "Missing TWN config.");
        var errors = config.Validate().ToList();
        Require(errors.Count == 0, string.Join("\n", errors));
        var references = new[] { config.StartScene, config.ForkScene, config.MergeScene }
            .Concat(config.Opening.Scenes).Concat(config.Branches.SelectMany(b => b.Path.Scenes)).Distinct().ToList();
        var ports = new Dictionary<string, Ports>();
        Scene active = SceneManager.GetActiveScene();
        try
        {
            foreach (var reference in references)
            {
                string path = AssetDatabase.GUIDToAssetPath(reference.SceneGuid);
                Require(!string.IsNullOrEmpty(path), $"Missing scene GUID: {reference.SceneName}");
                Scene scene = SceneManager.GetSceneByPath(path);
                bool opened = !scene.IsValid() || !scene.isLoaded;
                if (opened) scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
                try
                {
                    var roots = scene.GetRootGameObjects();
                    var entrances = roots.SelectMany(r => r.GetComponentsInChildren<TwnEntrance>()).ToArray();
                    var exits = roots.SelectMany(r => r.GetComponentsInChildren<TwnExit>()).ToArray();
                    var gates = roots.SelectMany(r => r.GetComponentsInChildren<TwnBranchGate>(true)).ToArray();
                    if (reference.SceneName == config.ForkScene.SceneName)
                        foreach (var branch in config.Branches)
                            Require(gates.Count(g => g.BranchId == branch.Id
                                && g.GetComponentInParent<TwnExit>()?.ExitId == branch.ExitId) == 1,
                                $"{reference}/{branch.ExitId}: needs exactly one gate for branch '{branch.Id}'.");
                    foreach (var gate in gates)
                    {
                        string branchId = new SerializedObject(gate).FindProperty("_branchId").stringValue;
                        var branch = config.FindBranch(branchId);
                        Require(branch != null, $"{reference}/{gate.name}: unknown gate branch '{branchId}'.");
                        var exit = gate.GetComponentInParent<TwnExit>();
                        if (exit != null && reference.SceneName == config.ForkScene.SceneName)
                            Require(exit.ExitId == branch.ExitId, $"{reference}/{gate.name}: gate branch does not match its fork exit.");
                    }
                    Require(entrances.Select(e => e.EntranceId).Distinct().Count() == entrances.Length,
                        $"{reference}: duplicate entrance IDs.");
                    Require(exits.Select(e => e.ExitId).Distinct().Count() == exits.Length, $"{reference}: duplicate exit IDs.");
                    ports[reference.SceneName] = new Ports
                    {
                        Entrances = entrances.ToDictionary(e => e.EntranceId, e => e.GetComponentsInChildren<TwnSpawn>()
                            .Where(s => s.transform.parent == e.transform).Select(s => s.Label).ToArray()),
                        EntranceTransitions = entrances.ToDictionary(e => e.EntranceId, e => e.GetComponentsInChildren<TwnTransition>()
                            .Select(t => new SerializedObject(t).FindProperty("_label").stringValue).Distinct().ToArray()),
                        Exits = exits.ToDictionary(e => e.ExitId, e => e.GetComponentsInChildren<TwnTransition>()
                            .Select(t => new SerializedObject(t).FindProperty("_label").stringValue).Distinct().ToArray()),
                        ExitSpawns = exits.ToDictionary(e => e.ExitId, e => e.GetComponentsInChildren<TwnSpawn>()
                            .Where(s => s.transform.parent == e.transform).Select(s => s.Label).ToArray())
                    };
                }
                finally { if (opened) EditorSceneManager.CloseScene(scene, true); }
            }
        }
        finally { if (active.IsValid() && active.isLoaded) SceneManager.SetActiveScene(active); }

        var enabled = SceneReferenceEditorUtility.GetEnabledScenePaths();
        foreach (var reference in references)
            Require(enabled.Contains(AssetDatabase.GUIDToAssetPath(reference.SceneGuid)), $"{reference}: not enabled in active build list.");
        var fork = ports[config.ForkScene.SceneName];
        Require(config.Branches.All(b => fork.Exits.ContainsKey(b.ExitId)), "Fork exit bindings are missing.");
        // Different seeds exercise every selected slot, plus both branches' common endpoint.
        for (int seed = 0; seed < 100; seed++)
        {
            var plan = TwnRoutePlan.Resolve(config, new System.Random(seed));
            foreach (var location in plan.Locations)
            {
                if (!string.IsNullOrEmpty(location.Next))
                    CheckConnection(ports[location.SceneName], ports[plan.Find(location.Next).SceneName], location.Id);
            }
            foreach (var branch in config.Branches)
                CheckConnection(fork, ports[plan.Find(branch.Id + ".1").SceneName], "canyon.fork/" + branch.Id, branch.ExitId);
        }
        RunPlanChecks();
        Debug.Log("TWN: authored route, build inclusion, transition/spawn labels and 100 seeded plans validated (read-only).");
    }

    private class Ports
    {
        public Dictionary<string, string[]> Entrances;
        public Dictionary<string, string[]> EntranceTransitions;
        public Dictionary<string, string[]> Exits;
        public Dictionary<string, string[]> ExitSpawns;
    }

    private static void CheckConnection(Ports source, Ports destination, string label, string exitId = null)
    {
        var exits = exitId == null ? source.Exits : source.Exits.Where(p => p.Key == exitId);
        Require(exits.Any(), $"{label}: no onward exit.");
        foreach (var exit in exits)
        {
            Require(exit.Value.Length > 0, $"{label}/{exit.Key}: no transitions.");
            foreach (string spawnLabel in exit.Value)
            {
                Require(destination.Entrances.Count(p => p.Value.Contains(spawnLabel)) == 1,
                    $"{label}/{exit.Key}: destination needs exactly one entrance with spawn '{spawnLabel}'.");
                Require(source.ExitSpawns[exit.Key].Contains(spawnLabel), $"{label}/{exit.Key}: missing return spawn '{spawnLabel}'.");
                var incoming = destination.Entrances.Single(p => p.Value.Contains(spawnLabel));
                foreach (string returnLabel in destination.EntranceTransitions[incoming.Key])
                    Require(source.ExitSpawns[exit.Key].Contains(returnLabel), $"{label}/{exit.Key}: missing reverse-transition spawn '{returnLabel}'.");
            }
        }
    }

    [MenuItem("Tools/The Way North/Run Route Plan Checks")]
    public static void RunPlanChecks()
    {
        var config = AssetDatabase.LoadAssetAtPath<TwnConfig>(ConfigPath);
        Require(config != null, "Missing TWN config.");
        for (int seed = 0; seed < 100; seed++)
        {
            var plan = TwnRoutePlan.Resolve(config, new System.Random(seed));
            Require(plan.IsValid(), "Invalid resolved plan.");
            Require(plan.Find("sawmill").Next == "canyon.1", "Opening connection changed.");
            foreach (var pair in new[] { ("canyon", config.Opening) }.Concat(config.Branches.Select(b => (b.Id, b.Path))))
            {
                var nodes = Enumerable.Range(1, pair.Item2.Scenes.Count).Select(i => plan.Find($"{pair.Item1}.{i}")).ToArray();
                var expected = pair.Item2.Scenes.Select(s => s.SceneName).ToArray();
                Require(nodes.All(n => n != null), "Path lost a configured scene slot.");
                var actual = nodes.Select(n => n.SceneName).ToArray();
                Require(actual.OrderBy(n => n).SequenceEqual(expected.OrderBy(n => n)), "Path must use every listed scene exactly once.");
                if (!pair.Item2.RandomizeOrder)
                    Require(actual.SequenceEqual(expected), "Nonrandomized path order changed.");
                Require(nodes[nodes.Length - 1].Next == (pair.Item1 == "canyon" ? "canyon.fork" : "loggers-rest"), "Path endpoint changed.");
            }
            Require(plan.Locations.Count(n => n.Id == "loggers-rest") == 1, "Merge duplicated.");
            var restored = JsonConvert.DeserializeObject<TwnRoutePlan>(JsonConvert.SerializeObject(plan));
            Require(restored.IsValid() && JsonConvert.SerializeObject(restored) == JsonConvert.SerializeObject(plan), "Plan save round trip changed selections.");
        }
        var copy = Object.Instantiate(config);
        try
        {
            var first = copy.Branches[0];
            first.Path.Scenes.Clear();
            Require(copy.Validate().Any(error => error.Contains("cannot be empty")), "Empty path was accepted.");
            first.Path.Scenes.Add(config.Branches[0].Path.Scenes[0]);
            first.Path.Scenes.Add(config.Branches[0].Path.Scenes[0]);
            Require(copy.Validate().Any(error => error.Contains("only once")), "Duplicate path scene was accepted.");
            first.Path = config.Branches[0].Path;
            copy.Branches.Add(new TwnBranch { Id = first.Id, ExitId = first.ExitId, Path = first.Path });
            Require(copy.Validate().Any(error => error.Contains("Fork exit IDs")), "Ambiguous fork binding was accepted.");
            Require(copy.Validate().Any(error => error.Contains("Branch IDs")), "Duplicate branch ID was accepted.");
            copy.Branches.RemoveAt(copy.Branches.Count - 1);
            first.Id = "canyon";
            Require(copy.Validate().Any(error => error.Contains("Branch IDs")), "Reserved branch ID was accepted.");
            first.Id = "test-branch";
            var extra = TwnRoutePlan.Resolve(copy, new System.Random(0));
            Require(extra.IsValid() && extra.Find("test-branch.1") != null, "Generic branch failed to resolve.");
        }
        finally { Object.DestroyImmediate(copy); }
        Debug.Log("TWN: 100 seeded route plan/save round trips and invalid-configuration checks passed.");
    }

    [MenuItem("Tools/The Way North/Run Editor Launch Spawn Checks")]
    public static void RunEditorLaunchSpawnChecks()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Run these checks outside Play Mode.");
        Scene previous = SceneManager.GetActiveScene();
        Scene test = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        Scene other = default;
        try
        {
            SceneManager.SetActiveScene(test);
            Require(TheWayNorth.GetEditorLaunchSpawn(test) == Vector3.zero, "Empty scene must fall back to origin.");
            var exit = new GameObject("Exit Right");
            exit.AddComponent<TwnExit>();
            CreateSpawn(exit.transform, "A", new Vector3(99f, 99f));
            Require(TheWayNorth.GetEditorLaunchSpawn(test) == Vector3.zero, "Exit spawns must not be selected.");
            var entrance = new GameObject("Entrance").AddComponent<TwnEntrance>();
            var fallback = CreateSpawn(entrance.transform, "B", new Vector3(3f, 4f));
            Require(TheWayNorth.GetEditorLaunchSpawn(test) == fallback.position, "Any entrance spawn must beat origin.");
            var preferred = CreateSpawn(entrance.transform, "A", new Vector3(7f, 8f));
            Require(TheWayNorth.GetEditorLaunchSpawn(test) == preferred.position, "Entrance A must beat earlier sibling B.");
            Object.DestroyImmediate(preferred.gameObject);
            entrance.name = "Alternate Entrance";
            Require(TheWayNorth.GetEditorLaunchSpawn(test) == fallback.position, "Alternate entrance must be eligible.");
            other = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            SceneManager.SetActiveScene(other);
            var foreign = new GameObject("Entrance").AddComponent<TwnEntrance>();
            CreateSpawn(foreign.transform, "A", new Vector3(50f, 50f));
            Require(TheWayNorth.GetEditorLaunchSpawn(test) == fallback.position, "Additive scene spawns must not leak into selection.");
            Object.DestroyImmediate(entrance.gameObject);
            Require(TheWayNorth.GetEditorLaunchSpawn(test) == Vector3.zero, "No local entrance spawns must mean origin.");
            Debug.Log("TWN: editor launch spawn priorities, origin fallback, exit exclusion and scene isolation checks passed.");
        }
        finally
        {
            if (other.IsValid()) EditorSceneManager.CloseScene(other, true);
            if (test.IsValid()) EditorSceneManager.CloseScene(test, true);
            if (previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
        }
    }

    private static Transform CreateSpawn(Transform parent, string label, Vector3 position)
    {
        var go = new GameObject("Spawn " + label);
        go.transform.SetParent(parent);
        go.transform.position = position;
        var spawn = new SerializedObject(go.AddComponent<TwnSpawn>());
        spawn.FindProperty("_label").stringValue = label;
        spawn.ApplyModifiedPropertiesWithoutUndo();
        return go.transform;
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("TWN: " + message);
    }
}
