using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(Narrator))]
public class NarratorEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        var narrator = (Narrator)target;
        using (new EditorGUI.DisabledScope(!Application.isPlaying || !narrator.isActiveAndEnabled))
        {
            if (GUILayout.Button("Post Test Message"))
                narrator.PostMessage("This is a test of the narrator.");
        }
    }
}
