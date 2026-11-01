using UnityEngine;
using UnityEngine.Assertions;

[CreateAssetMenu(fileName = "FlyingChaserMovementData", menuName = "Combat/Flying Chaser Movement Data")]
public class FlyingChaserMovementData : PhysicsMovementData
{
    public float WanderSpeed = 2f;
    public float WanderDriveForce = 1.5f;
    public float ChaseSpeed = 5f;
    public float ChaseDriveForce = 3f;

    public override void ValidateConfiguration()
    {
        base.ValidateConfiguration();
        Assert.IsTrue(WanderSpeed > 0f && ChaseSpeed > 0f);
        Assert.IsTrue(WanderDriveForce > 0f && ChaseDriveForce > 0f);
    }
}
