using System;
using ReactiveUnity;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.Serialization;

/// <summary>
/// Shared ranged weapon data. Owned by nobody: the player and enemies point the
/// same asset at their own <see cref="WeaponWielder"/>.
/// </summary>
[CreateAssetMenu(fileName = "NewRangedWeapon", menuName = "Combat/RangedWeapon")]
[Serializable]
public class RangedWeaponItem : Inventory.Item, Inventory.IInstancedItem<RangedWeaponItem.InstanceData>
{
    [Header("Firing")]
    [SerializeField, FormerlySerializedAs("FireRateShotsPerSec")] private float _fireRateShotsPerSec = 5f;
    [SerializeField, FormerlySerializedAs("ReloadTime")] private float _reloadTime = 3f;
    [SerializeField, FormerlySerializedAs("ClipSize")] private int _clipSize = 1;
    [SerializeField, FormerlySerializedAs("ProjectilePrefab")] private GameObject _projectilePrefab;
    [Tooltip("Multiplies the projectile prefab's speed for this weapon only.")]
    [SerializeField, Min(0.01f), FormerlySerializedAs("ProjectileSpeedMultiplier")] private float _projectileSpeedMultiplier = 1f;

    [Header("Active Reload (player only)")]
    [SerializeField, Range(0f, 1f)] private float _activeReloadTarget = 0.75f;
    [Tooltip("Total success-window width as a fraction of reload duration.")]
    [SerializeField, Range(0.01f, 1f)] private float _activeReloadWindow = 0.1f;

    [Header("Damage")]
    [SerializeField, FormerlySerializedAs("Damage")] private float _damage = 1f;
    [SerializeField, FormerlySerializedAs("KnockbackMode")] private KnockbackMode _knockbackMode = KnockbackMode.None;
    [SerializeField, FormerlySerializedAs("KnockbackForce")] private float _knockbackForce = 0f;

    [Header("Cost")]
    [SerializeField, FormerlySerializedAs("EnergyCost")] private int _energyCost = 0;

    // Linked variants delegate all balance reads; ammo/cooldowns remain per instance.
    protected virtual RangedWeaponItem BalanceSource => null;
    public float FireRateShotsPerSec => BalanceSource != null ? BalanceSource.FireRateShotsPerSec : _fireRateShotsPerSec;
    public float ReloadTime => BalanceSource != null ? BalanceSource.ReloadTime : _reloadTime;
    public float ActiveReloadTarget => BalanceSource != null ? BalanceSource.ActiveReloadTarget : Mathf.Clamp01(_activeReloadTarget);
    public float ActiveReloadWindow => BalanceSource != null ? BalanceSource.ActiveReloadWindow : Mathf.Clamp(_activeReloadWindow, 0.01f, 1f);
    public float ActiveReloadStart => Mathf.Clamp01(ActiveReloadTarget - ActiveReloadWindow * 0.5f);
    public float ActiveReloadEnd => Mathf.Clamp01(ActiveReloadTarget + ActiveReloadWindow * 0.5f);
    public int ClipSize => BalanceSource != null ? BalanceSource.ClipSize : _clipSize;
    public GameObject ProjectilePrefab => BalanceSource != null ? BalanceSource.ProjectilePrefab : _projectilePrefab;
    public float ProjectileSpeedMultiplier => BalanceSource != null ? BalanceSource.ProjectileSpeedMultiplier : _projectileSpeedMultiplier;
    public float Damage => BalanceSource != null ? BalanceSource.Damage : _damage;
    public KnockbackMode KnockbackMode => BalanceSource != null ? BalanceSource.KnockbackMode : _knockbackMode;
    public float KnockbackForce => BalanceSource != null ? BalanceSource.KnockbackForce : _knockbackForce;
    public int EnergyCost => BalanceSource != null ? BalanceSource.EnergyCost : _energyCost;

    [Serializable]
    public class InstanceData : Inventory.ItemInstanceData
    {
        [HideInInspector] public Reactive<bool> IsReloading;
        [HideInInspector] public Reactive<bool> IsCoolingDown;
        [HideInInspector] public float ReloadElapsed;
        [HideInInspector] public float CoolDownElapsed;
        [HideInInspector] public int CurrentClipCount;
        [HideInInspector] public bool ActiveReloadAttempted;

        public void RecordShot()
        {
            IsCoolingDown.Value = true;
            CurrentClipCount--;
            if (CurrentClipCount <= 0)
            {
                ReloadElapsed = 0f;
                ActiveReloadAttempted = false;
                IsReloading.Value = true;
            }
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
