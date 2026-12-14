using Newtonsoft.Json;
using ReactiveUnity;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.SceneManagement;

[RequireComponent(typeof(PlayerTemperatureManager), typeof(PlayerSceneData))]
public class PlayerEnergyManager : MonoBehaviour, ISaveable, IEnergyUser
{
    public interface IEnergyDepleting
    {
        public int EnergyCost { get; }
    }

    public string SaveableId => "PlayerEnergy";

    [Header("Energy")]
    public Reactive<int> CurrentEnergy = new Reactive<int>(0);
    [SerializeField] private int _maxEnergy = 100;
    [Tooltip("Bypass energy costs and keep the energy bar full. Not stored in save data.")]
    [SerializeField] private bool _infiniteEnergy;
    public int MaxEnergy => _maxEnergy;

    [Header("Diet")]
    public float TodaysProtein = 0;
    public float TodaysCarbs = 0;
    public float TodaysNutrients = 0;
    public const float PROTEIN_REQUIRED_DAILY = 100;
    public const float CARBS_REQUIRED_DAILY = 100;
    public const float NUTRIENTS_REQUIRED_DAILY = 100;

    [Header("Sleep")]
    [SerializeField, RequireSceneInBuild] private SceneReference _sleepScene;
    public bool IsPlayerSleeping = false;
    public int LastPlayerSleepTime = 0;

    private PlayerTemperatureManager _playerTemperatureManager;
    private PlayerSceneData _playerSceneData;
    private Logger _logger = new();

    [System.Serializable]
    private class State
    {
        public int CurrentEnergy;
        public int MaxEnergy;
        public float TodaysProtein;
        public float TodaysCarbs;
        public float TodaysNutrients;
        public bool IsPlayerSleeping;
        public int LastPlayerSleepTime;
    }

    private void Awake()
    {
        _playerTemperatureManager = GetComponent<PlayerTemperatureManager>();
        _playerSceneData = GetComponent<PlayerSceneData>();
        SetEnergy(CurrentEnergy.Value);
    }

    public void Sleep()
    {
        if (Bootstrapper.IsStandaloneScene)
        {
            RecoverEnergy(MaxEnergy);
            return;
        }

        _playerTemperatureManager.TryUpdatePlayerTempInstantly(true);
        _playerSceneData.SceneOnAwake = SceneManager.GetActiveScene().name;
        LastPlayerSleepTime = GameClock.Instance.GameMinutesElapsed;
        LevelChanger.ChangeLevel(_sleepScene);
    }

    public bool CanSpend(int amount) => _infiniteEnergy || CurrentEnergy.Value >= amount;

    // All replacements (including sleep/load) respect the temporary energy bypass.
    public void SetEnergy(int energy)
    {
        CurrentEnergy.Value = _infiniteEnergy ? MaxEnergy : Mathf.Clamp(energy, 0, MaxEnergy);
    }

    public void Spend(int amount) => DepleteEnergy(amount);

    public void DepleteEnergy(int energy)
    {
        Assert.IsTrue(energy >= 0, "Energy to deplete must be non negative.");
        if (_infiniteEnergy)
        {
            SetEnergy(MaxEnergy);
            return;
        }
        if (CurrentEnergy.Value >= energy)
        {
            CurrentEnergy.Value -= energy;
            _logger.Info("Energy depleted by " + energy + ". Current energy: " + CurrentEnergy.Value);
        }
        else if (CurrentEnergy.Value < energy && CurrentEnergy.Value > 0)
        {
            CurrentEnergy.Value = 0;
            _logger.Info("Energy insuffucient, this is the last player action");
            _logger.Info("Energy depleted by " + energy + ". Current energy: " + CurrentEnergy.Value);
        }
        else
        {
            _logger.Info("No energy left, player cannot perform this action");
        }
    }

    public void RecoverEnergy(int energy)
    {
        Assert.IsTrue(energy >= 0, "Energy to recover must be non negative.");
        if (_infiniteEnergy)
        {
            SetEnergy(MaxEnergy);
            return;
        }
        if (CurrentEnergy.Value + energy <= MaxEnergy)
        {
            CurrentEnergy.Value += energy;
            _logger.Info("Energy recovered by " + energy + ". Current energy: " + CurrentEnergy.Value);
        }
        else
        {
            CurrentEnergy.Value = MaxEnergy;
            _logger.Info("Energy recovered by " + energy + ". Current energy: " + CurrentEnergy.Value);
            _logger.Info("More than energy energy recovered, energy is now at max");
        }
    }

    public bool IsEnergyAvailable()
    {
        return _infiniteEnergy || CurrentEnergy.Value > 0;
    }

    public bool IsSufficientEnergyAvailable(IEnergyDepleting energyDepletingThing)
    {
        if(energyDepletingThing == null)
            return false;
        if (IsEnergyAvailable())
            return true;
        _logger.Info("Not enough energy remaining.");
        return false;
    }

    public string CaptureState()
    {
        var _state = new State
        {
            CurrentEnergy = CurrentEnergy.Value,
            MaxEnergy = _maxEnergy,
            TodaysProtein = TodaysProtein,
            TodaysCarbs = TodaysCarbs,
            TodaysNutrients = TodaysNutrients,
            IsPlayerSleeping = IsPlayerSleeping,
            LastPlayerSleepTime = LastPlayerSleepTime
        };
        return JsonConvert.SerializeObject(_state);
    }

    public void RestoreState(string json)
    {
        var _state = JsonConvert.DeserializeObject<State>(json);
        _maxEnergy = _state.MaxEnergy;
        SetEnergy(_state.CurrentEnergy);
        TodaysProtein = _state.TodaysProtein;
        TodaysCarbs = _state.TodaysCarbs;
        TodaysNutrients = _state.TodaysNutrients;
        IsPlayerSleeping = _state.IsPlayerSleeping;
        LastPlayerSleepTime = _state.LastPlayerSleepTime;
    }

    public void ResetState()
    {
        SetEnergy(MaxEnergy);
        TodaysProtein = 0;
        TodaysCarbs = 0;
        TodaysNutrients = 0;
        IsPlayerSleeping = false;
    }
}
