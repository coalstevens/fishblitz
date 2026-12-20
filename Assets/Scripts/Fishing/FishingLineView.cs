using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Visual-only sagging fishing string, rasterized into world-aligned one-pixel quads.</summary>
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class FishingLineView : MonoBehaviour
{
    public const float PixelsPerUnit = 32f;
    public MeshRenderer Renderer => _renderer != null ? _renderer : _renderer = GetComponent<MeshRenderer>();
    private MeshRenderer _renderer;
    private Mesh _mesh;
    private List<Vector2Int> _pixels = new(512);
    private List<Vector2Int> _meshPixels = new(512);
    private Matrix4x4 _meshToLocal;
    private float _meshZ;
    private bool _hasMeshGeometry;
    private readonly HashSet<Vector2Int> _visited = new();
    private readonly List<Vector3> _vertices = new(2048);
    private readonly List<int> _indices = new(3072);
    private Vector3 _lastStart;
    private Vector3 _lastEnd;
    private float _lastSag = -1f;
    private Matrix4x4 _lastToLocal;

    private void EnsureMesh()
    {
        if (_mesh != null) return;
        _mesh = new Mesh { name = "Fishing string pixels" };
        _mesh.MarkDynamic();
        GetComponent<MeshFilter>().sharedMesh = _mesh;
    }

    public void SetVisible(bool visible) => Renderer.enabled = visible;

    public void Refresh(Vector3 start, Vector3 end, float sag)
    {
        EnsureMesh();
        Matrix4x4 toLocal = transform.worldToLocalMatrix;
        if (start == _lastStart && end == _lastEnd && sag == _lastSag && toLocal == _lastToLocal) return;
        _lastToLocal = toLocal;
        _lastStart = start;
        _lastEnd = end;
        _lastSag = sag;
        Rasterize(start, end, sag, _pixels, _visited);
        RefreshMesh(toLocal, end.z);
    }

    /// <summary>Draw a simulated flexible rope using the same connected, deduplicated pixel mesh.</summary>
    public void Refresh(IReadOnlyList<Vector3> points)
    {
        EnsureMesh();
        _lastSag = -1f; // Invalidate the two-endpoint curve cache.
        Rasterize(points, _pixels, _visited);
        RefreshMesh(transform.worldToLocalMatrix, points.Count > 0 ? points[0].z : transform.position.z);
    }

    private void RefreshMesh(Matrix4x4 toLocal, float z)
    {
        if (_hasMeshGeometry && toLocal == _meshToLocal && z == _meshZ && _pixels.Count == _meshPixels.Count)
        {
            int i = 0;
            while (i < _pixels.Count && _pixels[i] == _meshPixels[i]) i++;
            if (i == _pixels.Count) return;
        }
        RebuildMesh(toLocal, z);
        (_pixels, _meshPixels) = (_meshPixels, _pixels);
        _meshToLocal = toLocal;
        _meshZ = z;
        _hasMeshGeometry = true;
    }

    private void RebuildMesh(Matrix4x4 toLocal, float z)
    {
        _vertices.Clear();
        _indices.Clear();
        foreach (var pixel in _pixels)
        {
            float x = pixel.x / PixelsPerUnit;
            float y = pixel.y / PixelsPerUnit;
            float size = 1f / PixelsPerUnit;
            int first = _vertices.Count;
            _vertices.Add(toLocal.MultiplyPoint3x4(new Vector3(x, y, z)));
            _vertices.Add(toLocal.MultiplyPoint3x4(new Vector3(x, y + size, z)));
            _vertices.Add(toLocal.MultiplyPoint3x4(new Vector3(x + size, y + size, z)));
            _vertices.Add(toLocal.MultiplyPoint3x4(new Vector3(x + size, y, z)));
            _indices.Add(first);
            _indices.Add(first + 1);
            _indices.Add(first + 2);
            _indices.Add(first);
            _indices.Add(first + 2);
            _indices.Add(first + 3);
        }
        _mesh.Clear();
        _mesh.SetVertices(_vertices);
        _mesh.SetTriangles(_indices, 0, true);
    }

    public static Vector2 EvaluateCurve(Vector2 start, Vector2 end, float t, float sag) =>
        Vector2.Lerp(start, end, t) - Vector2.up * (4f * sag * t * (1f - t));

    /// <summary>Continuous 8-connected pixels, including endpoint cells, without duplicate/overdraw quads.</summary>
    public static void Rasterize(Vector2 start, Vector2 end, float sag,
        List<Vector2Int> pixels, HashSet<Vector2Int> visited)
    {
        pixels.Clear();
        visited.Clear();
        // Subpixel curve samples plus Bresenham between samples prevent holes on steep/short casts.
        int samples = Mathf.Clamp(Mathf.CeilToInt((Vector2.Distance(start, end) + 4f * sag)
            * PixelsPerUnit * 2f), 1, 4096);
        Vector2Int Cell(Vector2 point) => new(Mathf.FloorToInt(point.x * PixelsPerUnit),
            Mathf.FloorToInt(point.y * PixelsPerUnit));
        Vector2Int previous = Cell(start);
        for (int i = 0; i <= samples; i++)
        {
            Vector2Int next = Cell(EvaluateCurve(start, end, i / (float)samples, sag));
            AppendSegment(previous, next, pixels, visited);
            previous = next;
        }
    }

    public static void Rasterize(IReadOnlyList<Vector3> points,
        List<Vector2Int> pixels, HashSet<Vector2Int> visited)
    {
        pixels.Clear();
        visited.Clear();
        Vector2Int Cell(Vector3 point) => new(Mathf.FloorToInt(point.x * PixelsPerUnit),
            Mathf.FloorToInt(point.y * PixelsPerUnit));
        for (int i = 1; i < points.Count; i++)
            AppendSegment(Cell(points[i - 1]), Cell(points[i]), pixels, visited);
    }

    private static void AppendSegment(Vector2Int a, Vector2Int b,
        List<Vector2Int> pixels, HashSet<Vector2Int> visited)
    {
        int dx = Math.Abs(b.x - a.x), dy = -Math.Abs(b.y - a.y);
        int sx = a.x < b.x ? 1 : -1, sy = a.y < b.y ? 1 : -1;
        int error = dx + dy;
        while (true)
        {
            if (visited.Add(a)) pixels.Add(a);
            if (a == b) return;
            int twice = error * 2;
            if (twice >= dy) { error += dy; a.x += sx; }
            if (twice <= dx) { error += dx; a.y += sy; }
        }
    }

    private void OnDisable()
    {
        if (_renderer != null) _renderer.enabled = false;
    }

    private void OnDestroy() => DestroyOwned(_mesh);

    private static void DestroyOwned(UnityEngine.Object resource)
    {
        if (resource == null) return;
        if (Application.isPlaying) UnityEngine.Object.Destroy(resource);
        else UnityEngine.Object.DestroyImmediate(resource);
    }
}
