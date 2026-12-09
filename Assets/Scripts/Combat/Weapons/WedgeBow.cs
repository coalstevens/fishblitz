using UnityEngine;

[CreateAssetMenu(fileName = "NewWedgeBow", menuName = "Combat/WedgeBow")]
public class WedgeBow : RangedWeaponItem
{
    [Header("Linked linear variant")]
    [Tooltip("Optional original bow. Inherits all tuning and its icon, but uses linear aiming and a flipped inventory icon. Link only to an original, not another variant.")]
    [SerializeField] private WedgeBow _linearVariantOf;

    public WedgeBow LinearVariantOf => _linearVariantOf;
    private WedgeBow Source => _linearVariantOf != null && _linearVariantOf != this
        && _linearVariantOf._linearVariantOf == null ? _linearVariantOf : null;
    protected override RangedWeaponItem BalanceSource => Source;
    public override Sprite ItemSprite => Source != null ? Source.ItemSprite : base.ItemSprite;
    public override bool FlipInventorySprite => Source != null;
    public override int StackCapacity => Source != null ? Source.StackCapacity : base.StackCapacity;

    private void OnValidate()
    {
        if (_linearVariantOf != null && Source == null)
            Debug.LogError("A linear bow variant must link directly to an original bow, not itself or another variant.", this);
    }

    [Header("Wedge Aiming")]
    [SerializeField] private bool _allowMovementWhileCharging = true;
    [SerializeField] private float _wideAngleDegrees = 90f;
    [SerializeField] private float _focusedAngleDegrees = 10f;
    [SerializeField] private float _movementAngleDegrees = 30f;
    [SerializeField] private float _focusTimeSecs = 1.0f;
    [Tooltip("1 = linear focus; higher values start slowly and accelerate.")]
    [SerializeField, Min(1f)] private float _focusExponent = 1f;
    [SerializeField] private float _unfocusTimeSecs = 0.5f;
    [SerializeField] private float _stationaryVelocityThreshold = 0.01f;

    /// <summary>Shared focus integration for bows and carried-object throws.</summary>
    public float AdvanceFocus(float currentAngle, bool stationary, ref float elapsed, float deltaTime)
    {
        float target = stationary ? FocusedAngleDegrees : MovementAngleDegrees;
        if (currentAngle > target + 0.001f)
        {
            float duration = Mathf.Max(0.0001f, FocusTimeSecs);
            float previous = elapsed / duration;
            elapsed += deltaTime;
            float narrowing = WideAngleDegrees * (Mathf.Pow(elapsed / duration, FocusExponent)
                - Mathf.Pow(previous, FocusExponent));
            return Mathf.MoveTowards(currentAngle, target, narrowing);
        }
        if (currentAngle < target - 0.001f)
        {
            elapsed = 0f;
            return Mathf.MoveTowards(currentAngle, target,
                WideAngleDegrees / Mathf.Max(0.0001f, UnfocusTimeSecs) * deltaTime);
        }
        return target;
    }

    public bool AllowMovementWhileCharging => Source != null ? Source.AllowMovementWhileCharging : _allowMovementWhileCharging;
    public float WideAngleDegrees => Source != null ? Source.WideAngleDegrees : _wideAngleDegrees;
    public float FocusedAngleDegrees => Source != null ? Source.FocusedAngleDegrees : _focusedAngleDegrees;
    public float MovementAngleDegrees => Source != null ? Source.MovementAngleDegrees : _movementAngleDegrees;
    public float FocusTimeSecs => Source != null ? Source.FocusTimeSecs : _focusTimeSecs;
    public float FocusExponent => Source != null ? 1f : Mathf.Max(1f, _focusExponent);
    public float UnfocusTimeSecs => Source != null ? Source.UnfocusTimeSecs : _unfocusTimeSecs;
    public float StationaryVelocityThreshold => Source != null ? Source.StationaryVelocityThreshold : _stationaryVelocityThreshold;
}
