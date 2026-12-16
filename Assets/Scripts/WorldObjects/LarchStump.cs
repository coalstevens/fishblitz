using System;
using System.Collections;
using System.Collections.Generic;
using Newtonsoft.Json;
using ReactiveUnity;
using UnityEngine;

public class LarchStump : MonoBehaviour, InteractInput.IInteractable, Axe.IUseableWithAxe, ISceneSaveable, BirdBrain.IPerchableLowElevation
{
    private const string IDENTIFIER = "LarchStump";
    private enum StumpStates { AxeIn, LogOn, Splitting, Idle };
    private class StumpSaveData
    {
        public StumpStates State;
    }

    [SerializeField] private Sprite _axeIn;
    [SerializeField] private Sprite _logOn;
    [SerializeField] private Sprite _idle;
    [SerializeField] private Reactive<StumpStates> _state = new Reactive<StumpStates>(StumpStates.Idle);
    [SerializeField] private SoundData _fallingSplitWoodSound;
    [SerializeField] private AudioSource _audioSource;
    [SerializeField] private Collider2D _birdPerchTarget;
    [SerializeField] private Inventory _inventory;
    [SerializeField] private Inventory.Item _dryLog;
    [SerializeField] private Inventory.Item _axe;
    private SpriteRenderer _spriteRenderer;
    private Animator _animator;
    private List<Action> _unsubscribeHooks = new();
    private bool _isBirdPerched = false;

    private void Awake()
    {
        _spriteRenderer = WorldObjectVisual.RendererFor(this);
        _animator = WorldObjectVisual.AnimatorFor(this);
        _animator.enabled = false;
    }

    private void OnEnable()
    {
        _unsubscribeHooks.Add(_state.OnChange((curr, prev) => OnStateChange()));
        OnStateChange();
    }

    private void OnDisable()
    {
        foreach (var _hook in _unsubscribeHooks)
            _hook();
        _unsubscribeHooks.Clear();
        StopAllCoroutines();
    }

    void OnStateChange()
    {
        switch (_state.Value)
        {
            case StumpStates.AxeIn:
                _spriteRenderer.sprite = _axeIn;
                return;
            case StumpStates.LogOn:
                _spriteRenderer.sprite = _logOn;
                return;
            case StumpStates.Splitting:
                _animator.enabled = true;
                _animator.Play("Splitting", 0, 0f);
                _animator.Update(0f); // Resolve the split clip before its coroutine reads the duration.
                StartCoroutine(WaitForAnimationThenSpawnFirewood());
                return;
            case StumpStates.Idle:
                _spriteRenderer.sprite = _idle;
                return;
            default:
                Debug.LogError("LarchStump state machine defaulted.");
                break;
        }
    }

    private Vector3[] GetFirewoodSpawnPositions()
    {
        // Positions were determined via trial and error to match spawn location with splitting animation
        Vector3 origin = WorldObjectVisual.AnchorFor(this).position;
        Vector3[] _spawnPositions = {
                                     origin + new Vector3(0.7f, 0.7f, 0),
                                     origin + new Vector3(-1.1f, 0.5f, 0),
                                     origin + new Vector3(0.9f, -0.3f, 0),
                                    };
        return _spawnPositions;
    }

    public void OnUseAxe()
    {
        if (_state.Value == StumpStates.LogOn)
            _state.Value = StumpStates.Splitting;
    }

    public bool TryLoadLog()
    {
        if (_state.Value == StumpStates.Idle)
        {
            _state.Value = StumpStates.LogOn;
            return true;
        }
        return false;
    }

    private IEnumerator WaitForAnimationThenSpawnFirewood()
    {
        // Let animation play, and add split wood sound effext in the middle.
        float _animationLength = _animator.GetCurrentAnimatorStateInfo(0).length;
        yield return new WaitForSeconds(_animationLength - 0.2f);
        AudioManager.PlaySFX(_audioSource, _fallingSplitWoodSound);
        yield return new WaitForSeconds(_animationLength - (_animationLength - 0.2f));

        // spawn firewood
        Vector3[] _spawnPositions = GetFirewoodSpawnPositions();
        // Plan the whole yield together. If blocked, keep the loaded log for another chop.
        bool spawned = FirewoodHeavyObjects.TrySpawn(_spawnPositions);
        if (!spawned) PlayerDialogue.Instance.PostMessage("There's no room for the split wood.");

        // stop animator
        _animator.StopPlayback();
        _animator.enabled = false;
        _state.Value = spawned ? StumpStates.Idle : StumpStates.LogOn;
    }

    public bool CursorInteract(Vector3 cursorLocation)
    {
        switch (_state.Value)
        {
            case StumpStates.AxeIn:
                if (_inventory.TryAddItem(_axe, 1))
                {
                    _state.Value = StumpStates.Idle;
                    return true;
                }
                else
                    return false;
            case StumpStates.LogOn:
                if (_inventory.TryAddItem(_dryLog, 1))
                {
                    _state.Value = StumpStates.Idle;
                    return true;
                }
                else
                    return false;
            default:
                return false;
        }
    }

    private string _persistentID;
    public string PrefabId => IDENTIFIER;
    public string PersistentID { get => _persistentID; set => _persistentID = value; }

    public string CaptureState()
    {
        var _extendedData = new StumpSaveData()
        {
            State = _state.Value,
        };
        return JsonConvert.SerializeObject(_extendedData);
    }

    public void RestoreState(string json)
    {
        var _extendedData = JsonConvert.DeserializeObject<StumpSaveData>(json);
        _state.Value = _extendedData.State;
    }

    public void ResetState() { }

    public Vector2 GetPositionTarget()
    {
        Bounds bounds = _birdPerchTarget.bounds;
        Vector2 randomPoint;

        do
        {
            float x = UnityEngine.Random.Range(bounds.min.x, bounds.max.x);
            float y = UnityEngine.Random.Range(bounds.min.y, bounds.max.y);
            randomPoint = new Vector2(x, y);
        } while (!_birdPerchTarget.OverlapPoint(randomPoint));

        return randomPoint;
    }
    public int GetSortingOrder()
    {
        return _spriteRenderer.sortingOrder;
    }

    public void OnBirdEntry(BirdBrain bird)
    {
        // do nothing
    }

    public void OnBirdExit(BirdBrain bird)
    {
        _isBirdPerched = false;
    }

    public bool IsThereSpace()
    {
        return !_isBirdPerched;
    }

    public void ReserveSpace(BirdBrain bird)
    {
        _isBirdPerched = true;
    }
}