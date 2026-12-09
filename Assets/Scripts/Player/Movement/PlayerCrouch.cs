using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.InputSystem;

/// <summary>Posture input only. Crouching grants no projectile protection or invulnerability.</summary>
[RequireComponent(typeof(PlayerInput), typeof(PlayerState))]
public class PlayerCrouch : MonoBehaviour
{
    private InputAction _crouchAction;
    private PlayerInput _inputController;
    private PlayerState _state;
    private WeaponWielder _weaponWielder;

    private void Awake()
    {
        _inputController = GetComponent<PlayerInput>();
        _state = GetComponent<PlayerState>();
        _weaponWielder = GetComponentInChildren<WeaponWielder>();
    }

    private void OnEnable()
    {
        _crouchAction = _inputController.actions["Crouch"];
        Assert.IsNotNull(_crouchAction);
        _crouchAction.started += OnCrouchStarted;
        _crouchAction.canceled += OnCrouchCanceled;
    }

    private void OnDisable()
    {
        if (_crouchAction != null)
        {
            _crouchAction.started -= OnCrouchStarted;
            _crouchAction.canceled -= OnCrouchCanceled;
        }
        StopCrouching();
    }

    private void OnCrouchCanceled(InputAction.CallbackContext context) => StopCrouching();

    private void OnCrouchStarted(InputAction.CallbackContext context)
    {
        if (_state.CanCrouch() && (_weaponWielder == null || !_weaponWielder.IsCharging))
            _state.TransitionTo(PlayerStates.Crouched);
    }

    private void StopCrouching()
    {
        if (_state != null && _state.Current.Value == PlayerStates.Crouched)
            _state.TransitionTo(PlayerStates.Idle);
    }
}
