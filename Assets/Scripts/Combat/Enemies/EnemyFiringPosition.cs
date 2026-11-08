using System.Collections.Generic;
using UnityEngine;

/// <summary>Optional authored route graph. Connections are directed; add both directions for a return route.</summary>
public class EnemyFiringPosition : MonoBehaviour
{
    private static readonly HashSet<EnemyFiringPosition> Active = new();
    [SerializeField] private EnemyFiringPosition[] _connections = new EnemyFiringPosition[0];
    public static IEnumerable<EnemyFiringPosition> All => Active;
    public IReadOnlyList<EnemyFiringPosition> Connections => _connections;
    public Vector2 Position => transform.position;

    private void OnEnable() => Active.Add(this);
    private void OnDisable() => Active.Remove(this);

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, 0.3f);
        foreach (EnemyFiringPosition connection in _connections)
            if (connection != null)
                Gizmos.DrawLine(transform.position, connection.transform.position);
    }
}
