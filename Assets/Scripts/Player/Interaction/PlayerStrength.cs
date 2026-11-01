using System.Collections.Generic;
using Newtonsoft.Json;
using ReactiveUnity;
using UnityEngine;
using UnityEngine.Assertions;

[RequireComponent(typeof(PlayerCarry))]
public class PlayerStrength : MonoBehaviour, ISaveable
{
    public string SaveableId => "PlayerStrength";

    [SerializeField] private StrengthData _strengthData;
    public StrengthData StrengthData => _strengthData;
    public int CurrentLevel => _currentLevel;
    private readonly Reactive<float> _carryingPenaltyScale = new(1f);
    public ReactiveBase<float> ReactiveCarryingPenaltyScale => _carryingPenaltyScale;
    public float CarryingPenaltyScale => _carryingPenaltyScale.Value;
    public int TotalPickupCount = 0;

    private WeightyObjectStack _carryStack;
    private PlayerCarry _playerCarry;
    private int _currentLevel;
    private HashSet<string> _seenObjectIDs = new();

    [System.Serializable]
    private class State
    {
        public int TotalPickupCount;
    }

    private void Awake()
    {
        Assert.IsNotNull(_strengthData);
        _strengthData.ValidateConfiguration();
        RefreshLevel();
    }

    private void Start()
    {
        _playerCarry = GetComponent<PlayerCarry>();
        _carryStack = _playerCarry.CarriedStack;

        RefreshLevel();
    }

    public void RegisterPickup(string objectId)
    {
        if (string.IsNullOrEmpty(objectId) || !_seenObjectIDs.Add(objectId))
            return;

        TotalPickupCount++;
        int newLevel = _strengthData.GetLevel(TotalPickupCount);
        if (newLevel > _currentLevel)
        {
            _currentLevel = newLevel;
            string message = _strengthData.GetLevelConfig(_currentLevel).LevelUpMessage;
            if (!string.IsNullOrEmpty(message))
                Narrator.Instance.PostMessage(message);
            ApplyCarryCapacity();
            _carryingPenaltyScale.Value = _strengthData.GetCarryingPenaltyScale(_currentLevel);
        }
    }

    private void RefreshLevel()
    {
        _currentLevel = _strengthData.GetLevel(TotalPickupCount);
        if (_carryStack != null)
            ApplyCarryCapacity();
        _carryingPenaltyScale.Value = _strengthData.GetCarryingPenaltyScale(_currentLevel);
    }

    private void ApplyCarryCapacity()
    {
        _carryStack.Capacity = _strengthData.GetLevelConfig(_currentLevel).CarryCapacity;
    }

    public string CaptureState()
    {
        var _state = new State { TotalPickupCount = TotalPickupCount };
        return JsonConvert.SerializeObject(_state);
    }

    public void RestoreState(string json)
    {
        var _state = JsonConvert.DeserializeObject<State>(json);
        TotalPickupCount = _state.TotalPickupCount;
        RefreshLevel();
    }

    public void ResetState()
    {
        TotalPickupCount = 0;
        RefreshLevel();
    }
}
