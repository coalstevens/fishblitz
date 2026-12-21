using System;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>Scene extent data, independent of physics contacts and queries.</summary>
[DisallowMultipleComponent]
public sealed class SceneBounds : MonoBehaviour
{
    [SerializeField] private Vector2 _center = Vector2.zero;
    [SerializeField] private Vector2 _size = new Vector2(40f, 40f);

    public Vector2 Center => _center;
    public Vector2 Size => _size;

    // Camera/cloud coverage uses the world AABB, just as Collider2D.bounds did.
    public Bounds WorldBounds
    {
        get
        {
            Vector2 min = _center - _size * 0.5f;
            Vector2 max = _center + _size * 0.5f;
            var bounds = new Bounds(transform.TransformPoint(new Vector3(min.x, min.y)), Vector3.zero);
            bounds.Encapsulate(transform.TransformPoint(new Vector3(max.x, min.y)));
            bounds.Encapsulate(transform.TransformPoint(new Vector3(max.x, max.y)));
            bounds.Encapsulate(transform.TransformPoint(new Vector3(min.x, max.y)));
            return bounds;
        }
    }

    // Inclusive edges; transform-aware containment without a physics query.
    public bool Contains(Vector2 worldPoint)
    {
        Vector3 local = transform.InverseTransformPoint(new Vector3(worldPoint.x, worldPoint.y, transform.position.z));
        return Mathf.Abs(local.x - _center.x) <= _size.x * 0.5f
            && Mathf.Abs(local.y - _center.y) <= _size.y * 0.5f;
    }

    /// <summary>No active-scene fallback: additive scenes must not borrow another world's extent.</summary>
    public static SceneBounds FindInScene(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded) return null;
        SceneBounds found = null;
        foreach (var root in scene.GetRootGameObjects())
        foreach (var candidate in root.GetComponentsInChildren<SceneBounds>())
        {
            if (!candidate.isActiveAndEnabled) continue;
            if (found != null)
                throw new InvalidOperationException($"Scene '{scene.name}' has multiple active SceneBounds owners.");
            found = candidate;
        }
        return found;
    }

    private void OnValidate()
    {
        _size.x = Mathf.Max(0.001f, _size.x);
        _size.y = Mathf.Max(0.001f, _size.y);
    }

    private void OnDrawGizmos()
    {
        var oldMatrix = Gizmos.matrix;
        var oldColor = Gizmos.color;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(0.2f, 0.85f, 1f, 0.8f);
        Gizmos.DrawWireCube(_center, _size);
        Gizmos.matrix = oldMatrix;
        Gizmos.color = oldColor;
    }
}
