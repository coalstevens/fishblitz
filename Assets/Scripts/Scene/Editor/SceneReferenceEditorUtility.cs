using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Build.Profile;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

public static class SceneReferenceEditorUtility
{
    private const string SceneReferenceTypeName = nameof(SceneReference);
    private const string NameProperty = "_sceneName";
    private const string GuidProperty = "_sceneGuid";

    public struct ValidationIssue
    {
        public string AssetPath;
        public string FieldPath;
        public string SceneName;
        public string SceneGuid;
        public string Reason;
        public bool IsBuildBlocking;
    }

    // Project maintenance: synchronize names/GUIDs, reporting unresolved references.
    // A scene being excluded from the current build is not a project-wide error.
    public static List<ValidationIssue> SyncAll() => Scan(GetCandidateAssetPaths(), null, null, true);

    public static void SyncGuids(HashSet<string> renamedSceneGuids)
    {
        Scan(GetCandidateAssetPaths(), renamedSceneGuids, null, true);
    }

    /// <summary>
    /// Read-only build validation. Call with the actual build options, not the
    /// global scene list, so profile overrides and scripted builds are respected.
    /// Additional roots support custom runtime loading outside Resources.
    /// </summary>
    public static List<ValidationIssue> ValidateBuild(string[] scenePaths, IEnumerable<string> additionalRoots = null)
    {
        var scenes = new HashSet<string>(scenePaths, StringComparer.Ordinal);
        var roots = new HashSet<string>(scenes, StringComparer.Ordinal);
        foreach (Object asset in PlayerSettings.GetPreloadedAssets())
            if (asset != null)
                roots.Add(AssetDatabase.GetAssetPath(asset));

        // Resources are included even when there is no serialized dependency on
        // them. Conservatively validate all of them, including string-loaded prefabs.
        foreach (string path in AssetDatabase.GetAllAssetPaths())
            if (path.StartsWith("Assets/", StringComparison.Ordinal) && path.Contains("/Resources/")
                && !AssetDatabase.IsValidFolder(path) && !path.EndsWith(".unity", StringComparison.Ordinal))
                roots.Add(path);

        if (additionalRoots != null)
            roots.UnionWith(additionalRoots);
        roots.RemoveWhere(string.IsNullOrEmpty);
        var paths = new HashSet<string>(AssetDatabase.GetDependencies(new List<string>(roots).ToArray(), true), StringComparer.Ordinal);
        paths.UnionWith(roots);
        // A SceneAsset used as editor data does not itself add a scene to a build.
        paths.RemoveWhere(path => path.EndsWith(".unity", StringComparison.Ordinal) && !scenes.Contains(path));
        List<ValidationIssue> issues = Scan(paths, null, scenes, false);
        // Only an explicitly self-contained, single-scene build can omit destinations.
        // Unresolved/stale references remain errors; normal builds stay strict.
        if (scenes.Count == 1 && IsStandaloneBuildScene(new List<string>(scenes)[0]))
            issues.RemoveAll(issue => issue.IsBuildBlocking &&
                issue.Reason == "loading destination is not in this build's enabled scene list" &&
                ResolveGuid(issue.SceneGuid, issue.SceneName, out string resolvedName) != null &&
                issue.SceneName == resolvedName);
        return issues;
    }

    private static bool IsStandaloneBuildScene(string path)
    {
        Scene activeScene = SceneManager.GetActiveScene();
        Scene scene = SceneManager.GetSceneByPath(path);
        bool openedHere = !scene.IsValid() || !scene.isLoaded;
        if (openedHere)
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            Bootstrapper bootstrapper = null;
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (Bootstrapper candidate in root.GetComponentsInChildren<Bootstrapper>(true))
                {
                    if (!candidate.isActiveAndEnabled) continue;
                    // Ambiguous/mixed bootstrap wiring must not relax validation.
                    if (bootstrapper != null) return false;
                    bootstrapper = candidate;
                }
            return bootstrapper != null && bootstrapper.StandaloneScene;
        }
        finally
        {
            if (openedHere)
                EditorSceneManager.CloseScene(scene, true);
            if (activeScene.IsValid() && activeScene.isLoaded)
                SceneManager.SetActiveScene(activeScene);
        }
    }

    [MenuItem("Tools/Scene References/Validate")]
    private static void Validate()
    {
        List<ValidationIssue> issues = SyncAll();
        if (issues.Count == 0)
        {
            Debug.Log("Scene References: all names/GUIDs valid.");
            return;
        }
        var sb = new StringBuilder("Scene References: unresolved project references (warnings only):\n");
        foreach (ValidationIssue issue in issues)
            sb.AppendLine(Describe(issue));
        Debug.LogWarning(sb.ToString());
    }

    public static string Describe(ValidationIssue issue) =>
        $"  {issue.AssetPath} ({issue.FieldPath}): name='{issue.SceneName}' guid='{issue.SceneGuid}' — {issue.Reason}";

    public static HashSet<string> GetEnabledScenePaths()
    {
        BuildProfile profile = BuildProfile.GetActiveBuildProfile();
        EditorBuildSettingsScene[] scenes = profile != null && profile.overrideGlobalScenes
            ? profile.scenes
            : EditorBuildSettings.scenes;
        var paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (EditorBuildSettingsScene scene in scenes)
            if (scene.enabled)
                paths.Add(scene.path);
        return paths;
    }

    public static string GetInspectorWarning(SerializedProperty property)
    {
        string name = property.FindPropertyRelative(NameProperty).stringValue;
        string guid = property.FindPropertyRelative(GuidProperty).stringValue;
        if (string.IsNullOrEmpty(name) && string.IsNullOrEmpty(guid))
            return null;
        string resolvedGuid = ResolveGuid(guid, name, out string resolvedName);
        if (resolvedGuid == null)
            return "Could not resolve scene from name or GUID.";
        if (RequiresSceneInBuild(property) && !GetEnabledScenePaths().Contains(AssetDatabase.GUIDToAssetPath(resolvedGuid)))
            return $"Loading destination '{resolvedName}' is not enabled in the active build profile.";
        return null;
    }

    public static bool RequiresSceneInBuild(SerializedProperty property) =>
        RequiresSceneInBuild(property.serializedObject.targetObject.GetType(), property.propertyPath);

    // Walk serialized field paths, including nested classes/lists and private base
    // fields. An annotation on a containing list also applies to its elements.
    public static bool RequiresSceneInBuild(Type type, string propertyPath)
    {
        string path = Regex.Replace(propertyPath, @"\.Array\.data\[\d+\]", "[]");
        foreach (string segment in path.Split('.'))
        {
            int index = segment.IndexOf('[');
            string name = index < 0 ? segment : segment.Substring(0, index);
            FieldInfo field = null;
            for (Type owner = type; owner != null && field == null; owner = owner.BaseType)
                field = owner.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            if (field == null)
                return false;
            if (field.IsDefined(typeof(RequireSceneInBuildAttribute), true))
                return true;
            type = field.FieldType;
            if (index >= 0)
            {
                type = type.IsArray ? type.GetElementType()
                    : typeof(IList).IsAssignableFrom(type) && type.IsGenericType ? type.GetGenericArguments()[0] : null;
                if (type == null)
                    return false;
            }
        }
        return false;
    }

    private static List<ValidationIssue> Scan(IEnumerable<string> paths, HashSet<string> guidFilter,
        HashSet<string> buildScenes, bool synchronize)
    {
        var issues = new List<ValidationIssue>();
        bool assetsChanged = false;
        Scene activeScene = SceneManager.GetActiveScene();
        try
        {
            foreach (string path in new SortedSet<string>(paths, StringComparer.Ordinal))
            {
                if (!path.StartsWith("Assets/", StringComparison.Ordinal))
                    continue;
                if (path.EndsWith(".unity", StringComparison.Ordinal))
                {
                    ScanScene(path, guidFilter, buildScenes, synchronize, issues);
                    continue;
                }
                if (path.EndsWith(".prefab", StringComparison.Ordinal))
                {
                    GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (prefab == null) continue;
                    bool changed = false;
                    foreach (Component component in prefab.GetComponentsInChildren<Component>(true))
                        if (component != null)
                            changed |= ScanObject(component, path, guidFilter, buildScenes, synchronize, issues);
                    if (changed)
                    {
                        PrefabUtility.SavePrefabAsset(prefab);
                        assetsChanged = true;
                    }
                    continue;
                }
                // Also inspect ScriptableObject sub-assets, not just the main asset.
                if (!path.EndsWith(".asset", StringComparison.Ordinal))
                    continue;
                foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
                    if (asset is ScriptableObject)
                        assetsChanged |= ScanObject(asset, path, guidFilter, buildScenes, synchronize, issues);
            }
        }
        finally
        {
            if (activeScene.IsValid() && activeScene.isLoaded)
                SceneManager.SetActiveScene(activeScene);
            if (assetsChanged)
                AssetDatabase.SaveAssets();
        }
        return issues;
    }

    private static void ScanScene(string path, HashSet<string> guidFilter, HashSet<string> buildScenes,
        bool synchronize, List<ValidationIssue> issues)
    {
        Scene scene = SceneManager.GetSceneByPath(path);
        bool openedHere = !scene.IsValid() || !scene.isLoaded;
        if (openedHere)
            scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Additive);
        try
        {
            bool changed = false;
            foreach (GameObject root in scene.GetRootGameObjects())
                foreach (Component component in root.GetComponentsInChildren<Component>(true))
                    if (component != null)
                        changed |= ScanObject(component, path, guidFilter, buildScenes, synchronize, issues);
            if (changed)
            {
                EditorSceneManager.MarkSceneDirty(scene);
                // Never silently save unrelated edits in a scene the user opened.
                if (openedHere)
                    EditorSceneManager.SaveScene(scene);
            }
        }
        finally
        {
            if (openedHere)
                EditorSceneManager.CloseScene(scene, true);
        }
    }

    private static bool ScanObject(Object asset, string path, HashSet<string> guidFilter,
        HashSet<string> buildScenes, bool synchronize, List<ValidationIssue> issues)
    {
        if (asset is TwnConfig routeConfig && guidFilter == null)
            foreach (string error in routeConfig.Validate())
                issues.Add(new ValidationIssue
                {
                    AssetPath = path,
                    FieldPath = asset.name + " (TwnConfig)",
                    Reason = error,
                    IsBuildBlocking = buildScenes != null
                });
        var serializedObject = new SerializedObject(asset);
        SerializedProperty iterator = serializedObject.GetIterator();
        bool changed = false;
        bool enterChildren = true;
        while (iterator.Next(enterChildren))
        {
            enterChildren = true;
            if (iterator.propertyType != SerializedPropertyType.Generic || iterator.type != SceneReferenceTypeName)
                continue;
            enterChildren = false;
            SerializedProperty nameProp = iterator.FindPropertyRelative(NameProperty);
            SerializedProperty guidProp = iterator.FindPropertyRelative(GuidProperty);
            if (nameProp == null || guidProp == null) continue;
            string storedGuid = guidProp.stringValue;
            string storedName = nameProp.stringValue;
            if (guidFilter != null && !guidFilter.Contains(storedGuid)) continue;
            if (string.IsNullOrEmpty(storedName) && string.IsNullOrEmpty(storedGuid)) continue;

            string resolvedGuid = ResolveGuid(storedGuid, storedName, out string resolvedName);
            bool loading = buildScenes != null && RequiresSceneInBuild(iterator);
            string reason = null;
            if (resolvedGuid == null)
                reason = "could not resolve scene from name or GUID";
            else
            {
                if (synchronize)
                {
                    if (storedGuid != resolvedGuid || storedName != resolvedName)
                    {
                        guidProp.stringValue = resolvedGuid;
                        nameProp.stringValue = resolvedName;
                        changed = true;
                    }
                }
                else if (storedName != resolvedName)
                    reason = $"stored scene name is stale; resolved name is '{resolvedName}'. Run Tools/Scene References/Validate to synchronize";

                if (loading && !buildScenes.Contains(AssetDatabase.GUIDToAssetPath(resolvedGuid)))
                    reason = "loading destination is not in this build's enabled scene list";
            }
            if (reason != null)
                issues.Add(new ValidationIssue
                {
                    AssetPath = path,
                    FieldPath = asset.name + " (" + asset.GetType().Name + ")." + iterator.propertyPath,
                    SceneName = storedName,
                    SceneGuid = storedGuid,
                    Reason = reason,
                    IsBuildBlocking = loading
                });
        }
        if (changed)
        {
            serializedObject.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(asset);
        }
        return changed;
    }

    private static string ResolveGuid(string guid, string sceneName, out string resolvedName)
    {
        resolvedName = null;
        if (!string.IsNullOrEmpty(guid))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!string.IsNullOrEmpty(path) && path.EndsWith(".unity", StringComparison.Ordinal))
            {
                resolvedName = Path.GetFileNameWithoutExtension(path);
                return guid;
            }
        }
        if (!string.IsNullOrEmpty(sceneName))
            foreach (string candidate in AssetDatabase.FindAssets($"t:Scene {sceneName}"))
            {
                string path = AssetDatabase.GUIDToAssetPath(candidate);
                if (path.EndsWith(".unity", StringComparison.Ordinal) && Path.GetFileNameWithoutExtension(path) == sceneName)
                {
                    resolvedName = sceneName;
                    return candidate;
                }
            }
        return null;
    }

    private static IEnumerable<string> GetCandidateAssetPaths()
    {
        var paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (string filter in new[] { "t:ScriptableObject", "t:Prefab", "t:Scene" })
            foreach (string guid in AssetDatabase.FindAssets(filter))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.StartsWith("Assets/", StringComparison.Ordinal))
                    paths.Add(path);
            }
        return paths;
    }
}
