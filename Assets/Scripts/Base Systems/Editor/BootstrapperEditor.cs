using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[CustomEditor(typeof(Bootstrapper))]
public class BootstrapperEditor : Editor
{
    private string _selectedSuffix;
    private string _selectedScenePath;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Scene Save", EditorStyles.boldLabel);

        var bootstrapper = (Bootstrapper)target;
        var scene = bootstrapper.gameObject.scene;
        bool isSceneInstance = !EditorUtility.IsPersistent(bootstrapper) &&
            scene.IsValid() && !string.IsNullOrEmpty(scene.path) &&
            PrefabStageUtility.GetPrefabStage(bootstrapper.gameObject) == null;
        bool playing = EditorApplication.isPlayingOrWillChangePlaymode;
        if (!isSceneInstance)
        {
            EditorGUILayout.HelpBox("Select a Bootstrapper in a saved scene, not a prefab asset or Prefab Mode.", MessageType.Info);
            return;
        }

        if (_selectedScenePath != scene.path)
        {
            _selectedScenePath = scene.path;
            _selectedSuffix = null;
        }

        string[] suffixes;
        try { suffixes = FindSaveSuffixes(Application.persistentDataPath, scene.name); }
        catch (Exception exception)
        {
            EditorGUILayout.HelpBox("Could not list scene saves: " + exception.Message, MessageType.Error);
            return;
        }

        int selected = Array.IndexOf(suffixes, _selectedSuffix);
        if (selected < 0 && suffixes.Length > 0) selected = 0;
        using (new EditorGUI.DisabledScope(playing || suffixes.Length == 0))
        {
            if (suffixes.Length > 0)
            {
                var names = suffixes.Select(s => SceneSaveLoadManager.GetSceneSaveFileName(scene.name, s)).ToArray();
                selected = EditorGUILayout.Popup("Existing Save", selected, names);
                _selectedSuffix = suffixes[selected];
                EditorGUILayout.SelectableLabel(Path.Combine(Application.persistentDataPath, names[selected]),
                    EditorStyles.wordWrappedLabel, GUILayout.MinHeight(EditorGUIUtility.singleLineHeight * 2f));
            }
            else
            {
                _selectedSuffix = null;
                EditorGUILayout.HelpBox($"No world-object saves found for '{scene.name}'.", MessageType.Info);
            }

            if (GUILayout.Button("Delete Selected Scene Save"))
            {
                string suffix = suffixes[selected];
                string fileName = SceneSaveLoadManager.GetSceneSaveFileName(scene.name, suffix);
                if (EditorUtility.DisplayDialog("Delete Scene Save?",
                    $"Delete this world-object save for scene '{scene.name}'?\n\n{Path.Combine(Application.persistentDataPath, fileName)}\n\nThis cannot be undone. Other scene variants and player/global progress (including sawmill repair) are unaffected.",
                    "Delete", "Cancel"))
                {
                    try
                    {
                        bool deleted = SceneSaveLoadManager.DeleteSceneSave(scene.name, suffix);
                        Debug.Log(deleted ? $"Deleted scene save: {fileName}" : $"No scene save found: {fileName}", bootstrapper);
                        _selectedSuffix = null;
                        Repaint();
                    }
                    catch (Exception exception)
                    {
                        Debug.LogException(exception, bootstrapper);
                        EditorUtility.DisplayDialog("Could Not Delete Scene Save", exception.Message, "OK");
                    }
                }
            }
        }

        EditorGUILayout.HelpBox(
            "Edit Mode only. Lists this scene's normal, TWN and legacy numbered world saves. " +
            "Defaults to a TWN variant when present, otherwise the normal save. Deletes only the selected file; " +
            "player/global progress and other variants are preserved. No scenes are opened.", MessageType.Info);
    }

    // Pure filename discovery: no AssetDatabase/scene loading and no save mutations.
    internal static string[] FindSaveSuffixes(string directory, string sceneName)
    {
        if (!Directory.Exists(directory)) return Array.Empty<string>();
        string normal = SceneSaveLoadManager.GetSceneSaveFileName(sceneName);
        string prefix = sceneName + "_";
        const string ending = "_savedData.json";
        return Directory.EnumerateFiles(directory, "*_savedData.json", SearchOption.TopDirectoryOnly)
            .Select(Path.GetFileName)
            .Where(file => string.Equals(file, normal, StringComparison.Ordinal)
                || (file.StartsWith(prefix, StringComparison.Ordinal)
                    && file.EndsWith(ending, StringComparison.Ordinal)
                    && file.Length > prefix.Length + ending.Length))
            .Select(file => file == normal ? "" : file.Substring(prefix.Length, file.Length - prefix.Length - ending.Length))
            // Do not mistake another scene such as Sawmill_Annex for a custom save suffix.
            .Where(suffix => suffix == "" || (suffix.StartsWith("twn-", StringComparison.Ordinal) && suffix.Length > 4)
                || int.TryParse(suffix, out _))
            .OrderBy(suffix => suffix.StartsWith("twn-", StringComparison.Ordinal) ? 0 : suffix == "" ? 1 : 2)
            .ThenBy(suffix => suffix, StringComparer.Ordinal)
            .ToArray();
    }

    [MenuItem("Tools/Persistence/Run Scene Save Discovery Checks")]
    public static void RunSaveDiscoveryChecks()
    {
        string directory = Path.Combine(Path.GetTempPath(), "fishblitz-scene-saves-" + Guid.NewGuid().ToString("N"));
        try
        {
            Require(FindSaveSuffixes(directory, "Sawmill").Length == 0, "Missing directory must be empty.");
            Directory.CreateDirectory(directory);
            foreach (string file in new[] { "Sawmill_savedData.json", "Sawmill_twn-sawmill_savedData.json",
                "Sawmill_2_savedData.json", "Sawmill_10_savedData.json", "SawmillInterior_savedData.json",
                "Sawmill_Annex_savedData.json", "PlayerComponents.json", "Sawmill_twn-_savedData.json",
                "Sawmill_twn-sawmill_savedData.json.bak" })
                File.WriteAllText(Path.Combine(directory, file), "{}");
            Require(FindSaveSuffixes(directory, "Sawmill").SequenceEqual(new[] { "twn-sawmill", "", "10", "2" }),
                "Scene isolation, variant recognition or TWN default failed.");
            File.Delete(Path.Combine(directory, "Sawmill_twn-sawmill_savedData.json"));
            Require(FindSaveSuffixes(directory, "Sawmill")[0] == "", "Normal save must be next preference.");
            Require(FindSaveSuffixes(directory, "Unvisited").Length == 0, "Unrelated saves must be excluded.");
            Debug.Log("Scene save discovery checks passed. Only disposable temp files were used; no campaign saves or scenes touched.");
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
