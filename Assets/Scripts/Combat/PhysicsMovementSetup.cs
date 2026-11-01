using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Explicit data-backed motor setup for stationary actors without a movement controller.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(PhysicsMovementMotor2D))]
public class PhysicsMovementSetup : MonoBehaviour
{
    [SerializeField] private PhysicsMovementData _movementData;

    private void Awake()
    {
        Assert.IsNotNull(_movementData);
        _movementData.ValidateConfiguration();
        GetComponent<PhysicsMovementMotor2D>().Configure(_movementData.Motor);
    }
}
