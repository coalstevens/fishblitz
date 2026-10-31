using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Assertions;

/// <summary>
/// Feeds the player's equipped weapon into the shared <see cref="WeaponWielder"/>.
/// Mirrors whatever instance data the inventory owns, so clip state survives slot swaps.
/// </summary>
[RequireComponent(typeof(WeaponWielder))]
public class PlayerWeaponStateBinder : MonoBehaviour
{
    [SerializeField] private Inventory _playerInventory;

    private WeaponWielder _wielder;
    private readonly List<Action> _unsubscribeHooks = new();

    private void OnEnable()
    {
        _wielder = GetComponent<WeaponWielder>();
        Assert.IsNotNull(_playerInventory);
        _unsubscribeHooks.Add(_playerInventory.ActiveItemSlot.OnChange(_ => BindActiveWeapon()));
        _playerInventory.SlotUpdated += OnSlotUpdated;
        BindActiveWeapon();
    }

    private void OnDisable()
    {
        _playerInventory.SlotUpdated -= OnSlotUpdated;
        _wielder.SetWeapon(null, null);

        foreach (Action hook in _unsubscribeHooks)
            hook?.Invoke();

        _unsubscribeHooks.Clear();
    }

    private void OnSlotUpdated(Inventory inventory, int slotNumber)
    {
        if (slotNumber == inventory.ActiveItemSlot.Value)
            BindActiveWeapon();
    }

    private void BindActiveWeapon()
    {
        if (_playerInventory.GetActiveItem() is WedgeBow weapon
            && _playerInventory.GetActiveItemInstanceData() is RangedWeaponItem.InstanceData weaponData)
        {
            // Quantity changes should not cancel an in-progress charge when
            // the equipped item instance itself has not changed.
            if (_wielder.Weapon != weapon || _wielder.WeaponData != weaponData)
                _wielder.SetWeapon(weapon, weaponData);
            return;
        }

        _wielder.SetWeapon(null, null);
    }
}
