using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Stable, query-only binocular target, independent of body altitude and damage.</summary>
[RequireComponent(typeof(Collider2D))]
public class BirdObservation : MonoBehaviour
{
    private BirdBrain _bird;
    private BirdMaterialController _material;
    public BirdBrain Bird => _bird;
    public bool IsObservable => isActiveAndEnabled && _bird != null && _bird.isActiveAndEnabled
        && _bird.InstanceData != null && _bird.BirdState is not BirdBrain.ShelteredState;

    private void Awake()
    {
        _bird = GetComponentInParent<BirdBrain>();
        Assert.IsNotNull(_bird);
        _material = _bird.GetComponentInChildren<BirdMaterialController>(true);
        Assert.IsNotNull(_material);
    }

    public void SetOutline(BirdMaterialController.OutlineColor color)
    {
        if (_material != null) _material.TryChangeOutlineColor(color, false);
    }

    public static void Query(Collider2D shape, List<Collider2D> hits, HashSet<BirdObservation> birds)
    {
        hits.Clear();
        birds.Clear();
        if (shape == null || !shape.enabled || !shape.gameObject.activeInHierarchy) return;
        var filter = new ContactFilter2D { useTriggers = true };
        filter.SetLayerMask(LayerMask.GetMask("BirdObservation"));
        // Binocular geometry is moved by transforms, sometimes immediately before a tag query.
        Physics2D.SyncTransforms();
        shape.Overlap(filter, hits);
        foreach (var hit in hits)
            if (hit.TryGetComponent<BirdObservation>(out var bird) && bird.IsObservable)
                birds.Add(bird);
    }
}
