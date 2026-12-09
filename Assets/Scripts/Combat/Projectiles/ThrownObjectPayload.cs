using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.SceneManagement;

/// <summary>A carried object's original identity/state follows one pooled flight, then returns to the world.</summary>
[RequireComponent(typeof(Projectile))]
public class ThrownObjectPayload : MonoBehaviour, IProjectileLanding
{
    [SerializeField, Min(1)] private int _landingSearchRadius = 8;
    private static readonly HashSet<ThrownObjectPayload> Active = new();
    private StoredWeightyObject _item;
    private Grid _grid;
    private WorldObjectOccupancyMap _occupancy;
    private Transform _worldParent;
    private GameObject _prefab;
    private readonly Collider2D[] _overlaps = new Collider2D[1];

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetRegistry() => Active.Clear();

    public void Initialize(StoredWeightyObject item)
    {
        Assert.IsNotNull(item);
        Assert.IsNull(_item);
        _item = item;
        _prefab = Resources.Load<GameObject>("WorldObjects/" + item.Record.PrefabId);
        _grid = FindFirstObjectByType<Grid>();
        _occupancy = FindFirstObjectByType<WorldObjectOccupancyMap>();
        var container = GameObject.FindGameObjectWithTag("Impermanent");
        Assert.IsNotNull(_prefab);
        Assert.IsNotNull(_grid);
        Assert.IsNotNull(_occupancy);
        Assert.IsNotNull(container);
        _worldParent = container.transform;
        Active.Add(this);
    }

    public bool TryLand(Vector2 position)
    {
        if (_item == null) return true;
        if (!TryFindLanding(position, out Vector3 landing)) return false;
        StoredWeightyObject item = _item;
        item.Record.Position = landing;
        GameObject spawned = item.Record.Instantiate(_worldParent);
        if (spawned == null) return false;
        var saveable = spawned.GetComponent<IWeighty>();
        Assert.IsNotNull(saveable);
        item.Record.Restore(saveable);
        Discard();
        return true;
    }

    private bool TryFindLanding(Vector2 position, out Vector3 landing)
    {
        landing = default;
        if (_grid == null || _occupancy == null || _prefab == null || _worldParent == null) return false;
        Vector3Int origin = _grid.WorldToCell(position);
        // Nearest rings first. Check the full solid footprint, not only its anchor cell.
        for (int ring = 0; ring <= _landingSearchRadius; ring++)
        {
            bool found = false;
            float bestDistance = float.PositiveInfinity;
            for (int x = -ring; x <= ring; x++)
                for (int y = -ring; y <= ring; y++)
                {
                    if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) != ring) continue;
                    Vector3Int cell = origin + new Vector3Int(x, y, 0);
                    if (_occupancy.CheckOccupied(cell)) continue;
                    Vector3 world = SceneSpawner.CalculateWorldPosition(_grid, cell, _prefab);
                    float distance = ((Vector2)world - position).sqrMagnitude;
                    if (distance >= bestDistance || !HasFreeFootprint(world)) continue;
                    bestDistance = distance;
                    landing = world;
                    found = true;
                }
            if (found) return true;
        }
        return false; // Projectile retains the record and retries when space clears.
    }

    private bool HasFreeFootprint(Vector3 position)
    {
        var filter = new ContactFilter2D { useLayerMask = true, useTriggers = false,
            layerMask = LayerMask.GetMask("HighObstacle", "LowObstacle", "GroundObstacle", "WorldBorder", "People", "GroundEnemy") };
        var physics = gameObject.scene.GetPhysicsScene2D();
        foreach (Collider2D shape in _prefab.GetComponentsInChildren<Collider2D>())
        {
            if (!shape.enabled || shape.isTrigger) continue;
            Vector3 scale = shape.transform.lossyScale;
            Vector2 center = (Vector2)position + (Vector2)(shape.transform.TransformPoint(shape.offset) - _prefab.transform.position);
            if (shape is CircleCollider2D circle)
            {
                float radius = circle.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y));
                if (physics.OverlapCircle(center, radius, filter, _overlaps) > 0) return false;
            }
            else if (shape is BoxCollider2D box)
            {
                Vector2 size = Vector2.Scale(box.size, new Vector2(Mathf.Abs(scale.x), Mathf.Abs(scale.y)));
                if (physics.OverlapBox(center, size, shape.transform.eulerAngles.z, filter, _overlaps) > 0) return false;
            }
            else if (physics.OverlapPoint(center, filter, _overlaps) > 0) return false;
        }
        return true;
    }

    /// <summary>World snapshots include in-flight objects once, restored as ground objects rather than projectiles.</summary>
    public static IEnumerable<SceneObjectRecord> CaptureInFlight(Scene scene)
    {
        foreach (ThrownObjectPayload payload in Active)
        {
            if (payload == null || payload._item == null || payload.gameObject.scene != scene) continue;
            SceneObjectRecord record = payload._item.Record;
            // In a completely blocked landing area, retain the object's original ground position in the save.
            Vector3 position = payload.TryFindLanding(payload.transform.position, out var landing) ? landing : record.Position;
            yield return new SceneObjectRecord { PrefabId = record.PrefabId, PersistentID = record.PersistentID,
                StateJson = record.StateJson, Position = position };
        }
    }

    public void Discard()
    {
        Active.Remove(this);
        _item = null;
        _prefab = null;
        _grid = null;
        _occupancy = null;
        _worldParent = null;
    }

    private void OnDisable() => Discard();
}
