using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

[RequireComponent(typeof(Tilemap), typeof(TilemapRenderer))]
public class WorldObjectOccupancyMap : MonoBehaviour
{
    [SerializeField] private Tile _marker;
    [SerializeField] private TilemapQuery _tilemapQuery;
    private Tilemap _tileMap;

    public bool CheckOccupied(Vector2 worldPosition)
    {
        if (_tileMap == null)
            _tileMap = GetComponent<Tilemap>();

        return CheckOccupied(_tileMap.WorldToCell(worldPosition));
    }
    public bool CheckOccupied(Vector3Int tilePosition)
    {
        if (_tileMap == null)
            _tileMap = GetComponent<Tilemap>();

        if (_tileMap.GetTile(tilePosition) != null)
            return true;

        return _tilemapQuery != null && !_tilemapQuery.IsOccupiable(tilePosition);
    }

    /// <summary>Checks every occupancy cell overlapped by a world-XY ground rectangle.
    /// Exact edge contact does not count as overlap. Intended for axis-aligned rectangular grids.
    /// Rotated grids use a conservative enclosing cell range.</summary>
    public bool CheckOccupied(Rect worldFootprint)
    {
        if (_tileMap == null)
            _tileMap = GetComponent<Tilemap>();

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

    // Mark an area as occupied and return a callback to erase it
    public Action SetOccupied(Vector2 worldPosition, int tilesToLeft, int tilesToRight, int tilesAbove, int tilesBelow)
    {
        if(_tileMap == null) 
            _tileMap = GetComponent<Tilemap>();

        Vector3Int centerTilePos = _tileMap.WorldToCell(worldPosition);
        HashSet<Vector3Int> placedTiles = new HashSet<Vector3Int>();

        for (int x = -tilesToLeft; x <= tilesToRight; x++)
        {
            for (int y = -tilesBelow; y <= tilesAbove; y++)
            {
                Vector3Int tilePos = centerTilePos + new Vector3Int(x, y, 0);
                _tileMap.SetTile(tilePos, _marker);
                placedTiles.Add(tilePos);
            }
        }

        return () =>
        {
            foreach (var tilePos in placedTiles)
            {
                if (_tileMap != null)
                {
                    _tileMap.SetTile(tilePos, null);
                }
            }
        };
    }
}