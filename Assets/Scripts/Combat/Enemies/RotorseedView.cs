using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Presentation only: spin through the committed attack and recovery; idle otherwise.</summary>
[DefaultExecutionOrder(10)]
[RequireComponent(typeof(FlyingChaser))]
[DisallowMultipleComponent]
public class RotorseedView : MonoBehaviour
{
    [SerializeField] private Animator _animator;

    private static readonly int IdleState = Animator.StringToHash("Base Layer.Idle");
    private static readonly int SpinState = Animator.StringToHash("Base Layer.Spin");
    private FlyingChaser _chaser;
    private bool _wasSpinning;

    private void Awake()
    {
        _chaser = GetComponent<FlyingChaser>();
        Assert.IsNotNull(_animator);
        Assert.IsNotNull(_animator.runtimeAnimatorController);
        Assert.IsTrue(_animator.HasState(0, IdleState) && _animator.HasState(0, SpinState),
            "Rotorseed animator needs Idle and Spin states on its base layer.");
    }

    private void OnEnable() => Refresh(true);
    private void LateUpdate() => Refresh(false);

    private void Refresh(bool force)
    {
        bool spinning = _chaser.IsCharging || _chaser.IsRecovering;
        if (!force && spinning == _wasSpinning) return;
        _wasSpinning = spinning;
        _animator.Play(spinning ? SpinState : IdleState, 0, 0f);
    }
}
