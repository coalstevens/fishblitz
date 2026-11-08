using System;
using ReactiveUnity;
using UnityEngine;
using UnityEngine.Assertions;

/// <summary>
/// Shared ranged weapon data. Owned by nobody: the player and enemies point the
/// same asset at their own <see cref="WeaponWielder"/>.
/// </summary>
[CreateAssetMenu(fileName = "NewRangedWeapon", menuName = "Combat/RangedWeapon")]
[Serializable]
public class RangedWeaponItem : Inventory.Item, Inventory.IInstancedItem<RangedWeaponItem.InstanceData>
{
    [Header("Firing")]
    public float FireRateShotsPerSec = 5f;
    public float ReloadTime = 3f;
    public int ClipSize = 1;
    public GameObject ProjectilePrefab;
    [Tooltip("Multiplies the projectile prefab's speed for this weapon only.")]
    [Min(0.01f)] public float ProjectileSpeedMultiplier = 1f;

    [Header("Damage")]
    public float Damage = 1f;
    public KnockbackMode KnockbackMode = KnockbackMode.None;
    public float KnockbackForce = 0f;

    [Header("Cost")]
    public int EnergyCost = 0;

    [Serializable]
    public class InstanceData : Inventory.ItemInstanceData
    {
        [HideInInspector] public Reactive<bool> IsReloading;
        [HideInInspector] public Reactive<bool> IsCoolingDown;
        [HideInInspector] public float ReloadElapsed;
        [HideInInspector] public float CoolDownElapsed;
        [HideInInspector] public int CurrentClipCount;

        public void RecordShot()
        {
            IsCoolingDown.Value = true;
            CurrentClipCount--;
            if (CurrentClipCount <= 0)
                IsReloading.Value = true;
        }
    }

    public InstanceData CreateInstanceData()
    {
        return new InstanceData
        {
            IsReloading = new Reactive<bool>(false),
            IsCoolingDown = new Reactive<bool>(false),
            ReloadElapsed = 0f,
            CoolDownElapsed = 0f,
            CurrentClipCount = ClipSize
        };
    }

    private void OnEnable()
    {
        Assert.IsTrue(ClipSize > 0);
        Assert.IsTrue(FireRateShotsPerSec > 0);
        Assert.IsNotNull(ProjectilePrefab);
    }
}
