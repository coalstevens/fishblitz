using ReactiveUnity;
using UnityEngine;
using UnityEngine.Assertions;

/// <summary>Scene-created, world-size health strip using the reload bar's sprite/material.</summary>
public class CombatHealthBar : MonoBehaviour
{
    private const float DamageDelay = 0.2f;
    private const float DamageDrainPerSecond = 0.8f;

    private Reactive<float> _health;
    private float _maximum;
    private float _heightAboveActor;
    private float _width;
    private float _height;
    private SpriteRenderer _background;
    private SpriteRenderer _fill;
    private SpriteRenderer _damage;
    private float _previousFraction;
    private float _damageFraction;
    private float _damageDelayRemaining;

    public static CombatHealthBar Create(Transform actor, Reactive<float> health, float maximum,
        SpriteRenderer style, float heightAboveActor)
    {
        Assert.IsNotNull(actor);
        Assert.IsNotNull(style);
        Assert.IsNotNull(style.sprite);
        Assert.IsTrue(maximum > 0f);
        var root = new GameObject("Health bar");
        root.transform.SetParent(actor, false);
        var bar = root.AddComponent<CombatHealthBar>();
        bar._health = health;
        bar._maximum = maximum;
        bar._heightAboveActor = heightAboveActor;
        bar._width = style.sprite.bounds.size.x;
        bar._height = style.sprite.bounds.size.y;
        bar._background = bar.CreateStrip(style, "Background", new Color(0.18f, 0.02f, 0.02f), 1);
        bar._damage = bar.CreateStrip(style, "Damage", new Color(1f, 0.8f, 0.1f), 2);
        bar._fill = bar.CreateStrip(style, "Health", new Color(0.95f, 0.1f, 0.1f), 3);
        bar._previousFraction = bar._damageFraction = Mathf.Clamp01(health.Value / maximum);
        bar.LateUpdate();
        return bar;
    }

    private SpriteRenderer CreateStrip(SpriteRenderer style, string label, Color color, int order)
    {
        var renderer = new GameObject(label).AddComponent<SpriteRenderer>();
        renderer.transform.SetParent(transform, false);
        renderer.sprite = style.sprite;
        renderer.sharedMaterial = style.sharedMaterial;
        renderer.sortingLayerID = style.sortingLayerID;
        renderer.sortingOrder = style.sortingOrder + order;
        renderer.color = color;
        return renderer;
    }

    private void LateUpdate()
    {
        if (_health == null) return;
        // Keep strips horizontal and the same world size, including on the half-scale chaser.
        Transform actor = transform.parent;
        transform.position = actor.position + Vector3.up * _heightAboveActor;
        transform.rotation = Quaternion.identity;
        Vector3 parentScale = actor.lossyScale;
        transform.localScale = new Vector3(1f / Mathf.Max(0.0001f, Mathf.Abs(parentScale.x)),
            1f / Mathf.Max(0.0001f, Mathf.Abs(parentScale.y)), 1f);
        float fraction = Mathf.Clamp01(_health.Value / _maximum);
        UpdateDamageTrail(fraction, Time.deltaTime);
        bool alive = _health.Value > 0f;
        _background.enabled = alive;
        _damage.enabled = alive;
        _fill.enabled = alive;
        SetStrip(_background, _width);
        SetStrip(_damage, _width * _damageFraction);
        SetStrip(_fill, _width * fraction);
    }

    private void UpdateDamageTrail(float fraction, float deltaTime)
    {
        if (fraction > _previousFraction || fraction <= 0f)
        {
            // Healing, encounter resets and death must not retain stale damage.
            _damageFraction = fraction;
            _damageDelayRemaining = 0f;
        }
        else if (fraction < _previousFraction)
        {
            _damageFraction = Mathf.Max(_damageFraction, _previousFraction);
            _damageDelayRemaining = DamageDelay;
        }
        else
        {
            float drainTime = Mathf.Max(0f, deltaTime - _damageDelayRemaining);
            _damageDelayRemaining = Mathf.Max(0f, _damageDelayRemaining - deltaTime);
            _damageFraction = Mathf.MoveTowards(_damageFraction, fraction, DamageDrainPerSecond * drainTime);
        }
        _previousFraction = fraction;
    }

    private void SetStrip(SpriteRenderer renderer, float width)
    {
        Bounds bounds = renderer.sprite.bounds;
        Vector3 scale = new(width / bounds.size.x, _height / bounds.size.y, 1f);
        renderer.transform.localScale = scale;
        // Anchor depletion at the left edge regardless of the sprite's authored pivot.
        renderer.transform.localPosition = new Vector3(-_width * 0.5f, -_height * 0.5f, 0f)
            - Vector3.Scale(bounds.min, scale);
    }

    private void OnDisable()
    {
        if (_background != null) _background.enabled = false;
        if (_fill != null) _fill.enabled = false;
        if (_damage != null) _damage.enabled = false;
        _damageFraction = _previousFraction = _health == null ? 0f : Mathf.Clamp01(_health.Value / _maximum);
        _damageDelayRemaining = 0f;
    }
}
