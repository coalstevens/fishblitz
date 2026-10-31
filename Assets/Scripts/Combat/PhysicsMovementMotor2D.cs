using UnityEngine;

/// <summary>
/// Bounded force-based locomotion. Controllers submit intent each FixedUpdate;
/// collisions and impulses remain owned by Unity's physics simulation.
/// </summary>
[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D))]
public class PhysicsMovementMotor2D : MonoBehaviour
{
    [SerializeField, Min(0f)] private float _driveForce = 12f;
    [SerializeField, Min(0f)] private float _brakingForce = 6f;
    [Tooltip("Corrective force per unit of velocity error; mass is not compensated.")]
    [SerializeField, Min(0f)] private float _velocityGain = 8f;

    private Rigidbody2D _body;
    private Vector2 _desiredVelocity;
    private float _requestedForce;
    private bool _hasRequest;

    private void Awake()
    {
        _body = GetComponent<Rigidbody2D>();
    }

    /// <summary>Call once per physics tick. No request means bounded idle braking.</summary>
    public void Drive(Vector2 desiredVelocity, float forceLimit = -1f)
    {
        _desiredVelocity = desiredVelocity;
        _requestedForce = forceLimit < 0f
            ? (desiredVelocity.sqrMagnitude > 0f ? _driveForce : _brakingForce)
            : forceLimit;
        _hasRequest = true;
    }

    private void FixedUpdate()
    {
        Vector2 desired = _hasRequest ? _desiredVelocity : Vector2.zero;
        float forceLimit = _hasRequest ? _requestedForce : _brakingForce;
        _hasRequest = false;

        Vector2 error = desired - _body.linearVelocity;
        // Also cap at the force needed to close the error in one tick, so very
        // light bodies do not oscillate. Never clamp the body's actual velocity.
        float gain = Mathf.Min(_velocityGain, _body.mass / Time.fixedDeltaTime);
        _body.AddForce(Vector2.ClampMagnitude(error * gain, Mathf.Max(0f, forceLimit)));
    }

    /// <summary>Reset/teleport only. Ordinary stops must use Drive(Vector2.zero).</summary>
    public void HardStop()
    {
        _hasRequest = false;
        _desiredVelocity = Vector2.zero;
        _body.linearVelocity = Vector2.zero;
        _body.angularVelocity = 0f;
    }

    private void OnDisable()
    {
        _hasRequest = false;
        _desiredVelocity = Vector2.zero;
    }

    private void OnValidate()
    {
        if (TryGetComponent<Rigidbody2D>(out var body) &&
            (body.bodyType != RigidbodyType2D.Dynamic || body.gravityScale != 0f ||
             (body.constraints & RigidbodyConstraints2D.FreezeRotation) == 0))
            Debug.LogWarning($"{nameof(PhysicsMovementMotor2D)} on {name} expects a dynamic, zero-gravity body with frozen rotation.", this);
    }
}
