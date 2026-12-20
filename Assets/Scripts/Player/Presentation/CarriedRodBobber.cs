using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Permanent player sibling of the mirrored art; visual-only rope/bobber, never gameplay physics.</summary>
[DefaultExecutionOrder(100)]
public sealed class CarriedRodBobber : MonoBehaviour
{
    [SerializeField] private PlayerAnimatorController _presentation;
    [SerializeField] private SpriteRenderer _rodSprite;
    [SerializeField] private RodTipAnimationEvents _animationEvents;
    [SerializeField] private SpriteRenderer _bobber;
    [SerializeField] private FishingLineView _line;
    [Header("Rod tip (sprite-local, grounded frame)")]
    [SerializeField] private Vector2 _rodTip = new(-0.421875f, 1.984375f);
    [Header("Cosmetic string physics")]
    [SerializeField, Min(0.05f)] private float _length = 0.75f;
    [SerializeField, Range(3, 24)] private int _segments = 10;
    [SerializeField, Min(0f)] private float _gravity = 12f;
    [SerializeField, Min(0f)] private float _damping = 1.5f;
    [SerializeField, Min(1f), Tooltip("Mass relative to each string particle.")] private float _bobberMass = 15f;
    [SerializeField, Range(8, 128)] private int _constraintIterations = 64;
    [SerializeField, Min(0.1f)] private float _teleportDistance = 2f;
    [Header("Motion influence (live)")]
    [UnityEngine.Serialization.FormerlySerializedAs("_movementInfluence")]
    [SerializeField, Range(0f, 1f), Tooltip("Horizontal travel: 0 follows without swing; 1 applies full world-space inertia.")]
    private float _horizontalMovementInfluence = 0.1f;
    [SerializeField, Range(0f, 1f), Tooltip("Vertical travel: 0 follows without swing; 1 applies full world-space inertia.")]
    private float _verticalMovementInfluence = 0.1f;
    [SerializeField, Range(0f, 1f), Tooltip("How much animation bobbing excites the string; facing changes are always ignored.")]
    private float _animationInfluence = 0.1f;
    private CarriedRodRope _rope;
    private Vector3[] _linePoints;
    private Vector3 _lastAnchor;
    private Vector3 _lastPlayerPosition;
    private Vector3 _lastGroundedOffset;
    private Vector3 _lastAnimationOffset;
    private float _configuredLength;
    private bool _visible;

    private void Awake()
    {
        Assert.IsNotNull(_presentation);
        Assert.IsNotNull(_rodSprite);
        Assert.IsNotNull(_animationEvents);
        Assert.IsNotNull(_bobber);
        Assert.IsNotNull(_line);
        Assert.IsFalse(transform.IsChildOf(_presentation.transform), "Carried rope must not inherit sprite mirroring.");
        RefreshSimulationSettings();
        Hide();
    }

    private void LateUpdate()
    {
        bool show = _presentation.isActiveAndEnabled && _presentation.IsShowingRod
            && _rodSprite.gameObject.activeInHierarchy;
        if (!show)
        {
            Hide();
            return;
        }

        RefreshSimulationSettings();
        Vector3 playerPosition = _presentation.transform.position;
        Vector3 groundedOffset = _rodSprite.transform.TransformPoint(_rodTip) - playerPosition;
        Vector3 animationOffset = _rodSprite.transform.TransformVector(
            Vector3.up * (_animationEvents.AirbornePixels / FishingLineView.PixelsPerUnit));
        Vector3 anchor = playerPosition + groundedOffset + animationOffset;
        bool reset = !_visible || Vector3.Distance(playerPosition, _lastPlayerPosition) > _teleportDistance
            || Time.deltaTime > 0.2f;
        if (reset)
        {
            _rope.Reset(anchor);
            _lastAnchor = anchor;
        }
        else
        {
            TransportMotion(playerPosition, groundedOffset, animationOffset);
            if (Time.deltaTime > 0f)
            {
                float dt = Mathf.Min(Time.deltaTime, 1f / 15f);
                int steps = Mathf.CeilToInt(dt * 120f);
                for (int i = 0; i < steps; i++)
                    _rope.Step(Vector3.Lerp(_lastAnchor, anchor, (i + 1f) / steps), dt / steps);
            }
        }
        _lastAnchor = anchor;
        _lastPlayerPosition = playerPosition;
        _lastGroundedOffset = groundedOffset;
        _lastAnimationOffset = animationOffset;
        _visible = true;
        for (int i = 0; i < _linePoints.Length; i++)
            _linePoints[i] = new Vector3(_rope.Points[i].x, _rope.Points[i].y, anchor.z);
        _linePoints[0] = anchor;

        // Match the player's depth-sorted art without putting the physics under its mirrored branch.
        _bobber.sortingLayerID = _rodSprite.sortingLayerID;
        _bobber.sortingOrder = _rodSprite.sortingOrder + 2;
        _line.Renderer.sortingLayerID = _rodSprite.sortingLayerID;
        _line.Renderer.sortingOrder = _rodSprite.sortingOrder + 1;
        RenderBobber();
        _line.SetVisible(true);
        _line.Refresh(_linePoints);
    }

    private void TransportMotion(Vector3 playerPosition, Vector3 groundedOffset, Vector3 animationOffset)
    {
        // Grounded attachment changes (including facing flips) are compensated in full.
        Vector3 travel = playerPosition - _lastPlayerPosition;
        Vector3 follow = new Vector3(travel.x * (1f - Mathf.Clamp01(_horizontalMovementInfluence)),
                travel.y * (1f - Mathf.Clamp01(_verticalMovementInfluence)), travel.z)
            + groundedOffset - _lastGroundedOffset
            + (animationOffset - _lastAnimationOffset) * (1f - Mathf.Clamp01(_animationInfluence));
        _rope.Translate(follow);
        _lastAnchor += follow;
    }

    private void RefreshSimulationSettings()
    {
        int segments = Mathf.Clamp(_segments, 3, 24);
        float length = Mathf.Max(0.05f, _length);
        if (_rope == null || _rope.Points.Length != segments + 1 || _configuredLength != length)
        {
            _rope = new CarriedRodRope(segments, length, _gravity, _damping, _constraintIterations, _bobberMass);
            _linePoints = new Vector3[segments + 1];
            _configuredLength = length;
            _visible = false; // Topology/length changes restart from a valid hanging pose.
        }
        else
            _rope.SetDynamics(_gravity, _damping, _constraintIterations, _bobberMass);
    }

    private void RenderBobber()
    {
        Vector3 towardString = _linePoints[^2] - _linePoints[^1];
        float angle = towardString.sqrMagnitude > 0.00000001f
            ? Mathf.Atan2(towardString.y, towardString.x) * Mathf.Rad2Deg - 90f
            : 0f;
        _bobber.transform.rotation = Quaternion.Euler(0f, 0f, angle);
        var sprite = _bobber.sprite;
        Vector3 attachment = new(sprite.bounds.center.x,
            sprite.bounds.max.y - sprite.bounds.size.y / sprite.rect.height * 0.5f, 0f);
        // Attach at the top visible pixel, not at the Aseprite canvas-relative pivot.
        _bobber.transform.position = _linePoints[^1] - _bobber.transform.TransformVector(attachment);
        _bobber.enabled = true;
    }

    private void Hide()
    {
        _visible = false;
        if (_bobber != null) _bobber.enabled = false;
        if (_line != null) _line.SetVisible(false);
    }

    private void OnDisable() => Hide();

    private void OnDrawGizmosSelected()
    {
        if (_rodSprite == null) return;
        Vector3 anchor = _rodSprite.transform.TransformPoint(_rodTip);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(anchor, 1f / FishingLineView.PixelsPerUnit);
        Gizmos.DrawLine(anchor, anchor + Vector3.down * _length);
    }
}
