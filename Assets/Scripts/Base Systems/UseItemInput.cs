using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerEnergyManager))]
[RequireComponent(typeof(PlayerCarry))]
[RequireComponent(typeof(PlayerCursor))]
[RequireComponent(typeof(PlayerWheelBarrow))]
public class UseItemInput : MonoBehaviour
{
    public interface IUsableTarget
    {
    }

    public interface IUsableOnWorldObject
    {
        /// <summary>
        /// Uses item on the world object under player cursor. Returns false if ignored.
        /// </summary>
        public bool UseOnWorldObject(Inventory.ItemInstanceData instanceData, IUsableTarget interactableWorldObject, Vector3Int cursorLocation);
    }

    public interface IUsableOnTileMap
    {
        /// <summary>
        /// Uses tool on the interactive tilemap under player cursor. Returns false if ignored.
        /// </summary>
        /// ///
        public bool UseOnTileMap(Inventory.ItemInstanceData instanceData, string tilemapLayerName, Vector3Int cursorLocation);
    }

    public interface IUsableWithoutTarget
    {
        /// <returns> True if energy is used </returns>
        public bool UseWithoutTarget(Inventory.ItemInstanceData instanceData);
    }

    public interface IUsableWithSound
    {
        public void PlayHitSound(Inventory.ItemInstanceData instanceData);
    }

    [SerializeField] private Inventory _inventory;
    [SerializeField] private Logger _logger = new();
    private PlayerCursor _playerCursor;
    private PlayerEnergyManager _playerEnergyManager;
    private PlayerCarry _playerCarry;
    private PlayerWheelBarrow _playerWheelBarrow;
    private bool _useItemQueued;
    private Axe _swingAxe;
    private Axe.IUseableWithAxe _axeTarget;
    private float _swingStartedAt;
    private bool _axeImpactApplied;

    [Header("Carried-object throwing")]
    [SerializeField, Min(0.01f)] private float _throwHoldThreshold = 0.2f;
    [Tooltip("Live source for medium-bow focus, damage, speed multiplier and shot cooldown. Reload/ammo are ignored.")]
    [SerializeField] private WedgeBow _throwWeapon;
    [SerializeField] private GameObject _throwProjectile;
    private PlayerInput _input;
    private PlayerState _state;
    private PlayerMovement _movement;
    private PlayerHealth _health;
    private WeaponWielder _wielder;
    private WedgeBowView _throwView;
    private InputAction _useAction;
    private System.Action _unsubscribeState;
    private System.Action _unsubscribeStack;
    private System.Action _unsubscribeHealth;
    private StoredWeightyObject _pressItem;
    private bool _carryPressReserved;
    private bool _carryReleased;
    private bool _throwCharging;
    private float _pressStartedAt;
    private float _throwAngle;
    private float _throwFocusElapsed;
    private float _nextThrowTime;
    private static readonly List<string> INTERACTABLE_TILEMAP_LAYERS = new List<string> { "Water" };

    private void OnEnable()
    {
        _playerEnergyManager = GetComponent<PlayerEnergyManager>();
        _playerCarry = GetComponent<PlayerCarry>();
        _playerCursor = GetComponent<PlayerCursor>();
        _playerWheelBarrow = GetComponent<PlayerWheelBarrow>();

        Assert.IsNotNull(_inventory);
        Assert.IsNotNull(_throwWeapon);
        Assert.IsNotNull(_throwProjectile);
        _input = GetComponent<PlayerInput>();
        _state = GetComponent<PlayerState>();
        _movement = GetComponent<PlayerMovement>();
        _health = GetComponent<PlayerHealth>();
        _wielder = GetComponentInChildren<WeaponWielder>();
        Assert.IsNotNull(_wielder);
        _throwView = _wielder.GetComponent<WedgeBowView>();
        Assert.IsNotNull(_throwView);
        _useAction = _input.actions.FindAction("Player/UseItem", true);
        _useAction.started += OnCarryPressStarted;
        _useAction.canceled += OnCarryPressReleased;
        _unsubscribeState = _state.Current.OnChange(next =>
        {
            if (next != PlayerStates.Axing) CancelAxeSwing();
            if (_pressItem != null && next != PlayerStates.ThrowCharging
                && (_throwCharging || !_state.CanUseItem()))
                CancelCarryUse();
        });
        _unsubscribeHealth = _health.CurrentHealth.OnChange(_ =>
        {
            CancelCarryUse();
            CancelAxeSwing();
        });
        _unsubscribeStack = _playerCarry.CarriedStack.StoredObjects.OnChange(_ =>
        {
            if (_pressItem != null && (_playerCarry.CarriedCount == 0 || _playerCarry.Peek() != _pressItem))
                CancelCarryUse();
        });
    }

    private void OnDisable()
    {
        if (_useAction != null)
        {
            _useAction.started -= OnCarryPressStarted;
            _useAction.canceled -= OnCarryPressReleased;
        }
        _unsubscribeState?.Invoke();
        _unsubscribeStack?.Invoke();
        _unsubscribeHealth?.Invoke();
        CancelCarryUse();
        CancelAxeSwing();
        _useItemQueued = false;
        _carryPressReserved = false;
        _nextThrowTime = 0f;
    }

    private void Update()
    {
        UpdateAxeSwing();
        UpdateCarryUse();
        if (!_useItemQueued) return;
        _useItemQueued = false;

        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;

        PlayerState state = PlayerState.Instance;

        if (state.Current.Value == PlayerStates.Barrowing)
        {
            _playerWheelBarrow.PutDownWheelBarrow();
            return;
        }

        if (!state.CanUseItem()) return;

        IUsableTarget _targetWorldObject = _playerCursor.FindTarget<IUsableTarget>();
        Vector3Int _cursorLocation = _playerCursor.GridPosition;
        string _targetTileMapTag = _playerCursor.FindInteractableTileMapByTags(INTERACTABLE_TILEMAP_LAYERS);

        if (TryUseCarriedObject(_targetWorldObject)) return;
        if (TryUseInventoryItem(_cursorLocation, _targetTileMapTag, _targetWorldObject)) return;
    }

    private void OnUseItem()
    {
        // The whole carrying press belongs to tap/hold, including its final release.
        if (_carryPressReserved || (_playerCarry != null && _playerCarry.IsCarrying.Value)) return;
        _useItemQueued = true;
    }

    private bool CanUseCarriedObject => isActiveAndEnabled && _input.inputIsActive && _useAction.enabled
        && _movement.isActiveAndEnabled && _wielder.isActiveAndEnabled && _health.CurrentHealth.Value > 0f
        && !_playerWheelBarrow.IsHoldingWheelBarrow.Value
        && (_state.Current.Value == PlayerStates.ThrowCharging || _state.CanUseItem())
        && (EventSystem.current == null || !EventSystem.current.IsPointerOverGameObject());

    private void OnCarryPressStarted(InputAction.CallbackContext context)
    {
        CancelCarryUse();
        _carryPressReserved = _playerCarry.IsCarrying.Value;
        if (!_carryPressReserved || !CanUseCarriedObject) return;
        _pressItem = _playerCarry.Peek();
        _pressStartedAt = Time.time;
        _carryReleased = false;
        _useItemQueued = false;
    }

    private void OnCarryPressReleased(InputAction.CallbackContext context)
    {
        if (_pressItem != null) _carryReleased = true;
    }

    private void UpdateCarryUse()
    {
        if (_pressItem == null) return;
        if (!CanUseCarriedObject || _playerCarry.CarriedCount == 0 || _playerCarry.Peek() != _pressItem)
        {
            CancelCarryUse();
            return;
        }
        float held = Time.time - _pressStartedAt;
        if (!_throwCharging && held >= _throwHoldThreshold)
        {
            _wielder.CancelCharge();
            _throwCharging = true;
            _throwAngle = _throwWeapon.WideAngleDegrees;
            _throwFocusElapsed = 0f;
            _state.TransitionTo(PlayerStates.ThrowCharging);
            _throwView.ShowWedge();
        }
        if (_throwCharging)
        {
            if (!TryGetThrowAim(out Vector2 aim))
            {
                CancelCarryUse();
                return;
            }
            _throwView.SetAim(aim);
            // Focus starts only after the hold threshold, not on the initial press.
            float delta = Mathf.Min(Time.deltaTime, Mathf.Max(0f, held - _throwHoldThreshold));
            _throwAngle = _throwWeapon.AdvanceFocus(_throwAngle,
                _movement.CurrentMotion.magnitude <= _throwWeapon.StationaryVelocityThreshold,
                ref _throwFocusElapsed, delta);
            _throwView.UpdateWedge(_throwAngle);
            if (_carryReleased) ThrowCarriedObject(aim);
        }
        else if (_carryReleased)
            TryUseCarriedObject(_playerCursor.FindTarget<IUsableTarget>());

        if (_carryReleased) CancelCarryUse();
    }

    private bool TryGetThrowAim(out Vector2 aim)
    {
        aim = default;
        if (Camera.main == null || Mouse.current == null) return false;
        aim = Camera.main.ScreenToWorldPoint(Mouse.current.position.ReadValue());
        return true;
    }

    private void ThrowCarriedObject(Vector2 aim)
    {
        if (Time.time < _nextThrowTime) return;
        if (Resources.Load<GameObject>("WorldObjects/" + _pressItem.Record.PrefabId) == null)
        {
            Debug.LogError("Cannot throw an object without a restorable world prefab.", this);
            return;
        }
        Vector2 origin = _wielder.FirePoint.position;
        Vector2 direction = aim - origin;
        if (direction.sqrMagnitude < 0.0001f) direction = _playerCursor.InteractDirection;
        float angle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg
            + Random.Range(-_throwAngle * 0.5f, _throwAngle * 0.5f);
        direction = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
        var damage = new Damage(_throwWeapon.Damage, _wielder.Faction,
            _throwWeapon.KnockbackMode, _throwWeapon.KnockbackForce, direction);
        // Start at the hand: an offset spawn could skip a nearby wall entirely.
        Projectile projectile = ProjectileEmitter.Fire(_throwProjectile, origin, direction, damage,
            _throwWeapon.ProjectileSpeedMultiplier);
        if (projectile == null) return;
        var payload = projectile.GetComponent<ThrownObjectPayload>();
        Assert.IsNotNull(payload);
        payload.Initialize(_playerCarry.Pop());
        _nextThrowTime = Time.time + 1f / _throwWeapon.FireRateShotsPerSec;
    }

    public void CancelCarryUse()
    {
        _pressItem = null;
        _carryReleased = false;
        if (_throwCharging) _throwView.HideWedge();
        _throwCharging = false;
        if (_state != null && _state.Current.Value == PlayerStates.ThrowCharging)
            _state.TransitionTo(PlayerStates.Idle);
    }

    private bool TryUseCarriedObject(IUsableTarget targetWorldObject)
    {
        _logger.Info("Trying to use carried object");
        if (!_playerCarry.IsCarrying.Value)
            return false;

        if (targetWorldObject is IWeightyObjectContainer container)
        {
            if (container.TryAddItem(_playerCarry.Peek()))
                _playerCarry.Pop();
            else
                _logger.Info("Container rejected item");
            return true;
        }

        _playerCarry.PutDown();
        return true;
    }

    private bool TryUseInventoryItem(Vector3Int cursorLocation, string targetTilemapTag, IUsableTarget targetWorldObject)
    {
        _logger.Info("Trying to use inventory item");
        Inventory.Item _activeItem = _inventory.GetActiveItem();
        Inventory.ItemInstanceData _activeItemInstanceData = _inventory.GetActiveItemInstanceData();

        if (_activeItem == null)
        {
            _logger.Info("Active item is null");
            return false;
        }

        if (!_playerEnergyManager.IsSufficientEnergyAvailable(_activeItem as PlayerEnergyManager.IEnergyDepleting)) return true;
        if (_activeItem is Axe axe)
        {
            _swingAxe = axe;
            _axeTarget = targetWorldObject as Axe.IUseableWithAxe;
            _axeImpactApplied = false;
            _swingStartedAt = Time.time;
            _state.TransitionTo(PlayerStates.Axing);
            return true;
        }
        if (TryUseItemOnWorldObject(_activeItem, _activeItemInstanceData, cursorLocation, targetWorldObject)) return true;
        if (TryUseItemOnTileMap(_activeItem, _activeItemInstanceData, targetTilemapTag, cursorLocation)) return true;
        if (TryUseItemWithoutTarget(_activeItem, _activeItemInstanceData)) return true;
        return false;
    }

    private void UpdateAxeSwing()
    {
        if (_swingAxe == null) return;
        if (_state.Current.Value != PlayerStates.Axing || !_input.inputIsActive
            || !_useAction.enabled || !_movement.isActiveAndEnabled || _health.CurrentHealth.Value <= 0f)
        {
            CancelAxeSwing();
            return;
        }

        float elapsed = Time.time - _swingStartedAt;
        if (!_axeImpactApplied && elapsed >= Axe.ImpactTime)
        {
            _axeImpactApplied = true;
            // Interfaces bypass Unity's destroyed-object null check. Lock the original
            // target for this swing; never retarget during windup.
            if (_axeTarget is Component target && target != null && target.gameObject.activeInHierarchy
                && _playerEnergyManager.IsSufficientEnergyAvailable(_swingAxe))
            {
                Axe axe = _swingAxe;
                Axe.IUseableWithAxe hit = _axeTarget;
                _playerEnergyManager.DepleteEnergy(axe.EnergyCost);
                axe.PlayHitSound();
                hit.OnUseAxe();
            }
        }
        if (_swingAxe != null && elapsed >= Axe.SwingDuration) CancelAxeSwing();
    }

    private void CancelAxeSwing()
    {
        bool wasSwinging = _swingAxe != null;
        _swingAxe = null;
        _axeTarget = null;
        _axeImpactApplied = false;
        if (wasSwinging && _state != null && _state.Current.Value == PlayerStates.Axing)
            _state.TransitionTo(PlayerStates.Idle);
    }

    private bool TryUseItemOnWorldObject(Inventory.Item item, Inventory.ItemInstanceData instanceData, Vector3Int cursorLocation, IUsableTarget interactableWorldObject)
    {
        _logger.Info("Trying to use item on world object");
        if (interactableWorldObject != null)
        {
            if (item is IUsableOnWorldObject)
            {
                if (((IUsableOnWorldObject)item).UseOnWorldObject(instanceData, interactableWorldObject, cursorLocation))
                {
                    DepleteUseEnergy(item, instanceData);
                    PlayHitSound(item, instanceData);
                    return true;
                }
            }
        }
        return false;
    }

    private bool TryUseItemOnTileMap(Inventory.Item item, Inventory.ItemInstanceData instanceData, string tilemapLayerName, Vector3Int cursorLocation)
    {
        _logger.Info("Trying to use item on tilemap");
        if (item is IUsableOnTileMap)
        {
            if (((IUsableOnTileMap)item).UseOnTileMap(instanceData, tilemapLayerName, cursorLocation))
            {
                DepleteUseEnergy(item, instanceData);
                PlayHitSound(item, instanceData);
                return true;
            }
        }
        return false;
    }

    private bool TryUseItemWithoutTarget(Inventory.Item item, Inventory.ItemInstanceData instanceData)
    {
        _logger.Info("Trying to use item without target");
        if (item is IUsableWithoutTarget)
        {
            if (((IUsableWithoutTarget)item).UseWithoutTarget(instanceData))
            {
                DepleteUseEnergy(item, instanceData);
                return true;
            }
        }
        return false;
    }

    private void PlayHitSound(Inventory.Item item, Inventory.ItemInstanceData instanceData)
    {
        if (item is IUsableWithSound)
            ((IUsableWithSound)item).PlayHitSound(instanceData);
    }

    private void DepleteUseEnergy(Inventory.Item activeItem, Inventory.ItemInstanceData instanceData)
    {
        if (activeItem is PlayerEnergyManager.IEnergyDepleting)
            _playerEnergyManager.DepleteEnergy(((PlayerEnergyManager.IEnergyDepleting)activeItem).EnergyCost);
    }
}
