using System.Collections;
using System.Collections.Generic;
using DG.Tweening;
using Newtonsoft.Json;
using UnityEngine;
using ReactiveUnity;
using System;

// Used for 4 different prefabs (different rod facing directions)
// Hence there is lots of serialized members
public class PlacedMountedRod : MonoBehaviour, InteractInput.IInteractable, ISceneSaveable
{
    private class PlacedMountedRodSaveData {
        public bool fishOnState;
    }
    [SerializeField] private string _identifier;
    
    [Header("Sprite Options")]
    [SerializeField] private Sprite _onSprite;
    [SerializeField] private Sprite _offSprite;
    [SerializeField] private Sprite _onSelectedSprite;
    [SerializeField] private Sprite _offSelectedSprite;

    [Header("Behavioural Options")]
    [SerializeField] private float _minChangeInterval = 3;
    [SerializeField] private float _maxChangeInterval = 10;

    [Header("Shake Options")]
    [SerializeField] private float _shakeDuration = 1;
    [SerializeField] private float _shakeStrength = 1;
    [SerializeField] private int _shakeVibrato = 10;
    [SerializeField] private float _shakeRandomness = 90;
    private Inventory _inventory;
    private SpriteRenderer _spriteRenderer;
    private Reactive<bool> _fishOn = new Reactive<bool>(false);
    private Reactive<bool> _selected = new Reactive<bool>(false);
    private FishingGame _fishBar;
    private Coroutine _changeStateRoutine;
    private InteractInput _activeGridCell;
    private List<Action> _unsubscribeHooks = new();

    public Collider2D ObjCollider {
        get {
            Collider2D _collider = GetComponent<Collider2D>();
            if (_collider != null) {
                return _collider;
            }
            else {
                Debug.LogError("PlacedMountedRod does not have a collider component");
                return null;
            }
        }
    }

    public string Identifier {
        get {
            if (_identifier == null) {
                Debug.LogError("PlacedMountedRod does not have an identifier.");
            }
            return _identifier;
        }
    }

    public int State { 
        get => _fishOn.Value ? 1 : 0;
        set => _fishOn.Value = value == 1; 
    }

    private void Awake()
    {
        // References
        _activeGridCell = GameObject.FindWithTag("ActiveGridCell").GetComponent<InteractInput>();
        _inventory = GameObject.FindWithTag("Inventory").GetComponent<Inventory>();
        _fishBar = GameObject.FindWithTag("Player").GetComponentInChildren<FishingGame>(true);
        _changeStateRoutine = StartCoroutine(ChangeStateRoutine());
        _spriteRenderer = WorldObjectVisual.RendererFor(this);
    }
    
    private void OnEnable() {
        // Reactive
        _unsubscribeHooks.Add(_fishOn.OnChange((_, curr) => ChangeSprite(curr, _selected.Value)));
        _unsubscribeHooks.Add(_fishOn.OnChange((_, curr) => Shake()));
        _unsubscribeHooks.Add(_selected.OnChange((_, selected) => ChangeSprite(_fishOn.Value, selected)));

        ChangeSprite(_fishOn.Value, _selected.Value);
    }

    private void OnDisable() {
        foreach (var hook in _unsubscribeHooks)
            hook();
    }

    private void Shake()
    {
        WorldObjectVisual.AnchorFor(this).DOShakePosition(_shakeDuration, _shakeStrength, _shakeVibrato, _shakeRandomness);
    }

    private IEnumerator ChangeStateRoutine()
    {
        while (true)
        {
            yield return new WaitForSeconds(UnityEngine.Random.Range(_minChangeInterval, _maxChangeInterval));
            _fishOn.Value = !_fishOn.Value;
        }
    }

    private void ChangeSprite(bool fishOn, bool selected)
    {
        if (fishOn)
        {
            _spriteRenderer.sprite = selected ? _onSelectedSprite : _onSprite;
        }
        else
        {
            _spriteRenderer.sprite = selected ? _offSelectedSprite : _offSprite;
        }
    }

    private void Update()
    {
        List<Collider2D> _results = new List<Collider2D>();
        //Physics2D.OverlapBox(_activeGridCell.GetActiveCursorLocation() + new Vector3(0.5f, 0.5f, 0f), new Vector2(1, 1), 0, new ContactFilter2D().NoFilter(), _results);

        bool _found = false;
        foreach (var _result in _results)
        {
            var _rod = _result.gameObject.GetComponent<PlacedMountedRod>();
            if (_rod == this)
            {
                _found = true;
                _selected.Value = true;
            }
        }

        if (!_found)
        {
            _selected.Value = false;
        }
    }

    public bool CursorInteract(Vector3 cursorLocation)
    {
        if (!_fishOn.Value) {
            Shake();
            return true;
        }

        StopCoroutine(_changeStateRoutine);
        //_inventory.TryAddItem("MountedRod", 1);
        _fishBar.Play();
        Destroy(gameObject);
        return true;
    }

    private string _persistentID;
    public string PrefabId => _identifier;
    public string PersistentID { get => _persistentID; set => _persistentID = value; }

    public string CaptureState()
    {
        var _extendedData = new PlacedMountedRodSaveData {
            fishOnState = _fishOn.Value            
        };
        return JsonConvert.SerializeObject(_extendedData);
    }

    public void RestoreState(string json)
    {
        var _extendedData = JsonConvert.DeserializeObject<PlacedMountedRodSaveData>(json);
        _fishOn.Value = _extendedData.fishOnState;
    }

    public void ResetState() { }
}