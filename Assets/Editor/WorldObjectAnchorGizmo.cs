using UnityEditor;
using UnityEngine;

public static class WorldObjectAnchorGizmo
{
    [DrawGizmo(GizmoType.Selected | GizmoType.InSelectionHierarchy)]
    private static void Draw(WorldObjectVisual visual, GizmoType type)
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireCube(visual.transform.position, Vector3.one * 0.12f);
        Handles.Label(visual.transform.position + Vector3.right * 0.15f, "Placement Anchor (occupancy/save root)");
        if (visual.SortAnchor == null) return;
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(visual.transform.position, visual.SortAnchor.position);
        Gizmos.DrawWireSphere(visual.SortAnchor.position, 0.06f);
        Handles.Label(visual.SortAnchor.position + Vector3.right * 0.15f, "Sort Anchor (visual pivot)");
    }
}
