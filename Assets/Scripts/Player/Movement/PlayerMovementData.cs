using UnityEngine;
using UnityEngine.Assertions;

[CreateAssetMenu(fileName = "PlayerMovementData", menuName = "Player/MovementData")]
public class PlayerMovementData : ScriptableObject
{
    public event System.Action ConfigurationChanged;

    [Header("Move Speeds")]
    public float DefaultMoveSpeed = 3.5f;
    public float WheelbarrowMoveSpeed = 3.5f;

    [Header("Motor Settings")]
    public PhysicsMovementSettings Walking = new()
    {
        DriveForce = 16f,
        BrakingForce = 6f,
        VelocityGain = 8f
    };
    public PhysicsMovementSettings Wheelbarrow = new()
    {
        DriveForce = 12f,
        BrakingForce = 6f,
        VelocityGain = 8f
    };

    [Header("Dive")]
    [Min(0.01f)] public float DiveDuration = 0.2625f;
    [Tooltip("Recovery time after the dive ends before another dive can start.")]
    [Min(0f)] public float DiveCooldown = 0.5f;
    [Min(0.01f)] public float DiveSpeed = 10f;
    [Min(0.01f)] public float DiveForce = 100f;

    [Header("Carrying at Full Load (before strength)")]
    [Range(0.01f, 1f)] public float FullLoadSpeedMultiplier = 0.7f;
    [Range(0.01f, 1f)] public float FullLoadForceMultiplier = 0.6f;

    [Header("Wheelbarrow at Full Load (before strength)")]
    [Range(0.01f, 1f)] public float FullWheelbarrowSpeedMultiplier = 0.8f;
    [Range(0.01f, 1f)] public float FullWheelbarrowForceMultiplier = 0.7f;

    public static float GetLoadFraction(int weight, int capacity)
    {
        Assert.IsTrue(capacity > 0, "Movement load requires a positive capacity.");
        Assert.IsTrue(weight >= 0 && weight <= capacity, "Load must be within capacity.");
        return (float)weight / capacity;
    }

    public static float GetLoadMultiplier(float load, float fullLoadMultiplier, float penaltyScale)
    {
        Assert.IsTrue(load >= 0f && load <= 1f);
        Assert.IsTrue(fullLoadMultiplier > 0f && fullLoadMultiplier <= 1f);
        Assert.IsTrue(penaltyScale >= 0f && penaltyScale <= 1f);
        return 1f - load * (1f - fullLoadMultiplier) * penaltyScale;
    }

    public void ValidateConfiguration()
    {
        Assert.IsTrue(DefaultMoveSpeed > 0f && WheelbarrowMoveSpeed > 0f);
        Assert.IsTrue(DiveDuration > 0f && DiveCooldown >= 0f && DiveSpeed > 0f && DiveForce > 0f);
        Walking.ValidateConfiguration();
        Wheelbarrow.ValidateConfiguration();
        GetLoadMultiplier(1f, FullLoadSpeedMultiplier, 1f);
        GetLoadMultiplier(1f, FullLoadForceMultiplier, 1f);
        GetLoadMultiplier(1f, FullWheelbarrowSpeedMultiplier, 1f);
        GetLoadMultiplier(1f, FullWheelbarrowForceMultiplier, 1f);
    }

    private void OnValidate()
    {
        ValidateConfiguration();
        ConfigurationChanged?.Invoke();
    }
}
