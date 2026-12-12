using UnityEngine;

public class TwnSpawn : MonoBehaviour
{
    [SerializeField] private string _label;

    public string Label => _label;

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.2f, 0.8f, 0.8f);
        Gizmos.DrawSphere(transform.position, 0.1f);
#if UNITY_EDITOR
        UnityEditor.Handles.Label(transform.position + Vector3.up * 0.2f,
            string.IsNullOrEmpty(_label) ? "Spawn (?)" : $"Spawn {_label}",
            UnityEditor.EditorStyles.whiteBoldLabel);
#endif
    }
}
