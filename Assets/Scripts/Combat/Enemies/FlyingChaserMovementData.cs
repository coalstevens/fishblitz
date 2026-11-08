using UnityEngine;
using UnityEngine.Assertions;

[CreateAssetMenu(fileName = "FlyingChaserMovementData", menuName = "Combat/Flying Chaser Movement Data")]
public class FlyingChaserMovementData : PhysicsMovementData
{
    public float WanderSpeed = 2f;
    public float WanderDriveForce = 1.5f;
    public float ChaseSpeed = 5f;
    public float ChaseDriveForce = 3f;

    [Header("Circling")]
    [Tooltip("Sideways bias on visible-target approach; committed charges remain straight.")]
    [Range(0f, 1f)] public float ApproachOrbitWeight = 0.3f;
    [Min(0.1f)] public float OrbitRadius = 9f;
    [Min(0.1f)] public float OrbitSpeed = 4f;
    [Min(0.1f)] public float OrbitDriveForce = 6f;
    [Tooltip("Brake/coast after a fly-by before curving sideways during the remaining recovery.")]
    [Min(0f)] public float RecoveryCoastTime = 0.6f;

    [Header("Committed fly-by")]
    [Min(0.1f)] public float ChargeRange = 6f;
    [Min(0.1f)] public float ChargeSpeed = 14f;
    [Min(0.1f)] public float ChargeDriveForce = 18f;
    [Tooltip("Maximum movement-prediction horizon when locking a lunge; zero disables leading.")]
    [Min(0f)] public float ChargeLeadTime = 0.3f;
    [Tooltip("Cap predicted aim displacement so fast movement/knockback cannot produce extreme lunges.")]
    [Min(0f)] public float MaximumChargeLeadDistance = 1.5f;
    [Tooltip("Distance past the locked target point before a missed charge can begin recovery.")]
    [Min(0.1f)] public float OvershootDistance = 8f;
    [Tooltip("Safety timeout for charges blocked by tall geometry or borders.")]
    [Min(0.1f)] public float ChargeTimeout = 2.5f;
    [Min(0.1f)] public float MissRecoveryTime = 2.75f;
    [Min(0.1f)] public float HitRecoveryTime = 1f;
    [Min(0.1f)] public float RecoveryBrakingForce = 3f;

    public override void ValidateConfiguration()
    {
        base.ValidateConfiguration();
        Assert.IsTrue(WanderSpeed > 0f && ChaseSpeed > 0f);
        Assert.IsTrue(WanderDriveForce > 0f && ChaseDriveForce > 0f);
        Assert.IsTrue(ChargeRange > 0f && ChargeSpeed > 0f && ChargeDriveForce > 0f);
        Assert.IsTrue(ChargeLeadTime >= 0f && MaximumChargeLeadDistance >= 0f);
        Assert.IsTrue(ApproachOrbitWeight >= 0f && ApproachOrbitWeight <= 1f);
        Assert.IsTrue(OrbitRadius > ChargeRange && OrbitSpeed > 0f && OrbitDriveForce > 0f);
        Assert.IsTrue(RecoveryCoastTime >= 0f && RecoveryCoastTime < HitRecoveryTime);
        Assert.IsTrue(OvershootDistance > 0f && ChargeTimeout > 0f);
        Assert.IsTrue(MissRecoveryTime >= HitRecoveryTime && HitRecoveryTime > 0f && RecoveryBrakingForce > 0f);
    }
}
