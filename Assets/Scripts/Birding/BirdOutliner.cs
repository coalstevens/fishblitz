using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Explicit binocular-frame query. No dependency on bird body contacts.</summary>
[RequireComponent(typeof(Collider2D))]
public class BirdOutliner : MonoBehaviour
{
    [SerializeField] private Transform _frameMask;
    private Collider2D _frame;
    private readonly List<Collider2D> _hits = new();
    private HashSet<BirdObservation> _previous = new();
    private HashSet<BirdObservation> _current = new();

    private void Awake() => _frame = GetComponent<Collider2D>();
    private void OnEnable() => Assert.IsNotNull(_frameMask);
    private void LateUpdate() => Refresh();

    public void Refresh()
    {
        BirdObservation.Query(_frame, _hits, _current);
        foreach (var bird in _previous)
            if (bird != null && !_current.Contains(bird))
                bird.SetOutline(BirdMaterialController.OutlineColor.Mask);
        foreach (var bird in _current)
        {
            // Both positions are evaluated in the mask's local space; its boundary is x = 0.
            bool beyondMask = _frameMask.InverseTransformPoint(bird.transform.position).x > 0f;
            bird.SetOutline(beyondMask ? BirdMaterialController.OutlineColor.Base
                : BirdMaterialController.OutlineColor.Mask);
        }
        (_previous, _current) = (_current, _previous);
    }

    private void OnDisable()
    {
        foreach (var bird in _previous)
            if (bird != null) bird.SetOutline(BirdMaterialController.OutlineColor.Mask);
        _previous.Clear();
        _current.Clear();
        _hits.Clear();
    }
}
