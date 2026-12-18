using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

[CreateAssetMenu(fileName = "NewTerrainOccupancyQuery", menuName = "Tilemaps/Terrain Occupancy Query")]
public class TerrainOccupancyQuery : ScriptableObject
{
    public List<TileSet> OccupiableTileSets = new();
    [Tooltip("These tiles allow objects only when all eight neighbors on their own tilemap are the same tile. Overrides the ordinary allow-list.")]
    public List<TileBase> InteriorOnlyOccupiableTiles = new();

    private HashSet<TileBase> _occupiableSet;
    private List<Tilemap> _worldTilemaps;
    private readonly HashSet<string> _reportedBlockers = new();

    // Sample each terrain grid in world space; occupancy and terrain grids need not share transforms.
    public bool IsOccupiable(Vector3 worldPosition) => IsOccupiable(worldPosition, true);

    private bool IsOccupiable(Vector3 worldPosition, bool reportBlocker)
    {
        TileBase topTile = GetTopTile(worldPosition, out Tilemap winningTilemap, out Vector3Int cell);
        bool occupiable = false;
        if (topTile != null)
        {
            if (InteriorOnlyOccupiableTiles != null && InteriorOnlyOccupiableTiles.Contains(topTile))
            {
                occupiable = true;
                for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
                    if ((x != 0 || y != 0) && winningTilemap.GetTile(cell + new Vector3Int(x, y)) != topTile)
                        occupiable = false;
            }
            else occupiable = OccupiableSet.Contains(topTile);
        }
        if (!occupiable && reportBlocker) ReportBlockerOnce(winningTilemap, topTile);
        return occupiable;
    }

    /// <summary>Rebuild finite terrain blockers in the destination grid. Empty holes inside the terrain bounds block too.</summary>
    public void CollectBlockedCells(Tilemap destination, HashSet<Vector3Int> blockedCells)
    {
        _worldTilemaps = FindWorldTilemaps(destination.gameObject.scene);
        _occupiableSet = null;
        _reportedBlockers.Clear();
        blockedCells.Clear();
        GetWorldTilemaps().Remove(destination);
        bool hasBounds = false;
        Vector3Int min = default, max = default;
        foreach (var map in GetWorldTilemaps())
        {
            var renderer = map.GetComponent<TilemapRenderer>();
            if (map == destination || !map.gameObject.activeInHierarchy || renderer == null || !renderer.enabled
                || map.GetUsedTilesCount() == 0) continue;
            // cellBounds can retain large empty margins after painting/erasing (or on a new Tilemap).
            // Find painted bounds without CompressBounds(), which would mutate the terrain map.
            bool hasPaint = false;
            Vector3Int paintedMin = default, paintedMax = default;
            foreach (var paintedCell in map.cellBounds.allPositionsWithin)
            {
                if (paintedCell.z != 0 || !map.HasTile(paintedCell)) continue;
                if (!hasPaint) { paintedMin = paintedMax = paintedCell; hasPaint = true; }
                else { paintedMin = Vector3Int.Min(paintedMin, paintedCell); paintedMax = Vector3Int.Max(paintedMax, paintedCell); }
            }
            if (!hasPaint) continue;
            var bounds = new BoundsInt(paintedMin, paintedMax - paintedMin + Vector3Int.one);
            Vector3 center = (map.CellToWorld(bounds.min) + map.CellToWorld(bounds.max)) * .5f;
            for (int y = 0; y <= 1; y++) for (int x = 0; x <= 1; x++)
            {
                Vector3 corner = map.CellToWorld(new Vector3Int(x == 0 ? bounds.xMin : bounds.xMax,
                    y == 0 ? bounds.yMin : bounds.yMax, bounds.zMin));
                // The maximum corner is exclusive; inset before converting to another grid.
                corner = Vector3.MoveTowards(corner, center, .00001f);
                // WorldToCell snaps very-near boundaries on Unity's Grid. Floor interpolated coordinates
                // explicitly so an exclusive maximum cannot accidentally add another marker row/column.
                Vector3 coordinates = destination.LocalToCellInterpolated(destination.transform.InverseTransformPoint(corner));
                var cell = new Vector3Int(Mathf.FloorToInt(coordinates.x), Mathf.FloorToInt(coordinates.y));
                if (!hasBounds) { min = max = cell; hasBounds = true; }
                else { min = Vector3Int.Min(min, cell); max = Vector3Int.Max(max, cell); }
            }
        }
        if (!hasBounds) return;
        for (int y = min.y; y <= max.y; y++) for (int x = min.x; x <= max.x; x++)
        {
            var cell = new Vector3Int(x, y);
            if (!IsOccupiable(destination.GetCellCenterWorld(cell), false)) blockedCells.Add(cell);
        }
    }

    private TileBase GetTopTile(Vector3 worldPosition, out Tilemap winningTilemap, out Vector3Int winningCell)
    {
        TileBase winner = null;
        winningTilemap = null;
        winningCell = default;
        int highestLayer = int.MinValue;
        int highestOrder = int.MinValue;
        foreach (Tilemap tilemap in GetWorldTilemaps())
        {
            TilemapRenderer renderer = tilemap.GetComponent<TilemapRenderer>();
            if (!tilemap.gameObject.activeInHierarchy || renderer == null || !renderer.enabled) continue;
            var cell = tilemap.WorldToCell(new Vector3(worldPosition.x, worldPosition.y, tilemap.transform.position.z));
            cell.z = 0;
            TileBase tile = tilemap.GetTile(cell);
            if (tile == null) continue;
            int layer = SortingLayer.GetLayerValueFromID(renderer.sortingLayerID);
            int order = renderer.sortingOrder;
            if (layer > highestLayer || (layer == highestLayer && order > highestOrder))
            {
                highestLayer = layer;
                highestOrder = order;
                winner = tile;
                winningTilemap = tilemap;
                winningCell = cell;
            }
        }
        return winner;
    }

    private void ReportBlockerOnce(Tilemap tilemap, TileBase tile)
    {
        string source = tilemap != null ? tilemap.name : "(no tilemap)";
        string tileName = tile != null ? tile.name : "(empty)";
        if (_reportedBlockers.Add($"{source}:{tileName}")) Debug.Log($"TerrainOccupancyQuery blocking '{tileName}' on '{source}'");
    }

    private HashSet<TileBase> OccupiableSet
    {
        get
        {
            if (_occupiableSet == null)
            {
                _occupiableSet = new HashSet<TileBase>();
                if (OccupiableTileSets != null)
                    foreach (TileSet tileSet in OccupiableTileSets)
                        if (tileSet != null && tileSet.Tiles != null)
                            foreach (TileBase tile in tileSet.Tiles)
                                if (tile != null) _occupiableSet.Add(tile);
            }
            return _occupiableSet;
        }
    }

    private List<Tilemap> GetWorldTilemaps()
    {
        if (_worldTilemaps == null) _worldTilemaps = FindWorldTilemaps(SceneManager.GetActiveScene());
        return _worldTilemaps;
    }

    private static List<Tilemap> FindWorldTilemaps(Scene scene)
    {
        var maps = new List<Tilemap>();
        foreach (var root in scene.GetRootGameObjects())
            foreach (var transform in root.GetComponentsInChildren<Transform>())
                if (transform.CompareTag("Tilemaps")) maps.AddRange(transform.GetComponentsInChildren<Tilemap>());
        return maps;
    }

    private void OnEnable() { SceneManager.activeSceneChanged += OnActiveSceneChanged; }
    private void OnDisable() { SceneManager.activeSceneChanged -= OnActiveSceneChanged; }
    private void OnActiveSceneChanged(Scene current, Scene next)
    {
        _worldTilemaps = null;
        _reportedBlockers.Clear();
    }
    private void OnValidate()
    {
        _occupiableSet = null;
        _worldTilemaps = null;
        _reportedBlockers.Clear();
    }
}
