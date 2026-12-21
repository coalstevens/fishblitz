using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Assertions;

public class PlayerAnimatorController : MonoBehaviour
{
    private static PlayerAnimatorController _instance;
    public static PlayerAnimatorController Instance
    {
        get
        {
            if (_instance == null)
                Debug.LogError("This object does not exist");
            return _instance;
        }
    }
    private Animator _defaultAnimator;
    private Animator _barrowAnimator;
    private Animator _carryAnimator;
    private Animator _crouchAnimator;
    [SerializeField] private Inventory _inventory;
    [SerializeField] private GameObject _DefaultSprite;
    [SerializeField] private GameObject _BarrowingSprite;
    [SerializeField] private GameObject _CarryingSprite;
    [SerializeField] private GameObject _CrouchSprite;
    private PlayerMovement _playerMovementController;
    private PlayerWheelBarrow _wheelBarrow;
    private PlayerCarry _playerCarry;
    private WeightyObjectStack _carriedObjects;
    private List<Action> _unsubscribeHooks = new();
    public CompassDirection AnimationDirection = CompassDirection.SouthEast;
    public bool IsShowingRod { get; private set; }
    private FishingGame _fishingGame;
    private float _castAnimationDuration;
    [Header("Rod pose attachments (FlatSprite-local, 32 PPU)")]
    [SerializeField] private Vector2 _castingRodTip = new(1.265625f, 2.421875f);
    [SerializeField] private Vector2 _fishingRodTip = new(0.796875f, 1.890625f);
    [SerializeField] private Vector2 _castBobberRelease = new(0.765625f, 3.109375f);
    [Tooltip("Final cast-frame displacement; Y positive up, not Aseprite canvas-down.")]
    [SerializeField] private Vector2 _castReleaseTravelPixels = new(32f, 18f);
    [SerializeField, Min(0.001f)] private float _castReleaseFrameSeconds = 0.085f;
    public Vector3 CastBobberReleaseVelocity => _DefaultSprite.transform.TransformVector(
        _castReleaseTravelPixels / (FishingLineView.PixelsPerUnit * _castReleaseFrameSeconds));
    // The release frame was removed from S_Cast. Launch at the shortened clip's end,
    // preserving that deleted frame's authored release position and velocity.
    public float CastReleaseTime => _castAnimationDuration;
    public Vector3 CastBobberReleasePosition => _DefaultSprite.transform.TransformPoint(_castBobberRelease);
    public Vector3 FishingRodTipPosition => _DefaultSprite.transform.TransformPoint(
        _fishingGame.CurrentRodPose == FishingGame.RodPose.Casting ? _castingRodTip : _fishingRodTip);

    private void OnRodPoseChanged() => OnStateChange(PlayerState.Instance.Current.Value);

    private void Awake()
    {
        _instance = this;
    }

    private void OnEnable()
    {
        _defaultAnimator = GetSpriteAnimator(_DefaultSprite);
        _barrowAnimator = GetSpriteAnimator(_BarrowingSprite);
        _carryAnimator = GetSpriteAnimator(_CarryingSprite);
        _crouchAnimator = GetSpriteAnimator(_CrouchSprite);
        _playerMovementController = GetComponentInParent<PlayerMovement>();
        _wheelBarrow = GetComponentInParent<PlayerWheelBarrow>();
        _playerCarry = GetComponentInParent<PlayerCarry>();
        _carriedObjects = _playerCarry.CarriedStack;
        _fishingGame = _playerCarry.GetComponentInChildren<FishingGame>(true);
        Assert.IsNotNull(_fishingGame);
        _castAnimationDuration = 0f;
        foreach (var clip in _defaultAnimator.runtimeAnimatorController.animationClips)
            if (clip.name == "S_Cast") _castAnimationDuration = clip.length;
        Assert.IsTrue(_castAnimationDuration > 0f, "Main_Flat must bind the imported S_Cast clip.");
        _fishingGame.RodPoseChanged += OnRodPoseChanged;
        _unsubscribeHooks.Add(() => _fishingGame.RodPoseChanged -= OnRodPoseChanged);

        _unsubscribeHooks.Add(PlayerState.Instance.Current.OnChange(curr => OnStateChange(curr)));
        _unsubscribeHooks.Add(PlayerState.Instance.IsRunning.OnChange(_ => OnStateChange(PlayerState.Instance.Current.Value)));
        _unsubscribeHooks.Add(_carriedObjects.StoredObjects.OnChange(_ => OnStateChange(PlayerState.Instance.Current.Value)));
        _unsubscribeHooks.Add(_playerMovementController.Direction.OnChange(_ => OnStateChange(PlayerState.Instance.Current.Value)));
        _unsubscribeHooks.Add(_wheelBarrow.IsHoldingWheelBarrow.OnChange(_ => OnStateChange(PlayerState.Instance.Current.Value)));
        _unsubscribeHooks.Add(_playerCarry.IsCarrying.OnChange(_ => OnStateChange(PlayerState.Instance.Current.Value)));
        _unsubscribeHooks.Add(_inventory.ActiveItemSlot.OnChange(_ => OnStateChange(PlayerState.Instance.Current.Value)));

        OnStateChange(PlayerState.Instance.Current.Value);
    }

    private static Animator GetSpriteAnimator(GameObject sprite)
    {
        Assert.IsNotNull(sprite, "Player sprite roots must be assigned.");
        Animator animator = sprite.GetComponent<Animator>();
        Assert.IsNotNull(animator, $"Player sprite root {sprite.name} requires an Animator.");
        return animator;
    }

    private void OnDisable()
    {
        IsShowingRod = false;
        foreach (var hook in _unsubscribeHooks)
            hook();
        _unsubscribeHooks.Clear();
    }

    public GameObject ActiveSprite =>
        _CrouchSprite.activeSelf ? _CrouchSprite :
        _BarrowingSprite.activeSelf ? _BarrowingSprite :
        _CarryingSprite.activeSelf ? _CarryingSprite :
        _DefaultSprite;

    private Animator CurrentAnimator =>
        _CrouchSprite.activeSelf ? _crouchAnimator :
        _BarrowingSprite.activeSelf ? _barrowAnimator :
        _CarryingSprite.activeSelf ? _carryAnimator :
        _defaultAnimator;

    private void ShowSprite(GameObject selected)
    {
        // Disable the old root before enabling the new one; the authored roots
        // also own body/hurtbox colliders, not just renderers.
        if (_DefaultSprite != selected) _DefaultSprite.SetActive(false);
        if (_BarrowingSprite != selected) _BarrowingSprite.SetActive(false);
        if (_CarryingSprite != selected) _CarryingSprite.SetActive(false);
        if (_CrouchSprite != selected) _CrouchSprite.SetActive(false);
        selected.SetActive(true);
    }

    private void ShowDefaultSprite() => ShowSprite(_DefaultSprite);

    private void ShowBarrowingSprite() => ShowSprite(_BarrowingSprite);

    private void ShowCarryingSprite() => ShowSprite(_CarryingSprite);

    private void OnStateChange(PlayerStates curr)
    {
        IsShowingRod = false;
        CompassDirection playerDirection = _playerMovementController.Direction.Value;
        CompassDirection[] faceSouthEast = {CompassDirection.East, CompassDirection.NorthEast, CompassDirection.SouthEast};
        CompassDirection[] faceSouthWest = {CompassDirection.West, CompassDirection.NorthWest, CompassDirection.SouthWest};

        if (faceSouthEast.Contains(playerDirection))
        {
            AnimationDirection = CompassDirection.SouthEast;
            transform.localScale = new Vector2(1, 1);
            _BarrowingSprite.transform.localScale = Vector2.one;
            _CarryingSprite.transform.localScale = Vector2.one;
        }
        else if (faceSouthWest.Contains(playerDirection))
        {
            AnimationDirection = CompassDirection.SouthWest;
            transform.localScale = new Vector2(-1, 1);
        }

        bool isRunning = PlayerState.Instance.IsRunning.Value;

        switch (curr)
        {
            case PlayerStates.Idle:
            case PlayerStates.ThrowCharging:
                if (isRunning)
                    HandleRunning();
                else
                    HandleIdle();
                break;
            case PlayerStates.Birding:
                if (isRunning)
                    PlayRunningBinos();
                else
                    PlayIdleBinos();
                break;
            case PlayerStates.Fishing:
                HandleFishing();
                break;
            case PlayerStates.Catching:
                HandleCatching();
                break;
            case PlayerStates.Axing:
                HandleChopping();
                break;
            case PlayerStates.Celebrating:
                HandleCelebrating();
                break;
            case PlayerStates.PickingUp:
                HandlePickingUp();
                break;
            case PlayerStates.Crouched:
            case PlayerStates.Diving:
                HandleCrouched();
                break;
            case PlayerStates.BowCharging:
                if (isRunning)
                    PlayRunningBow();
                else
                    PlayIdleBow();
                break;
            case PlayerStates.Barrowing:
                HandleBarrowing();
                break;
        }
    }

    private void HandleBarrowing()
    {
        ShowBarrowingSprite();

        if (PlayerState.Instance.IsRunning.Value)
            PlayRunningBarrow();
        else
            HandleBarrowIdle();
    }

    private void HandleRunning()
    {
        if (_wheelBarrow.IsHoldingWheelBarrow.Value)
        {
            ShowBarrowingSprite();
            PlayRunningBarrow();
            return;
        }

        if (_playerCarry.IsCarrying.Value)
        {
            ShowCarryingSprite();
            PlayRunningCarry();
            return;
        }

        ShowDefaultSprite();

        if (!_inventory.TryGetActiveItemType(out var _activeItem))
        {
            PlayRunning();
            return;
        }

        switch (_activeItem.ItemLabel)
        {
            case "Axe":
                PlayRunningAxe();
                break;
            case "Fishing Rod":
                IsShowingRod = true;
                CurrentAnimator.Play("S_Running_Rod");
                break;
            default:
                PlayRunning();
                break;
        }
    }

    private void PlayRunning()
    {
        switch (AnimationDirection)
        {
            case CompassDirection.SouthEast:
            case CompassDirection.SouthWest:
                CurrentAnimator.Play("S_Running");
                break;
        }
    }

    private void HandleIdle()
    {
        if (_wheelBarrow.IsHoldingWheelBarrow.Value)
        {
            ShowBarrowingSprite();
            HandleBarrowIdle();
            return;
        }

        if (_playerCarry.IsCarrying.Value)
        {
            ShowCarryingSprite();
            HandleCarryIdle();
            return;
        }

        ShowDefaultSprite();

        if (!_inventory.TryGetActiveItemType(out var _activeItem))
        {
            PlayIdle();
            return;
        }

        switch (_activeItem.ItemLabel)
        {
            case "Axe":
                PlayIdleAxe();
                break;
            case "Fishing Rod":
                IsShowingRod = true;
                CurrentAnimator.Play("S_Idle_Rod");
                break;
            default:
                PlayIdle();
                break;
        }
    }

    private void PlayIdle()
    {
        switch (AnimationDirection)
        {
            case CompassDirection.SouthEast:
            case CompassDirection.SouthWest:
                CurrentAnimator.Play("S_Idle");
                break;
        }
    }

    private void PlayIdleAxe()
    {
        switch (AnimationDirection)
        {
            case CompassDirection.SouthEast:
            case CompassDirection.SouthWest:
                CurrentAnimator.Play("S_Idle_Axe");
                break;
        }
    }

    private void PlayRunningAxe()
    {
        switch (AnimationDirection)
        {
            case CompassDirection.SouthEast:
            case CompassDirection.SouthWest:
                CurrentAnimator.Play("S_Running_Axe");
                break;
        }
    }

    private void PlayRunningBinos()
    {
        ShowDefaultSprite();
        switch (AnimationDirection)
        {
            case CompassDirection.SouthEast:
            case CompassDirection.SouthWest:
                CurrentAnimator.Play("S_Running_Binos");
                break;
        }
    }

    private void PlayIdleBinos()
    {
        ShowDefaultSprite();
        switch (AnimationDirection)
        {
            case CompassDirection.SouthEast:
            case CompassDirection.SouthWest:
                CurrentAnimator.Play("S_Idle_Binos");
                break;
        }
    }

    private void PlayRunningBarrow()
    {
        switch (AnimationDirection)
        {
            case CompassDirection.SouthEast:
            case CompassDirection.SouthWest:
                CurrentAnimator.Play("SE_Running_Barrow");
                break;
        }
    }

    private void HandleCarryIdle()
    {
        switch (AnimationDirection)
        {
            case CompassDirection.SouthWest:
            case CompassDirection.SouthEast:
                CurrentAnimator.Play("SE_Idle_Carry");
                break;
        }
    }

    private void PlayRunningCarry()
    {
        switch (AnimationDirection)
        {
            case CompassDirection.SouthWest:
            case CompassDirection.SouthEast:
                CurrentAnimator.Play("SE_Running_Carry");
                break;
        }
    }

    private void SetPlayerIdle()
    {
        PlayerState.Instance.TransitionTo(PlayerStates.Idle);
    }

    private void HandleBarrowIdle()
    {
        switch (AnimationDirection)
        {
            case CompassDirection.SouthEast:
            case CompassDirection.SouthWest:
                CurrentAnimator.Play("SE_Idle_Barrow");
                break;
        }
    }

    private void HandleCatching()
    {
        // A won fish already belongs to the hands while its visual lobs in.
        if (_playerCarry.IsCarrying.Value)
        {
            ShowCarryingSprite();
            HandleCarryIdle();
            return;
        }
        ShowDefaultSprite();
        string animation = _fishingGame.CurrentRodPose switch
        {
            FishingGame.RodPose.Charge => "S_Idle_Rod",
            FishingGame.RodPose.Cast => "S_Cast",
            FishingGame.RodPose.Casting => "S_Casting",
            FishingGame.RodPose.Fishing => "S_Fishing",
            _ => "S_Idle_Rod"
        };
        IsShowingRod = _fishingGame.CurrentRodPose == FishingGame.RodPose.Charge;
        // Reactive updates must not restart the one-shot cast.
        if (!CurrentAnimator.GetCurrentAnimatorStateInfo(0).IsName(animation))
            CurrentAnimator.Play(animation, 0, 0f);
    }
    
    private void HandleCrouched()
    {
        ShowSprite(_CrouchSprite);
        CurrentAnimator.Play("Crouch");
    }

    private void HandleCelebrating()
    {
        ShowDefaultSprite();
        CurrentAnimator.Play("Caught");
        Invoke(nameof(SetPlayerIdle), 1.5f);
    }

    private void HandlePickingUp()
    {
        ShowCarryingSprite();
        switch (AnimationDirection)
        {
            case CompassDirection.SouthEast:
            case CompassDirection.SouthWest:
                CurrentAnimator.Play("SE_Pickup");
                break;
        }
        Invoke(nameof(SetPlayerIdle), 0.06f*8); // duration is half the pickup animation
    }

    private void HandleFishing()
    {
        ShowDefaultSprite();
        CurrentAnimator.Play("S_Fishing");
    }

    private void HandleChopping()
    {
        ShowDefaultSprite();
        switch (AnimationDirection)
        {
            case CompassDirection.SouthEast:
            case CompassDirection.SouthWest:
                CurrentAnimator.Play("S_Chop");
                break;
        }
    }

    private void PlayIdleBow()
    {
        ShowDefaultSprite();
        switch (AnimationDirection)
        {
            case CompassDirection.SouthEast:
            case CompassDirection.SouthWest:
                CurrentAnimator.Play("SE_Idle_Bow_Charging");
                break;
        }
    }

    private void PlayRunningBow()
    {
        ShowDefaultSprite();
        switch (AnimationDirection)
        {
            case CompassDirection.SouthEast:
            case CompassDirection.SouthWest:
                CurrentAnimator.Play("SE_Running_Bow_Charging");
                break;
        }
    }
}
