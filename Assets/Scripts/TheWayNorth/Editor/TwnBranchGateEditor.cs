using System.Linq;
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(TwnBranchGate))]
public class TwnBranchGateEditor : Editor
{
    private TwnConfig Config => AssetDatabase.LoadAssetAtPath<TwnConfig>(TwnRouteTools.ConfigPath);

    public override bool RequiresConstantRepaint() => Application.isPlaying;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        var gate = (TwnBranchGate)target;
        var config = Config;
        var branch = config != null ? config.FindBranch(gate.BranchId) : null;
        EditorGUILayout.Space();
        using (new EditorGUI.DisabledScope(true))
            EditorGUILayout.ObjectField("Route Config", config, typeof(TwnConfig), false);
        if (branch == null)
        {
            EditorGUILayout.HelpBox("Branch ID must match a branch in the route config.", MessageType.Error);
            return;
        }

        var exit = gate.GetComponentInParent<TwnExit>();
        bool matches = exit != null && exit.ExitId == branch.ExitId
            && gate.gameObject.scene.path == AssetDatabase.GUIDToAssetPath(config.ForkScene.SceneGuid);
        EditorGUILayout.LabelField("Connection", $"{branch.ExitId} → {branch.Id}.1", EditorStyles.boldLabel);
        if (!matches)
            EditorGUILayout.HelpBox("This gate is not on its configured fork exit. It can display state, but does not change routing.", MessageType.Warning);

        bool blocked = Application.isPlaying ? gate.IsBlocked : !branch.InitiallyUnlocked;
        EditorGUILayout.HelpBox(blocked ? "BLOCKED" : "OPEN", MessageType.Info);
        EditorGUILayout.LabelField("State Source", Application.isPlaying ? "Current run" : "Initial state (fresh run)");
        EditorGUILayout.HelpBox("Change the initial state and destination path in Route Config. Saved unlocks take precedence in Play Mode.", MessageType.None);
        if (branch.Path?.Scenes != null)
            EditorGUILayout.LabelField("Path", string.Join(" → ", branch.Path.Scenes.Select(s => s.SceneName)), EditorStyles.wordWrappedLabel);
        if (branch.Path != null && branch.Path.RandomizeOrder)
            EditorGUILayout.LabelField("Order", "Shuffled once per run");
        if (GUILayout.Button("Select Branch Configuration")) Selection.activeObject = config;
        using (new EditorGUI.DisabledScope(!Application.isPlaying || !blocked || TheWayNorth.Instance == null || !TheWayNorth.Instance.IsActive))
            if (GUILayout.Button("Unlock Branch (Play Mode)")) gate.Unlock();
    }

    private void OnSceneGUI()
    {
        var gate = (TwnBranchGate)target;
        var config = Config;
        var branch = config != null ? config.FindBranch(gate.BranchId) : null;
        if (branch == null) return;
        bool blocked = Application.isPlaying ? gate.IsBlocked : !branch.InitiallyUnlocked;
        var transition = gate.GetComponentInChildren<TwnTransition>();
        var collider = transition != null ? transition.GetComponent<Collider2D>() : null;
        Vector3 position = collider != null ? collider.bounds.center : gate.transform.position;
        var style = new GUIStyle(EditorStyles.boldLabel);
        style.normal.textColor = blocked ? new Color(1f, 0.5f, 0.3f) : Color.green;
        Handles.Label(position + Vector3.up * 0.5f,
            $"{branch.ExitId} → {branch.Id}\n{(blocked ? "BLOCKED" : "OPEN")}{(Application.isPlaying ? "" : " (initial)")}", style);
    }
}
