using System;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Campaign repair progression, independent of route and per-scene object saves.</summary>
public class SawmillRepairProgress : MonoBehaviour, ISaveable
{
    public static SawmillRepairProgress Instance { get; private set; }
    public bool IsRepaired { get; private set; }
    public event Action Changed;
    public string SaveableId => "SawmillRepair";

    private bool _hasRestored;
    private bool _savePending;

    private class State
    {
        public bool IsRepaired;
    }

    private void Awake()
    {
        if (Instance != null) { Destroy(this); return; }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    public string CaptureState() => JsonConvert.SerializeObject(new State { IsRepaired = IsRepaired });

    public void RestoreState(string json)
    {
        // Scene/additive loads restore player components repeatedly; never roll back live progression.
        if (_hasRestored) return;
        _hasRestored = true;
        IsRepaired = JsonConvert.DeserializeObject<State>(json)?.IsRepaired ?? false;
        Changed?.Invoke();
    }

    public void ResetState()
    {
        _hasRestored = true;
        _savePending = false;
        IsRepaired = false;
        Changed?.Invoke();
    }

    public void CompleteRepair()
    {
        if (IsRepaired) return;
        _hasRestored = true;
        IsRepaired = true;
        _savePending = true;
        Changed?.Invoke();
    }

    private void LateUpdate()
    {
        if (!_savePending) return;
        _savePending = false;
        // Box.TryAddItem returns before the caller pops the final log from the carried stack.
        // Save after that transfer, not inside the acceptance callback (which would duplicate the log).
        var persistence = FindFirstObjectByType<SceneSaveLoadManager>();
        Assert.IsNotNull(persistence);
        persistence.SaveScene();
        SceneSaveLoadManager.SavePlayerComponents();
    }
}
