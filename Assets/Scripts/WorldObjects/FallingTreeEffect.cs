using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Visual-only, stump-relative fall. A grounded FallenTree owns its lifetime.</summary>
public sealed class FallingTreeEffect : MonoBehaviour
{
    [SerializeField] private Animator _animator;
    [SerializeField] private SpriteRenderer _renderer;
    [SerializeField] private AnimationClip _eastClip;
    [SerializeField] private AnimationClip _westClip;
    [Tooltip("Animation origin relative to the stump; independent of the resting tree's placement.")]
    [SerializeField] private Vector3 _eastAnimationOffset = new Vector3(6f, 0.5f, 0f);
    [SerializeField] private Vector3 _westAnimationOffset = new Vector3(-0.5f, 0.5f, 0f);

    public float Duration { get; private set; }

    public void Play(bool east, int sortingLayerID, int sortingOrder)
    {
        Assert.IsNotNull(_animator);
        Assert.IsNotNull(_renderer);
        Assert.IsNotNull(_eastClip);
        Assert.IsNotNull(_westClip);
        Duration = (east ? _eastClip : _westClip).length;
        _animator.transform.localPosition = east ? _eastAnimationOffset : _westAnimationOffset;
        _renderer.sortingLayerID = sortingLayerID;
        _renderer.sortingOrder = sortingOrder;
        _animator.enabled = true;
        _animator.Play(east ? "E_Falling" : "W_Falling", 0, 0f);
        _animator.Update(0f);
    }
}
