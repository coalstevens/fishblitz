using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.InputSystem;

[RequireComponent(typeof(PlayerInput))]
public class PlayerCrouch : MonoBehaviour
{
    private InputAction _crouchAction;

    private void OnEnable()
    {
        PlayerInput _inputController = GetComponent<PlayerInput>();

        _crouchAction = _inputController.actions["Crouch"];
        Assert.IsNotNull(_crouchAction);

        _crouchAction.started += OnCrouchStarted;
        _crouchAction.canceled += OnCrouchCanceled;
    }

    private void OnDisable()
    {
        _crouchAction.started -= OnCrouchStarted;
        _crouchAction.canceled -= OnCrouchCanceled;
    }

    private void OnCrouchCanceled(InputAction.CallbackContext context)
    {
        if (PlayerState.Instance.Current.Value == PlayerStates.Crouched)
        {
            PlayerState.Instance.TransitionTo(PlayerStates.Idle);
            return;
        }
    }

    private void OnCrouchStarted(InputAction.CallbackContext context)
    {
        if (PlayerState.Instance.CanCrouch())
        {
            PlayerState.Instance.TransitionTo(PlayerStates.Crouched);
            return;
        }
    }

}
