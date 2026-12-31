using System;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Assertions;

/// <summary>One accepted hit per art frame, independent of projectile damage.</summary>
[DisallowMultipleComponent]
public sealed class BreakableTarget : MonoBehaviour, IDamageable, ISceneSaveable
{
    public enum DamageStage { Intact, Cracked_1, Cracked_2, Broken }

    [Serializable]
    private sealed class LayerFrames
    {
        public SpriteRenderer Renderer;
        public Sprite[] Frames = new Sprite[4];
    }

    [Serializable]
    private sealed class StateData
    {
        public DamageStage Stage;
    }

    [SerializeField] private Collider2D _faceCollider;
    [SerializeField] private Hurtbox _hurtbox;
    [SerializeField] private ReduceOpacityWhenPlayerBehind _fadeSensor;
    [SerializeField] private LayerFrames[] _layers;
    private DamageStage _stage;

    public DamageStage Stage => _stage;
    public bool IsVulnerable => isActiveAndEnabled && _stage != DamageStage.Broken;
    public string PrefabId => "Target";
    public string PersistentID { get; set; }

    private void Awake()
    {
        Assert.IsNotNull(_faceCollider);
        Assert.IsNotNull(_hurtbox);
        Assert.IsNotNull(_fadeSensor);
        Assert.IsNotNull(_layers);
        foreach (var layer in _layers)
        {
            Assert.IsNotNull(layer.Renderer);
            Assert.AreEqual(4, layer.Frames.Length);
        }
    }

    private void OnEnable() => ApplyStage();

    public void TakeDamage(in Damage damage)
    {
        if (!IsVulnerable || !damage.IsValid) return;
        // Commit before presentation; a broken target cannot accept reentrant hits.
        _stage++;
        ApplyStage();
    }

    private void ApplyStage()
    {
        foreach (var layer in _layers)
        {
            var sprite = layer.Frames[(int)_stage];
            layer.Renderer.sprite = sprite;
            layer.Renderer.enabled = sprite != null;
        }
        bool intact = _stage != DamageStage.Broken;
        _faceCollider.enabled = intact;
        _hurtbox.enabled = intact;
        // Disable the whole sensor: OnDisable restores opacity and clears overlaps.
        _fadeSensor.gameObject.SetActive(intact);
    }

    public string CaptureState() => JsonConvert.SerializeObject(new StateData { Stage = _stage });

    public void RestoreState(string json)
    {
        var state = JsonConvert.DeserializeObject<StateData>(json);
        _stage = (DamageStage)Mathf.Clamp((int)(state?.Stage ?? DamageStage.Intact), 0, 3);
        ApplyStage();
    }

    public void ResetState()
    {
        _stage = DamageStage.Intact;
        ApplyStage();
    }
}
