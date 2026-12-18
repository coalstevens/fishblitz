using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

public static class GroundCoverChecks
{
    [MenuItem("Tools/Spawning/Run Ground Cover Checks")]
    public static void Run()
    {
        var root = new GameObject("Ground cover check fixture", typeof(Grid));
        root.hideFlags = HideFlags.HideAndDontSave;
        var grass = ScriptableObject.CreateInstance<Tile>();
        var blocker = ScriptableObject.CreateInstance<Tile>();
        var marker = ScriptableObject.CreateInstance<Tile>();
        var profile = ScriptableObject.CreateInstance<GroundCoverProfile>();
        var randomState = UnityEngine.Random.state;
        try
        {
            CheckOccupancyFootprints(root, marker);
            profile.GroundFootprintSize = Vector2.zero; // Keep original point-sampling coverage tests.
            var originalWorldCellSize = root.GetComponent<Grid>().cellSize;
            var markers = Map(root, "Markers");
            var terrain = Map(root, "Terrain");
            terrain.transform.localPosition = new Vector3(10, 0, 0);
            var overlay = Map(root, "Overlay");
            overlay.GetComponent<TilemapRenderer>().sortingOrder = 1;
            var outputRoot = new GameObject("Grass grid", typeof(Grid));
            outputRoot.transform.SetParent(root.transform, false);
            var output = Map(outputRoot, "Output");
            var outputGrid = outputRoot.GetComponent<Grid>();
            profile.SpacingPixels = 32;
            GroundCoverGenerator.ConfigureOutput(outputGrid, output, profile, Vector3.zero);
            var occupancyTiles = Map(root, "Occupancy");
            var occupancy = occupancyTiles.gameObject.AddComponent<OccupancyMap>();
            for (int x = 10; x <= 13; x++) markers.SetTile(new Vector3Int(x, 0, 0), marker);
            for (int x = 0; x <= 3; x++) terrain.SetTile(new Vector3Int(x, 0, 0), grass);
            overlay.SetTile(new Vector3Int(11, 0, 0), blocker);
            occupancyTiles.SetTile(new Vector3Int(12, 0, 0), marker);
            profile.ValidTerrain.Add(grass);
            profile.PatchThreshold = -1; // Isolate terrain/occupancy checks from noise.
            var maps = new[] { terrain, overlay };
            var cells = GroundCoverGenerator.CollectCells(markers, output, maps, occupancy, profile, 123);
            Check(cells.SetEquals(new[] { new Vector3Int(10, 0, 0), new Vector3Int(13, 0, 0) }),
                "World-space terrain lookup, top-layer filtering, marker bounds or occupancy failed.");
            profile.ObstacleClearance = 1;
            cells = GroundCoverGenerator.CollectCells(markers, output, maps, occupancy, profile, 123);
            Check(cells.SetEquals(new[] { new Vector3Int(10, 0, 0) }), "Obstacle clearance failed.");
            profile.ObstacleClearance = 0;
            for (int pixels = 8; pixels <= 32; pixels++)
            {
                profile.SpacingPixels = pixels;
                GroundCoverGenerator.ConfigureOutput(outputGrid, output, profile, new Vector3(0.007f, 0.007f, 0));
                cells = GroundCoverGenerator.CollectCells(markers, output, maps, occupancy, profile, 123);
                Check(cells.Count > 0, "Spacing produced no samples.");
                foreach (var cell in cells)
                {
                    var world = output.GetCellCenterWorld(cell);
                    Check(Mathf.Abs(world.x * 32 - Mathf.Round(world.x * 32)) < 0.001f &&
                        Mathf.Abs(world.y * 32 - Mathf.Round(world.y * 32)) < 0.001f,
                        $"{pixels}-pixel spacing produced a subpixel anchor.");
                    var owner = markers.WorldToCell(world);
                    Check(owner == new Vector3Int(10, 0, 0) || owner == new Vector3Int(13, 0, 0),
                        "Subcell sampling escaped markers or ignored terrain/occupancy.");
                }
                int expectedCount = 0;
                // Independent world-pixel enumeration, including odd spacings crossing tile boundaries.
                for (int x = pixels / 2; x < 14 * 32; x += pixels)
                    for (int y = pixels / 2; y < 32; y += pixels)
                        if ((x >= 10 * 32 && x < 11 * 32) || x >= 13 * 32) expectedCount++;
                Check(cells.Count == expectedCount, $"{pixels}-pixel spacing skipped or duplicated samples.");
                if (pixels == 16) Check(cells.Count == 8, "Half-unit spacing should yield four clumps per valid world cell.");
                profile.GroundFootprintSize = new Vector2(0.75f, 0.375f);
                var expectedFootprints = new HashSet<Vector3Int>();
                foreach (var cell in cells)
                {
                    var world = output.GetCellCenterWorld(cell);
                    // Independent rectangle overlap against occupied world cell [12,13) x [0,1).
                    bool overlaps = world.x - 0.375f < 13f && world.x + 0.375f > 12f
                        && world.y - 0.1875f < 1f && world.y + 0.1875f > 0f;
                    if (!overlaps) expectedFootprints.Add(cell);
                }
                var footprintCells = GroundCoverGenerator.CollectCells(markers, output, maps, occupancy, profile, 123);
                Check(footprintCells.SetEquals(expectedFootprints),
                    $"{pixels}-pixel grass spacing failed to respect occupancy footprint overlap.");
                profile.GroundFootprintSize = Vector2.zero;
            }
            // Fringe collection must obey the identical marker/terrain/occupancy filters.
            var eligible = new HashSet<Vector3Int>(cells);
            profile.EdgeTile = grass;
            profile.EdgeFadeWidth = 0.3f;
            profile.PatchThreshold = 0.7f;
            var expectedFringe = new HashSet<Vector3Int>();
            foreach (var cell in eligible)
                if (GroundCoverGenerator.IsFringeSample(output.GetCellCenterWorld(cell), cell, profile, 123))
                    expectedFringe.Add(cell);
            var fringeCells = GroundCoverGenerator.CollectCells(markers, output, maps, occupancy, profile, 123, fringe: true);
            Check(fringeCells.SetEquals(expectedFringe), "Fringe escaped terrain, marker or occupancy restrictions.");
            profile.EdgeTile = null;
            profile.EdgeFadeWidth = 0f;
            Check(root.GetComponent<Grid>().cellSize == originalWorldCellSize, "Grass changed the world grid.");
            profile.PatchThreshold = 0.48f;
            int seed = GroundCoverGenerator.StableSeed("Lobby|", profile.SeedOffset);
            Check(seed == GroundCoverGenerator.StableSeed("Lobby|", profile.SeedOffset), "Unstable seed.");
            Check(seed != GroundCoverGenerator.StableSeed("Lobby|other-location", profile.SeedOffset), "Location seed ignored.");
            var samples = new List<bool>();
            for (int x = -30; x < 30; x++)
                samples.Add(GroundCoverGenerator.IsPatchSample(new Vector3(x, 2, 0), profile, seed));
            Check(samples.Contains(true) && samples.Contains(false), "Noise does not produce patches and gaps.");
            var before = UnityEngine.Random.state;
            for (int x = -30; x < 30; x++)
                Check(samples[x + 30] == GroundCoverGenerator.IsPatchSample(new Vector3(x, 2, 0), profile, seed),
                    "Repeated sampling changed grass.");
            float next = UnityEngine.Random.value;
            UnityEngine.Random.state = before;
            Check(next == UnityEngine.Random.value, "Sampling consumed shared random state.");

            var lobbyProfile = AssetDatabase.LoadAssetAtPath<GroundCoverProfile>("Assets/SpawnPresets/LobbyGrass.asset");
            Check(lobbyProfile != null && lobbyProfile.Tile != null && lobbyProfile.ValidTerrain.Count > 0,
                "Lobby profile references are incomplete.");
            Check(lobbyProfile.SpacingPixels == 24, "Lobby should use three-quarter-unit / 24-pixel spacing.");
            Check(lobbyProfile.EdgeTile != null && lobbyProfile.EdgeFadeWidth > 0f && lobbyProfile.EdgeDensity > 0f,
                "Lobby main grass should have a sparse fringe configured.");
            Check(lobbyProfile.GroundFootprintSize == new Vector2(0.75f, 0.375f),
                "Lobby main grass footprint is not configured.");
            CheckHeightRules(root, lobbyProfile);
            CheckFringe(lobbyProfile);
            CheckLayerExclusion(root, grass);
            var shortProfile = AssetDatabase.LoadAssetAtPath<GroundCoverProfile>("Assets/SpawnPresets/LobbyShortGrass.asset");
            var shortTile = AssetDatabase.LoadAssetAtPath<RuleTile>("Assets/Art/World/Tilemaps/Grass/Tiles/Short Grass.asset");
            Check(shortProfile != null && shortProfile.Tile == shortTile && shortProfile.Priority > lobbyProfile.Priority,
                "Short filler must run after the existing grass profile.");
            Check(shortProfile.GroundFootprintSize == lobbyProfile.GroundFootprintSize,
                "Filler must use the same ground footprint as the core/fringe.");
            Check(shortProfile.SpacingPixels == 24 && shortProfile.SeedOffset != lobbyProfile.SeedOffset &&
                shortProfile.NoiseScale > lobbyProfile.NoiseScale && shortProfile.PatchThreshold > lobbyProfile.PatchThreshold,
                "Short filler should use separate, smaller and sparser patches at the existing spacing.");
            Debug.Log("Ground cover checks passed: all 8–32 pixel spacings, terrain/occupancy, deterministic patches/fringes, fringe density falloff, core separation, random isolation and Lobby wiring.");
        }
        finally
        {
            UnityEngine.Random.state = randomState;
            UnityEngine.Object.DestroyImmediate(root);
            UnityEngine.Object.DestroyImmediate(grass);
            UnityEngine.Object.DestroyImmediate(blocker);
            UnityEngine.Object.DestroyImmediate(marker);
            UnityEngine.Object.DestroyImmediate(profile);
        }
    }

    private static void CheckOccupancyFootprints(GameObject root, Tile marker)
    {
        var gridRoot = new GameObject("Translated scaled occupancy", typeof(Grid));
        gridRoot.transform.SetParent(root.transform, false);
        gridRoot.transform.localPosition = new Vector3(-2f, 3f, 0f);
        gridRoot.transform.localScale = new Vector3(2f, 0.5f, 1f);
        var tiles = Map(gridRoot, "Footprint occupancy");
        var occupancy = tiles.gameObject.AddComponent<OccupancyMap>();
        tiles.SetTile(new Vector3Int(-1, 0, 0), marker); // World [-4,-2) x [3,3.5).
        Check(!occupancy.CheckOccupied(new Vector2(-1.875f, 3.125f)), "Point fixture should be unoccupied.");
        Check(occupancy.CheckOccupied(new Rect(-2.125f, 3f, 0.5f, 0.25f)),
            "Footprint with free centre must detect neighboring occupancy across translated/scaled grids.");
        Check(!occupancy.CheckOccupied(new Rect(-2f, 3f, 0.5f, 0.25f)),
            "Touching an occupied cell edge should not count as overlap.");
        Check(!occupancy.CheckOccupied(new Rect(-4.5f, 3f, 0.5f, 0.25f)),
            "Upper footprint edge must not claim the next occupancy cell.");
        Check(occupancy.CheckOccupied(new Rect(-6f, 2f, 8f, 3f)),
            "Footprint query must check interior cells, not just corners.");
        Check(occupancy.CheckOccupied(new Rect(new Vector2(-3f, 3.25f), Vector2.zero)),
            "Zero-sized footprint must preserve point-query behavior.");
    }

    private static void CheckFringe(GroundCoverProfile source)
    {
        var profile = UnityEngine.Object.Instantiate(source);
        var randomState = UnityEngine.Random.state;
        try
        {
            float threshold = profile.PatchThreshold;
            float width = profile.EdgeFadeWidth;
            Check(GroundCoverGenerator.FringeProbability(threshold - width, profile) == 0f,
                "Outer fringe boundary should have no grass.");
            Check(GroundCoverGenerator.FringeProbability(threshold + 0.001f, profile) == 0f,
                "Fringe must never enter the solid core.");
            Check(Mathf.Abs(GroundCoverGenerator.FringeProbability(threshold, profile) - profile.EdgeDensity) < 0.0001f,
                "Inner fringe boundary should use Edge Density.");
            Check(Mathf.Abs(GroundCoverGenerator.FringeProbability(threshold - width * 0.5f, profile)
                - profile.EdgeDensity * 0.5f) < 0.0001f, "Fringe density should fade smoothly outward.");
            int seed = GroundCoverGenerator.StableSeed("Fringe check", profile.SeedOffset);
            int selected = 0, changedSeed = 0;
            for (int x = -50; x < 50; x++)
                for (int y = -50; y < 50; y++)
                {
                    var cell = new Vector3Int(x, y, 0);
                    var world = new Vector3((x + 0.5f) * profile.SpacingUnits, (y + 0.5f) * profile.SpacingUnits, 0);
                    bool core = GroundCoverGenerator.IsPatchSample(world, profile, seed);
                    bool fringe = GroundCoverGenerator.IsFringeSample(world, cell, profile, seed);
                    Check(!core || !fringe, "Core and fringe overlap.");
                    Check(fringe == GroundCoverGenerator.IsFringeSample(world, cell, profile, seed),
                        "Fringe is not deterministic.");
                    if (fringe) selected++;
                    if (fringe != GroundCoverGenerator.IsFringeSample(world, cell, profile, seed + 1)) changedSeed++;
                }
            Check(selected > 0 && selected < 10000 && changedSeed > 0, "Fringe lacks scatter or ignores its seed.");
            float next = UnityEngine.Random.value;
            UnityEngine.Random.state = randomState;
            Check(next == UnityEngine.Random.value, "Fringe consumed shared random state.");
            profile.EdgeFadeWidth = 0f;
            Check(GroundCoverGenerator.FringeProbability(threshold, profile) == 0f, "Zero fade width must disable fringe.");
            profile.EdgeFadeWidth = width;
            profile.EdgeDensity = 0f;
            Check(GroundCoverGenerator.FringeProbability(threshold, profile) == 0f, "Zero density must disable fringe.");
            profile.EdgeDensity = 1f;
            profile.EdgeTile = null;
            Check(!GroundCoverGenerator.IsFringeSample(Vector3.zero, Vector3Int.zero, profile, seed),
                "Missing edge tile must disable fringe.");
        }
        finally
        {
            UnityEngine.Random.state = randomState;
            UnityEngine.Object.DestroyImmediate(profile);
        }
    }

    private static void CheckHeightRules(GameObject root, GroundCoverProfile profile)
    {
        var tile = AssetDatabase.LoadAssetAtPath<RuleTile>("Assets/Art/World/Tilemaps/Grass/Tiles/Generated Grass.asset");
        var original = AssetDatabase.LoadAssetAtPath<RuleTile>("Assets/Art/World/Tilemaps/Grass/Tiles/Long Grass.asset");
        Check(tile != null && profile.Tile == tile && tile != original, "Generated grass must use its own RuleTile.");
        var small = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/World/Tilemaps/Grass/Small Grass.prefab");
        var medium = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/World/Tilemaps/Grass/Medium Grass.prefab");
        var tall = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Art/World/Tilemaps/Grass/Tall Grass.prefab");
        Check(small != null && medium != null && tall != null, "Grass prefab references are incomplete.");
        var map = Map(root, "Height rules");
        var shortTile = AssetDatabase.LoadAssetAtPath<RuleTile>("Assets/Art/World/Tilemaps/Grass/Tiles/Short Grass.asset");
        Check(shortTile != null, "Short-only RuleTile missing.");
        var shortMap = Map(root, "Short-only height rules");
        var offsets = new[]
        {
            Vector3Int.left, Vector3Int.right, Vector3Int.up, Vector3Int.down,
            new Vector3Int(-1, -1, 0), new Vector3Int(1, -1, 0),
            new Vector3Int(-1, 1, 0), new Vector3Int(1, 1, 0)
        };
        var positions = new Vector3Int[9];
        Array.Copy(offsets, positions, offsets.Length);
        positions[8] = Vector3Int.zero;
        var tiles = new TileBase[9];
        tiles[8] = tile;
        // Tall needs immediate neighbors plus second-ring cardinals, not the outer diagonals.
        var outerRing = new List<Vector3Int>();
        for (int x = -2; x <= 2; x++)
            for (int y = -2; y <= 2; y++)
                if (Mathf.Abs(x) == 2 || Mathf.Abs(y) == 2)
                {
                    var cell = new Vector3Int(x, y, 0);
                    outerRing.Add(cell);
                    map.SetTile(cell, tile);
                }
        for (int mask = 0; mask < 256; mask++)
        {
            for (int i = 0; i < offsets.Length; i++) tiles[i] = (mask & (1 << i)) != 0 ? tile : null;
            map.SetTiles(positions, tiles);
            map.RefreshAllTiles();
            int cardinalCount = 0;
            for (int i = 0; i < 4; i++)
                if ((mask & (1 << i)) != 0) cardinalCount++;
            var expected = mask == 255 ? tall : cardinalCount >= 3 ? medium : small;
            Check(map.GetObjectToInstantiate(Vector3Int.zero) == expected,
                $"Grass height mismatch for neighbor mask {mask}: expected {expected.name}.");
            var shortTiles = new TileBase[9];
            for (int i = 0; i < shortTiles.Length; i++) shortTiles[i] = tiles[i] != null ? shortTile : null;
            shortMap.SetTiles(positions, shortTiles);
            shortMap.RefreshAllTiles();
            Check(shortMap.GetObjectToInstantiate(Vector3Int.zero) == small,
                $"Fringe/filler must use Small Grass for neighbor mask {mask}.");
            Check(map.GetObjectToInstantiate(Vector3Int.zero) == expected,
                "Separate filler tilemap changed existing grass height.");
        }
        // Missing second-ring cardinals still yields medium; outer diagonals no
        // longer suppress tall grass along curved and irregular patch interiors.
        foreach (var cell in outerRing)
        {
            map.SetTile(cell, null);
            map.RefreshAllTiles();
            bool cardinal = cell.x == 0 || cell.y == 0;
            Check(map.GetObjectToInstantiate(Vector3Int.zero) == (cardinal ? medium : tall),
                "Only second-ring cardinal gaps should suppress tall grass.");
            map.SetTile(cell, tile);
            map.RefreshAllTiles();
            Check(map.GetObjectToInstantiate(Vector3Int.zero) == tall,
                "A complete interior should still produce tall grass.");
        }
        foreach (var cell in outerRing)
            if (cell.x != 0 && cell.y != 0) map.SetTile(cell, null);
        map.RefreshAllTiles();
        Check(map.GetObjectToInstantiate(Vector3Int.zero) == tall,
            "Immediate 3x3 plus second-ring cardinals must be sufficient for tall grass.");
    }

    private static void CheckLayerExclusion(GameObject root, Tile tile)
    {
        var earlier = Map(root, "Earlier claimed cells");
        earlier.SetTile(Vector3Int.zero, tile);
        var fineRoot = new GameObject("Filler grid", typeof(Grid));
        fineRoot.transform.SetParent(root.transform, false);
        fineRoot.GetComponent<Grid>().cellSize = new Vector3(0.5f, 0.5f, 0);
        var filler = Map(fineRoot, "Filler");
        filler.tileAnchor = new Vector3(0.5f, 0.5f, 0);
        var cells = new HashSet<Vector3Int>
        {
            Vector3Int.zero, Vector3Int.right, Vector3Int.up, new Vector3Int(1, 1, 0), new Vector3Int(2, 2, 0)
        };
        GroundCoverGenerator.ExcludeClaimedCells(cells, filler, new[] { earlier });
        Check(cells.SetEquals(new[] { new Vector3Int(2, 2, 0) }), "Filler failed to exclude earlier cells through world space.");
        Check(earlier.HasTile(Vector3Int.zero), "Filler removed existing grass.");
        var repeated = new HashSet<Vector3Int>(cells);
        GroundCoverGenerator.ExcludeClaimedCells(cells, filler, new[] { earlier });
        Check(cells.SetEquals(repeated), "Repeated exclusion changed surviving filler cells.");
        var edge = Map(fineRoot, "Claimed sparse fringe");
        edge.tileAnchor = filler.tileAnchor;
        edge.SetTile(new Vector3Int(2, 2, 0), tile);
        GroundCoverGenerator.ExcludeClaimedCells(cells, filler, new[] { earlier, edge });
        Check(cells.Count == 0 && edge.HasTile(new Vector3Int(2, 2, 0)),
            "Later filler must respect claimed fringe cells without deleting them.");
    }

    private static Tilemap Map(GameObject root, string name)
    {
        var go = new GameObject(name, typeof(Tilemap), typeof(TilemapRenderer));
        go.transform.SetParent(root.transform, false);
        return go.GetComponent<Tilemap>();
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
