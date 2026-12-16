using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.Tilemaps;

/// <summary>Grounded, saveable logs reserve their cells while a visual-only copy bounces in.</summary>
public class FallenTreeLogBounce : MonoBehaviour
{
    private const int SearchRadius = 8;
    private GameObject _visual;
    private SpriteRenderer _renderer;
    private readonly List<Collider2D> _colliders = new();

    public static bool TrySpawn(Collider2D area, SpawnItems.SpawnItemData[] drops, float speed, float drag)
    {
        Assert.IsNotNull(area);
        var container = GameObject.FindGameObjectWithTag("Impermanent");
        Assert.IsNotNull(container);
        var occupancy = container.GetComponent<WorldObjectOccupancyMap>();
        var tilemap = container.GetComponent<Tilemap>();
        Assert.IsNotNull(occupancy);
        Assert.IsNotNull(tilemap);
        var loosePrefab = Resources.Load<GameObject>("Items/LooseItem");
        Assert.IsNotNull(loosePrefab);
        var controller = loosePrefab.GetComponent<Animator>().runtimeAnimatorController;
        Assert.IsNotNull(controller);
        float duration = 0f;
        foreach (var clip in controller.animationClips)
            if (clip.name == "BounceItem") duration = clip.length;
        Assert.IsTrue(duration > 0f, "LooseItem controller must contain BounceItem.");

        // Plan the entire yield before spawning anything: no partial drops on failure.
        var reserved = new HashSet<Vector3Int>();
        var plans = new List<(GameObject prefab, Vector3 origin, Vector3 landing)>();
        foreach (var drop in drops)
        {
            var prefab = Resources.Load<GameObject>("WorldObjects/" + drop.ItemType.ItemLabel);
            Assert.IsNotNull(prefab);
            var footprint = prefab.GetComponent<OccupyWorldObjectSpace>();
            Assert.IsNotNull(footprint);
            // Match the existing loose-drop quantity range (integer maximum is exclusive).
            int quantity = Random.Range(drop.MinQuantity, drop.MaxQuantity);
            var origins = SpawnItems.GetRandomPositionsWithinCollider(area, quantity);
            if (origins.Length != quantity) return false;
            foreach (Vector3 origin in origins)
            {
                Vector2 scatter = Random.insideUnitCircle.normalized * (speed / Mathf.Max(drag, 0.1f));
                Vector3 desired = origin + (Vector3)scatter;
                if (!TryFindCell(tilemap.WorldToCell(desired), footprint, occupancy, reserved, out var cell))
                {
                    Debug.LogWarning("No room for fallen-tree logs; clear nearby space and chop again.", area);
                    return false;
                }
                Reserve(cell, footprint, reserved);
                plans.Add((prefab, origin, SceneSpawner.CalculateWorldPosition(tilemap, cell)));
            }
        }

        foreach (var plan in plans)
        {
            // The real object stays at its final position, with normal occupancy/save identity.
            var log = Instantiate(plan.prefab, plan.landing, Quaternion.identity, container.transform);
            log.AddComponent<FallenTreeLogBounce>().Begin(plan.origin, controller, duration, drag);
        }
        return true;
    }

    private static bool TryFindCell(Vector3Int origin, OccupyWorldObjectSpace footprint,
        WorldObjectOccupancyMap occupancy, HashSet<Vector3Int> reserved, out Vector3Int result)
    {
        for (int ring = 0; ring <= SearchRadius; ring++)
            for (int x = -ring; x <= ring; x++)
                for (int y = -ring; y <= ring; y++)
                {
                    if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) != ring) continue;
                    var cell = origin + new Vector3Int(x, y, 0);
                    bool free = true;
                    for (int dx = -footprint.extraTilesToLeft; dx <= footprint.extraTilesToRight && free; dx++)
                        for (int dy = -footprint.extraTilesBelow; dy <= footprint.extraTilesAbove; dy++)
                        {
                            var check = cell + new Vector3Int(dx, dy, 0);
                            if (!reserved.Contains(check) && !occupancy.CheckOccupied(check)) continue;
                            free = false;
                            break;
                        }
                    if (!free) continue;
                    result = cell;
                    return true;
                }
        result = default;
        return false;
    }

    private static void Reserve(Vector3Int cell, OccupyWorldObjectSpace footprint, HashSet<Vector3Int> reserved)
    {
        for (int x = -footprint.extraTilesToLeft; x <= footprint.extraTilesToRight; x++)
            for (int y = -footprint.extraTilesBelow; y <= footprint.extraTilesAbove; y++)
                reserved.Add(cell + new Vector3Int(x, y, 0));
    }

    private void Begin(Vector3 origin, RuntimeAnimatorController controller, float duration, float drag)
    {
        _renderer = WorldObjectVisual.RendererFor(this);
        Assert.IsNotNull(_renderer);
        foreach (var shape in GetComponentsInChildren<Collider2D>())
        {
            if (!shape.enabled) continue;
            _colliders.Add(shape);
            shape.enabled = false;
        }
        _renderer.enabled = false;

        _visual = new GameObject("Log bounce visual");
        _visual.transform.SetParent(transform, false);
        _visual.transform.position = origin;
        var sprite = new GameObject("SpriteForAnimation");
        sprite.transform.SetParent(_visual.transform, false);
        var renderer = sprite.AddComponent<SpriteRenderer>();
        renderer.sprite = _renderer.sprite;
        renderer.sharedMaterial = _renderer.sharedMaterial;
        renderer.sortingLayerID = _renderer.sortingLayerID;
        renderer.sortingOrder = _renderer.sortingOrder;
        var animator = _visual.AddComponent<Animator>();
        animator.runtimeAnimatorController = controller;
        animator.Play("BounceItem", 0, 0f);
        animator.Update(0f);
        StartCoroutine(Animate(origin, duration, drag));
    }

    private IEnumerator Animate(Vector3 origin, float duration, float drag)
    {
        float elapsed = 0f;
        float damping = Mathf.Max(drag, 0.1f);
        float normalization = 1f - Mathf.Exp(-damping * duration);
        while (elapsed < duration)
        {
            elapsed = Mathf.Min(elapsed + Time.deltaTime, duration);
            float progress = (1f - Mathf.Exp(-damping * elapsed)) / normalization;
            _visual.transform.position = Vector3.Lerp(origin, _renderer.transform.position, progress);
            yield return null;
        }
        RestoreGroundObject();
        Destroy(this);
    }

    private void RestoreGroundObject()
    {
        if (_renderer != null) _renderer.enabled = true;
        foreach (var shape in _colliders)
            if (shape != null) shape.enabled = true;
        _colliders.Clear();
        if (_visual != null)
        {
            _visual.SetActive(false);
            Destroy(_visual);
            _visual = null;
        }
    }

    private void OnDisable() => RestoreGroundObject();
}
