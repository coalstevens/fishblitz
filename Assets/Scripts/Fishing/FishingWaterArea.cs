using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

/// <summary>Cast-local water collider snapshot. Spans follow collider geometry, not whole painted cells.</summary>
public sealed class FishingWaterArea
{
    private readonly struct Triangle
    {
        public readonly Vector2 A, B, C, Minimum, Maximum;

        public Triangle(Vector2 a, Vector2 b, Vector2 c)
        {
            A = a; B = b; C = c;
            Minimum = Vector2.Min(a, Vector2.Min(b, c));
            Maximum = Vector2.Max(a, Vector2.Max(b, c));
        }

        public Vector2 this[int index] => index == 0 ? A : index == 1 ? B : C;
    }

    private readonly List<Triangle> _triangles = new();
    // Reused per snapshot: queries are synchronous, non-reentrant, and return only scalar bounds.
    private readonly List<Triangle> _queryTriangles = new();
    private readonly List<float> _planes = new();
    private readonly List<Vector2> _intervals = new();
    private readonly List<Vector2> _merged = new();
    private List<Vector2> _candidates = new();
    private List<Vector2> _intersection = new();
    private const float Epsilon = 0.0001f;
    private static readonly System.Comparison<Vector2> IntervalComparison = (a, b) => a.x.CompareTo(b.x);

    public FishingWaterArea(IEnumerable<Tilemap> maps) : this(WaterColliders(maps)) { }

    public FishingWaterArea(IEnumerable<Collider2D> colliders)
    {
        var seen = new HashSet<Collider2D>();
        foreach (var collider in colliders)
        {
            if (collider == null || !collider.isActiveAndEnabled || !seen.Add(collider)) continue;
            // Include body position/rotation so the snapshot is entirely in world space.
            bool hasBody = collider.attachedRigidbody != null;
            Mesh mesh = collider.CreateMesh(hasBody, hasBody);
            if (mesh == null) continue;
            try
            {
                Vector3[] vertices = mesh.vertices;
                int[] indices = mesh.triangles;
                for (int i = 0; i < indices.Length; i += 3)
                    _triangles.Add(new Triangle(vertices[indices[i]],
                        vertices[indices[i + 1]], vertices[indices[i + 2]]));
            }
            finally
            {
                if (Application.isPlaying) Object.Destroy(mesh);
                else Object.DestroyImmediate(mesh);
            }
        }
    }

    private static IEnumerable<Collider2D> WaterColliders(IEnumerable<Tilemap> maps)
    {
        int layer = LayerMask.NameToLayer(Rod.FishableWaterLayer);
        foreach (var map in maps)
        {
            if (map == null || !map.isActiveAndEnabled || map.gameObject.layer != layer
                || !map.TryGetComponent<TilemapCollider2D>(out var tiles) || !tiles.enabled) continue;
            if (tiles.hasTilemapChanges) tiles.ProcessTilemapChanges();
            yield return tiles.compositeOperation != Collider2D.CompositeOperation.None
                ? tiles.composite : tiles;
        }
    }

    /// <summary>Water sprite pixel size in world units; rejects ambiguous non-uniform grid scaling.</summary>
    public static bool TryGetPixelSize(Tilemap map, Vector3 point, out float size)
    {
        size = 0f;
        if (map == null) return false;
        Vector3Int cell = map.WorldToCell(point);
        Sprite sprite = map.GetSprite(cell);
        if (sprite == null || sprite.pixelsPerUnit <= 0f) return false;
        Matrix4x4 matrix = map.transform.localToWorldMatrix * map.orientationMatrix * map.GetTransformMatrix(cell);
        float x = matrix.MultiplyVector(Vector3.right).magnitude;
        float y = matrix.MultiplyVector(Vector3.up).magnitude;
        if (x <= 0f || Mathf.Abs(x - y) > Epsilon) return false;
        size = x / sprite.pixelsPerUnit;
        return true;
    }

    /// <summary>
    /// Connected water interval containing the target. Clearance keeps the full footprint inside
    /// water, including sloping banks and holes. Defaults to a square; transverseClearance overrides
    /// its half-size perpendicular to the span for rectangular footprints.
    /// If clearance splits the interval, choose its nearest surviving part unless requireSeedInside
    /// is set: actual cast landings must already be safe, never snapped into a nearby interval.
    /// </summary>
    public bool TryGetSpan(Vector2 point, bool horizontal, out float minimum, out float maximum,
        float clearance = 0f, bool requireSeedInside = false, float? transverseClearance = null)
    {
        float crossClearance = transverseClearance ?? clearance;
        float line = horizontal ? point.y : point.x;
        float seed = horizontal ? point.x : point.y;
        minimum = maximum = 0f;
        float lowerPlane = line - crossClearance;
        float upperPlane = line + crossClearance;
        _queryTriangles.Clear();
        foreach (var triangle in _triangles)
        {
            float lo = horizontal ? triangle.Minimum.y : triangle.Minimum.x;
            float hi = horizontal ? triangle.Maximum.y : triangle.Maximum.x;
            if (hi >= lowerPlane - Epsilon && lo <= upperPlane + Epsilon)
                _queryTriangles.Add(triangle);
        }

        bool found = false;
        foreach (var span in Slice(line, horizontal))
        {
            if (seed < span.x - Epsilon || seed > span.y + Epsilon) continue;
            minimum = span.x;
            maximum = span.y;
            found = true;
            break;
        }
        if (!found) return false;
        if (clearance <= 0f && crossClearance <= 0f) return true;
        _candidates.Clear();
        _candidates.Add(new Vector2(minimum, maximum));

        // Polygon slices vary linearly between vertex planes. Intersect every such plane and
        // each intervening open strip to retain only positions safe across the entire clearance.
        _planes.Clear();
        _planes.Add(lowerPlane);
        _planes.Add(upperPlane);
        foreach (var triangle in _queryTriangles)
            for (int i = 0; i < 3; i++)
            {
                Vector2 vertex = triangle[i];
                float cross = horizontal ? vertex.y : vertex.x;
                if (cross > lowerPlane && cross < upperPlane) _planes.Add(cross);
            }
        _planes.Sort();
        float previous = _planes[0];
        IntersectCandidates(Slice(previous, horizontal, 1));
        for (int i = 1; i < _planes.Count && _candidates.Count > 0; i++)
        {
            float current = _planes[i];
            if (current - previous <= Epsilon) continue;
            IntersectCandidates(Slice((previous + current) * 0.5f, horizontal));
            // One-sided slices exclude triangles lying only on the other side of a bank.
            // Otherwise a horizontal hole boundary could incorrectly fill its own dry interval.
            IntersectCandidates(Slice(current, horizontal, -1));
            if (current < upperPlane)
                IntersectCandidates(Slice(current, horizontal, 1));
            previous = current;
        }
        found = false;
        float nearest = float.PositiveInfinity;
        foreach (var span in _candidates)
        {
            float lo = span.x + clearance;
            float hi = span.y - clearance;
            if (hi - lo <= Epsilon || (requireSeedInside && (seed < lo || seed > hi))) continue;
            float distance = Mathf.Abs(seed - Mathf.Clamp(seed, lo, hi));
            if (distance >= nearest) continue;
            minimum = lo;
            maximum = hi;
            nearest = distance;
            found = true;
        }
        return found;
    }

    // Result is scratch storage, consumed before the next slice.
    private List<Vector2> Slice(float line, bool horizontal, int side = 0)
    {
        _intervals.Clear();
        foreach (var triangle in _queryTriangles)
        {
            float crossMin = horizontal ? triangle.Minimum.y : triangle.Minimum.x;
            float crossMax = horizontal ? triangle.Maximum.y : triangle.Maximum.x;
            if (line < crossMin - Epsilon || line > crossMax + Epsilon
                || (side > 0 && crossMax <= line) || (side < 0 && crossMin >= line)) continue;
            float lo = float.PositiveInfinity;
            float hi = float.NegativeInfinity;
            for (int i = 0; i < 3; i++)
            {
                Vector2 a = triangle[i];
                Vector2 b = triangle[(i + 1) % 3];
                float aCross = horizontal ? a.y : a.x;
                float bCross = horizontal ? b.y : b.x;
                float aAlong = horizontal ? a.x : a.y;
                float bAlong = horizontal ? b.x : b.y;
                if (Mathf.Abs(bCross - aCross) <= Epsilon)
                {
                    if (Mathf.Abs(line - aCross) > Epsilon) continue;
                    lo = Mathf.Min(lo, Mathf.Min(aAlong, bAlong));
                    hi = Mathf.Max(hi, Mathf.Max(aAlong, bAlong));
                    continue;
                }
                float t = (line - aCross) / (bCross - aCross);
                if (t < 0f || t > 1f) continue;
                float along = Mathf.Lerp(aAlong, bAlong, t);
                lo = Mathf.Min(lo, along);
                hi = Mathf.Max(hi, along);
            }
            if (hi - lo > Epsilon) _intervals.Add(new Vector2(lo, hi));
        }
        _intervals.Sort(IntervalComparison);
        _merged.Clear();
        foreach (var interval in _intervals)
        {
            int last = _merged.Count - 1;
            if (last >= 0 && interval.x <= _merged[last].y + Epsilon)
                _merged[last] = new Vector2(_merged[last].x, Mathf.Max(_merged[last].y, interval.y));
            else _merged.Add(interval);
        }
        return _merged;
    }

    private void IntersectCandidates(List<Vector2> spans)
    {
        _intersection.Clear();
        int i = 0, j = 0;
        while (i < _candidates.Count && j < spans.Count)
        {
            float lo = Mathf.Max(_candidates[i].x, spans[j].x);
            float hi = Mathf.Min(_candidates[i].y, spans[j].y);
            if (hi - lo > Epsilon) _intersection.Add(new Vector2(lo, hi));
            if (_candidates[i].y < spans[j].y) i++;
            else j++;
        }
        (_candidates, _intersection) = (_intersection, _candidates);
    }
}
