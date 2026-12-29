using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Tilemaps;

[CustomEditor(typeof(RiverBankController))]
public class RiverBankControllerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        var controller = (RiverBankController)target;
        serializedObject.Update();
        DrawPropertiesExcluding(serializedObject, "m_Script", "_state");
        serializedObject.ApplyModifiedProperties();
        if (!controller.gameObject.scene.IsValid())
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_state"), new GUIContent("Initial State"));
            serializedObject.ApplyModifiedProperties();
            return;
        }
        EditorGUI.BeginChangeCheck();
        var state = (RiverBankState)EditorGUILayout.EnumPopup("Scene State", controller.State);
        if (EditorGUI.EndChangeCheck())
        {
            var scene = controller.gameObject.scene;
            foreach (var root in scene.GetRootGameObjects())
                foreach (var other in root.GetComponentsInChildren<RiverBankController>(true))
                    Undo.RecordObject(other, "Change RiverBank scene state");
            controller.SetState(state);
            EditorSceneManager.MarkSceneDirty(scene);
        }
        EditorGUILayout.HelpBox("Paint RiverBank Rules on Logical only. Ground and Water are derived. Scene State affects every RiverBank in this scene; other scenes are independent. Sprite physics are edited on RiverBank.aseprite's per-layer slices.", MessageType.Info);
        if (controller.IsConfigured && GUILayout.Button("Rebuild Derived Layers")) controller.Rebuild();
    }
}

[CustomEditor(typeof(RiverBankRuleTile))]
public class RiverBankRuleTileEditor : RuleTileEditor
{
    public override void OnInspectorGUI()
    {
        EditorGUI.BeginChangeCheck();
        base.OnInspectorGUI(); // Native RuleTile inspector already draws the custom Variants field.
        if (EditorGUI.EndChangeCheck()) RiverBankAuthoringRefresh.RefreshAll();
    }
}

[InitializeOnLoad]
public static class RiverBankAuthoringRefresh
{
    static RiverBankAuthoringRefresh()
    {
        Tilemap.tilemapTileChanged += Changed;
        Undo.undoRedoPerformed += RefreshAll;
    }

    private static void Changed(Tilemap map, Tilemap.SyncTile[] changes)
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode || map == null) return;
        if (map.TryGetComponent<RiverBankController>(out var controller) && controller.IsConfigured)
            controller.RequestRefresh();
    }

    internal static void RefreshAll()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode) return;
        foreach (var controller in Resources.FindObjectsOfTypeAll<RiverBankController>())
            if (controller.gameObject.scene.IsValid() && controller.gameObject.scene.isLoaded)
                controller.RequestRefresh();
    }
}

public class RiverBankAssetRefresh : AssetPostprocessor
{
    private static bool _sourceRefreshQueued;

    private static void OnPostprocessAllAssets(string[] imported, string[] deleted, string[] moved, string[] oldPaths)
    {
        foreach (string path in imported)
        {
            if (path == RiverBankSetup.Source)
            {
                // Art edits can repack whole layers without updating custom SpriteSheet rects.
                // Importing again inside this callback would recurse; defer and ignore our own packing passes.
                if (!RiverBankSetup.IsRefreshingSourceSlices && !_sourceRefreshQueued &&
                    !EditorApplication.isPlayingOrWillChangePlaymode &&
                    AssetDatabase.LoadAssetAtPath<RiverBankRuleTile>(RiverBankSetup.RulesPath) != null)
                {
                    _sourceRefreshQueued = true;
                    EditorApplication.delayCall += RefreshSource;
                }
            }
            else if (path == RiverBankSetup.RulesPath) RiverBankAuthoringRefresh.RefreshAll();
        }
    }

    private static void RefreshSource()
    {
        _sourceRefreshQueued = false;
        if (EditorApplication.isPlayingOrWillChangePlaymode || RiverBankSetup.IsRefreshingSourceSlices) return;
        try { RiverBankSetup.RefreshSourceSlices(); }
        catch (System.Exception error) { Debug.LogException(error); }
    }
}
