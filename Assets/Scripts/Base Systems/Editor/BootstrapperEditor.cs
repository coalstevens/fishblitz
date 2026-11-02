using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

[CustomEditor(typeof(Bootstrapper))]
public class BootstrapperEditor : Editor
{
    private string _saveSuffix = "";

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Scene Save", EditorStyles.boldLabel);
        _saveSuffix = EditorGUILayout.TextField("Save Suffix (optional)", _saveSuffix);

        var bootstrapper = (Bootstrapper)target;
        var scene = bootstrapper.gameObject.scene;
        bool isSceneInstance = !EditorUtility.IsPersistent(bootstrapper) &&
            scene.IsValid() && !string.IsNullOrEmpty(scene.path) &&
            PrefabStageUtility.GetPrefabStage(bootstrapper.gameObject) == null;
        bool validSuffix = _saveSuffix.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
            !_saveSuffix.Contains('/') && !_saveSuffix.Contains('\\');
        bool playing = EditorApplication.isPlayingOrWillChangePlaymode;

        if (isSceneInstance)
            EditorGUILayout.LabelField("Save File", SceneSaveLoadManager.GetSceneSaveFileName(scene.name, _saveSuffix));

        using (new EditorGUI.DisabledScope(playing || !isSceneInstance || !validSuffix))
        {
            if (GUILayout.Button("Delete This Scene's Save"))
            {
                string fileName = SceneSaveLoadManager.GetSceneSaveFileName(scene.name, _saveSuffix);
                if (EditorUtility.DisplayDialog("Delete Scene Save?",
                    $"Delete the world-object save for scene '{scene.name}'?\n\n{Path.Combine(Application.persistentDataPath, fileName)}\n\nThis cannot be undone. Player/global saves are unaffected.",
                    "Delete", "Cancel"))
                {
                    try
                    {
                        bool deleted = SceneSaveLoadManager.DeleteSceneSave(scene.name, _saveSuffix);
                        Debug.Log(deleted ? $"Deleted scene save: {fileName}" : $"No scene save found: {fileName}", bootstrapper);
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
            "Edit Mode only, on a Bootstrapper in a saved scene. Deletes only this scene's world-object save. " +
            "Leave suffix empty for normal saves; enter the number for a TWN save. Other variants are preserved.",
            MessageType.Info);
        if (!validSuffix)
            EditorGUILayout.HelpBox("Suffix must be a filename suffix, not a path.", MessageType.Warning);
    }
}
