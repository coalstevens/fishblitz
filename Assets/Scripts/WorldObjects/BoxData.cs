using System;
using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "BoxData", menuName = "Quest/BoxData")]
public class BoxData : ScriptableObject
{
    public interface IBoxPrize
    {
        void AwardPrize();
    }

    [Header("Requirements")]
    public List<RequiredObject> RequiredObjects = new();

    [Header("Progression")]
    [Tooltip("Completes the saved sawmill repair instead of spawning a prize.")]
    public bool CompletesSawmillRepair;

    [Header("Prize")]
    public GameObject PrizePrefab;
    public Inventory.Item PrizeItem;
    public GameObject PrizePlaceholderPrefab;
    public Vector3 PrizeSpawnOffset;

    [Serializable]
    public class RequiredObject
    {
        public WeightyObjectType Type;
        public int Quantity;
    }
}
