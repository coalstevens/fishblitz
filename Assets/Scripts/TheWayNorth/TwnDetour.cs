using UnityEngine;

public class TwnDetour : MonoBehaviour, InteractInput.IInteractable
{
    public enum Mode { Enter, Exit }
    public enum ExitMode { Return, Warp }

    [SerializeField] private Mode _mode = Mode.Enter;

    [Header("Enter")]
    [SerializeField, RequireSceneInBuild] private SceneReference _detourScene;
    [SerializeField] private Vector3 _detourSpawn;
    [SerializeField] private Vector3 _returnSpawn;

    [Header("Exit")]
    [SerializeField] private ExitMode _exitMode = ExitMode.Return;
    [SerializeField] private TwnTarget _warpTarget = new TwnTarget();

    [SerializeField] private bool _onInteract;
    [SerializeField] private SoundData _sound;
    [SerializeField] private AudioSource _audioSource;

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (_onInteract || !other.transform.root.CompareTag("Player")) return;
        Activate();
    }

    public bool CursorInteract(Vector3 cursorLocation)
    {
        if (!_onInteract) return false;
        Activate();
        return true;
    }

    private void Activate()
    {
        TheWayNorth mgr = TheWayNorth.Instance;
        if (mgr == null) return;

        PlaySound();

        if (_mode == Mode.Enter)
        {
            mgr.TakeDetour(_detourScene, _detourSpawn, _returnSpawn);
            return;
        }

        if (_exitMode == ExitMode.Warp)
            mgr.ReturnFromDetour(_warpTarget);
        else
            mgr.ReturnFromDetour();
    }

    private void PlaySound()
    {
        if (_sound != null)
            AudioManager.PlaySFX(_audioSource, _sound);
    }
}
