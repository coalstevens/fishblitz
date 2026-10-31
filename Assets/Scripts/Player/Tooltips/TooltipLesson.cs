using UnityEngine;

/// <summary>
/// Owns one hint's view, visibility, conditions, and progress. PlayerTooltips ticks lessons and persists progress.
/// </summary>
public abstract class TooltipLesson : MonoBehaviour
{
    [SerializeField] private GameObject _root;
    [SerializeField] private Vector3 _worldOffset = new(0f, 0.1f, 0f);

    public abstract TooltipId Id { get; }
    public abstract bool WantsToShow { get; }
    private bool _isComplete;
    public bool IsComplete
    {
        get => _isComplete;
        protected set
        {
            if (_isComplete == value)
                return;
            _isComplete = value;
            CompletionChanged?.Invoke(this, value);
        }
    }
    public bool IsVisible { get; private set; }
    public virtual string ShowReason => "conditions_met";
    public event System.Action<TooltipLesson, bool> VisibilityChanged;
    public event System.Action<TooltipLesson, bool> CompletionChanged;

    public abstract void Tick(float deltaTime);

    public void UpdateVisibility()
    {
        SetVisible(isActiveAndEnabled && !IsComplete && WantsToShow);
    }

    public void SetVisible(bool visible)
    {
        bool wasVisible = IsVisible;
        if (_root != null)
            _root.SetActive(visible);
        IsVisible = visible && _root != null && _root.activeInHierarchy;
        if (IsVisible)
            PositionTooltip(_root.transform, _worldOffset);
        if (wasVisible != IsVisible)
            VisibilityChanged?.Invoke(this, IsVisible);
    }

    // Player-relative hints keep their authored transforms; only Pickup overrides this.
    protected virtual void PositionTooltip(Transform root, Vector3 worldOffset) { }

    public virtual void ResetLesson()
    {
        IsComplete = false;
        SetVisible(false);
    }

    public void RestoreCompletion(bool complete)
    {
        IsComplete = complete;
    }

    protected virtual void OnDisable()
    {
        SetVisible(false);
    }
}
