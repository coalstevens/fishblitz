using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(PlayerInput), typeof(PlayerState), typeof(Rigidbody2D))]
public class PlayerCrouch : MonoBehaviour, IProjectileProtection
{
    private InputAction _crouchAction;
    private PlayerInput _inputController;
    private PlayerState _state;
    private Rigidbody2D _body;
    private WeaponWielder _weaponWielder;

    private void Awake()
    {
        _inputController = GetComponent<PlayerInput>();
        _state = GetComponent<PlayerState>();
        _body = GetComponent<Rigidbody2D>();
        TryGetComponent(out _weaponWielder);
    }

    private void OnEnable()
    {
        _crouchAction = _inputController.actions["Crouch"];
        Assert.IsNotNull(_crouchAction);

        _crouchAction.started += OnCrouchStarted;
        _crouchAction.canceled += OnCrouchCanceled;
    }

    /// <summary>
    /// Presentation hint: nearby cover protects against every visible archer targeting us.
    /// Not invulnerability; actual arrows still use their own trajectory at impact.
    /// </summary>
    public bool HasCoverProtection
    {
        get
        {
            if (!CanUseCover)
                return false;

            bool hasThreat = false;
            var physicsScene = gameObject.scene.GetPhysicsScene2D();
            foreach (FactionMember member in FactionMember.All)
            {
                if (member == null || !member.isActiveAndEnabled
                    || member.gameObject.scene.GetPhysicsScene2D() != physicsScene
                    || !member.TryGetComponent<EnemyAimProvider>(out var aim)
                    || !aim.isActiveAndEnabled || !aim.HasVisualContact
                    || aim.Target == null || aim.Target.gameObject != gameObject
                    || !member.TryGetComponent<WeaponWielder>(out var weapon)
                    || !weapon.isActiveAndEnabled)
                    continue;

                hasThreat = true;
                if (!IsProtectedFromProjectile(weapon.FirePoint.position, _body.position))
                    return false;
            }
            return hasThreat;
        }
    }

    private bool CanUseCover => isActiveAndEnabled && _state.Current.Value == PlayerStates.Crouched
        && (_weaponWielder == null || !_weaponWielder.IsCharging);

    public bool IsProtectedFromProjectile(Vector2 shotOrigin, Vector2 shotPosition)
    {
        return CanUseCover && CoverObject.IsProtected(gameObject.scene.GetPhysicsScene2D(), shotOrigin,
                shotPosition, _body.position);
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

    private void OnCrouchCanceled(InputAction.CallbackContext context)
    {
        StopCrouching();
    }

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
