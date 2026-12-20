using ReactiveUnity;
using UnityEngine;
using UnityEngine.Serialization;

public enum PlayerStates
{
    Idle,
    Fishing,
    Axing,
    Catching,
    Celebrating,
    Birding,
    PickingUp,
    Crouched,
    BowCharging,
    Barrowing,
    Diving,
    ThrowCharging
}

public class PlayerState : MonoBehaviour
{
    private static PlayerState _instance;
    public static PlayerState Instance
    {
        get
        {
            if (_instance == null)
                _instance = FindAnyObjectByType<PlayerState>();
            return _instance;
        }
    }

    [FormerlySerializedAs("PlayerState")]
    public Reactive<PlayerStates> Current = new Reactive<PlayerStates>(PlayerStates.Idle);
    public Reactive<bool> IsRunning = new Reactive<bool>(false);

    private PlayerStates _playerState = PlayerStates.Idle;
    private bool _transitioning;

    public bool CanMove() =>
        Current.Value is PlayerStates.Idle or PlayerStates.Birding or PlayerStates.BowCharging or PlayerStates.Barrowing or PlayerStates.ThrowCharging;

    public bool CanInteract() => Current.Value is PlayerStates.Idle;

    public bool CanDive() => Current.Value is PlayerStates.Idle or PlayerStates.Crouched or PlayerStates.BowCharging or PlayerStates.ThrowCharging;

    public bool CanCrouch() => Current.Value is PlayerStates.Idle;

    public bool IsBowCharging() => Current.Value is PlayerStates.BowCharging;

    public bool CanUseItem() =>
        Current.Value is not (PlayerStates.Celebrating or PlayerStates.Catching or PlayerStates.Axing
            or PlayerStates.PickingUp or PlayerStates.Birding or PlayerStates.BowCharging
            or PlayerStates.Barrowing or PlayerStates.Diving or PlayerStates.ThrowCharging);

    private void Awake()
    {
        _instance = this;
    }

    public void TransitionTo(PlayerStates next)
    {
        if (_transitioning) return;
        if (next == _playerState) return;

        _transitioning = true;
        ExitState(_playerState);
        EnterState(next);
        _transitioning = false;
    }

    public void SetRunning(bool running)
    {
        IsRunning.Value = running;
    }

    /// <summary>Accepted hits end focused actions, without changing crouch/dive or neutral movement.</summary>
    public void InterruptOnHit()
    {
        if (Current.Value is PlayerStates.Fishing or PlayerStates.Catching or PlayerStates.Birding
            or PlayerStates.BowCharging or PlayerStates.ThrowCharging)
            TransitionTo(PlayerStates.Idle);
    }

    public void ResetPlayerState()
    {
        TransitionTo(PlayerStates.Idle);
    }

    private void EnterState(PlayerStates next)
    {
        switch (next)
        {
            // Enter side effects
        }

        _playerState = next;
        Current.Value = next;
    }

    private void ExitState(PlayerStates current)
    {
        switch (current)
        {
            case PlayerStates.BowCharging:
                if (GetComponentInChildren<WeaponWielder>() is { } wielder)
                    wielder.AbortCharge();
                break;
        }
    }
}
