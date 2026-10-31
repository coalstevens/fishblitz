using UnityEngine;

[CreateAssetMenu(fileName = "NewWedgeBow", menuName = "Combat/WedgeBow")]
public class WedgeBow : RangedWeaponItem
{
    [Header("Wedge Aiming")]
    [SerializeField] private bool _allowMovementWhileCharging = true;
    [SerializeField] private float _wideAngleDegrees = 90f;
    [SerializeField] private float _focusedAngleDegrees = 10f;
    [SerializeField] private float _movementAngleDegrees = 30f;
    [SerializeField] private float _focusTimeSecs = 1.0f;
    [SerializeField] private float _unfocusTimeSecs = 0.5f;
    [SerializeField] private float _stationaryVelocityThreshold = 0.01f;

    public bool AllowMovementWhileCharging => _allowMovementWhileCharging;
    public float WideAngleDegrees => _wideAngleDegrees;
    public float FocusedAngleDegrees => _focusedAngleDegrees;
    public float MovementAngleDegrees => _movementAngleDegrees;
    public float FocusTimeSecs => _focusTimeSecs;
    public float UnfocusTimeSecs => _unfocusTimeSecs;
    public float StationaryVelocityThreshold => _stationaryVelocityThreshold;
}
