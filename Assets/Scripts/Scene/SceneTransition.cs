using UnityEngine;
using UnityEngine.Assertions;

[RequireComponent(typeof(Collider2D))]
public class SceneTransition : MonoBehaviour, InteractInput.IInteractable
{
    public enum Activation { [InspectorName("Walkthrough")] WalkThrough, Interact }
    [SerializeField] private Activation _activation;
    private LevelChanger _connection;

    public Activation ActivationMode => _activation;

    private void Awake()
    {
        _connection = GetComponentInParent<LevelChanger>();
        Assert.IsNotNull(_connection, "SceneTransition needs a parent LevelChanger.");
        Assert.IsTrue(_activation != Activation.WalkThrough || GetComponent<Collider2D>().isTrigger,
            "Walkthrough SceneTransition collider must be a trigger.");
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (_activation == Activation.WalkThrough && other.transform.root.CompareTag("Player"))
            _connection.TryTravel();
    }

    public bool CursorInteract(Vector3 cursorLocation) =>
        _activation == Activation.Interact && _connection.TryTravel();

    private void OnDrawGizmos()
    {
        Gizmos.color = new Color(1f, 0.6f, 0.2f);
        if (TryGetComponent<Collider2D>(out var collider))
            Gizmos.DrawWireCube(collider.bounds.center, collider.bounds.size);
#if UNITY_EDITOR
        UnityEditor.Handles.Label(transform.position + Vector3.up * 0.2f,
            $"Transition · {_activation}", UnityEditor.EditorStyles.whiteBoldLabel);
#endif
    }
}
