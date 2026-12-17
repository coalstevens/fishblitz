using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.Tilemaps;

/// <summary>Static visual-only forest. Full-canopy row caches sort by root Y; underfill renders separately.</summary>
[ExecuteAlways, DisallowMultipleComponent]
[RequireComponent(typeof(Tilemap), typeof(TilemapRenderer))]
public sealed class BorderForestRenderer : MonoBehaviour
{
    [SerializeField] private Shader _bakeShader;
    [SerializeField] private Material _displayMaterial;
    [SerializeField] private Sprite _larch;
    [SerializeField] private Sprite _spruce;
    [Tooltip("A world-space point on the playable side of the border. May lie outside the painted bounds; must not be on a painted tile.")]
    [SerializeField] private Vector2 _interiorPoint = Vector2.zero;
    [SerializeField, Range(0.6f, 2f)] private float _spacing = 1.1f;
    [SerializeField, Range(0f, 1f)] private float _spruceFraction = 0.5f;
    [SerializeField] private int _seed = 17;
    [SerializeField, Min(0.1f)] private float _normalDepth = 0.25f;
    [SerializeField, Min(0.2f)] private float _blueDepth = 4f;
    [SerializeField, Min(0.3f)] private float _darknessDepth = 9f;
    [SerializeField] private Color _blueTint = new Color(0.16f, 0.23f, 0.32f, 1f);
    [SerializeField] private Color _darknessColor = new Color(0.018f, 0.025f, 0.04f, 1f);
    [Tooltip("Tree rows must share a sorting layer with the player/props to interleave with them.")]
    [SerializeField] private string _sortingLayer = "Main";
    [Tooltip("Offset added to -Round(root world Y × 100), matching YDepthSorter.")]
    [SerializeField] private int _sortingOrder;
    [Tooltip("Separate layer behind tree rows and gameplay sprites, but above ground tiles.")]
    [SerializeField] private string _underfillSortingLayer = "Forebackground";

    private const int PixelsPerUnit = 32;
    private const int ChunkUnits = 16;
    private const int MaxMaskCells = 262144;
    private const long MaxCachePixels = 64L * 1024 * 1024; // 256 MiB RGBA, no mips.
    private const int MaxCacheCount = 1024;
    private long _cachePixels;
    private static readonly Vector2Int[] Neighbours = { Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down };
    private readonly List<RenderTexture> _textures = new List<RenderTexture>();
    private readonly List<GameObject> _chunks = new List<GameObject>();
    private Tilemap _map;
    private TilemapRenderer _source;
    private Material _baker;
    private Texture2D _mask;
    private Sprite _quad;
    private bool _pending = true;
    private bool _ownsSourceVisibility;
    private bool _sourceWasForcedOff;

    private void OnEnable() => _pending = true;
    private void OnValidate() => _pending = true;

    private void LateUpdate()
    {
        // OnValidate only queues: never allocate/destroy objects inside serialization callbacks.
        bool lost = _textures.Count > 0 && _textures.Exists(t => t == null || !t.IsCreated());
        if (!_pending && !lost) return;
        _pending = false;
        Rebuild();
    }

    [ContextMenu("Rebuild Border Forest")]
    public void Rebuild() => TryRebuild();

    /// <summary>Returns true only after a successful bake; failures restore source art.</summary>
    public bool TryRebuild()
    {
        _pending = false;
        Release();
        if (!isActiveAndEnabled) return false;
        _map = GetComponent<Tilemap>();
        _source = GetComponent<TilemapRenderer>();
        try
        {
            Assert.IsNotNull(_bakeShader);
            Assert.IsNotNull(_displayMaterial);
            Assert.IsNotNull(_larch);
            Assert.IsNotNull(_spruce);
            if (_bakeShader == null || !_bakeShader.isSupported || _displayMaterial == null ||
                !_displayMaterial.shader.isSupported || _larch == null || _spruce == null)
                throw new InvalidOperationException("Assign supported bake/display shaders and both tree sprites.");
            if (_normalDepth < 0f || _blueDepth <= _normalDepth || _darknessDepth <= _blueDepth)
                throw new InvalidOperationException("Depths must increase: normal < blue < darkness.");
            if (_spacing < 0.6f || _spacing > 2f)
                throw new InvalidOperationException("Spacing must be 0.6–2 world units.");

            BoundsInt cells = OccupiedBounds();
            if (cells.size.x == 0)
                throw new InvalidOperationException("Paint at least one border tile before rebuilding.");
            Vector3 origin = _map.CellToWorld(cells.min);
            Vector3 dx = _map.CellToWorld(cells.min + Vector3Int.right) - origin;
            Vector3 dy = _map.CellToWorld(cells.min + Vector3Int.up) - origin;
            if (dx.x <= 0f || Mathf.Abs(dx.y) > 0.0001f || Mathf.Abs(dx.z) > 0.0001f ||
                dy.y <= 0f || Mathf.Abs(dy.x) > 0.0001f || Mathf.Abs(dy.z) > 0.0001f ||
                Mathf.Abs(dx.x - dy.y) > 0.0001f)
                throw new InvalidOperationException("Prototype needs an axis-aligned, positive, square XY grid.");
            BuildMask(cells, dx.x);
            _baker = new Material(_bakeShader) { hideFlags = HideFlags.HideAndDontSave };
            BindSprite(_larch, "_Larch");
            BindSprite(_spruce, "_Spruce");
            _baker.SetTexture("_ForestMask", _mask);
            _baker.SetVector("_ForestMaskRect", new Vector4(origin.x, origin.y, cells.size.x * dx.x, cells.size.y * dy.y));
            _baker.SetVector("_ForestSettings", new Vector4(_spacing, _spruceFraction, _seed, _darknessDepth));
            _baker.SetVector("_ForestDepths", new Vector4(_normalDepth, _blueDepth, _darknessDepth, 0f));
            _baker.SetColor("_ForestBlue", _blueTint.linear);
            _baker.SetColor("_ForestDarkness", _darknessColor.linear);
            _quad = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, Texture2D.whiteTexture.width, Texture2D.whiteTexture.height), Vector2.zero, Texture2D.whiteTexture.width);
            _quad.hideFlags = HideFlags.HideAndDontSave;

            int layer = RequireSortingLayer(_sortingLayer);
            int underfillLayer = RequireSortingLayer(_underfillSortingLayer);
            if (SortingLayer.GetLayerValueFromID(underfillLayer) >= SortingLayer.GetLayerValueFromID(layer))
                throw new InvalidOperationException("Underfill sorting layer must be behind the tree sorting layer.");
            BakeUnderfill(cells, origin, dx.x, underfillLayer);
            BakeTreeRows(cells, origin, dx.x, layer);
            _sourceWasForcedOff = _source.forceRenderingOff;
            _ownsSourceVisibility = true;
            // Non-serialized visibility override: saving an editor preview must
            // never persist a disabled source renderer. Colliders are untouched.
            _source.forceRenderingOff = true;
            return true;
        }
        catch (Exception exception)
        {
            Release();
            Debug.LogError("Border forest: " + exception.Message, this);
            return false;
        }
    }

    private BoundsInt OccupiedBounds()
    {
        BoundsInt authored = _map.cellBounds;
        if ((long)authored.size.x * authored.size.y * Mathf.Max(1, authored.size.z) > MaxMaskCells)
            throw new InvalidOperationException("Tilemap bounds too large. Compress bounds or split the border.");
        Vector3Int min = new Vector3Int(int.MaxValue, int.MaxValue, 0);
        Vector3Int max = new Vector3Int(int.MinValue, int.MinValue, 1);
        foreach (Vector3Int p in authored.allPositionsWithin)
        {
            if (!_map.HasTile(p)) continue;
            if (p.z != 0) throw new InvalidOperationException("Paint border tiles on Z=0 only.");
            min = Vector3Int.Min(min, p);
            max = Vector3Int.Max(max, p + Vector3Int.one);
        }
        if (min.x == int.MaxValue) return new BoundsInt();
        min -= new Vector3Int(1, 1, 0);
        max += new Vector3Int(1, 1, 0);
        return new BoundsInt(min, max - min);
    }

    private void BuildMask(BoundsInt bounds, float cellSize)
    {
        int w = bounds.size.x, h = bounds.size.y;
        if ((long)w * h > MaxMaskCells || w > SystemInfo.maxTextureSize || h > SystemInfo.maxTextureSize)
            throw new InvalidOperationException("Border mask exceeds texture/cell limit.");
        var occupied = new bool[w * h];
        var interior = new bool[w * h];
        var depth = new int[w * h];
        for (int y = 0; y < h; y++)
        for (int x = 0; x < w; x++)
        {
            int i = x + y * w;
            occupied[i] = _map.HasTile(new Vector3Int(bounds.xMin + x, bounds.yMin + y, 0));
            depth[i] = -1;
        }
        Vector3Int seedCell = _map.WorldToCell(new Vector3(_interiorPoint.x, _interiorPoint.y, _map.transform.position.z));
        int sx = seedCell.x - bounds.xMin, sy = seedCell.y - bounds.yMin;
        bool seedInBounds = sx >= 0 && sy >= 0 && sx < w && sy < h;
        if (seedInBounds && occupied[sx + sy * w])
            throw new InvalidOperationException("Interior Point must be on the playable side, not on a painted border tile.");
        var queue = new Queue<Vector2Int>();
        // A strip need not enclose the playable-side reference point. Outside
        // points go straight to directional edge seeding; do not clamp them into
        // the mask or enlarge the texture to include an arbitrarily distant point.
        bool open = !seedInBounds;
        if (seedInBounds)
        {
            interior[sx + sy * w] = true;
            queue.Enqueue(new Vector2Int(sx, sy));
        }
        while (queue.Count > 0)
        {
            Vector2Int p = queue.Dequeue();
            if (p.x == 0 || p.y == 0 || p.x == w - 1 || p.y == h - 1) open = true;
            foreach (Vector2Int d in Neighbours)
            {
                Vector2Int n = p + d;
                if (n.x < 0 || n.y < 0 || n.x >= w || n.y >= h) continue;
                int i = n.x + n.y * w;
                if (occupied[i] || interior[i]) continue;
                interior[i] = true;
                queue.Enqueue(n);
            }
        }
        // Closed rings use the exact playable empty region. Open borders use only
        // empty edges facing the explicit interior point (not both sides of a strip).
        for (int y = 1; y < h - 1; y++)
        for (int x = 1; x < w - 1; x++)
        {
            int i = x + y * w;
            if (!occupied[i]) continue;
            foreach (Vector2Int d in Neighbours)
            {
                int n = x + d.x + (y + d.y) * w;
                bool inward = !open ? interior[n] : !occupied[n] && Vector2.Dot(new Vector2(sx - x, sy - y), d) > 0f;
                if (!inward) continue;
                depth[i] = 0;
                queue.Enqueue(new Vector2Int(x, y));
                break;
            }
        }
        while (queue.Count > 0)
        {
            Vector2Int p = queue.Dequeue();
            foreach (Vector2Int d in Neighbours)
            {
                Vector2Int n = p + d;
                if (n.x < 0 || n.y < 0 || n.x >= w || n.y >= h) continue;
                int i = n.x + n.y * w;
                if (!occupied[i] || depth[i] >= 0) continue;
                depth[i] = depth[p.x + p.y * w] + 1;
                queue.Enqueue(n);
            }
        }
        if (open) Debug.LogWarning("Border forest: open border; using edges facing Interior Point for depth. Closed rings support concave edges more accurately.", this);
        var pixels = new Color32[w * h];
        for (int i = 0; i < pixels.Length; i++)
        {
            float distance = depth[i] < 0 ? _darknessDepth : depth[i] * cellSize;
            pixels[i] = new Color32(occupied[i] ? (byte)255 : (byte)0,
                (byte)Mathf.RoundToInt(Mathf.Clamp01(distance / _darknessDepth) * 255f), 0, 255);
        }
        _mask = new Texture2D(w, h, TextureFormat.RGBA32, false, true)
        {
            name = "Border forest occupancy/depth", filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave
        };
        _mask.SetPixels32(pixels);
        _mask.Apply(false, true);
    }

    private void BindSprite(Sprite sprite, string prefix)
    {
        if (sprite.packed && sprite.packingRotation != SpritePackingRotation.None)
            throw new InvalidOperationException("Rotated atlas sprites are unsupported; disable atlas rotation for border trees.");
        // UVs work for tight source meshes too. Affine UV reconstruction avoids
        // sampling unrelated Aseprite frames and does not require readable textures.
        Vector2[] uv = sprite.uv;
        Vector2[] vertices = sprite.vertices;
        int a = 0, b = -1, c = -1;
        for (int i = 1; i < vertices.Length; i++)
        {
            if (b < 0 && (vertices[i] - vertices[a]).sqrMagnitude > 0.000001f) b = i;
            if (b >= 0 && Mathf.Abs(Cross(vertices[b] - vertices[a], vertices[i] - vertices[a])) > 0.000001f) { c = i; break; }
        }
        if (c < 0) throw new InvalidOperationException("Tree sprite has degenerate geometry.");
        Vector2 v1 = vertices[b] - vertices[a], v2 = vertices[c] - vertices[a];
        Vector2 u1 = uv[b] - uv[a], u2 = uv[c] - uv[a];
        float det = Cross(v1, v2);
        Vector2 axisX = (u1 * v2.y - u2 * v1.y) / det;
        Vector2 axisY = (-u1 * v2.x + u2 * v1.x) / det;
        Vector2 uvOrigin = uv[a] - axisX * vertices[a].x - axisY * vertices[a].y;
        Vector2 size = sprite.rect.size / sprite.pixelsPerUnit;
        Vector2 pivot = sprite.pivot / sprite.pixelsPerUnit;
        if (Mathf.Max(size.x, size.y) * 1.1f > 10f)
            throw new InvalidOperationException("Prototype supports tree sprites up to 9 world units tall/wide.");
        _baker.SetTexture(prefix + "Tex", sprite.texture);
        _baker.SetVector(prefix + "UV", new Vector4(uvOrigin.x, uvOrigin.y, 0f, 0f));
        _baker.SetVector(prefix + "Axes", new Vector4(axisX.x, axisX.y, axisY.x, axisY.y));
        _baker.SetVector(prefix + "Bounds", new Vector4(-pivot.x, -pivot.y, size.x, size.y));
    }

    private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

    private bool HasNearbyRoot(BoundsInt cells, Rect rect, float padding)
    {
        Vector3Int min = _map.WorldToCell(new Vector3(rect.xMin - padding, rect.yMin - padding, _map.transform.position.z));
        Vector3Int max = _map.WorldToCell(new Vector3(rect.xMax + padding, rect.yMax + padding, _map.transform.position.z));
        for (int y = Mathf.Max(min.y, cells.yMin); y <= Mathf.Min(max.y, cells.yMax - 1); y++)
        for (int x = Mathf.Max(min.x, cells.xMin); x <= Mathf.Min(max.x, cells.xMax - 1); x++)
            if (_map.HasTile(new Vector3Int(x, y, 0))) return true;
        return false;
    }

    private static int RequireSortingLayer(string name)
    {
        // NameToID returns Default for unknown names, so IsValid alone cannot detect typos.
        foreach (SortingLayer layer in SortingLayer.layers)
            if (layer.name == name) return layer.id;
        throw new InvalidOperationException("Unknown forest sorting layer: " + name);
    }

    private void BakeUnderfill(BoundsInt cells, Vector3 origin, float cellSize, int layer)
    {
        int minX = Mathf.FloorToInt(origin.x / ChunkUnits);
        int minY = Mathf.FloorToInt(origin.y / ChunkUnits);
        int maxX = Mathf.CeilToInt((origin.x + cells.size.x * cellSize) / ChunkUnits);
        int maxY = Mathf.CeilToInt((origin.y + cells.size.y * cellSize) / ChunkUnits);
        for (int y = minY; y < maxY; y++)
        for (int x = minX; x < maxX; x++)
        {
            Rect rect = new Rect(x * ChunkUnits, y * ChunkUnits, ChunkUnits, ChunkUnits);
            if (HasNearbyRoot(cells, rect, 0f))
                BakeCache(rect, layer, origin.z, 0, new Vector4(0f, 0f, 0f, 0f));
        }
    }

    private void BakeTreeRows(BoundsInt cells, Vector3 origin, float cellSize, int layer)
    {
        Vector2 minExtent = Vector2.Min(-_larch.pivot / _larch.pixelsPerUnit, -_spruce.pivot / _spruce.pixelsPerUnit) * 1.1f;
        Vector2 maxExtent = Vector2.Max((_larch.rect.size - _larch.pivot) / _larch.pixelsPerUnit,
            (_spruce.rect.size - _spruce.pivot) / _spruce.pixelsPerUnit) * 1.1f;
        float jitter = _spacing * 0.22f;
        int firstRow = Mathf.FloorToInt((origin.y - jitter) / _spacing);
        int lastRow = Mathf.CeilToInt((origin.y + cells.size.y * cellSize + jitter) / _spacing);
        for (int row = firstRow; row <= lastRow; row++)
        {
            float rootY = RowWorldY(row);
            int cellY = _map.WorldToCell(new Vector3(origin.x, rootY, origin.z)).y;
            if (cellY < cells.yMin || cellY >= cells.yMax) continue;
            int firstCell = int.MaxValue, lastCell = int.MinValue;
            for (int x = cells.xMin; x < cells.xMax; x++)
            {
                if (!_map.HasTile(new Vector3Int(x, cellY, 0))) continue;
                firstCell = Mathf.Min(firstCell, x);
                lastCell = Mathf.Max(lastCell, x);
            }
            if (firstCell == int.MaxValue) continue;
            float left = _map.CellToWorld(new Vector3Int(firstCell, cellY, 0)).x;
            float right = _map.CellToWorld(new Vector3Int(lastCell + 1, cellY, 0)).x;
            int firstChunk = Mathf.FloorToInt((left + minExtent.x) / ChunkUnits);
            int lastChunk = Mathf.CeilToInt((right + maxExtent.x) / ChunkUnits);
            float bottom = Mathf.Floor((rootY + minExtent.y) * PixelsPerUnit) / PixelsPerUnit;
            float top = Mathf.Ceil((rootY + maxExtent.y) * PixelsPerUnit) / PixelsPerUnit;
            int order = -Mathf.RoundToInt(rootY * 100f) + _sortingOrder;
            if (order < short.MinValue || order > short.MaxValue)
                throw new InvalidOperationException("Tree root Y exceeds Unity's sorting-order range at 100 orders/unit.");
            for (int x = firstChunk; x < lastChunk; x++)
            {
                Rect rect = Rect.MinMaxRect(x * ChunkUnits, bottom, (x + 1) * ChunkUnits, top);
                // Test only the root row, not the canopy's Y span. Widen the root
                // search by sprite extents so trees crossing X splits are included.
                Rect roots = Rect.MinMaxRect(rect.xMin - maxExtent.x, rootY, rect.xMax - minExtent.x, rootY);
                if (!HasNearbyRoot(cells, roots, 0f)) continue;
                BakeCache(rect, layer, origin.z, order, new Vector4(row, rootY, 1f, 0f));
            }
        }
    }

    private float RowWorldY(int row)
    {
        // CPU owns the row anchor; the bake shader receives this exact float.
        // Integer hashing avoids CPU/GPU disagreement in floating-point hashes.
        unchecked
        {
            uint hash = (uint)row ^ (uint)_seed;
            hash = (hash ^ (hash >> 16)) * 0x7feb352du;
            hash = (hash ^ (hash >> 15)) * 0x846ca68bu;
            hash ^= hash >> 16;
            float random = (hash & 0xffffu) / 65535f;
            return row * _spacing + (random - 0.5f) * _spacing * 0.44f;
        }
    }

    private void BakeCache(Rect rect, int layer, float z, int sortingOrder, Vector4 rowInfo)
    {
        int width = Mathf.RoundToInt(rect.width * PixelsPerUnit);
        int height = Mathf.RoundToInt(rect.height * PixelsPerUnit);
        long pixels = (long)width * height;
        if (_textures.Count >= MaxCacheCount || _cachePixels + pixels > MaxCachePixels)
            throw new InvalidOperationException("Forest exceeds 1024 caches / 256 MiB. Split or reduce border coverage.");
        if (width < 1 || height < 1 || width > SystemInfo.maxTextureSize || height > SystemInfo.maxTextureSize)
            throw new InvalidOperationException("Forest strip exceeds texture dimensions.");
        _cachePixels += pixels;
        var texture = new RenderTexture(width, height, 0,
            RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
        {
            name = rowInfo.z > 0f ? "Border forest row cache" : "Border forest underfill cache", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave, useMipMap = false, autoGenerateMips = false
        };
        _textures.Add(texture);
        if (!texture.Create()) throw new InvalidOperationException("Forest cache allocation failed.");
        Vector4 bounds = new Vector4(rect.x, rect.y, rect.width, rect.height);
        _baker.SetVector("_ForestBakeRect", bounds);
        _baker.SetVector("_ForestBakeRow", rowInfo);
        RenderTexture previous = RenderTexture.active;
        bool previousSRGB = GL.sRGBWrite;
        try
        {
            GL.sRGBWrite = false;
            Graphics.Blit(null, texture, _baker, 0);
        }
        finally { RenderTexture.active = previous; GL.sRGBWrite = previousSRGB; }
        var chunk = new GameObject(rowInfo.z > 0f ? "Border forest row " + (int)rowInfo.x : "Border forest underfill")
            { hideFlags = HideFlags.HideAndDontSave };
        _chunks.Add(chunk);
        chunk.transform.SetParent(transform, false);
        chunk.transform.position = new Vector3(rect.x, rect.y, z);
        // Grid validation ensures no rotation; cancel parent scale for world-sized chunks.
        chunk.transform.localScale = new Vector3(rect.width / transform.lossyScale.x, rect.height / transform.lossyScale.y, 1f);
        var renderer = chunk.AddComponent<SpriteRenderer>();
        renderer.sprite = _quad;
        renderer.sharedMaterial = _displayMaterial;
        renderer.sortingLayerID = layer;
        renderer.sortingOrder = sortingOrder;
        var properties = new MaterialPropertyBlock();
        properties.SetTexture("_BorderForestCache", texture);
        properties.SetVector("_BorderForestCacheRect", bounds);
        properties.SetVector("_BorderForestRowInfo", rowInfo); // Also exposes the root anchor to editor checks.
        renderer.SetPropertyBlock(properties);
    }

    private void OnDisable() => Release();
    private void OnDestroy() => Release();

    private void Release()
    {
        foreach (GameObject chunk in _chunks)
        {
            if (chunk != null) chunk.SetActive(false);
            Dispose(chunk);
        }
        _chunks.Clear();
        foreach (RenderTexture texture in _textures)
        {
            if (texture != null) texture.Release();
            Dispose(texture);
        }
        _textures.Clear();
        _cachePixels = 0;
        Dispose(_baker); _baker = null;
        Dispose(_mask); _mask = null;
        Dispose(_quad); _quad = null;
        if (_ownsSourceVisibility && _source != null) _source.forceRenderingOff = _sourceWasForcedOff;
        _ownsSourceVisibility = false;
    }

    private static void Dispose(UnityEngine.Object value)
    {
        if (value == null) return;
        if (Application.isPlaying) Destroy(value);
        else DestroyImmediate(value);
    }
}
