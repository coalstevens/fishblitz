using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(PlayerTooltips))]
public class PlayerTooltipsEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        using (new EditorGUI.DisabledScope(!Application.isPlaying))
        {
            if (GUILayout.Button("Reset All Tooltips"))
                ((PlayerTooltips)target).ResetAllTooltips();
        }

        EditorGUILayout.HelpBox("Reset seen tooltips during Play Mode. Changes persist with the next normal save.", MessageType.Info);
    }
}
