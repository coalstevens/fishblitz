using UnityEngine;
using UnityEngine.Assertions;

[DisallowMultipleComponent]
public class PickupTooltipLesson : TooltipLesson
{
    [Tooltip("Seconds the same heavy object must remain outlined before showing the pickup hint.")]
    [SerializeField, Min(0f)] private float _highlightDuration = 2f;

    public float HighlightDuration => _highlightDuration;
    public override string ShowReason => "outline_duration";
    public override TooltipId Id => TooltipId.Pickup;
    public override bool WantsToShow =>
        !IsComplete && _followTarget != null && _highlightElapsed >= _highlightDuration;

    private PlayerInteractionHighlight _highlight;
    private PlayerCarry _playerCarry;
    private WorldObjectOutline _currentTarget;
    private Transform _followTarget;
    private Vector3 _followOffset;
    private float _highlightElapsed;

    private void Awake()
    {
        _highlight = GetComponentInParent<PlayerInteractionHighlight>();
        Assert.IsNotNull(_highlight, "PickupTooltipLesson requires a PlayerInteractionHighlight on a parent.");

        _playerCarry = GetComponentInParent<PlayerCarry>();
        Assert.IsNotNull(_playerCarry, "PickupTooltipLesson requires a PlayerCarry on a parent.");
    }

    private void OnEnable()
    {
        _playerCarry.ItemPickedUp += OnItemPickedUp;
        ClearTarget();
    }

    protected override void OnDisable()
    {
        _playerCarry.ItemPickedUp -= OnItemPickedUp;
        base.OnDisable();
        ClearTarget();
    }

    private void OnItemPickedUp()
    {
        // Learning does not depend on whether the hint had time to appear.
        IsComplete = true;
        ClearTarget();
        SetVisible(false);
    }

    public override void Tick(float deltaTime)
    {
        WorldObjectOutline target = _highlight.CurrentTarget;
        if (IsComplete || target == null)
        {
            ClearTarget();
            return;
        }

        if (_currentTarget != target)
        {
            _currentTarget = target;
            _followTarget = target.transform;
            _followOffset = CalculateTopOffset(_followTarget);
            _highlightElapsed = 0f;
        }

        // Pausing cannot advance the lesson's delay.
        _highlightElapsed += Mathf.Max(0f, deltaTime);
    }

    protected override void PositionTooltip(Transform root, Vector3 worldOffset)
    {
        if (_followTarget != null)
            root.position = _followTarget.position + _followOffset + worldOffset;
    }

    public override void ResetLesson()
    {
        base.ResetLesson();
        ClearTarget();
    }

    private void ClearTarget()
    {
        _currentTarget = null;
        _followTarget = null;
        _highlightElapsed = 0f;
    }

    private static Vector3 CalculateTopOffset(Transform target)
    {
        Renderer[] renderers = target.GetComponentsInChildren<Renderer>();
        if (renderers.Length > 0)
        {
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                bounds.Encapsulate(renderers[i].bounds);
            return new Vector3(0f, bounds.max.y - target.position.y, 0f);
        }

        Collider2D targetCollider = target.GetComponentInChildren<Collider2D>();
        if (targetCollider != null)
            return new Vector3(0f, targetCollider.bounds.max.y - target.position.y, 0f);

        return Vector3.zero;
    }
}
