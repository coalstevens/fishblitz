using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

public static class FirewoodHeavyObjectChecks
{
    [MenuItem("Tools/World Objects/Run Heavy Firewood Checks")]
    public static void Run()
    {
        var fixture = new GameObject("Heavy firewood checks", typeof(Grid));
        fixture.hideFlags = HideFlags.HideAndDontSave;
        var inactive = new GameObject("Inactive gameplay fixtures");
        inactive.transform.SetParent(fixture.transform, false);
        inactive.SetActive(false);
        var marker = ScriptableObject.CreateInstance<Tile>();
        var wrongType = ScriptableObject.CreateInstance<WeightyObjectType>();
        try
        {
            var prefab = Resources.Load<GameObject>("WorldObjects/Firewood");
            Check(prefab != null && prefab.GetComponent<IWeighty>() != null, "Heavy firewood prefab missing.");
            Check(prefab.GetComponent<IWeighty>().WeightyObject == FirewoodHeavyObjects.Type, "Firewood type mismatch.");
            Check(prefab.GetComponent<OccupyWorldObjectSpace>() != null, "Firewood must reserve occupancy.");
            Check(FirewoodHeavyObjects.Type.Weight == 1, "Firewood weight changed unexpectedly.");
            var first = FirewoodHeavyObjects.CreateStored(new Vector3(-3, 2, 0));
            var second = FirewoodHeavyObjects.CreateStored(Vector3.zero);
            Check(FirewoodHeavyObjects.IsFirewood(first) && first.Record.PersistentID != second.Record.PersistentID,
                "New pieces need valid types and distinct persistent IDs.");
            var restored = StoredWeightyObjectSaveData.Capture(first).Restore();
            Check(FirewoodHeavyObjects.IsFirewood(restored) && restored.Record.PersistentID == first.Record.PersistentID
                && restored.Record.Position == first.Record.Position, "Carry save round-trip lost firewood identity.");
            Check(!FirewoodHeavyObjects.IsFirewood(null)
                && !FirewoodHeavyObjects.IsFirewood(new StoredWeightyObject(wrongType, first.Record))
                && !FirewoodHeavyObjects.IsFirewood(new StoredWeightyObject(first.Type, null)), "Invalid fuel accepted.");
            var badRecord = FirewoodHeavyObjects.CreateStored(Vector3.zero);
            badRecord.Record.PrefabId = "Dry Log";
            Check(!FirewoodHeavyObjects.IsFirewood(badRecord), "Mismatched world prefab accepted as fuel.");

            foreach (string name in new[] { "WoodStove", "Campfire" })
            {
                var fuelPrefab = Resources.Load<GameObject>("WorldObjects/" + name);
                Check(fuelPrefab.GetComponent<IWeightyObjectReceiver>() != null
                    && fuelPrefab.GetComponent<UseItemInput.IUsableTarget>() != null,
                    name + " must be a carried-use receiver and target.");
                Check(fuelPrefab.GetComponent<IWeightyObjectContainer>() == null, name + " must not fake a storage stack.");
                var instance = UnityEngine.Object.Instantiate(fuelPrefab, inactive.transform);
                Check(!instance.GetComponent<IWeightyObjectReceiver>().TryAddItem(first), "Disabled fire accepted fuel.");
            }
            Check(typeof(IWeightyObjectReceiver).IsAssignableFrom(typeof(IWeightyObjectContainer)),
                "Existing containers must remain receivers.");
            Check(Resources.Load<GameObject>("WorldObjects/FirewoodPile").GetComponent<IWeightyObjectSource>() != null,
                "Pile must permit taking another piece while carrying.");

            var playerFixture = new GameObject("Full hands");
            playerFixture.transform.SetParent(inactive.transform, false);
            // Inactive hierarchy avoids input/strength/scene singleton callbacks.
            var carry = playerFixture.AddComponent<PlayerCarry>();
            carry.CarriedStack.Capacity = 0;
            Check(!carry.TryReceiveWeightyObject(first) && carry.CarriedCount == 0 && !carry.IsCarrying.Value,
                "Full hands must reject a source transfer without mutation.");

            var mapObject = new GameObject("Occupancy", typeof(Tilemap), typeof(TilemapRenderer));
            mapObject.transform.SetParent(fixture.transform, false);
            var map = mapObject.GetComponent<Tilemap>();
            var occupancy = mapObject.AddComponent<WorldObjectOccupancyMap>();
            var serialized = new SerializedObject(occupancy);
            serialized.FindProperty("_marker").objectReferenceValue = marker;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            var origins = new[] { new Vector3(-2, -3, 0), new Vector3(-2, -3, 0), new Vector3(-2, -3, 0) };
            var blocked = map.WorldToCell(origins[0]);
            map.SetTile(blocked, marker);
            Check(FirewoodHeavyObjects.TryPlan(map, occupancy, prefab, origins, out var positions), "Nearby drop planning failed.");
            var cells = new HashSet<Vector3Int>();
            foreach (var position in positions)
            {
                var cell = map.WorldToCell(position);
                Check(cell != blocked && cells.Add(cell) && !occupancy.CheckOccupied(cell),
                    "Drops overlap each other or an occupied cell.");
            }
            Check(map.GetUsedTilesCount() == 1, "Planning must not change occupancy.");
            map.ClearAllTiles();
            Check(!FirewoodHeavyObjects.TryPlan(map, occupancy, prefab, origins, out positions, 0)
                && positions.Count == 0 && map.GetUsedTilesCount() == 0,
                "Insufficient space must reject the entire yield without partial plans/reservations.");
            Debug.Log("Heavy firewood checks passed: assets, unique/saveable records, fuel validation, receiver/source contracts, full-hand rejection and atomic occupancy-safe drop planning. Play Mode still needs successful pickup/fueling, fire states, stump animation and scene/player save-reload.");
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(fixture);
            UnityEngine.Object.DestroyImmediate(marker);
            UnityEngine.Object.DestroyImmediate(wrongType);
        }
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
