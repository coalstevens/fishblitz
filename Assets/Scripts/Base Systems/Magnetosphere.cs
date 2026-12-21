using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Assertions;

[RequireComponent(typeof(Collider2D))]
public class Magnetosphere : MonoBehaviour
{
    [SerializeField, Min(0f)] private float _strength = 1f;
    [SerializeField] private Inventory _inventory;
    [SerializeField] private Rigidbody2D _collector;
    private Collider2D _range;
    private readonly List<Collider2D> _nearby = new();
    private readonly List<Collider2D> _bodies = new();
    private readonly HashSet<LooseItem> _seen = new();

    private void Start()
    {
        _range = GetComponent<Collider2D>();
        Assert.IsNotNull(_inventory);
        Assert.IsNotNull(_collector, "Magnet needs its owning character Rigidbody2D.");
        Assert.IsTrue(_range.isTrigger);
    }

    private void FixedUpdate()
    {
        if (_inventory == null || _collector == null || !_range.enabled) return;
        // Collider-local query: independent of collision-matrix pairs and global query settings.
        _range.Overlap(new ContactFilter2D { useTriggers = true }, _nearby);
        _collector.GetAttachedColliders(_bodies);
        _seen.Clear();
        foreach (var collider in _nearby)
        {
            var item = collider.GetComponentInParent<LooseItem>();
            if (item == null || !item.isActiveAndEnabled || !_seen.Add(item) || !item.IsMagnetic
                || item.Item?.Item == null || item.Item.Quantity <= 0
                || !_inventory.HasEnoughInventorySpace(item.Item.Item.name, item.Item.Quantity)) continue;
            if (TryCollect(item))
            {
                // Make collection immediately invisible to other sensors; destruction is deferred.
                item.gameObject.SetActive(false);
                Destroy(item.gameObject);
                continue;
            }
            var body = collider.attachedRigidbody;
            if (body == null) continue;
            Vector2 delta = (Vector2)_range.transform.position - body.position;
            float squaredDistance = delta.sqrMagnitude;
            if (squaredDistance > 0.0001f)
                body.AddForce(delta.normalized * (_strength / Mathf.Max(0.01f, squaredDistance)), ForceMode2D.Impulse);
        }
    }

    private bool TryCollect(LooseItem item)
    {
        // Follow whichever solid posture is active; no stale serialized FlatSprite reference.
        foreach (var body in _bodies)
        {
            if (body == null || !body.enabled || !body.gameObject.activeInHierarchy || body.isTrigger
                || body.gameObject.layer != LayerMask.NameToLayer("Characters")) continue;
            foreach (var candidate in _nearby)
            {
                if (candidate == null || candidate.GetComponentInParent<LooseItem>() != item) continue;
                var distance = body.Distance(candidate);
                if (distance.isValid && distance.distance <= 0f)
                    return _inventory.TryAddItem(item.Item.Item, item.Item.Quantity);
            }
        }
        return false;
    }

    private void OnDisable()
    {
        _nearby.Clear();
        _bodies.Clear();
        _seen.Clear();
    }
}
