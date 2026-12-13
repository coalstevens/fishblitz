using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Sort cosmetic cones behind/above the body using their orbit slot, not their bobbing sprite.</summary>
[DefaultExecutionOrder(100)]
[RequireComponent(typeof(SpriteRenderer))]
[DisallowMultipleComponent]
public class MulcherConeSpriteSorter : MonoBehaviour
{
    [SerializeField] private SpriteRenderer _bodyRenderer;
    [SerializeField] private Transform _orbitCenter;
    [SerializeField] private Transform _orbitRoot;

    private SpriteRenderer _spriteRenderer;

    private void Awake()
    {
        _spriteRenderer = GetComponent<SpriteRenderer>();
        Assert.IsNotNull(_bodyRenderer);
        Assert.IsNotNull(_orbitCenter);
        Assert.IsNotNull(_orbitRoot);
    }

    private void OnEnable() => Sort();

    // After the body's Update sorting and MulcherConeOrbit's LateUpdate positioning.
    private void LateUpdate() => Sort();

    private void Sort()
    {
        bool topHalf = _orbitRoot.position.y > _orbitCenter.position.y;
        _spriteRenderer.sortingLayerID = _bodyRenderer.sortingLayerID;
        _spriteRenderer.sortingOrder = _bodyRenderer.sortingOrder + (topHalf ? -1 : 1);
    }
}
