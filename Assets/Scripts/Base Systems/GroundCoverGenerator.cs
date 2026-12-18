using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.SceneManagement;
using UnityEngine.Tilemaps;

// Lives on the active spawner container, not a marker that WorldObjectSpawner disables.
public class GroundCoverGenerator : MonoBehaviour
{
    private readonly List<GameObject> _outputs = new();

    public void RebuildGroundCover()
    {
        var terrainRoot = SceneInitializer.FindSceneObject(gameObject.scene, "Tilemaps");
        var objectsRoot = SceneInitializer.FindSceneObject(gameObject.scene, "Impermanent");
        var occupancy = objectsRoot != null ? objectsRoot.GetComponent<OccupancyMap>() : null;
        var grid = GetComponentInParent<Grid>();
        Assert.IsNotNull(terrainRoot);
        Assert.IsNotNull(occupancy);
        Assert.IsNotNull(grid);
        if (terrainRoot == null || occupancy == null || grid == null) return;
        if (!occupancy.IsTerrainInitialized)
            throw new System.InvalidOperationException("SceneInitializer must build terrain occupancy before ground cover.");
        foreach (var previous in _outputs)
            if (previous != null) { previous.SetActive(false); Destroy(previous); }
        _outputs.Clear();

        // Snapshot terrain before creating outputs. Outputs never join terrain queries or saves.
        var terrain = terrainRoot.GetComponentsInChildren<Tilemap>();
        var outputs = new Dictionary<GroundCoverProfile, Tilemap>();
        var cellsByProfile = new Dictionary<GroundCoverProfile, HashSet<Vector3Int>>();
        var edges = new Dictionary<GroundCoverProfile, Tilemap>();
        var edgeCellsByProfile = new Dictionary<GroundCoverProfile, HashSet<Vector3Int>>();
        var profileOrder = new List<GroundCoverProfile>();
        foreach (var spawner in GetComponentsInChildren<WorldObjectSpawner>(true))
        {
            var markers = spawner.GetComponent<Tilemap>();
            Assert.IsNotNull(markers);
            if (markers == null) continue;

            foreach (var profile in spawner.GroundCoverProfiles)
            {
                if (profile == null || profile.Tile == null) continue;
                if (!outputs.TryGetValue(profile, out var output))
                {
                    // Independent world-space grid: never resize the terrain/object grid.
                    var root = new GameObject($"Ground Cover - {profile.name}", typeof(Grid));
                    SceneManager.MoveGameObjectToScene(root, gameObject.scene);
                    _outputs.Add(root);
                    output = CreateLayer(root.transform, "Clumps", profile);
                    ConfigureOutput(root.GetComponent<Grid>(), output, profile, grid.transform.position);
                    outputs.Add(profile, output);
                    cellsByProfile.Add(profile, new HashSet<Vector3Int>());
                    profileOrder.Add(profile);
                    if (profile.EdgeTile != null && profile.EdgeFadeWidth > 0f && profile.EdgeDensity > 0f)
                    {
                        var edge = CreateLayer(root.transform, "Sparse edge", profile);
                        edge.tileAnchor = output.tileAnchor;
                        edges.Add(profile, edge);
                        edgeCellsByProfile.Add(profile, new HashSet<Vector3Int>());
                    }
                }

                int seed = StableSeed(gameObject.scene.path + "|" + SceneInitializer.SceneSaveSuffix, profile.SeedOffset);
                cellsByProfile[profile].UnionWith(CollectCells(markers, output, terrain, occupancy, profile, seed));
                if (edges.TryGetValue(profile, out var edgeOutput))
                    edgeCellsByProfile[profile].UnionWith(
                        CollectCells(markers, edgeOutput, terrain, occupancy, profile, seed, fringe: true));
            }
        }

        var claimed = new List<Tilemap>();
        // OrderBy is stable: ties retain first discovery order across regions/profile lists.
        foreach (var profile in profileOrder.OrderBy(p => p.Priority))
        {
            var output = outputs[profile];
            var cells = cellsByProfile[profile];
            ExcludeClaimedCells(cells, output, claimed);
            PlaceTiles(output, cells, profile.Tile);
            claimed.Add(output);
            if (edges.TryGetValue(profile, out var edge))
            {
                var edgeCells = edgeCellsByProfile[profile];
                // Neither earlier profiles nor this profile's solid core may be overwritten.
                ExcludeClaimedCells(edgeCells, edge, claimed);
                PlaceTiles(edge, edgeCells, profile.EdgeTile);
                claimed.Add(edge); // Later filler respects both core and fringe.
            }
        }
    }

    private static Tilemap CreateLayer(Transform parent, string name, GroundCoverProfile profile)
    {
        var go = new GameObject(name, typeof(Tilemap), typeof(TilemapRenderer));
        go.transform.SetParent(parent, false);
        var renderer = go.GetComponent<TilemapRenderer>();
        renderer.sortingLayerName = profile.SortingLayer;
        renderer.sortingOrder = profile.SortingOrder;
        return go.GetComponent<Tilemap>();
    }

    private static void PlaceTiles(Tilemap output, HashSet<Vector3Int> cells, TileBase tile)
    {
        var positions = new List<Vector3Int>(cells).ToArray();
        var tiles = new TileBase[positions.Length];
        for (int i = 0; i < tiles.Length; i++) tiles[i] = tile;
        output.SetTiles(positions, tiles);
        // Separate tilemaps keep sparse edges/filler from changing core RuleTile neighbors.
        output.RefreshAllTiles();
    }

    public static void ExcludeClaimedCells(HashSet<Vector3Int> cells, Tilemap output, IReadOnlyList<Tilemap> claimed)
    {
        cells.RemoveWhere(cell =>
        {
            var world = output.GetCellCenterWorld(cell);
            foreach (var earlier in claimed)
                if (earlier.HasTile(earlier.WorldToCell(world))) return true;
            return false;
        });
    }

    public static void ConfigureOutput(Grid grid, Tilemap output, GroundCoverProfile profile, Vector3 origin)
    {
        int pixels = Mathf.Clamp(profile.SpacingPixels, 8, 32);
        float ppu = GroundCoverProfile.PixelsPerUnit;
        grid.cellSize = new Vector3(profile.SpacingUnits, profile.SpacingUnits, 0);
        grid.transform.position = new Vector3(Mathf.Round(origin.x * ppu) / ppu,
            Mathf.Round(origin.y * ppu) / ppu, origin.z);
        // Odd pixel spacing cannot use a centered anchor: that would land on half pixels.
        float anchor = (pixels / 2) / (float)pixels;
        output.tileAnchor = new Vector3(anchor, anchor, 0);
    }

    public static HashSet<Vector3Int> CollectCells(Tilemap markers, Tilemap output,
        IReadOnlyList<Tilemap> terrain, OccupancyMap occupancy, GroundCoverProfile profile, int seed, bool fringe = false)
    {
        var cells = new HashSet<Vector3Int>();
        var validTerrain = new HashSet<TileBase>(profile.ValidTerrain);
        foreach (var markerCell in markers.cellBounds.allPositionsWithin)
        {
            if (!markers.HasTile(markerCell)) continue;
            // Project all marker corners; ownership checks below keep boundaries half-open.
            // This also supports spacings (e.g. 17 pixels) that do not divide a world tile.
            var min = output.WorldToCell(markers.CellToWorld(markerCell));
            var max = min;
            for (int x = 0; x <= 1; x++)
                for (int y = 0; y <= 1; y++)
                {
                    var corner = output.WorldToCell(markers.CellToWorld(markerCell + new Vector3Int(x, y, 0)));
                    min = Vector3Int.Min(min, corner);
                    max = Vector3Int.Max(max, corner);
                }
            for (int x = min.x; x <= max.x; x++)
                for (int y = min.y; y <= max.y; y++)
                {
                    var cell = new Vector3Int(x, y, min.z);
                    Vector3 center = output.GetCellCenterWorld(cell);
                    if (markers.WorldToCell(center) != markerCell) continue;
                    if (!validTerrain.Contains(TopTerrain(center, terrain))) continue;

                    // Query all occupancy cells intersected by the ground footprint,
                    // rather than just anchors sampled on the unrelated grass grid.
                    if (occupancy.CheckOccupied(GroundFootprint(center, profile))) continue;
                    bool selected = fringe ? IsFringeSample(center, cell, profile, seed) : IsPatchSample(center, profile, seed);
                    if (!selected) continue;
                    cells.Add(cell);
                }
        }
        return cells;
    }

    public static Rect GroundFootprint(Vector3 center, GroundCoverProfile profile)
    {
        float padding = Mathf.Max(0, profile.ObstacleClearance) * profile.SpacingUnits;
        var size = new Vector2(Mathf.Max(0f, profile.GroundFootprintSize.x),
            Mathf.Max(0f, profile.GroundFootprintSize.y)) + Vector2.one * (padding * 2f);
        return new Rect((Vector2)center - size * 0.5f, size);
    }

    public static bool IsPatchSample(Vector3 worldPosition, GroundCoverProfile profile, int seed)
        => PatchNoise(worldPosition, profile, seed) > profile.PatchThreshold;

    public static float FringeProbability(float noise, GroundCoverProfile profile)
    {
        if (profile.EdgeFadeWidth <= 0f || noise > profile.PatchThreshold) return 0f;
        float t = Mathf.InverseLerp(profile.PatchThreshold - profile.EdgeFadeWidth, profile.PatchThreshold, noise);
        return Mathf.SmoothStep(0f, 1f, t) * Mathf.Clamp01(profile.EdgeDensity);
    }

    public static bool IsFringeSample(Vector3 worldPosition, Vector3Int cell, GroundCoverProfile profile, int seed)
    {
        if (profile.EdgeTile == null) return false;
        float probability = FringeProbability(PatchNoise(worldPosition, profile, seed), profile);
        // Avalanche hash: neighboring grid cells scatter independently, without Unity Random.
        uint hash;
        unchecked
        {
            hash = (uint)seed ^ (uint)cell.x * 0x9e3779b9u ^ (uint)cell.y * 0x85ebca6bu ^ (uint)cell.z * 0xc2b2ae35u;
            hash ^= hash >> 16;
            hash *= 0x7feb352du;
            hash ^= hash >> 15;
            hash *= 0x846ca68bu;
            hash ^= hash >> 16;
        }
        float roll = (hash >> 8) / 16777216f; // [0, 1), stable on reload.
        return roll < probability;
    }

    private static float PatchNoise(Vector3 worldPosition, GroundCoverProfile profile, int seed)
    {
        // Explicit integer hashing: independent of process hash randomization and Unity Random.
        uint hash = unchecked((uint)seed);
        float offsetX = (hash & 65535) * 0.03125f;
        float offsetY = (hash >> 16) * 0.03125f;
        return Mathf.PerlinNoise(worldPosition.x * profile.NoiseScale + offsetX,
            worldPosition.y * profile.NoiseScale + offsetY);
    }

    public static int StableSeed(string location, int offset)
    {
        unchecked
        {
            int hash = 17;
            foreach (char c in location) hash = hash * 31 + c;
            return hash * 31 + offset;
        }
    }

    private static TileBase TopTerrain(Vector3 worldPosition, IReadOnlyList<Tilemap> terrain)
    {
        TileBase winner = null;
        int highestLayer = int.MinValue;
        int highestOrder = int.MinValue;
        foreach (var map in terrain)
        {
            if (!map.TryGetComponent<TilemapRenderer>(out var renderer) || !renderer.enabled) continue;
            var tile = map.GetTile(map.WorldToCell(worldPosition));
            if (tile == null) continue;
            int layer = SortingLayer.GetLayerValueFromID(renderer.sortingLayerID);
            if (layer > highestLayer || (layer == highestLayer && renderer.sortingOrder > highestOrder))
            {
                winner = tile;
                highestLayer = layer;
                highestOrder = renderer.sortingOrder;
            }
        }
        return winner;
    }

    private void OnDestroy()
    {
        foreach (var output in _outputs)
            if (output != null) Destroy(output);
    }
}
