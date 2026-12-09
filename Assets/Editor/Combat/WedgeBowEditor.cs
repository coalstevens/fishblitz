using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(WedgeBow))]
public class WedgeBowEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        var source = serializedObject.FindProperty("_linearVariantOf");
        EditorGUILayout.PropertyField(source);
        if (source.objectReferenceValue == null)
        {
            DrawPropertiesExcluding(serializedObject, "m_Script", "_linearVariantOf");
        }
        else
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty("ItemLabel"));
            EditorGUILayout.HelpBox("Linear aiming + horizontally flipped inventory icon. All other weapon tuning comes from the original bow; edit it there to update both versions.", MessageType.Info);
            if (GUILayout.Button("Select original bow"))
                Selection.activeObject = source.objectReferenceValue;
        }
        serializedObject.ApplyModifiedProperties();
    }
}
