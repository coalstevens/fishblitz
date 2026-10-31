using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.InputSystem;

[DisallowMultipleComponent]
public class MovementTooltipLesson : TooltipLesson
{
    [SerializeField, Min(0f)] private float _movementIdleDelay = 10f;
    [SerializeField, Min(0.01f)] private float _movementDismissDistance = 2f;

    [System.Flags]
    public enum Trigger { None = 0, ArrowKey = 1, Inactivity = 2 }

    public float IdleDelay => _movementIdleDelay;
    public float DismissDistance => _movementDismissDistance;
    public Trigger RequestTrigger { get; private set; }
    public override string ShowReason => RequestTrigger.ToString();

    public override TooltipId Id => TooltipId.Movement;
    public override bool WantsToShow => !IsComplete && _requested && _canMove;

    private PlayerMovement _playerMovement;
    private Vector2 _previousPlayerPosition;
    private float _idleTime;
    private float _distanceTravelled;
    private bool _requested;
    private bool _canMove;

    private void Awake()
    {
        _playerMovement = GetComponentInParent<PlayerMovement>();
        Assert.IsNotNull(_playerMovement, "MovementTooltipLesson requires a PlayerMovement on a parent.");
    }

    private void OnEnable()
    {
        ResetProgress();
    }

    public override void Tick(float deltaTime)
    {
        Vector2 position = _playerMovement.transform.position;
        float distance = Vector2.Distance(position, _previousPlayerPosition);
        _previousPlayerPosition = position;

        // Keep the position baseline current while paused, without accepting tutorial input.
        if (deltaTime <= 0f || IsComplete)
            return;

        PlayerStateController stateController = PlayerStateController.Instance;
        _canMove = stateController != null && stateController.PlayerState.Value.CanMove();
        if (!_canMove)
        {
            _idleTime = 0f;
            return;
        }

        _idleTime = distance > 0.001f ? 0f : _idleTime + deltaTime;

        if (_playerMovement.CurrentMotion.sqrMagnitude > 0f)
        {
            _distanceTravelled += distance;
            if (_distanceTravelled >= _movementDismissDistance)
            {
                IsComplete = true;
                _requested = false;
                return;
            }
        }

        Keyboard keyboard = Keyboard.current;
        bool pressedArrow = keyboard != null && (keyboard.upArrowKey.wasPressedThisFrame
            || keyboard.downArrowKey.wasPressedThisFrame
            || keyboard.leftArrowKey.wasPressedThisFrame
            || keyboard.rightArrowKey.wasPressedThisFrame);

        if (!_requested && (_idleTime >= _movementIdleDelay || pressedArrow))
        {
            _requested = true;
            RequestTrigger = (pressedArrow ? Trigger.ArrowKey : Trigger.None)
                | (_idleTime >= _movementIdleDelay ? Trigger.Inactivity : Trigger.None);
        }
    }

    public override void ResetLesson()
    {
        base.ResetLesson();
        ResetProgress();
    }

    private void ResetProgress()
    {
        _idleTime = 0f;
        _distanceTravelled = 0f;
        _requested = false;
        RequestTrigger = Trigger.None;
        _canMove = false;
        if (_playerMovement != null)
            _previousPlayerPosition = _playerMovement.transform.position;
    }
}
