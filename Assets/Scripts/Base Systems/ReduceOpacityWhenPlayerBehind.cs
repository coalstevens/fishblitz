using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Assertions;
using UnityEngine.Rendering;
using UnityEngine.UI;

[RequireComponent(typeof(Collider2D))]
public class ReduceOpacityWhenPlayerBehind : MonoBehaviour
{
    [SerializeField, Range(0f, 1f)] private float _fadedOpacity = 0.5f;
    [SerializeField, Min(0f)] private float _fadeDuration = 0.5f;
    [Tooltip("Visual owner: SpriteRenderer, SortingGroup, CanvasGroup, Image or IPlayerOcclusionVisual. Never inferred from hierarchy.")]
    [SerializeField] private Transform _visualTarget;

    private Collider2D _sensor;
    private SortingGroup _sortingGroup;
    private readonly List<SpriteRenderer> _sprites = new();
    private readonly Dictionary<SpriteRenderer, float> _spriteAlphas = new();
    private Image _image;
    private CanvasGroup _canvasGroup;
    private IPlayerOcclusionVisual _opacityVisual;
    private float _originalAlpha;
    private readonly List<Collider2D> _overlaps = new();
    private bool _initialized;
    private bool _dirty = true;
    private bool _occupied;
    private float _blend;

    private void Start() => Initialize();
    private void OnEnable() => _dirty = true;

    private void Initialize()
    {
        if (_initialized) return;
        _sensor = GetComponent<Collider2D>();
        Assert.IsNotNull(_visualTarget, "Fade sensor needs an explicit visual target.");
        Assert.IsTrue(_sensor.isTrigger, "Fade sensor must be a trigger.");
        if (_visualTarget == null) { enabled = false; return; }
        _opacityVisual = _visualTarget.GetComponent<IPlayerOcclusionVisual>();
        if (_opacityVisual != null)
            _originalAlpha = 1f;
        else if (_visualTarget.TryGetComponent<SortingGroup>(out _sortingGroup))
            _visualTarget.GetComponentsInChildren(true, _sprites);
        else if (_visualTarget.TryGetComponent<SpriteRenderer>(out var sprite))
            _sprites.Add(sprite);
        else if (_visualTarget.TryGetComponent<CanvasGroup>(out _canvasGroup))
            _originalAlpha = _canvasGroup.alpha;
        else if (_visualTarget.TryGetComponent<Image>(out _image))
            _originalAlpha = _image.color.a;
        else
        {
            Debug.LogError("Fade target needs a SpriteRenderer, SortingGroup, CanvasGroup, Image or IPlayerOcclusionVisual.", this);
            enabled = false;
            return;
        }
        RememberSpriteAlphas();
        _initialized = true;
        _dirty = true;
    }

    /// <summary>Dynamic visual bounds can move the sensor without a physics enter/exit yet.</summary>
    public void InvalidateOverlap() => _dirty = true;

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (WorldSensorActors.IsPlayerBody(other)) _dirty = true;
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        // Disabled/destroyed posture colliders still need to invalidate the cached overlap.
        if (_occupied || WorldSensorActors.IsPlayerBody(other)) _dirty = true;
    }

    private void LateUpdate()
    {
        Initialize();
        if (!_initialized) return;
        if (_sortingGroup != null)
        {
            // Box quantity text pools glyph renderers after Start and rewrites their
            // colors on content changes. Track new glyphs without frame allocations.
            _visualTarget.GetComponentsInChildren(true, _sprites);
            RememberSpriteAlphas();
        }
        foreach (var collider in _overlaps)
            if (!WorldSensorActors.IsPlayerBody(collider)) { _dirty = true; break; }
        if (!_sensor.enabled) { _occupied = false; _dirty = true; }
        else if (_dirty)
        {
            // Reconcile once after changes, not once per tree per physics step. This also
            // collapses compound-collider exits/enters and posture swaps into one decision.
            Physics2D.SyncTransforms();
            _sensor.Overlap(new ContactFilter2D { useLayerMask = true,
                layerMask = LayerMask.GetMask("Characters"), useTriggers = false }, _overlaps);
            _occupied = false;
            for (int i = _overlaps.Count - 1; i >= 0; i--)
                if (!WorldSensorActors.IsPlayerBody(_overlaps[i])) _overlaps.RemoveAt(i);
            _occupied = _overlaps.Count > 0;
            _dirty = false;
        }
        float next = _fadeDuration <= 0f ? (_occupied ? 1f : 0f)
            : Mathf.MoveTowards(_blend, _occupied ? 1f : 0f, Time.deltaTime / _fadeDuration);
        if (next != _blend || next > 0f) { _blend = next; Apply(); }
    }

    private void RememberSpriteAlphas()
    {
        foreach (var sprite in _sprites)
            if (sprite != null && !_spriteAlphas.ContainsKey(sprite)) _spriteAlphas.Add(sprite, sprite.color.a);
    }

    private float Alpha(float original) => Mathf.Lerp(original, Mathf.Min(original, _fadedOpacity), _blend);

    private void Apply()
    {
        foreach (var pair in _spriteAlphas)
        {
            if (pair.Key == null) continue;
            Color color = pair.Key.color;
            color.a = Alpha(pair.Value);
            pair.Key.color = color;
        }
        if (_image != null) { Color color = _image.color; color.a = Alpha(_originalAlpha); _image.color = color; }
        if (_canvasGroup != null) _canvasGroup.alpha = Alpha(_originalAlpha);
        if (_opacityVisual is MonoBehaviour owner && owner != null)
            _opacityVisual.SetOcclusionOpacity(Mathf.Lerp(1f, _fadedOpacity, _blend));
    }

    private void OnDisable()
    {
        _blend = 0f;
        if (_initialized) Apply();
        _overlaps.Clear();
        _occupied = false;
        _dirty = true;
    }
}
