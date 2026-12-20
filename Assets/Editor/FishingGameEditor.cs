using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(FishingGame))]
public sealed class FishingGameEditor : Editor
{
    public override void OnInspectorGUI()
    {
        EditorGUILayout.HelpBox("Gameplay tuning lives here. Edit sprites, materials and layout on the permanent child-view prefabs. Fishing must remain a unit-scale sibling of the mirrored character art.", MessageType.Info);
        DrawDefaultInspector();
        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Edit child views", EditorStyles.boldLabel);
        using (new EditorGUILayout.HorizontalScope())
        {
            Select("Power", "_powerView");
            Select("Drift", "_driftView");
            Select("Ticker", "_tickerView");
            Select("Catch", "_catchView");
        }
        EditorGUILayout.HelpBox("Enable a view temporarily to preview its authored layout; keep the four view roots inactive in the saved prefab. The Track sets power-bar dimensions. Silhouette sprite scale sets both visual size and gameplay footprint. Bobber width is controlled by water-pixel tuning.", MessageType.None);
    }

    private void Select(string label, string field)
    {
        var view = serializedObject.FindProperty(field).objectReferenceValue as Component;
        using (new EditorGUI.DisabledScope(view == null))
            if (GUILayout.Button(label))
            {
                Selection.activeGameObject = view.gameObject;
                EditorGUIUtility.PingObject(view.gameObject);
            }
    }
}
