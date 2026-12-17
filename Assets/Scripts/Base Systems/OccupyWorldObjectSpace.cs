using System;
using UnityEngine;

public class OccupyWorldObjectSpace : MonoBehaviour
{
    public int extraTilesToLeft = 0;
    public int extraTilesToRight = 0;
    public int extraTilesAbove = 0;
    public int extraTilesBelow = 0;
    private WorldObjectOccupancyMap _occupancyMap;
    private Action _removeOccupancy;

#if UNITY_EDITOR
    private UnityEngine.Tilemaps.Tilemap _registeredTilemap;
    private BoundsInt _registeredCells;
#endif

    private void OnEnable()
    {
        _occupancyMap = GameObject.FindGameObjectWithTag("Impermanent")?.GetComponent<WorldObjectOccupancyMap>();
        if (_occupancyMap == null)
        {
            Debug.LogError("There is no occupancy map in this scene", this);
            return;
        }
        _removeOccupancy = _occupancyMap.SetOccupied(transform.position, extraTilesToLeft, extraTilesToRight, extraTilesAbove, extraTilesBelow);
#if UNITY_EDITOR
        _registeredTilemap = _occupancyMap.GetComponent<UnityEngine.Tilemaps.Tilemap>();
        _registeredCells = GetFootprint(_registeredTilemap);
#endif
    }

    private void OnDisable()
    {
        _removeOccupancy?.Invoke();
        _removeOccupancy = null;
#if UNITY_EDITOR
        _registeredTilemap = null;
#endif
    }

#if UNITY_EDITOR
    private BoundsInt GetFootprint(UnityEngine.Tilemaps.Tilemap tilemap)
    {
        // Match SetOccupied's Vector2 world-position conversion, including its Z = 0.
        Vector3 position = (Vector2)transform.position;
        Vector3Int center = tilemap != null
            ? tilemap.WorldToCell(position)
            : Vector3Int.FloorToInt(position);
        return new BoundsInt(center - new Vector3Int(extraTilesToLeft, extraTilesBelow, 0),
            new Vector3Int(Mathf.Max(0, extraTilesToLeft + extraTilesToRight + 1),
                Mathf.Max(0, extraTilesBelow + extraTilesAbove + 1), 1));
    }

    private void OnDrawGizmosSelected()
    {
        UnityEngine.Tilemaps.Tilemap tilemap;
        BoundsInt cells;
        if (Application.isPlaying)
        {
            // Root movement and Inspector edits do not move an existing reservation.
            tilemap = _registeredTilemap;
            cells = _registeredCells;
        }
        else
        {
            var prefabStage = UnityEditor.SceneManagement.PrefabStageUtility.GetCurrentPrefabStage();
            bool inPrefabStage = prefabStage != null && prefabStage.scene == gameObject.scene;
            if (inPrefabStage)
            {
                // Prefabs have no scene occupancy map. Preview the project's standard unit grid.
                tilemap = null;
            }
            else
            {
                var container = GameObject.FindGameObjectWithTag("Impermanent");
                if (container == null || container.scene != gameObject.scene ||
                    !container.TryGetComponent<WorldObjectOccupancyMap>(out var map))
                    return;

                tilemap = map.GetComponent<UnityEngine.Tilemaps.Tilemap>();
                if (tilemap == null) return;
            }
            cells = GetFootprint(tilemap);
        }

        if (Application.isPlaying && tilemap == null) return;

        if (cells.size.x <= 0 || cells.size.y <= 0) return;

        var corners = new Vector3[5];
        corners[0] = CellCornerToWorld(tilemap, cells.min);
        corners[1] = CellCornerToWorld(tilemap, new Vector3Int(cells.xMax, cells.yMin, cells.zMin));
        corners[2] = CellCornerToWorld(tilemap, new Vector3Int(cells.xMax, cells.yMax, cells.zMin));
        corners[3] = CellCornerToWorld(tilemap, new Vector3Int(cells.xMin, cells.yMax, cells.zMin));
        corners[4] = corners[0];

        Color previousColor = UnityEditor.Handles.color;
        UnityEditor.Handles.color = new Color(1f, 0.15f, 0.65f, 1f);
        UnityEditor.Handles.DrawAAPolyLine(2f, corners);
        UnityEditor.Handles.color = previousColor;
    }

    private static Vector3 CellCornerToWorld(UnityEngine.Tilemaps.Tilemap tilemap, Vector3Int cell)
    {
        return tilemap != null ? tilemap.CellToWorld(cell) : (Vector3)cell;
    }
#endif
}
