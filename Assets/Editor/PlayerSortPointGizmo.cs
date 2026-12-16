using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Shows the actual YDepthSorter origin, not sprite bounds or the player root.</summary>
public static class PlayerSortPointGizmo
{
    [DrawGizmo(GizmoType.Selected | GizmoType.InSelectionHierarchy)]
    private static void DrawSortPoint(YDepthSorter sorter, GizmoType gizmoType)
    {
        if (!sorter.isActiveAndEnabled || sorter.GetComponentInParent<PlayerAnimatorController>() == null)
            return;

        var point = sorter.transform.position;
        var previousColor = Handles.color;
        var previousDepthTest = Handles.zTest;
        try
        {
            Handles.color = Color.yellow;
            Handles.zTest = CompareFunction.Always;
            Handles.DrawWireDisc(point, Vector3.forward, 0.07f);
            Handles.DrawLine(point - Vector3.right * 0.25f, point + Vector3.right * 0.25f);
            Handles.DrawLine(point - Vector3.up * 0.1f, point + Vector3.up * 0.1f);
            Handles.Label(point + new Vector3(0.15f, 0.12f, 0f),
                $"Player Sort Point ({sorter.name})\nY: {point.y:F3}");
        }
        finally
        {
            Handles.color = previousColor;
            Handles.zTest = previousDepthTest;
        }
    }
}
