using UnityEngine;

[CreateAssetMenu(fileName = "WedgeBowEnemyData", menuName = "Combat/Wedge Bow Enemy Data")]
public class WedgeBowEnemyData : ScriptableObject
{
    public PhysicsMovementSettings Motor = new PhysicsMovementSettings { DriveForce = 12f, BrakingForce = 10f, VelocityGain = 8f };
    [Min(0.1f)] public float MoveSpeed = 2.8f;
    [Header("Range and navigation")]
    [Min(0.1f)] public float MinimumRange = 4f;
    [Min(0.1f)] public float PreferredRange = 7f;
    [Min(0.1f)] public float MaximumRange = 10f;
    [Min(1f)] public float LeashRadius = 14f;
    [Min(0.1f)] public float ArrivalDistance = 0.3f;
    [Min(0.1f)] public float PositionCommitment = 1.2f;
    [Min(0.1f)] public float MoveTimeout = 5f;
    [Min(0.1f)] public float DecisionInterval = 0.5f;
    [Min(0)] public int MaximumConsecutiveRetreats = 2;
    [Header("Duel rhythm")]
    [Min(0.1f)] public float DrawTime = 0.8f;
    [Min(0.05f)] public float AimCommitTime = 0.25f;
    [Min(1f)] public float AimDegreesPerSecond = 100f;
    [Min(0.1f)] public float RecoveryTime = 0.9f;
    [Min(0.1f)] public float CoverGraceTime = 1.8f;
    [Min(0.1f)] public float MemoryTime = 3f;
    [Min(0.01f)] public float StationarySpeed = 0.15f;
    [Header("Group pressure")]
    [Tooltip("Reposition around cover and seek crossfire angles. Disable for basic archers.")]
    public bool EnableFlanking = true;
    [Tooltip("World-space direction of the side to occupy relative to the observed target. TargetRange uses left.")]
    public Vector2 FlankDirection = Vector2.left;
    [Min(1f)] public float FlankDistance = 8f;
    [Tooltip("Extra navigation space on either side of the journey, allowing a wide bypass.")]
    [Min(2f)] public float FlankDetourDistance = 12f;
    [Min(0.1f)] public float ReservationSeparation = 1.5f;
    [Range(0f, 180f)] public float PreferredCrossfireAngle = 55f;
    [Min(1)] public int MaximumSimultaneousFlankers = 1;
    [Header("Geometry")]
    [Tooltip("Solid movement geometry only. Exclude actor layers and enclosing World bounds.")]
    public LayerMask MovementObstacles;
    [Tooltip("High obstacles / world borders, never low cover.")]
    public LayerMask ShotObstacles;

    private void OnValidate()
    {
        MinimumRange = Mathf.Max(0.1f, MinimumRange);
        PreferredRange = Mathf.Max(MinimumRange, PreferredRange);
        MaximumRange = Mathf.Max(PreferredRange, MaximumRange);
    }
}
