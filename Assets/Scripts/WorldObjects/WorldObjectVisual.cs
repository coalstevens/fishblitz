using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Presentation references on a placement root. No gameplay, occupancy, or save state lives on Visual.</summary>
[DisallowMultipleComponent]
public sealed class WorldObjectVisual : MonoBehaviour
{
    [SerializeField] private Transform _anchor;
    [SerializeField] private SpriteRenderer _renderer;
    [SerializeField] private Animator _animator;

    private void Awake() => Assert.IsNotNull(_anchor);

    public Transform Anchor => _anchor;
    // Multipart SortingGroup objects may have no single primary renderer.
    public SpriteRenderer Renderer => _renderer;
    public Animator Animator => _animator;
    public Transform SortAnchor => _renderer != null ? _renderer.transform : _anchor;

    public static Transform AnchorFor(Component owner)
    {
        if (!owner.TryGetComponent<WorldObjectVisual>(out var visual)) return owner.transform;
        Assert.IsNotNull(visual._anchor);
        return visual._anchor;
    }

    public static SpriteRenderer RendererFor(Component owner)
    {
        var renderer = owner.TryGetComponent<WorldObjectVisual>(out var visual)
            ? visual._renderer : owner.GetComponentInChildren<SpriteRenderer>(true);
        Assert.IsNotNull(renderer);
        return renderer;
    }

    public static Animator AnimatorFor(Component owner)
    {
        var animator = owner.TryGetComponent<WorldObjectVisual>(out var visual)
            ? visual._animator : owner.GetComponentInChildren<Animator>(true);
        Assert.IsNotNull(animator);
        return animator;
    }
}
