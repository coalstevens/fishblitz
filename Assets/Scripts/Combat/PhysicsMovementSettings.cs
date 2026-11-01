using System;
using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Authored in data assets, copied and resolved by controllers. Never mutates shared assets.</summary>
[Serializable]
public struct PhysicsMovementSettings
{
    [Min(0f)] public float DriveForce;
    [Min(0f)] public float BrakingForce;
    [Tooltip("Corrective force per unit of velocity error; mass is not compensated.")]
    [Min(0f)] public float VelocityGain;

    public void ValidateConfiguration()
    {
        Assert.IsTrue(IsPositiveFinite(DriveForce), "Drive force must be positive and finite.");
        Assert.IsTrue(IsPositiveFinite(BrakingForce), "Braking force must be positive and finite.");
        Assert.IsTrue(IsPositiveFinite(VelocityGain), "Velocity gain must be positive and finite.");
    }

    private static bool IsPositiveFinite(float value) => value > 0f && !float.IsInfinity(value);
}
