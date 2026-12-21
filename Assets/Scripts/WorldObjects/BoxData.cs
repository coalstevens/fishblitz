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

    public const int MaxRequests = 6;

    [Header("Requirements")]
    [Tooltip("One to six distinct carried-object types, each with a positive quantity.")]
    public List<RequiredObject> RequiredObjects = new();

    public bool IsValid(out string error)
    {
        if (RequiredObjects == null || RequiredObjects.Count < 1 || RequiredObjects.Count > MaxRequests)
        { error = "Box recipes require 1–6 requested types."; return false; }
        for (int i = 0; i < RequiredObjects.Count; i++)
        {
            var request = RequiredObjects[i];
            if (request == null || request.Type == null || request.Quantity <= 0)
            { error = "Each request needs a type and a positive quantity."; return false; }
            if (request.Type.NSCarry == null)
            { error = "Each requested type needs an NSCarry icon."; return false; }
            for (int j = 0; j < i; j++)
                if (RequiredObjects[j].Type == request.Type)
                { error = "Request types must be unique; combine duplicate quantities."; return false; }
        }
        error = null;
        return true;
    }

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
