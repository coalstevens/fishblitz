using System.Collections.Generic;
using System.Linq;
using UnityEngine.Assertions;
using UnityEngine;

public class ObjectPooling : MonoBehaviour
{
    [SerializeField] private static Logger _logger = new();
    [HideInInspector] public static List<PooledObjectInfo> Pools = new();
    private static Transform _container;

    public class PooledObjectInfo
    {
        public string LookupString;
        public GameObject Prefab;
        public List<GameObject> InactiveObjects = new();
    }

    private void Awake()
    {
        _container = transform;
    }

    public static GameObject SpawnObject(GameObject prefab, Vector2 position, Quaternion rotation)
    {
        PooledObjectInfo pool = Pools.Find(p => p.Prefab == prefab);

        if (pool == null)
        {
            pool = new PooledObjectInfo { LookupString = prefab.name, Prefab = prefab };
            Pools.Add(pool);
        }

        GameObject spawnableObj = pool.InactiveObjects.FirstOrDefault();

        // Scene loads destroy pooled instances while the static list survives; drop
        // those entries before trusting the pool.
        pool.InactiveObjects.RemoveAll(o => o == null);

        if (spawnableObj == null)
        {
            _logger.Info($"Instantiating new {prefab.name} in pool: ");
            Transform parent = _container != null ? _container : null;
            spawnableObj = Instantiate(prefab, position, rotation, parent);
        }
        else
        {
            _logger.Info($"Reusing existing {prefab.name} in pool ");
            spawnableObj.transform.position = position;
            spawnableObj.transform.rotation = rotation;
            pool.InactiveObjects.Remove(spawnableObj);
            spawnableObj.SetActive(true);
        }

        Assert.IsNotNull(spawnableObj);
        return spawnableObj;
    }

    public static void ReturnObjectToPool(GameObject obj)
    {
        if (obj == null)
            return;

        string lookupName = obj.name.Replace("(Clone)", string.Empty);
        PooledObjectInfo pool = Pools.Find(p => p.LookupString == lookupName);
        if (pool == null)
        {
            Debug.LogWarning($"Object {lookupName} not found in pool.");
            return;
        }

        if (pool.InactiveObjects.Contains(obj))
            return;

        pool.InactiveObjects.Add(obj);
        obj.SetActive(false);
    }
}
