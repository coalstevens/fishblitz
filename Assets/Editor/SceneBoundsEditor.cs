using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

[CustomEditor(typeof(SceneBounds))]
public sealed class SceneBoundsEditor : Editor
{
    private readonly BoxBoundsHandle _handle = new BoxBoundsHandle { axes = PrimitiveBoundsHandle.Axes.X | PrimitiveBoundsHandle.Axes.Y };

    private void OnSceneGUI()
    {
        var bounds = (SceneBounds)target;
        using (new Handles.DrawingScope(new Color(0.2f, 0.85f, 1f), bounds.transform.localToWorldMatrix))
        {
            _handle.center = bounds.Center;
            _handle.size = bounds.Size;
            EditorGUI.BeginChangeCheck();
            _handle.DrawHandle();
            if (!EditorGUI.EndChangeCheck()) return;
            Undo.RecordObject(bounds, "Resize Scene Bounds");
            serializedObject.Update();
            serializedObject.FindProperty("_center").vector2Value = _handle.center;
            serializedObject.FindProperty("_size").vector2Value = new Vector2(
                Mathf.Max(0.001f, _handle.size.x), Mathf.Max(0.001f, _handle.size.y));
            serializedObject.ApplyModifiedProperties();
        }
    }
}
