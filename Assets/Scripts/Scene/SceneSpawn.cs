using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

public class SceneSpawn : MonoBehaviour
{
    [Tooltip("Stable arrival ID, unique within this scene. Connections target this ID, not the object name.")]
    [SerializeField] private string _id;
    public string Id => _id;

    public static SceneSpawn[] Find(Scene scene, string id) => scene.GetRootGameObjects()
        .SelectMany(root => root.GetComponentsInChildren<SceneSpawn>())
        .Where(spawn => spawn.isActiveAndEnabled && spawn.Id == id).ToArray();

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(0.2f, 0.8f, 0.8f);
        Gizmos.DrawSphere(transform.position, 0.15f);
#if UNITY_EDITOR
        UnityEditor.Handles.Label(transform.position + Vector3.up * 0.2f,
            $"Spawn · {_id}", UnityEditor.EditorStyles.whiteBoldLabel);
#endif
    }
}
