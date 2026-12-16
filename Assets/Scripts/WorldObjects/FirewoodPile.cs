using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using ReactiveUnity;
using UnityEngine;
using UnityEngine.Assertions;

public class FirewoodPile : MonoBehaviour, IWeightyObjectSource, ISceneSaveable
{
    private class LogPileSaveData
    {
        public int NumLogs;
    }

    private const string IDENTIFIER = "FirewoodPile";
    [SerializeField] private Reactive<int> _numLogs = new Reactive<int>(4);
    [SerializeField] private List<Sprite> _sprites = new();
    [Tooltip("Renderer on the Visual sort-anchor child; gameplay/occupancy stay on the placement root.")]
    [SerializeField] private SpriteRenderer _spriteRenderer;
    private List<Action> _unsubscribeCBs = new();

    private void Awake()
    {
        // Legacy scene-owned piles may still have their renderer on the root.
        if (_spriteRenderer == null) _spriteRenderer = WorldObjectVisual.RendererFor(this);
        Assert.IsNotNull(_spriteRenderer);
        UpdateRackSprite();
    }

    private void OnEnable()
    {
        _unsubscribeCBs.Add(_numLogs.OnChange((prev, curr) => UpdateRackSprite()));
    }

    private void OnDisable()
    {
        foreach (var _cb in _unsubscribeCBs)
            _cb();
        _unsubscribeCBs.Clear();
    }

    private void UpdateRackSprite()
    {
        if (_numLogs.Value <= 0)
            return;
        _spriteRenderer.sprite = _sprites[_numLogs.Value - 1];
    }

    public bool CursorInteract(Vector3 cursorLocation)
    {
        if (!isActiveAndEnabled || _numLogs.Value <= 0) return false;
        var player = GameObject.FindGameObjectWithTag("Player");
        Assert.IsNotNull(player);
        var carry = player.GetComponent<PlayerCarry>();
        Assert.IsNotNull(carry);
        if (!carry.TryReceiveWeightyObject(FirewoodHeavyObjects.CreateStored(transform.position)))
        {
            PlayerDialogue.Instance.PostMessage("I'm all full up");
            return false;
        }

        _numLogs.Value--;
        if (_numLogs.Value == 0)
        {
            // Release occupancy/interaction immediately, before deferred destruction.
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
        return true;
    }

    private string _persistentID;
    public string PrefabId => IDENTIFIER;
    public string PersistentID { get => _persistentID; set => _persistentID = value; }

    public string CaptureState()
    {
        var _extendedData = new LogPileSaveData()
        {
            NumLogs = _numLogs.Value,
        };
        return JsonConvert.SerializeObject(_extendedData);
    }

    public void RestoreState(string json)
    {
        var _extendedData = JsonConvert.DeserializeObject<LogPileSaveData>(json);
        _numLogs.Value = _extendedData.NumLogs;
        // A same-frame save can still contain a pile awaiting deferred destruction.
        if (_numLogs.Value <= 0)
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
    }

    public void ResetState() { }
}
