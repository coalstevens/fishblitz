using ReactiveUnity;
using UnityEngine;

public class Reloader : MonoBehaviour
{
    [HideInInspector] public Reactive<RangedWeaponItem> ActiveWeapon = new Reactive<RangedWeaponItem>(null);
    [HideInInspector] public Reactive<RangedWeaponItem.InstanceData> ActiveWeaponData = new Reactive<RangedWeaponItem.InstanceData>(null);
    public float CoolDownTime
    {
        get
        {
            if (ActiveWeapon.Value == null)
                return 0f;
            return 1f / ActiveWeapon.Value.FireRateShotsPerSec;
        }
    }

    public void SetActiveWeapon(RangedWeaponItem weapon, RangedWeaponItem.InstanceData weaponData)
    {
        ActiveWeapon.Value = weapon;
        ActiveWeaponData.Value = weaponData;
    }

    private void FixedUpdate()
    {
        if (ActiveWeapon.Value == null || ActiveWeaponData.Value == null)
            return;

        if (!ActiveWeaponData.Value.IsReloading.Value && !ActiveWeaponData.Value.IsCoolingDown.Value)
            return;

        if (ActiveWeaponData.Value.IsReloading.Value)
            UpdateReloading();

        if (ActiveWeaponData.Value.IsCoolingDown.Value)
            UpdateCooldown();
    }

    private void UpdateReloading()
    {
        ActiveWeaponData.Value.ReloadElapsed += Time.fixedDeltaTime;
        if (ActiveWeaponData.Value.ReloadElapsed >= ActiveWeapon.Value.ReloadTime)
            CompleteReload();
    }

    // Called only by the player input adapter; AI keeps ordinary timed reloads.
    public bool TryActiveReload()
    {
        var weapon = ActiveWeapon.Value;
        var data = ActiveWeaponData.Value;
        if (weapon == null || data == null || !data.IsReloading.Value || data.ActiveReloadAttempted)
            return false;

        data.ActiveReloadAttempted = true;
        float progress = data.ReloadElapsed / Mathf.Max(0.0001f, weapon.ReloadTime);
        if (progress < weapon.ActiveReloadStart || progress > weapon.ActiveReloadEnd)
            return false;

        CompleteReload();
        return true;
    }

    private void CompleteReload()
    {
        var data = ActiveWeaponData.Value;
        data.ReloadElapsed = 0f;
        data.CurrentClipCount = ActiveWeapon.Value.ClipSize;
        data.IsReloading.Value = false;
    }

    private void UpdateCooldown()
    {
        ActiveWeaponData.Value.CoolDownElapsed += Time.fixedDeltaTime;
        if (ActiveWeaponData.Value.CoolDownElapsed >= CoolDownTime)
        {
            ActiveWeaponData.Value.CoolDownElapsed = 0;
            ActiveWeaponData.Value.IsCoolingDown.Value = false;
        }
    }
}
