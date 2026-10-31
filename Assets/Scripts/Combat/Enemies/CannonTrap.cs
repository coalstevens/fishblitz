using System.Collections;
using UnityEngine;
using UnityEngine.Assertions;

public class CannonTrap : MonoBehaviour
{
    [SerializeField] private GameObject _projectilePrefab;
    [SerializeField] private CompassDirection _fireDirection = CompassDirection.South;
    [SerializeField] private float _fireInterval = 1f;
    [SerializeField] private Vector2 _projectileSpawnOffset = Vector2.zero;
    [SerializeField] private float _damage = 1f;
    [SerializeField] private Faction _faction = Faction.Enemy;

    private Coroutine _firingLoop;

    private void OnEnable()
    {
        Assert.IsNotNull(_projectilePrefab);
        Assert.IsTrue(_fireInterval > 0);

        _firingLoop = StartCoroutine(FiringLoop());
    }

    private void OnDisable()
    {
        if (_firingLoop != null)
            StopCoroutine(_firingLoop);
    }

    private IEnumerator FiringLoop()
    {
        while (true)
        {
            Fire();
            yield return new WaitForSeconds(_fireInterval);
        }
    }

    private void Fire()
    {
        Vector2 direction = GetDirectionVector(_fireDirection);
        Vector2 spawnPos = (Vector2)transform.position + direction * 0.5f + _projectileSpawnOffset;

        Damage damage = new Damage(
            _damage,
            _faction,
            KnockbackMode.KnockTarget,
            15f,
            direction);

        ProjectileEmitter.Fire(_projectilePrefab, spawnPos, direction, damage);
    }

    private static Vector2 GetDirectionVector(CompassDirection direction)
    {
        return direction switch
        {
            CompassDirection.North => Vector2.up,
            CompassDirection.South => Vector2.down,
            CompassDirection.West => Vector2.left,
            CompassDirection.East => Vector2.right,
            CompassDirection.NorthEast => new Vector2(1f, 1f).normalized,
            CompassDirection.NorthWest => new Vector2(-1f, 1f).normalized,
            CompassDirection.SouthEast => new Vector2(1f, -1f).normalized,
            CompassDirection.SouthWest => new Vector2(-1f, -1f).normalized,
            _ => Vector2.down,
        };
    }

    private void OnDrawGizmosSelected()
    {
        Vector2 direction = GetDirectionVector(_fireDirection);
        Vector2 origin = (Vector2)transform.position + _projectileSpawnOffset;

        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(origin, origin + direction * 2f);
    }
}