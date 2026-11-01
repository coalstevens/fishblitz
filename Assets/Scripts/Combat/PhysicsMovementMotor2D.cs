using UnityEngine;
using UnityEngine.Assertions;

/// <summary>
/// Bounded force-based locomotion. Controllers submit intent each FixedUpdate;
/// collisions and impulses remain owned by Unity's physics simulation.
/// </summary>
[DefaultExecutionOrder(100)]
[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody2D))]
public class PhysicsMovementMotor2D : MonoBehaviour
{
    private PhysicsMovementSettings _settings;
    public bool IsConfigured { get; private set; }
    public float DriveForce => _settings.DriveForce;
    public float BrakingForce => _settings.BrakingForce;
    public float VelocityGain => _settings.VelocityGain;

    /// <summary>Resolved data settings, retained across missing requests and disable/re-enable.</summary>
    public void Configure(PhysicsMovementSettings settings)
    {
        settings.ValidateConfiguration();
        _settings = settings;
        IsConfigured = true;
    }

    private Rigidbody2D _body;
    private Vector2 _desiredVelocity;
    private float _requestedForce;
    private bool _hasRequest;

    private void Awake()
    {
        _body = GetComponent<Rigidbody2D>();
    }

    private void Start()
    {
        Assert.IsTrue(IsConfigured, $"{nameof(PhysicsMovementMotor2D)} on {name} requires data-backed configuration in Awake.");
    }

    /// <summary>Call once per physics tick. No request means bounded idle braking.</summary>
    public void Drive(Vector2 desiredVelocity, float forceLimit = -1f)
    {
        _desiredVelocity = desiredVelocity;
        _requestedForce = forceLimit < 0f
            ? (desiredVelocity.sqrMagnitude > 0f ? DriveForce : BrakingForce)
            : forceLimit;
        _hasRequest = true;
    }

    private void FixedUpdate()
    {
        if (!IsConfigured)
        {
            _hasRequest = false;
            return; // Missing setup must not introduce hidden locomotion forces.
        }

        Vector2 desired = _hasRequest ? _desiredVelocity : Vector2.zero;
        float forceLimit = _hasRequest ? _requestedForce : BrakingForce;
        _hasRequest = false;

        Vector2 error = desired - _body.linearVelocity;
        // Also cap at the force needed to close the error in one tick, so very
        // light bodies do not oscillate. Never clamp the body's actual velocity.
        float gain = Mathf.Min(VelocityGain, _body.mass / Time.fixedDeltaTime);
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
