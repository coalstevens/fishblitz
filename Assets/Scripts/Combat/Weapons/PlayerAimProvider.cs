using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// Player input adapter: mouse aim, held UseItem to charge, movement state for
/// cone focus, and the usual player action gates.
/// </summary>
[RequireComponent(typeof(Reloader))]
public class PlayerAimProvider : MonoBehaviour, IAimProvider
{
    [SerializeField] private float _stationaryVelocityThreshold = 0.01f;

    private PlayerInput _playerInput;
    private InputAction _useItemAction;
    private Reloader _reloader;
    private PlayerMovement _playerMovement;
    private PlayerCarry _playerCarry;
    private PlayerWheelBarrow _playerWheelBarrow;
    private PlayerState _stateController;
    private PlayerHealth _health;
    private WeaponWielder _wielder;
    private bool _requiresRelease;

    private bool HandsOccupied =>
        (_playerCarry != null && _playerCarry.IsCarrying.Value)
        || (_playerWheelBarrow != null && _playerWheelBarrow.IsHoldingWheelBarrow.Value);

    public bool WantsToAttack
    {
        get
        {
            if (_useItemAction == null)
                return false;

            return _useItemAction.IsPressed();
        }
    }

    public bool IsStationary
    {
        get
        {
            if (_playerMovement == null)
                return true;

            return _playerMovement.CurrentMotion.magnitude <= _stationaryVelocityThreshold;
        }
    }

    public bool CanUseWeapon
    {
        get
        {
            if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
                return false;

            if (HandsOccupied)
            {
                _requiresRelease = true;
                return false;
            }

            if (_requiresRelease)
                return false;

            // BowCharging blocks starting other items, not continuing this bow.
            if (_stateController != null && !_stateController.IsBowCharging()
                && !_stateController.CanUseItem())
                return false;

            return true;
        }
    }

    private void Awake()
    {
        _reloader = GetComponent<Reloader>();
        _playerInput = GetComponentInParent<PlayerInput>();
        _playerMovement = GetComponentInParent<PlayerMovement>();
        _playerCarry = GetComponentInParent<PlayerCarry>();
        _playerWheelBarrow = GetComponentInParent<PlayerWheelBarrow>();
        _stateController = GetComponentInParent<PlayerState>();
        _health = GetComponentInParent<PlayerHealth>();
        TryGetComponent(out _wielder);

        if (_playerInput != null)
        {
            _useItemAction = _playerInput.actions["UseItem"];
        }
    }

    private void OnEnable()
    {
        _requiresRelease = HandsOccupied;
        if (_health != null) _health.HitTaken += OnHitTaken;
        if (_useItemAction == null) return;
        _useItemAction.started += OnUseStarted;
        _useItemAction.canceled += OnUseCanceled;
    }

    private void OnDisable()
    {
        if (_health != null) _health.HitTaken -= OnHitTaken;
        if (_useItemAction == null) return;
        _useItemAction.started -= OnUseStarted;
        _useItemAction.canceled -= OnUseCanceled;
    }

    private void OnHitTaken()
    {
        // Movement-enabled bows may charge while Idle, so a state reset alone is insufficient.
        _requiresRelease = true; // Canceled edge or a fresh press clears this reservation.
        if (_wielder != null) _wielder.CancelCharge();
    }

    private void OnUseStarted(InputAction.CallbackContext context)
    {
        // Input callbacks precede UseItemInput.Update's putdown. Remember that
        // this press began with full hands even if it puts down the last item.
        _requiresRelease = HandsOccupied;
        var data = _reloader.ActiveWeaponData.Value;
        if (data != null && data.IsReloading.Value && CanUseWeapon)
        {
            // Reserve this press for active reload, even after instant completion.
            // Release and press again before charging the next shot.
            _reloader.TryActiveReload();
            _requiresRelease = true;
        }
    }

    private void OnUseCanceled(InputAction.CallbackContext context)
    {
        _requiresRelease = false;
    }

    public bool TryGetAimPoint(out Vector2 worldPoint)
    {
        worldPoint = default;

        Camera camera = Camera.main;
        if (camera == null || Mouse.current == null)
            return false;

        worldPoint = camera.ScreenToWorldPoint(Mouse.current.position.ReadValue());
        return true;
    }
}
