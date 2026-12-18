using System;
using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Canonical heavy-log types and new world records; drying belongs to WoodRack.StateData.</summary>
public static class LogHeavyObjects
{
    public const string WetPrefabId = "Wet Log";
    public const string DryPrefabId = "Dry Log";
    public static WeightyObjectType WetType => Resources.Load<WeightyObjectType>("WeightyObjects/" + WetPrefabId);
    public static WeightyObjectType DryType => Resources.Load<WeightyObjectType>("WeightyObjects/" + DryPrefabId);

    public static bool IsWet(StoredWeightyObject item) => Matches(item, WetType, WetPrefabId);
    public static bool IsDry(StoredWeightyObject item) => Matches(item, DryType, DryPrefabId);
    public static bool IsLog(StoredWeightyObject item) => IsWet(item) || IsDry(item);

    private static bool Matches(StoredWeightyObject item, WeightyObjectType type, string prefabId) =>
        type != null && item != null && item.Type == type && item.Record != null
        && item.Record.PrefabId == prefabId && !string.IsNullOrEmpty(item.Record.PersistentID);

    public static StoredWeightyObject CreateStored(bool wet, Vector3 position)
    {
        var type = wet ? WetType : DryType;
        Assert.IsNotNull(type);
        return new StoredWeightyObject(type, new SceneObjectRecord
        {
            PrefabId = wet ? WetPrefabId : DryPrefabId,
            PersistentID = Guid.NewGuid().ToString(),
            Position = position,
            StateJson = null
        });
    }

}
