using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(LevelChanger))]
public class LevelChangerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        var connection = (LevelChanger)target;
        EditorGUILayout.LabelField("Destination", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_toScene"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_destinationSpawnId"));
        if (string.IsNullOrWhiteSpace(serializedObject.FindProperty("_destinationSpawnId").stringValue))
            EditorGUILayout.HelpBox("Set a destination SceneSpawn ID before this connection can travel.", MessageType.Warning);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_endsTwnRun"), new GUIContent("End TWN Run On Exit"));
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Activation", EditorStyles.boldLabel);
        var transitions = connection.GetComponentsInChildren<SceneTransition>(true);
        if (transitions.Length == 1)
        {
            using var transitionObject = new SerializedObject(transitions[0]);
            transitionObject.Update();
            EditorGUILayout.PropertyField(transitionObject.FindProperty("_activation"), new GUIContent("Trigger"));
            transitionObject.ApplyModifiedProperties();
        }
        if (transitions.Length > 0)
            EditorGUILayout.HelpBox("Activation is owned by the child Transition(s). Spawn is an arrival IN THIS scene; Destination Spawn Id targets the OTHER scene. Keep arrivals clear of the transition collider.", MessageType.Info);
        else
            EditorGUILayout.HelpBox("Add a child SceneTransition with a collider. Walkthrough requires a trigger collider; Interact also supports a solid collider.", MessageType.Warning);
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_sound"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("_audioSource"));
        serializedObject.ApplyModifiedProperties();
        if (connection.EndsTwnRun)
            EditorGUILayout.HelpBox("REGION BOUNDARY: saves the departing scene, clears canyon/cave/forest worlds, resets route and gate unlocks, then saves globals. Special scenes and campaign progress remain.", MessageType.Warning);
    }
}
