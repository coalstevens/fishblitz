using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Shows repair status, not the interior saw's current on/off state.</summary>
[RequireComponent(typeof(Animator))]
public class SawmillWaterwheel : MonoBehaviour
{
    private Animator _animator;
    private SawmillRepairProgress _progress;

    private void Awake()
    {
        _animator = GetComponent<Animator>();
        _animator.Play("Stopped", 0, 0f);
    }

    private void Start()
    {
        _progress = SawmillRepairProgress.Instance;
        Assert.IsNotNull(_progress);
        _progress.Changed += Refresh;
        Refresh();
    }

    private void OnDestroy()
    {
        if (_progress != null) _progress.Changed -= Refresh;
    }

    private void Refresh() => _animator.Play(_progress.IsRepaired ? "Spinning" : "Stopped", 0, 0f);
}
