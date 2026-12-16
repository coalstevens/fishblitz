using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.Tilemaps;

/// <summary>Firewood identity and all-or-nothing, occupancy-safe world drops.</summary>
public static class FirewoodHeavyObjects
{
    public const string PrefabId = "Firewood";
    public static WeightyObjectType Type => Resources.Load<WeightyObjectType>("WeightyObjects/Firewood");

    public static bool IsFirewood(StoredWeightyObject item)
    {
        var type = Type;
        return type != null && item != null && item.Type == type && item.Record != null
            && item.Record.PrefabId == PrefabId;
    }

    public static StoredWeightyObject CreateStored(Vector3 position)
    {
        var type = Type;
        Assert.IsNotNull(type);
        return new StoredWeightyObject(type, new SceneObjectRecord
        {
            PrefabId = PrefabId,
            PersistentID = Guid.NewGuid().ToString(),
            Position = position,
            StateJson = null
        });
    }

    public static bool TrySpawn(IReadOnlyList<Vector3> origins)
    {
        var container = GameObject.FindGameObjectWithTag("Impermanent");
        Assert.IsNotNull(container);
        var map = container.GetComponent<Tilemap>();
        var occupancy = container.GetComponent<WorldObjectOccupancyMap>();
        Assert.IsNotNull(map);
        Assert.IsNotNull(occupancy);
        var prefab = Resources.Load<GameObject>("WorldObjects/" + PrefabId);
        Assert.IsNotNull(prefab);
        var weighty = prefab.GetComponent<IWeighty>();
        Assert.IsNotNull(weighty);
        Assert.IsTrue(weighty.WeightyObject == Type);
        if (!TryPlan(map, occupancy, prefab, origins, out var positions)) return false;

        foreach (var position in positions)
        {
            var record = CreateStored(position).Record;
            var instance = record.Instantiate(container.transform);
            record.Restore(instance.GetComponent<IWeighty>());
        }
        return true;
    }

    // Public for editor checks; does not spawn, reserve tiles, or consume Unity's random state.
    public static bool TryPlan(Tilemap map, WorldObjectOccupancyMap occupancy, GameObject prefab,
        IReadOnlyList<Vector3> origins, out List<Vector3> positions, int searchRadius = 8)
    {
        positions = new List<Vector3>();
        var footprint = prefab.GetComponent<OccupyWorldObjectSpace>();
        Assert.IsNotNull(footprint);
        var reserved = new HashSet<Vector3Int>();
        foreach (var origin in origins)
        {
            if (!TryFindPosition(map, occupancy, footprint, reserved, map.WorldToCell(origin),
                searchRadius, out var position, out var cell))
            {
                positions.Clear();
                return false;
            }
            positions.Add(position);
            foreach (var occupied in Cells(cell, footprint)) reserved.Add(occupied);
        }
        return true;
    }

    private static bool TryFindPosition(Tilemap map, WorldObjectOccupancyMap occupancy,
        OccupyWorldObjectSpace footprint, HashSet<Vector3Int> reserved, Vector3Int origin, int radius,
        out Vector3 position, out Vector3Int anchorCell)
    {
        for (int ring = 0; ring <= radius; ring++)
            for (int x = -ring; x <= ring; x++)
                for (int y = -ring; y <= ring; y++)
                {
                    if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(y)) != ring) continue;
                    position = SceneSpawner.CalculateWorldPosition(map, origin + new Vector3Int(x, y, 0));
                    anchorCell = map.WorldToCell(position);
                    bool free = true;
                    foreach (var cell in Cells(anchorCell, footprint))
                        if (reserved.Contains(cell) || occupancy.CheckOccupied(cell))
                        {
                            free = false;
                            break;
                        }
                    if (free) return true;
                }
        position = default;
        anchorCell = default;
        return false;
    }

    private static IEnumerable<Vector3Int> Cells(Vector3Int anchor, OccupyWorldObjectSpace footprint)
    {
        for (int x = -footprint.extraTilesToLeft; x <= footprint.extraTilesToRight; x++)
            for (int y = -footprint.extraTilesBelow; y <= footprint.extraTilesAbove; y++)
                yield return anchor + new Vector3Int(x, y, 0);
    }
}
