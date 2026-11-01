using UnityEngine;

[CreateAssetMenu(fileName = "PhysicsMovementData", menuName = "Combat/Physics Movement Data")]
public class PhysicsMovementData : ScriptableObject
{
    public PhysicsMovementSettings Motor = new()
    {
        DriveForce = 12f,
        BrakingForce = 6f,
        VelocityGain = 8f
    };

    public virtual void ValidateConfiguration() => Motor.ValidateConfiguration();

    protected virtual void OnValidate() => ValidateConfiguration();
}
