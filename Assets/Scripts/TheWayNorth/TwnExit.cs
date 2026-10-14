using UnityEngine;

public class TwnExit : MonoBehaviour
{
    public enum ForkDirection { None, Left, Right }

    [SerializeField] private ForkDirection _forkDirection;

    public string ExitId => gameObject.name;
    public ForkDirection ForkDir => _forkDirection;

    public TwnSpawn GetSpawn(string label)
    {
        foreach (Transform child in transform)
            if (child.TryGetComponent<TwnSpawn>(out var spawn) && spawn.Label == label)
                return spawn;
        return null;
    }

    private void OnDrawGizmos()
    {
        Gizmos.color = Color.white;
        Gizmos.DrawSphere(transform.position, 0.15f);
    }
}
