using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// Player input adapter: mouse aim, held UseItem to charge, movement state for
/// cone focus, and the usual player action gates.
/// </summary>
public class PlayerAimProvider : MonoBehaviour, IAimProvider
{
    [SerializeField] private float _stationaryVelocityThreshold = 0.01f;

    private PlayerInput _playerInput;
    private InputAction _useItemAction;
    private PlayerMovement _playerMovement;
    private PlayerCarry _playerCarry;
    private PlayerWheelBarrow _playerWheelBarrow;
    private PlayerStateController _stateController;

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

            if (_playerCarry != null && _playerCarry.IsCarrying.Value)
                return false;

            if (_playerWheelBarrow != null && _playerWheelBarrow.IsHoldingWheelBarrow.Value)
                return false;

            if (_stateController != null && !_stateController.PlayerState.Value.CanUseItem())
                return false;

            return true;
        }
    }

    private void Awake()
    {
        _playerInput = GetComponentInParent<PlayerInput>();
        _playerMovement = GetComponentInParent<PlayerMovement>();
        _playerCarry = GetComponentInParent<PlayerCarry>();
        _playerWheelBarrow = GetComponentInParent<PlayerWheelBarrow>();
        _stateController = GetComponentInParent<PlayerStateController>();

        if (_playerInput != null)
            _useItemAction = _playerInput.actions["UseItem"];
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
