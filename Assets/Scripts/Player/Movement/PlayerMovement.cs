using System;
using System.Collections.Generic;
using ReactiveUnity;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.InputSystem;

public enum CompassDirection
{
    North,
    South,
    West,
    East,
    NorthEast,
    NorthWest,
    SouthEast,
    SouthWest,
}

[RequireComponent(typeof(Rigidbody2D), typeof(PlayerSceneData), typeof(PlayerStrength))]
[RequireComponent(typeof(PlayerWheelBarrow), typeof(PlayerCarry), typeof(PlayerInput))]
[RequireComponent(typeof(PlayerHealth))]
[RequireComponent(typeof(PlayerState), typeof(PhysicsMovementMotor2D))]
public class PlayerMovement : MonoBehaviour
{
    private static PlayerMovement _instance;

    public static PlayerMovement Instance
    {
        get
        {
            if (_instance == null)
                Debug.LogError("This object does not exist");
            return _instance;
        }
    }

    [SerializeField] private PlayerMovementData _movementData;

    public float CurrentDriveForce => _currentDriveForce;
    public float CurrentBrakingForce => _currentBrakingForce;
    public float CurrentMaxMoveSpeed => _currentMaxMoveSpeed;

    private float _currentDriveForce;
    private float _currentBrakingForce;
    private float _currentMaxMoveSpeed;
    private bool _movementParametersDirty = true;
    private readonly List<Action> _unsubscribeHooks = new();

    public Reactive<CompassDirection> Direction = new(CompassDirection.SouthEast);
    public Vector2 CurrentMotion => _currentMotion;

    private PlayerSceneData _sceneData;
    private PlayerWheelBarrow _wheelBarrow;
    private PlayerCarry _playerCarry;
    private PlayerStrength _strength;
    private PlayerState _stateController;
    private PhysicsMovementMotor2D _motor;

    private Vector2 _currentMotion;
    private PlayerInput _playerInput;
    private PlayerHealth _health;
    private InputAction _diveAction;
    private Vector2 _diveDirection;
    private float _diveRemaining;
    private float _nextDiveTime;

    public bool IsDiving => isActiveAndEnabled && _stateController != null
        && _stateController.Current.Value == PlayerStates.Diving;

    private bool HasMovementInput => _currentMotion.sqrMagnitude > 0f;
    private bool CanMove => _stateController.CanMove();

    private void Awake()
    {
        _instance = this;
        Assert.IsNotNull(_movementData);
        _movementData.ValidateConfiguration();

        _sceneData = GetComponent<PlayerSceneData>();
        _wheelBarrow = GetComponent<PlayerWheelBarrow>();
        _playerCarry = GetComponent<PlayerCarry>();
        _strength = GetComponent<PlayerStrength>();
        _stateController = GetComponent<PlayerState>();
        _motor = GetComponent<PhysicsMovementMotor2D>();
        _playerInput = GetComponent<PlayerInput>();
        _health = GetComponent<PlayerHealth>();
        _diveAction = _playerInput.actions.FindAction("Player/Dive");
        Assert.IsNotNull(_diveAction);
        // Safe before other components finish initializing; load-dependent tuning follows in FixedUpdate.
        _motor.Configure(_movementData.Walking);
    }

    private void OnEnable()
    {
        _diveAction.started += OnDiveStarted;
        _unsubscribeHooks.Add(() => _diveAction.started -= OnDiveStarted);
        _movementData.ConfigurationChanged += InvalidateMovementParameters;
        _unsubscribeHooks.Add(() => _movementData.ConfigurationChanged -= InvalidateMovementParameters);
        _unsubscribeHooks.Add(_wheelBarrow.IsHoldingWheelBarrow.OnChange(_ => InvalidateMovementParameters()));
        _unsubscribeHooks.Add(_playerCarry.CarriedStack.StoredObjects.OnChange(_ => InvalidateMovementParameters()));
        _unsubscribeHooks.Add(_wheelBarrow.WheelBarrowStack.StoredObjects.OnChange(_ => InvalidateMovementParameters()));
        _unsubscribeHooks.Add(_playerCarry.CarriedStack.ReactiveCapacity.OnChange(_ => InvalidateMovementParameters()));
        _unsubscribeHooks.Add(_wheelBarrow.WheelBarrowStack.ReactiveCapacity.OnChange(_ => InvalidateMovementParameters()));
        _unsubscribeHooks.Add(_strength.ReactiveCarryingPenaltyScale.OnChange(_ => InvalidateMovementParameters()));
        InvalidateMovementParameters();
    }

    private void InvalidateMovementParameters()
    {
        _movementParametersDirty = true;
    }

    private void Start()
    {
        if (!PlayerSceneData.HasPendingSpawn)
            return;

        transform.position = PlayerSceneData.PendingSpawnPosition;
        _sceneData.SceneSpawnPosition = PlayerSceneData.PendingSpawnPosition;
        PlayerSceneData.HasPendingSpawn = false;
    }

    private void Update()
    {
        if (IsDiving && (!_playerInput.inputIsActive || !_diveAction.enabled || _health.CurrentHealth.Value <= 0f))
            CancelDive();

        bool canMove = CanMove;
        _stateController.SetRunning(canMove && HasMovementInput);

        if (canMove)
            UpdateFacingDirection();
    }

    private void FixedUpdate()
    {
        if (_movementParametersDirty)
        {
            UpdateMovementParameters();
            _movementParametersDirty = false;
        }

        if (IsDiving)
        {
            if (_diveRemaining > 0f)
            {
                _diveRemaining -= Time.fixedDeltaTime;
                _motor.Drive(_diveDirection * _movementData.DiveSpeed, _movementData.DiveForce);
                return;
            }
            CancelDive();
        }

        // Braking stops intentional movement without cancelling external physics.
        if (!CanMove || !HasMovementInput)
        {
            _motor.Drive(Vector2.zero);
            return;
        }

        Vector2 desiredVelocity = _currentMotion.normalized * _currentMaxMoveSpeed;
        _motor.Drive(desiredVelocity);
    }

    private void OnDisable()
    {
        foreach (var unsubscribe in _unsubscribeHooks)
            unsubscribe();
        _unsubscribeHooks.Clear();
        ResetDive();
        _currentMotion = Vector2.zero;
        // Replace any unconsumed drive request with data-owned braking.
        _motor.Drive(Vector2.zero);
    }

    public void OnMove(InputValue value)
    {
        _currentMotion = value.Get<Vector2>();
    }

    /// <summary>Immediate stop for resets/tutorials; ordinary stops use motor braking.</summary>
    public void StopMovement()
    {
        ResetDive();
        _currentMotion = Vector2.zero;
        _motor.HardStop();
        _stateController.SetRunning(false);
    }

    private void OnDiveStarted(InputAction.CallbackContext context)
    {
        TryStartDive();
    }

    public bool TryStartDive()
    {
        if (!isActiveAndEnabled || !_playerInput.inputIsActive || !_diveAction.enabled
            || !_stateController.CanDive() || Time.time < _nextDiveTime || _health.CurrentHealth.Value <= 0f
            || _wheelBarrow.IsHoldingWheelBarrow.Value)
            return false;

        _diveDirection = HasMovementInput ? _currentMotion.normalized : Direction.Value switch
        {
            CompassDirection.North => Vector2.up,
            CompassDirection.South => Vector2.down,
            CompassDirection.West => Vector2.left,
            CompassDirection.East => Vector2.right,
            CompassDirection.NorthEast => new Vector2(1f, 1f).normalized,
            CompassDirection.NorthWest => new Vector2(-1f, 1f).normalized,
            CompassDirection.SouthWest => new Vector2(-1f, -1f).normalized,
            _ => new Vector2(1f, -1f).normalized
        };
        _diveRemaining = _movementData.DiveDuration;
        _nextDiveTime = Time.time + _movementData.DiveDuration + _movementData.DiveCooldown;
        Direction.Value = GetInputDirection(_diveDirection, Direction.Value);
        _stateController.SetRunning(false);
        _stateController.TransitionTo(PlayerStates.Diving);
        return true;
    }

    private void CancelDive()
    {
        _diveRemaining = 0f;
        if (_stateController != null && _stateController.Current.Value == PlayerStates.Diving)
            _stateController.TransitionTo(PlayerStates.Idle);
    }

    /// <summary>Clear transient dive/protection/cooldown on reset or disable.</summary>
    public void ResetDive()
    {
        CancelDive();
        _nextDiveTime = 0f;
    }

    private void UpdateFacingDirection()
    {
        if (HasMovementInput)
        {
            Direction.Value = GetInputDirection(_currentMotion, Direction.Value);
            return;
        }

        if (_stateController.Current.Value is PlayerStates.BowCharging or PlayerStates.ThrowCharging)
        {
            Vector3 mouseWorld = Camera.main.ScreenToWorldPoint(Mouse.current.position.ReadValue());
            Direction.Value = mouseWorld.x > transform.position.x
                ? CompassDirection.SouthEast
                : CompassDirection.SouthWest;
        }
    }

    private static CompassDirection GetInputDirection(Vector2 input, CompassDirection fallback)
    {
        return (input.x, input.y) switch
        {
            (> 0f, > 0f) => CompassDirection.NorthEast,
            (> 0f, < 0f) => CompassDirection.SouthEast,
            (< 0f, > 0f) => CompassDirection.NorthWest,
            (< 0f, < 0f) => CompassDirection.SouthWest,
            (> 0f, _) => CompassDirection.East,
            (< 0f, _) => CompassDirection.West,
            (_, > 0f) => CompassDirection.North,
            (_, < 0f) => CompassDirection.South,
            _ => fallback
        };
    }

    private void UpdateMovementParameters()
    {
        bool usingWheelbarrow = _wheelBarrow.IsHoldingWheelBarrow.Value;
        WeightyObjectStack stack = usingWheelbarrow ? _wheelBarrow.WheelBarrowStack : _playerCarry.CarriedStack;
        float baseSpeed = usingWheelbarrow ? _movementData.WheelbarrowMoveSpeed : _movementData.DefaultMoveSpeed;
        PhysicsMovementSettings settings = usingWheelbarrow ? _movementData.Wheelbarrow : _movementData.Walking;
        float fullLoadSpeedMultiplier = usingWheelbarrow
            ? _movementData.FullWheelbarrowSpeedMultiplier
            : _movementData.FullLoadSpeedMultiplier;
        float fullLoadForceMultiplier = usingWheelbarrow
            ? _movementData.FullWheelbarrowForceMultiplier
            : _movementData.FullLoadForceMultiplier;

        float load = PlayerMovementData.GetLoadFraction(stack.CurrentWeight, stack.Capacity);
        float penaltyScale = _strength.CarryingPenaltyScale;

        _currentMaxMoveSpeed = baseSpeed * PlayerMovementData.GetLoadMultiplier(load, fullLoadSpeedMultiplier, penaltyScale);
        settings.DriveForce *= PlayerMovementData.GetLoadMultiplier(load, fullLoadForceMultiplier, penaltyScale);
        _currentDriveForce = settings.DriveForce;
        _currentBrakingForce = settings.BrakingForce;
        _motor.Configure(settings);
    }
}
