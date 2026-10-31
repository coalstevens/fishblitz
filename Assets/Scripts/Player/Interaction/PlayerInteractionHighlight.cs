using UnityEngine;
using UnityEngine.SceneManagement;

// Resolve presentation before PlayerTooltips ticks its lessons in LateUpdate.
[DefaultExecutionOrder(-10)]
[DisallowMultipleComponent]
[RequireComponent(typeof(PlayerCursor))]
[RequireComponent(typeof(PlayerCarry))]
public class PlayerInteractionHighlight : MonoBehaviour
{
    private PlayerCursor _cursor;
    private PlayerCarry _carry;
    private WorldObjectOutline _highlighted;
    public event System.Action<WorldObjectOutline> TargetChanged;

    public WorldObjectOutline CurrentTarget =>
        isActiveAndEnabled && _highlighted != null && _highlighted.isActiveAndEnabled
            ? _highlighted
            : null;

    private void Awake()
    {
        _cursor = GetComponent<PlayerCursor>();
        _carry = GetComponent<PlayerCarry>();
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SetTarget(null);
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        SetTarget(null);
    }

    private void LateUpdate()
    {
        SetTarget(FindOutline());
    }

    private WorldObjectOutline FindOutline()
    {
        PlayerStateController state = PlayerStateController.Instance;
        if (state == null || !state.PlayerState.Value.CanInteract() || !_cursor.isActiveAndEnabled)
            return null;

        // Match InteractInput's query, then filter. Querying IWeighty directly would
        // skip other interactables that take priority over the heavy object.
        InteractInput.IInteractable target = _cursor.FindTarget<InteractInput.IInteractable>();
        if (target is not IWeighty weighty || target is not MonoBehaviour behaviour
            || behaviour == null || !behaviour.isActiveAndEnabled
            || !_carry.HasEnoughSpace(weighty.WeightyObject.Weight))
            return null;

        return behaviour.TryGetComponent(out WorldObjectOutline outline) && outline.isActiveAndEnabled
            ? outline
            : null;
    }

    private void SetTarget(WorldObjectOutline target)
    {
        if (_highlighted == target)
            return;

        if (_highlighted != null)
            _highlighted.SetHighlighted(false);

        _highlighted = target;
        if (_highlighted != null)
            _highlighted.SetHighlighted(true);
        TargetChanged?.Invoke(_highlighted);
    }
}
