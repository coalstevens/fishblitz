using System;
using System.Collections.Generic;
using UnityEngine;

public class FishType : MonoBehaviour
{
    public List<SceneReference> CatchableScenes;

    public bool IsCatchableIn(string sceneName)
    {
        foreach (var scene in CatchableScenes)
            if (scene.SceneName == sceneName)
                return true;
        return false;
    }

    public WeightyObjectType CaughtObject;
    public string CaughtPrefabId;

    public bool HasValidHeavyCatch()
    {
        if (CaughtObject == null || CaughtObject.Weight <= 0 || CaughtObject.NSCarry == null
            || string.IsNullOrEmpty(CaughtPrefabId)) return false;
        var prefab = Resources.Load<GameObject>("WorldObjects/" + CaughtPrefabId);
        return prefab != null && prefab.TryGetComponent<IWeighty>(out var weighty)
            && weighty.WeightyObject == CaughtObject && weighty.PrefabId == CaughtPrefabId;
    }

    public StoredWeightyObject CreateCatch(Vector3 position)
    {
        return new StoredWeightyObject(CaughtObject, new SceneObjectRecord
        {
            PrefabId = CaughtPrefabId,
            PersistentID = Guid.NewGuid().ToString(),
            Position = position
        });
    }
    [SerializeField] public List<GameClock.Seasons> SpawnableSeasons = new();
    [SerializeField] public List<GameClock.DayPeriods> SpawnablePeriods = new();

}
