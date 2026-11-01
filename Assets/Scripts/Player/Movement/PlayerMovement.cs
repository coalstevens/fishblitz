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
[RequireComponent(typeof(PlayerWheelBarrow), typeof(PlayerCarry))]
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
        // Safe before other components finish initializing; load-dependent tuning follows in FixedUpdate.
        _motor.Configure(_movementData.Walking);
    }

    private void OnEnable()
    {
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
        _currentMotion = Vector2.zero;
        _motor.HardStop();
        _stateController.SetRunning(false);
    }

    private void UpdateFacingDirection()
    {
        if (HasMovementInput)
        {
            Direction.Value = GetInputDirection(_currentMotion, Direction.Value);
            return;
        }

        if (_stateController.Current.Value == PlayerStates.BowCharging)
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
