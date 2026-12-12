using System;
using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json;
using ReactiveUnity;
using UnityEngine;
using UnityEngine.Assertions;

public class Mill : MonoBehaviour, IWeightyObjectContainer, UseItemInput.IUsableTarget, ISceneSaveable
{
    private enum MillStates { Idle, Running }
    private const string IDENTIFIER = "Mill";
    
    private class MillSaveData
    {
        public MillStates State;
        public int PlankCount;
    }
    
    [Header("Weighty Object Types")]
    [SerializeField] private WeightyObjectType _dryLogType;
    [SerializeField] private WeightyObjectType _wetLogType;
    [SerializeField] private WeightyObjectType _plankType;
    
    [Header("Child References")]
    [SerializeField] private Animator _millBodyAnimator;
    [SerializeField] private Animator _logAnimator;
    [SerializeField] private Transform _plankStack;
    
    [Header("Settings")]
    [SerializeField] private bool _requiresSawmillRepair;
    [SerializeField] private float _idleTimeoutSeconds = 30f;
    
    [Header("Container")]
    [SerializeField] private WeightyObjectStack _weightyContainer = new();
    [SerializeField] private WeightyObjectStackConfig _stackConfig;

    [SerializeField] private Logger _logger = new();
    
    private Reactive<MillStates> _millState = new Reactive<MillStates>(MillStates.Idle);
    private List<GameObject> _plankChildren = new List<GameObject>();
    private List<Action> _unsubscribeHooks = new List<Action>();
    private PlayerCarry _playerCarry;
    private Coroutine _idleTimeoutCoroutine;
    private Coroutine _feedCoroutine;
    private bool _isFeedingInProgress;
    private string _persistentID;
    private SawmillRepairProgress _repairProgress;
    public bool IsOperational => !_requiresSawmillRepair
        || (SawmillRepairProgress.Instance != null && SawmillRepairProgress.Instance.IsRepaired);
    
    public string PrefabId => IDENTIFIER;
    public string PersistentID { get => _persistentID; set => _persistentID = value; }
    public WeightyObjectStack WeightyStack => _weightyContainer;
    
    public string CaptureState()
    {
        var extendedData = new MillSaveData
        {
            State = _millState.Value,
            PlankCount = GetActivePlankCount()
        };
        _logger.Info($"CaptureState: state={_millState.Value}, planks={extendedData.PlankCount}");
        return JsonConvert.SerializeObject(extendedData);
    }

    public void RestoreState(string json)
    {
        var extendedData = JsonConvert.DeserializeObject<MillSaveData>(json);
        if (extendedData == null)
        {
            _logger.Warning("RestoreState: deserialized save data was null, ignoring.");
            return;
        }

        _logger.Info($"RestoreState: state={extendedData.State}, planks={extendedData.PlankCount}");
        _millState.Value = extendedData.State;
        RestorePlankCount(extendedData.PlankCount);
    }
    
    public void ResetState() { }
    
    private void Awake()
    {
        // Child wiring must be serialized - no name lookups
        Assert.IsNotNull(_millBodyAnimator, "MillBody Animator must be assigned in inspector");
        Assert.IsNotNull(_logAnimator, "Log Animator must be assigned in inspector");
        Assert.IsNotNull(_plankStack, "PlankStack must be assigned in inspector");
        Assert.IsNotNull(_dryLogType, "DryLog WeightyObjectType must be assigned in inspector");
        Assert.IsNotNull(_wetLogType, "WetLog WeightyObjectType must be assigned in inspector");
        Assert.IsNotNull(_plankType, "Plank WeightyObjectType must be assigned in inspector");

        // Cache first 10 plank children and hide them
        _plankChildren.Clear();
        for (int i = 0; i < _plankStack.childCount && i < 10; i++)
        {
            GameObject plankChild = _plankStack.GetChild(i).gameObject;
            _plankChildren.Add(plankChild);
            plankChild.SetActive(false);
        }
        _logger.Info($"Awake: cached {_plankChildren.Count} plank slots (expected 10).");
    }
    
    private void OnEnable()
    {
        _unsubscribeHooks.Add(_millState.OnChange((curr, prev) => OnStateChange()));
        if (_requiresSawmillRepair)
        {
            _repairProgress = SawmillRepairProgress.Instance;
            Assert.IsNotNull(_repairProgress);
            _repairProgress.Changed += OnStateChange;
            _unsubscribeHooks.Add(() => { if (_repairProgress != null) _repairProgress.Changed -= OnStateChange; });
        }
        OnStateChange();
    }
    
    private void OnDisable()
    {
        _logger.Info($"OnDisable: state={_millState.Value}, feedingInProgress={_isFeedingInProgress}");

        // If feeding in progress, complete feed now and cancel coroutines
        if (_isFeedingInProgress)
        {
            _logger.Info("OnDisable: feed in progress - completing feed early.");
            CompleteFeedNow();
        }
        
        if (_idleTimeoutCoroutine != null)
        {
            StopCoroutine(_idleTimeoutCoroutine);
            _idleTimeoutCoroutine = null;
        }
        
        if (_feedCoroutine != null)
        {
            StopCoroutine(_feedCoroutine);
            _feedCoroutine = null;
        }
        
        foreach (var hook in _unsubscribeHooks)
        {
            hook();
        }
        _unsubscribeHooks.Clear();
    }
    
    private void OnDestroy()
    {
        if (_isFeedingInProgress)
        {
            _logger.Info("OnDestroy: feed in progress - completing feed early.");
            CompleteFeedNow();
        }
        
        if (_idleTimeoutCoroutine != null)
        {
            StopCoroutine(_idleTimeoutCoroutine);
            _idleTimeoutCoroutine = null;
        }
        
        if (_feedCoroutine != null)
        {
            StopCoroutine(_feedCoroutine);
            _feedCoroutine = null;
        }
    }
    
    private void OnStateChange()
    {
        _logger.Info($"State change -> {_millState.Value}");
        if (!IsOperational)
        {
            EnterIdle();
            return;
        }
        switch (_millState.Value)
        {
            case MillStates.Idle:
                EnterIdle();
                break;
            case MillStates.Running:
                EnterRunning();
                break;
        }
    }

    private void EnterIdle()
    {
        _logger.Verbose("EnterIdle: playing Idle on body + log, stopping idle timer.");
        _millBodyAnimator.Play("Idle");
        _logAnimator.Play("Idle");

        if (_idleTimeoutCoroutine != null)
        {
            StopCoroutine(_idleTimeoutCoroutine);
            _idleTimeoutCoroutine = null;
        }
    }

    private void EnterRunning()
    {
        _logger.Verbose("EnterRunning: playing Running on body, starting idle timer.");
        _millBodyAnimator.Play("Running");
        _logAnimator.Play("Idle");

        RestartIdleTimeout();
    }

    public bool CursorInteract(Vector3 cursorLocation)
    {
        if (!IsOperational) return RejectUnrepaired();
        _logger.Info($"CursorInteract: player interacted at {cursorLocation}, state={_millState.Value}, planks={GetActivePlankCount()}/10");

        int activePlanks = GetActivePlankCount();
        if (activePlanks > 0)
        {
            _logger.Verbose("CursorInteract: taking plank from stack.");
            return TakePlankFromStack();
        }

        if (_millState.Value == MillStates.Running)
        {
            _logger.Info("CursorInteract: no planks in stack - turning saw OFF.");
            _millState.Value = MillStates.Idle;
            return true;
        }

        _logger.Info("CursorInteract: turning saw ON.");
        _millState.Value = MillStates.Running;
        return true;
    }

    /// <summary>
    /// Lazy lookup of the player's carry component - resolved on first plank take,
    /// not during OnEnable (player may not exist yet when the mill enables).
    /// </summary>
    private PlayerCarry GetPlayerCarry()
    {
        if (_playerCarry == null)
        {
            GameObject _player = GameObject.FindGameObjectWithTag("Player");
            Assert.IsNotNull(_player, "Mill requires a Player tagged object in scene");
            _playerCarry = _player.GetComponent<PlayerCarry>();
            Assert.IsNotNull(_playerCarry, "Player object has no PlayerCarry component");
        }
        return _playerCarry;
    }

    /// <summary>
    /// Hands the topmost plank of the stack to the player's carry pile.
    /// Returns false if the player has no carry space left (command ignored).
    /// </summary>
    private bool TakePlankFromStack()
    {
        PlayerCarry playerCarry = GetPlayerCarry();
        if (playerCarry.HasEnoughSpace(_plankType.Weight) == false)
        {
            _logger.Info("TakePlank: rejected - player has no carry space.");
            return false;
        }

        int activeCount = GetActivePlankCount();
        _plankChildren[activeCount - 1].SetActive(false);

        var plankRecord = new SceneObjectRecord
        {
            PrefabId = "Plank",
            PersistentID = Guid.NewGuid().ToString(),
            Position = transform.position,
            StateJson = null
        };
        playerCarry.Push(new StoredWeightyObject(_plankType, plankRecord));

        if (_stackConfig != null && _stackConfig.RemoveSound != null)
            PlayerAudioManager.Instance.PlayOneShot(_stackConfig.RemoveSound);

        _logger.Info($"TakePlank: gave player a plank - stack now {activeCount - 1}/10.");
        if (_millState.Value == MillStates.Running)
            RestartIdleTimeout();
        return true;
    }

    private bool RejectUnrepaired()
    {
        Narrator.Instance?.PostMessage("the sawmill needs repairing first.");
        return false;
    }

    public bool TryAddItem(StoredWeightyObject item)
    {
        if (!IsOperational) return RejectUnrepaired();
        string itemName = item?.Type != null ? item.Type.name : "null";
        _logger.Info($"TryAddItem: player fed '{itemName}', state={_millState.Value}, feeding={_isFeedingInProgress}, planks={GetActivePlankCount()}/10");

        if (_isFeedingInProgress)
        {
            _logger.Info("TryAddItem: rejected - mill is mid-feed.");
            return false;
        }

        if (item.Type == _wetLogType)
        {
            _logger.Info("TryAddItem: rejected - log is wet.");
            Narrator.Instance?.PostMessage("only dry logs can be milled.");
            return false;
        }
        else if (item.Type == _dryLogType)
        {
            if (GetActivePlankCount() >= 10)
            {
                _logger.Info("TryAddItem: rejected - plank stack is full.");
                return false;
            }
            _logger.Info("TryAddItem: accepted dry log - saw on, starting feed.");
            if (_stackConfig != null && _stackConfig.InsertSound != null)
                PlayerAudioManager.Instance.PlayOneShot(_stackConfig.InsertSound);
            // Must happen before the feed starts: EnterRunning plays Idle on the log animator
            _millState.Value = MillStates.Running;
            RestartIdleTimeout();
            StartFeedCoroutine();
            return true;
        }
        else
        {
            _logger.Info("TryAddItem: rejected - item is not a log.");
            return false;
        }
    }

    private void RestartIdleTimeout()
    {
        _logger.Verbose($"RestartIdleTimeout: saw will shut off after {_idleTimeoutSeconds}s of inactivity.");
        if (_idleTimeoutCoroutine != null)
        {
            StopCoroutine(_idleTimeoutCoroutine);
            _idleTimeoutCoroutine = null;
        }
        _idleTimeoutCoroutine = StartCoroutine(IdleTimeoutCoroutine());
    }

    private IEnumerator IdleTimeoutCoroutine()
    {
        yield return new WaitForSeconds(_idleTimeoutSeconds);
        _logger.Info($"IdleTimeout: {_idleTimeoutSeconds}s of inactivity elapsed - shutting saw off.");
        _millState.Value = MillStates.Idle;
        _idleTimeoutCoroutine = null;
    }
    
    private void StartFeedCoroutine()
    {
        if (_feedCoroutine != null)
        {
            StopCoroutine(_feedCoroutine);
            _feedCoroutine = null;
        }
        _feedCoroutine = StartCoroutine(FeedCoroutine());
    }
    
    private IEnumerator FeedCoroutine()
    {
        _isFeedingInProgress = true;
        _logAnimator.Play("Feeding");

        float feedDuration = _logAnimator.GetClipLength("Feeding");
        if (feedDuration <= 0f)
        {
            _logger.Warning("FeedCoroutine: 'Feeding' clip length was 0 - falling back to 1s.");
            feedDuration = 1f;
        }
        _logger.Info($"FeedCoroutine: feeding animation started, waiting {feedDuration}s.");
        yield return new WaitForSeconds(feedDuration);

        AddPlankIfNotFull();
        _logAnimator.Play("Idle");

        _isFeedingInProgress = false;
        _feedCoroutine = null;
        _logger.Info("FeedCoroutine: feed complete, log returned to Idle.");
    }

    private void CompleteFeedNow()
    {
        _logger.Info("CompleteFeedNow: finishing in-progress feed immediately.");
        AddPlankIfNotFull();
        _isFeedingInProgress = false;

        if (_feedCoroutine != null)
        {
            StopCoroutine(_feedCoroutine);
            _feedCoroutine = null;
        }

        _logAnimator.Play("Idle");
    }

    private void AddPlankIfNotFull()
    {
        int activeCount = GetActivePlankCount();
        if (activeCount < _plankChildren.Count)
        {
            _plankChildren[activeCount].SetActive(true);
            _logger.Info($"AddPlank: plank added - stack now {activeCount + 1}/{_plankChildren.Count}.");
        }
        else
        {
            _logger.Warning("AddPlank: stack already full - plank discarded.");
        }
    }

    private int GetActivePlankCount()
    {
        int count = 0;
        for (int i = 0; i < _plankChildren.Count; i++)
        {
            if (_plankChildren[i].activeSelf)
            {
                count++;
            }
        }
        return count;
    }

    private void RestorePlankCount(int plankCount)
    {
        _logger.Info($"RestorePlankCount: restoring {plankCount}/{_plankChildren.Count} planks.");
        for (int i = 0; i < _plankChildren.Count; i++)
        {
            if (i < plankCount)
            {
                _plankChildren[i].SetActive(true);
            }
            else
            {
                _plankChildren[i].SetActive(false);
            }
        }
    }
}