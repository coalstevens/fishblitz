using UnityEngine;

/// <summary>Optional branch blocker/visual adapter. The route manager also enforces access.</summary>
public class TwnBranchGate : MonoBehaviour
{
    [SerializeField] private string _branchId;
    [SerializeField] private GameObject _blockedVisual;
    [SerializeField] private Collider2D _blocker;
    private TheWayNorth _manager;

    public string BranchId => _branchId;
    public bool IsBlocked => _manager == null || !_manager.IsBranchUnlocked(_branchId);

    private void Start()
    {
        _manager = TheWayNorth.Instance;
        if (_manager != null) _manager.BranchStateChanged += Refresh;
        Refresh(null);
    }

    private void OnDestroy()
    {
        if (_manager != null) _manager.BranchStateChanged -= Refresh;
    }

    // Can also be wired directly to a UnityEvent on the clearing interaction.
    public void Unlock() => _manager?.UnlockBranch(_branchId);

    private void Refresh(string branchId)
    {
        if (branchId != null && branchId != _branchId) return;
        bool blocked = IsBlocked;
        if (_blockedVisual != null) _blockedVisual.SetActive(blocked);
        if (_blocker != null) _blocker.enabled = blocked;
    }
}
