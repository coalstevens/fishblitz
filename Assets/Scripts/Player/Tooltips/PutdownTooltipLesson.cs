using UnityEngine;
using UnityEngine.Assertions;

[DisallowMultipleComponent]
public class PutdownTooltipLesson : TooltipLesson
{
    [SerializeField, Min(0f)] private float _putdownShowDelay = 0.5f;
    [SerializeField, Min(0f)] private float _putdownDuration = 3f;

    public float ShowDelay => _putdownShowDelay;
    public float VisibleDuration => _putdownDuration;
    public override string ShowReason => "carrying_delay";
    public override TooltipId Id => TooltipId.Putdown;
    public override bool WantsToShow => !IsComplete && _playerCarry.IsCarrying.Value
        && _carryingElapsed >= _putdownShowDelay;

    private PlayerCarry _playerCarry;
    private float _elapsed;
    private float _carryingElapsed;

    private void Awake()
    {
        _playerCarry = GetComponentInParent<PlayerCarry>();
        Assert.IsNotNull(_playerCarry, "PutdownTooltipLesson requires a PlayerCarry on a parent.");
    }

    private void OnEnable()
    {
        _playerCarry.ItemPutDown += OnItemPutDown;
        _elapsed = 0f;
        _carryingElapsed = 0f;
    }

    protected override void OnDisable()
    {
        _playerCarry.ItemPutDown -= OnItemPutDown;
        base.OnDisable();
    }

    public override void Tick(float deltaTime)
    {
        if (deltaTime <= 0f || IsComplete)
            return;

        if (!_playerCarry.IsCarrying.Value)
        {
            if (_carryingElapsed > 0f)
                IsComplete = true;
            return;
        }

        _carryingElapsed += deltaTime;

        if (IsVisible)
            _elapsed += deltaTime;

        if (_elapsed >= _putdownDuration)
            IsComplete = true;
    }

    private void OnItemPutDown()
    {
        IsComplete = true;
    }

    public override void ResetLesson()
    {
        base.ResetLesson();
        _elapsed = 0f;
        _carryingElapsed = 0f;
    }
}
