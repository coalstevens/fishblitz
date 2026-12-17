using Newtonsoft.Json;
using UnityEngine;

public class FallenLarch : FallenTree, ISceneSaveable
{
    [SerializeField] private string _identifier;
    private class FallenLarchSaveData
    {
        public FallenTreeStates State;
    }

    private string _persistentID;
    public string PrefabId => _identifier;
    public string PersistentID { get => _persistentID; set => _persistentID = value; }

    public string CaptureState()
    {
        var _extendedData = new FallenLarchSaveData()
        {
            // The separate falling effect is transient; persist a grounded tree.
            State = FallenTreeStates.Idle,
        };
        return JsonConvert.SerializeObject(_extendedData);
    }

    public void RestoreState(string json)
    {
        var _extendedData = JsonConvert.DeserializeObject<FallenLarchSaveData>(json);
        // Historical in-progress falls also restore as grounded trees.
        _state.Value = FallenTreeStates.Idle;
        if (_state.Value == FallenTreeStates.Idle)
            StopAnimation(); 
    }

    public void ResetState() { }
}
