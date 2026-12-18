using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.Tilemaps;

[RequireComponent(typeof(Tilemap), typeof(TilemapRenderer))]
public class OccupancyMap : MonoBehaviour
{
    [SerializeField] private Tile _marker;
    [SerializeField] private TerrainOccupancyQuery _tilemapQuery;
    private Tilemap _tileMap;
    private bool _initialized;
    private readonly HashSet<Vector3Int> _terrainCells = new();
    private readonly HashSet<Vector3Int> _authoredCells = new();
    private readonly Dictionary<Vector3Int, int> _objectReservations = new();

    public bool IsTerrainInitialized { get; private set; }

    private void EnsureStorageInitialized()
    {
        if (_tileMap == null) _tileMap = GetComponent<Tilemap>();
        if (_initialized) return;
        _initialized = true;
        foreach (var cell in _tileMap.cellBounds.allPositionsWithin)
            if (_tileMap.HasTile(cell)) _authoredCells.Add(cell);
    }

    /// <summary>Call after changing terrain, sorting, renderer visibility or query configuration at runtime.</summary>
    public void RebuildTerrainOccupancy()
    {
        EnsureStorageInitialized();
        var previous = new HashSet<Vector3Int>(_terrainCells);
        _terrainCells.Clear();
        if (_tilemapQuery != null) _tilemapQuery.CollectBlockedCells(_tileMap, _terrainCells);
        if (_terrainCells.Count > 0) Assert.IsNotNull(_marker);
        previous.UnionWith(_terrainCells);
        foreach (var cell in previous) UpdateMarker(cell);
        IsTerrainInitialized = true;
    }

    [ContextMenu("Refresh Terrain Occupancy Markers")]
    private void RebuildTerrainOccupancyFromInspector()
    {
        if (Application.isPlaying) RebuildTerrainOccupancy();
        else Debug.Log("Terrain markers are runtime-only; enter Play Mode to refresh.", this);
    }

    private void UpdateMarker(Vector3Int cell)
    {
        if (_tileMap == null || _authoredCells.Contains(cell)) return;
        bool occupied = _terrainCells.Contains(cell) || _objectReservations.ContainsKey(cell);
        _tileMap.SetTile(cell, occupied ? _marker : null);
    }

    public bool CheckOccupied(Vector2 worldPosition)
    {
        EnsureStorageInitialized();
        return CheckOccupied(_tileMap.WorldToCell(worldPosition));
    }
    public bool CheckOccupied(Vector3Int tilePosition)
    {
        EnsureStorageInitialized();
        if (_tileMap.GetTile(tilePosition) != null)
            return true;

        return _tilemapQuery != null && !_tilemapQuery.IsOccupiable(_tileMap.GetCellCenterWorld(tilePosition));
    }

    /// <summary>Checks every occupancy cell overlapped by a world-XY ground rectangle.
    /// Exact edge contact does not count as overlap. Intended for axis-aligned rectangular grids.
    /// Rotated grids use a conservative enclosing cell range.</summary>
    public bool CheckOccupied(Rect worldFootprint)
    {
        EnsureStorageInitialized();
        if (worldFootprint.width <= 0f && worldFootprint.height <= 0f)
            return CheckOccupied(worldFootprint.center);

        // Half-open rectangle: don't include a neighboring cell merely touched by
        // the upper edge. Keep the inset much smaller than an artwork pixel.
        float insetX = Mathf.Min(Mathf.Max(0f, worldFootprint.width) * 0.25f, 0.00001f);
        float insetY = Mathf.Min(Mathf.Max(0f, worldFootprint.height) * 0.25f, 0.00001f);
        float z = _tileMap.transform.position.z;
        var min = _tileMap.WorldToCell(new Vector3(worldFootprint.xMin + insetX, worldFootprint.yMin + insetY, z));
        var max = min;
        for (int x = 0; x <= 1; x++)
            for (int y = 0; y <= 1; y++)
            {
                var corner = new Vector3(x == 0 ? worldFootprint.xMin + insetX : worldFootprint.xMax - insetX,
                    y == 0 ? worldFootprint.yMin + insetY : worldFootprint.yMax - insetY, z);
                var cell = _tileMap.WorldToCell(corner);
                min = Vector3Int.Min(min, cell);
                max = Vector3Int.Max(max, cell);
            }
        for (int x = min.x; x <= max.x; x++)
            for (int y = min.y; y <= max.y; y++)
                if (CheckOccupied(new Vector3Int(x, y, min.z))) return true;
        return false;
    }

    // Reservations are reference-counted; releasing one cannot erase terrain or another object.
    public Action SetOccupied(Vector2 worldPosition, int tilesToLeft, int tilesToRight, int tilesAbove, int tilesBelow)
    {
        EnsureStorageInitialized();
        Assert.IsNotNull(_marker);
        Vector3Int centerTilePos = _tileMap.WorldToCell(worldPosition);
        HashSet<Vector3Int> placedTiles = new HashSet<Vector3Int>();

        for (int x = -tilesToLeft; x <= tilesToRight; x++)
        {
            for (int y = -tilesBelow; y <= tilesAbove; y++)
            {
                Vector3Int tilePos = centerTilePos + new Vector3Int(x, y, 0);
                _objectReservations.TryGetValue(tilePos, out int count);
                _objectReservations[tilePos] = count + 1;
                UpdateMarker(tilePos);
                placedTiles.Add(tilePos);
            }
        }

        bool released = false;
        return () =>
        {
            if (released || this == null) return;
            released = true;
            foreach (var tilePos in placedTiles)
            {
                int count = _objectReservations[tilePos];
                if (count > 1) _objectReservations[tilePos] = count - 1;
                else _objectReservations.Remove(tilePos);
                UpdateMarker(tilePos);
            }
        };
    }
}