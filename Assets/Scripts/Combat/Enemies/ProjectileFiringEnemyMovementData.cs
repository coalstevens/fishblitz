using UnityEngine;
using UnityEngine.Assertions;

[CreateAssetMenu(fileName = "ProjectileFiringEnemyMovementData", menuName = "Combat/Projectile Firing Enemy Movement Data")]
public class ProjectileFiringEnemyMovementData : PhysicsMovementData
{
    public float IdleSpeed = 1.5f;
    public float EngageSpeed = 3f;

    public override void ValidateConfiguration()
    {
        base.ValidateConfiguration();
        Assert.IsTrue(IdleSpeed > 0f && EngageSpeed > 0f);
    }
}
