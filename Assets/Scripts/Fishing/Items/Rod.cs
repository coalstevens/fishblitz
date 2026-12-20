using UnityEngine;

[CreateAssetMenu(fileName = "NewRod", menuName = "Items/Rod")]
public class Rod : Inventory.Item, PlayerEnergyManager.IEnergyDepleting
{
    public const string FishableWaterLayer = "Water_Fishable";

    [SerializeField] private int _energyCost = 2;
    public int EnergyCost => _energyCost;

    // Rods start without a nearby tile target; water/energy commit is checked at touchdown.
    public bool BeginCast(Vector2 direction) => FishingGame.Instance.BeginCast(this, direction);
}
