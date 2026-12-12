using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Serialization;

[Serializable]
public class TwnRouteSection
{
    [FormerlySerializedAs("OrderedScenes"), RequireSceneInBuild]
    public List<SceneReference> Scenes = new();
    public bool RandomizeOrder;

    public List<SceneReference> Resolve(System.Random random)
    {
        var result = new List<SceneReference>(Scenes);
        if (RandomizeOrder)
            for (int i = result.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (result[i], result[j]) = (result[j], result[i]);
            }
        return result;
    }

    public IEnumerable<string> Validate(string label)
    {
        if (Scenes == null || Scenes.Count == 0)
        {
            yield return $"{label}: scene list cannot be empty.";
            yield break;
        }
        if (Scenes.Any(s => !s.IsValid))
            yield return $"{label}: scene list contains an empty reference.";
        if (Scenes.Select(s => s.SceneName).Distinct().Count() != Scenes.Count)
            yield return $"{label}: each scene must be listed only once.";
    }
}

[Serializable]
public class TwnBranch
{
    [Tooltip("Stable location-ID prefix. Do not rename in existing runs.")]
    public string Id;
    [Tooltip("TwnExit ID (GameObject name) in the fork scene.")]
    public string ExitId;
    public TwnRouteSection Path = new();
    public bool InitiallyUnlocked;
}

[CreateAssetMenu(fileName = "TwnConfig", menuName = "Core/The Way North Config")]
public class TwnConfig : ScriptableObject
{
    [RequireSceneInBuild] public SceneReference StartScene;
    public TwnRouteSection Opening = new();
    [RequireSceneInBuild] public SceneReference ForkScene;
    public List<TwnBranch> Branches = new();
    [RequireSceneInBuild] public SceneReference MergeScene;

    public TwnBranch FindBranch(string id) => Branches.Find(b => b != null && b.Id == id);
    public TwnBranch BranchAt(string locationId) => Branches.Find(b => b != null
        && locationId != null && locationId.StartsWith(b.Id + ".", StringComparison.Ordinal));

    [Header("Persistence")]
    [Tooltip("Persistent special interiors. These are not cleared with wilderness runs.")]
    public List<SceneReference> InteriorScenes = new();
    public List<SceneReference> ExcludedFromTwnClear = new();

    [Header("Debug")]
    [FormerlySerializedAs("AlwaysRegenerateNetwork")] public bool AlwaysRegenerateRoute;

    public IEnumerable<string> Validate()
    {
        if (!StartScene.IsValid || !ForkScene.IsValid || !MergeScene.IsValid)
            yield return "Start, fork and merge scenes are required.";
        if (Opening == null) yield return "Opening: section is required.";
        else foreach (string error in Opening.Validate("Opening")) yield return error;
        if (Branches == null || Branches.Count == 0)
        {
            yield return "At least one fork branch is required.";
            yield break;
        }
        var ids = new HashSet<string>();
        var exits = new HashSet<string>();
        foreach (var branch in Branches)
        {
            if (branch == null) { yield return "Branch is required."; continue; }
            if (string.IsNullOrWhiteSpace(branch.Id) || branch.Id.Any(c => !char.IsLetterOrDigit(c) && c != '-')
                || branch.Id == "canyon" || !ids.Add(branch.Id))
                yield return "Branch IDs must be distinct, nonempty letters/digits/hyphens, and not 'canyon'.";
            if (string.IsNullOrWhiteSpace(branch.ExitId) || !exits.Add(branch.ExitId))
                yield return "Fork exit IDs must be nonempty and distinct.";
            if (branch.Path == null) yield return $"{branch.Id}: section is required.";
            else foreach (string error in branch.Path.Validate(branch.Id)) yield return error;
        }
    }

    public HashSet<string> GetTwnSceneNamesToClear()
    {
        // Only wilderness belongs to a run. Hubs and special interiors retain their world saves.
        var scenes = new[] { ForkScene }
            .Concat(Opening.Scenes).Concat(Branches.SelectMany(b => b.Path.Scenes));
        var names = new HashSet<string>(scenes.Where(s => s.IsValid).Select(s => s.SceneName));
        names.ExceptWith((ExcludedFromTwnClear ?? new List<SceneReference>()).Select(s => s.SceneName));
        return names;
    }
}
